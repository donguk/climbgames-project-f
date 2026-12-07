using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 화면 줄: 채비 물리의 구간마다 보기 전용 체인(LineChain)을 두고, 그 점들을 이어 LineRenderer 하나로 그림
    // 물리에 영향을 주지 않음. FishingRig 이 LateUpdate 에 보간한 노드 위치와 스냅샷을 넘김.
    // 수면·지면 높이는 구간 양 끝 노드의 값만 씀 (구간 중간의 지형은 보지 않음)
    // 늘어진 구간은 체인 점 사이를 곡선(LineSmoothing)으로 이어 그림. 노드에서는 줄이 실제로 꺾이므로 구간마다 따로 이음.
    [RequireComponent(typeof(LineRenderer))]
    public class FishingLineView : MonoBehaviour
    {
        private const float MinForce = 1e-7f;   // 이보다 작은 힘(N)은 방향을 알 수 없는 것으로 봄

        [Tooltip("팁 쪽 구간(릴로 길이가 바뀌는 구간)의 점 개수")]
        [SerializeField, Range(LineChain.MinPointCount, 64)] private int tipSpanPointCount = 32;
        [Tooltip("나머지 구간의 점 개수")]
        [SerializeField, Range(LineChain.MinPointCount, 64)] private int spanPointCount = 16;
        [Tooltip("늘어진 구간에서 체인 점 사이를 곡선으로 나누는 수 (1 이면 직선으로 이음)")]
        [SerializeField, Range(LineSmoothing.MinSubdivision, LineSmoothing.MaxSubdivision)] private int curveSubdivision = 4;

        private readonly List<LineChain> chains = new List<LineChain>();    // 구간 순서 (spanCount 개만 씀, 나머지는 다시 쓰려고 둠)
        private readonly List<float> upperAngles = new List<float>();
        private readonly List<float> lowerAngles = new List<float>();
        private LineRenderer lineRenderer;
        private Vector3[] positions = new Vector3[0];
        private int positionCount;
        private int spanCount;
        private float updateMilliseconds;

        public int SpanCount => spanCount;
        // 이번 프레임에 그린 점 (PositionCount 개, 팁에서 바늘 순서)
        public Vector3[] Positions => positions;
        public int PositionCount => positionCount;
        // 마지막 Apply 에 걸린 시간 (ms)
        public float UpdateMilliseconds => updateMilliseconds;

        void Awake()
        {
            lineRenderer = GetComponent<LineRenderer>();
            lineRenderer.useWorldSpace = true;
            if (spanCount == 0)
                lineRenderer.enabled = false;
        }

        // 구간에 맞춰 체인을 준비 (줄 굵기·밀도는 구간 값). 체인은 다음 Apply 에 계산 곡선 위에 놓임.
        public void Build(IReadOnlyList<RigSpan> spans)
        {
            spanCount = spans != null ? spans.Count : 0;
            upperAngles.Clear();
            lowerAngles.Clear();

            int total = 0;
            for (int i = 0; i < spanCount; i++)
            {
                if (i >= chains.Count)
                    chains.Add(new LineChain());

                RigSpan span = spans[i];
                chains[i].Configure(i == 0 ? tipSpanPointCount : spanPointCount, span.LineDiameter, span.LineDensity);
                chains[i].Reset();
                upperAngles.Add(-1f);
                lowerAngles.Add(-1f);

                // 이웃 구간은 끝 점을 함께 씀 (버퍼는 모든 구간을 곡선으로 나눌 때의 개수)
                total += LineSmoothing.GetCount(chains[i].PointCount, curveSubdivision) - (i > 0 ? 1 : 0);
            }

            if (positions.Length < total)
                positions = new Vector3[total];
            positionCount = 0;

            if (lineRenderer == null)
                lineRenderer = GetComponent<LineRenderer>();
            lineRenderer.positionCount = 0;
            lineRenderer.enabled = spanCount > 0;
        }

        // 줄을 숨김
        public void Clear()
        {
            spanCount = 0;
            positionCount = 0;
            if (lineRenderer != null)
            {
                lineRenderer.positionCount = 0;
                lineRenderer.enabled = false;
            }
        }

        // 한 프레임: 체인을 풀고 그림
        // nodePositions 보간한 노드 위치 (노드 순서), restLengths 같은 비율로 보간한 구간 줄 길이 (구간 순서, null 이면 snapshot 값),
        // snapshot 가장 최근 스텝 결과, poleTip 로드 모델 끝 (줄의 첫 점, 없으면 팁 노드)
        // 줄 길이는 위치와 같은 시점 값이어야 함: 한 스텝 앞선 값을 쓰면 줄 길이가 빨리 바뀔 때 팽팽한 구간이 늘어진 줄로 보임
        public void Apply(IReadOnlyList<Vector3> nodePositions, IReadOnlyList<float> restLengths, RigSnapshot snapshot, Vector3 gravity, Vector3 wind, Vector3 current, Transform poleTip, float deltaTime)
        {
            if (spanCount == 0 || nodePositions == null || snapshot == null)
                return;

            long start = System.Diagnostics.Stopwatch.GetTimestamp();

            int count = Mathf.Min(spanCount, nodePositions.Count - 1);
            positionCount = 0;
            for (int i = 0; i < count; i++)
            {
                LineChain chain = chains[i];
                LineChainInput input = CreateInput(i, nodePositions, restLengths ?? snapshot.RestLengths, snapshot, gravity, wind, current);
                chain.Step(input, deltaTime);
                UpdateAngles(i, chain, input, snapshot);

                // 이웃 구간과 함께 쓰는 끝 점 자리부터 다시 씀 (같은 위치)
                int first = i > 0 ? positionCount - 1 : 0;
                positionCount = first + WritePoints(chain, input, first);
            }

            // 줄은 로드 모델 끝에서 시작 (팁 노드와의 틈은 FishingRig.TipGap 으로 봄)
            if (poleTip != null && positionCount > 0)
                positions[0] = poleTip.position;

            lineRenderer.positionCount = positionCount;
            lineRenderer.SetPositions(positions);

            updateMilliseconds = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        }

        // 구간의 점을 positions[start] 부터 쓰고 쓴 개수를 돌려줌. 늘어진 구간(체인이 섞인 구간)은 곡선으로 나눔.
        int WritePoints(LineChain chain, in LineChainInput input, int start)
        {
            Vector3[] points = chain.Positions;
            int written = chain.Blend < 1f && curveSubdivision > 1
                ? LineSmoothing.Smooth(points, chain.PointCount, curveSubdivision, positions, start)
                : 0;
            if (written == 0)
            {
                // 곡선만 쓰는 구간(직선이나 얕은 포물선)은 체인 점 그대로
                written = Mathf.Min(chain.PointCount, positions.Length - start);
                for (int k = 0; k < written; k++)
                    positions[start + k] = points[k];
                return written;
            }

            // 나눈 점도 지면 아래로 내려가지 않게 (양 끝은 그대로)
            if (input.hasGround)
            {
                for (int k = 1; k < written - 1; k++)
                {
                    float ground = Mathf.LerpUnclamped(input.upperGround, input.lowerGround, (float)k / (written - 1));
                    if (positions[start + k].y < ground)
                        positions[start + k].y = ground;
                }
            }
            return written;
        }

        // 구간의 체인 (진단용, 범위를 벗어나면 null)
        public LineChain GetChain(int span)
        {
            return span >= 0 && span < spanCount ? chains[span] : null;
        }

        // 화면 줄 끝이 나가는 방향과 물리가 계산한 힘 방향의 각도 차 (deg, 알 수 없으면 −1): 구간의 위쪽 끝, 아래쪽 끝
        public float GetUpperAngle(int span)
        {
            return span >= 0 && span < upperAngles.Count ? upperAngles[span] : -1f;
        }

        public float GetLowerAngle(int span)
        {
            return span >= 0 && span < lowerAngles.Count ? lowerAngles[span] : -1f;
        }

        static LineChainInput CreateInput(int span, IReadOnlyList<Vector3> nodePositions, IReadOnlyList<float> restLengths, RigSnapshot snapshot, Vector3 gravity, Vector3 wind, Vector3 current)
        {
            var input = new LineChainInput
            {
                upper = nodePositions[span],
                lower = nodePositions[span + 1],
                restLength = span < restLengths.Count ? restLengths[span] : Vector3.Distance(nodePositions[span], nodePositions[span + 1]),
                load = span < snapshot.Loads.Count ? snapshot.Loads[span] : Vector3.zero,
                gravity = gravity,
                wind = wind,
                current = current,
            };

            // 한쪽 끝에만 수면·지면이 있으면 그 값을 양쪽에 씀
            if (span + 1 < snapshot.WaterHeights.Count)
                input.hasWater = GetHeights(snapshot.WaterHeights[span], snapshot.WaterHeights[span + 1], out input.upperWater, out input.lowerWater);
            if (span + 1 < snapshot.GroundHeights.Count)
                input.hasGround = GetHeights(snapshot.GroundHeights[span], snapshot.GroundHeights[span + 1], out input.upperGround, out input.lowerGround);
            return input;
        }

        static bool GetHeights(float upper, float lower, out float upperHeight, out float lowerHeight)
        {
            bool hasUpper = float.IsFinite(upper);
            bool hasLower = float.IsFinite(lower);
            upperHeight = hasUpper ? upper : lower;
            lowerHeight = hasLower ? lower : upper;
            return hasUpper || hasLower;
        }

        // 물리가 구간 끝 노드에 주는 힘의 방향 = 장력 × 구간 방향 + 하중 × 줄 길이 / 2 (휜 줄의 끝 접선 방향)
        void UpdateAngles(int span, LineChain chain, in LineChainInput input, RigSnapshot snapshot)
        {
            upperAngles[span] = -1f;
            lowerAngles[span] = -1f;

            Vector3 offset = input.lower - input.upper;
            float distance = offset.magnitude;
            if (distance < 1e-6f || span >= snapshot.Tensions.Count)
                return;

            Vector3 pull = offset / distance * snapshot.Tensions[span];
            Vector3 halfLoad = input.load * (input.restLength * 0.5f);
            upperAngles[span] = GetAngle(pull + halfLoad, chain.UpperTangent);
            lowerAngles[span] = GetAngle(halfLoad - pull, chain.LowerTangent);
        }

        static float GetAngle(Vector3 force, Vector3 tangent)
        {
            if (force.IsFinite() == false || force.magnitude < MinForce || tangent == Vector3.zero)
                return -1f;
            return Vector3.Angle(force, tangent);
        }
    }
}
