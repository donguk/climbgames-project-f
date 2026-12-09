using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 화면 줄: 채비 물리가 가진 점(장비 노드 · 줄 점)만으로 LineRenderer 하나에 그림. 스스로 움직이는 상태가 없어 노드 · 줄 점이 멈추면 줄도 멈춤.
    // - 구간(노드 ~ 노드)마다 [위 노드, 줄 점들, 아래 노드] 를 구심 Catmull-Rom(LineSmoothing.Smooth) 곡선 하나로 이음
    // - 이웃 구간은 함께 쓰는 노드에서 만나 물리대로 꺾임 (찌는 연결구에 따로 매달려 줄 위에 없으므로 이어 그릴 장비가 없음)
    // - 줄 점이 없는 구간(짧은 구간, 줄 굵기 0, 순간 이동 직후)은 두 노드를 직선으로 이음. 모양을 추측해 더하지 않음(처진 포물선 없음)
    // 물리에 영향을 주지 않음. FishingRig 이 LateUpdate 에 보간한 노드 · 줄 점 위치와 스냅샷을 넘김.
    // 지면 높이는 환경이 있으면 그리기 직전 그린 점마다 지금 위치에서 조회 (레이캐스트 1번, 지면보다 SkipHeight 넘게 떠 있던 점은 지난 값을 씀).
    // 코어의 줄은 지형을 통과하므로(직선으로 장력 전달), 화면 줄만 지형 위로 휘어 그려짐
    [RequireComponent(typeof(LineRenderer))]
    public class FishingLineView : MonoBehaviour
    {
        private const float MinForce = 1e-7f;   // 이보다 작은 힘(N)은 방향을 알 수 없는 것으로 봄
        private const float SkipHeight = 0.5f;  // 지면보다 이만큼(m) 넘게 떠 있는 점은 지면을 다시 재지 않음
        private const float ResampleDistance = 0.25f;   // 지면을 잰 자리에서 옆으로 이만큼(m) 넘게 움직였으면 떠 있어도 다시 잼

        [Tooltip("물리 점 사이를 곡선으로 나누는 수 (1 이면 직선으로 이음)")]
        [SerializeField, Range(LineSmoothing.MinSubdivision, LineSmoothing.MaxSubdivision)] private int curveSubdivision = 4;

        private readonly List<float> upperAngles = new List<float>();
        private readonly List<float> lowerAngles = new List<float>();
        private readonly List<float[]> drawnGrounds = new List<float[]>();      // 구간 순서, 그린 점마다 아래 지면 높이 (m, 없으면 −무한대)
        private readonly List<Vector2[]> drawnSamples = new List<Vector2[]>();  // 구간 순서, 그린 점마다 지면을 잰 자리 (x, z)
        private readonly List<int> drawnCounts = new List<int>();               // 구간마다 지난 프레임에 그린 점 수 (다르면 drawnGrounds 를 다시 씀)
        private readonly List<int> spanFirsts = new List<int>();                // 구간 순서, 이번 프레임에 그린 첫 점 (positions 번호)
        private readonly List<int> spanWrittens = new List<int>();              // 구간 순서, 이번 프레임에 그린 점 수
        private readonly List<float> spanLengths = new List<float>();           // 구간 순서, 이번 프레임에 그린 꺾은선 길이 (m)
        private readonly List<int> spanPointCounts = new List<int>();           // 구간 순서, 이번 프레임에 그린 물리 줄 점 수 (0 이면 두 노드만 이음)
        private Vector3[] shape = new Vector3[0];                               // 구간 하나의 [위 노드, 줄 점들, 아래 노드]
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

        // 구간에 맞춰 준비
        public void Build(IReadOnlyList<RigSpan> spans)
        {
            spanCount = spans != null ? spans.Count : 0;
            upperAngles.Clear();
            lowerAngles.Clear();
            drawnCounts.Clear();
            spanFirsts.Clear();
            spanWrittens.Clear();
            spanLengths.Clear();
            spanPointCounts.Clear();

            for (int i = 0; i < spanCount; i++)
            {
                upperAngles.Add(-1f);
                lowerAngles.Add(-1f);
                drawnCounts.Add(-1);
                spanFirsts.Add(0);
                spanWrittens.Add(0);
                spanLengths.Add(0f);
                spanPointCounts.Add(0);
                if (i >= drawnGrounds.Count)
                {
                    drawnGrounds.Add(new float[0]);
                    drawnSamples.Add(new Vector2[0]);
                }
            }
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

        // 한 프레임: 구간마다 물리 점(노드 · 줄 점)을 곡선 하나로 이어 그림
        // nodePositions 보간한 노드 위치 (노드 순서), restLengths 같은 비율로 보간한 구간 줄 길이 (구간 순서, null 이면 snapshot 값, 진단 각도에만 씀),
        // snapshot 가장 최근 스텝 결과, poleTip 로드 모델 끝 (줄의 첫 점, 없으면 팁 노드)
        // environment 그린 점마다 지면을 조회할 환경 (null 이면 구간 양 끝 노드의 지면 높이를 직선으로 이음)
        // pointPositions 보간한 물리 줄 점 위치 (구간 i 의 점은 snapshot.PointStarts[i] 부터 snapshot.PointCounts[i] 개, null 이면 없음)
        public void Apply(IReadOnlyList<Vector3> nodePositions, IReadOnlyList<float> restLengths, RigSnapshot snapshot, Transform poleTip, RaycastFishingEnvironment environment, IReadOnlyList<Vector3> pointPositions = null)
        {
            if (spanCount == 0 || nodePositions == null || snapshot == null)
                return;

            long start = System.Diagnostics.Stopwatch.GetTimestamp();

            int count = Mathf.Min(spanCount, nodePositions.Count - 1);
            restLengths ??= snapshot.RestLengths;
            int subdivision = Mathf.Clamp(curveSubdivision, LineSmoothing.MinSubdivision, LineSmoothing.MaxSubdivision);
            EnsurePositions(count, snapshot, pointPositions, subdivision);

            positionCount = 0;
            for (int span = 0; span < count; span++)
            {
                // 앞 구간과 함께 쓰는 노드 자리부터 다시 씀 (같은 위치)
                int first = span > 0 ? positionCount - 1 : 0;
                positionCount = first + WriteSpan(span, nodePositions, snapshot, pointPositions, first, subdivision);
            }
            for (int i = 0; i < count; i++)
                UpdateAngles(i, nodePositions, restLengths, snapshot);

            // 지면 보정 (구간마다 따로, 구간 양 끝 노드는 그대로)
            float groundOffset = lineRenderer.widthMultiplier * 0.5f;
            for (int i = 0; i < count; i++)
            {
                if (environment != null)
                    ClampDrawnToGround(i, spanFirsts[i], spanWrittens[i], groundOffset, environment);
                else
                    ClampToNodeGround(i, spanFirsts[i], spanWrittens[i], groundOffset, snapshot);
            }

            // 줄은 로드 모델 끝에서 시작 (팁 노드와의 틈은 FishingRig.TipGap 으로 봄)
            if (poleTip != null && positionCount > 0)
                positions[0] = poleTip.position;

            lineRenderer.positionCount = positionCount;
            lineRenderer.SetPositions(positions);

            updateMilliseconds = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        }

        // 이번 프레임에 쓸 점 수만큼 positions 를 늘림 (줄 점 수는 실행 중 바뀜): 1 + (구간 수 + 줄 점 합) × 나눔 수
        void EnsurePositions(int count, RigSnapshot snapshot, IReadOnlyList<Vector3> pointPositions, int subdivision)
        {
            int total = 1;
            for (int i = 0; i < count; i++)
                total += (GetPointCount(i, snapshot, pointPositions) + 1) * subdivision;
            if (positions.Length < total)
                positions = new Vector3[Mathf.NextPowerOfTwo(total)];
        }

        // 구간 하나를 곡선으로 positions[first] 부터 쓰고 쓴 개수를 돌려줌. 그린 범위(spanFirsts · spanWrittens)도 채움
        int WriteSpan(int span, IReadOnlyList<Vector3> nodePositions, RigSnapshot snapshot, IReadOnlyList<Vector3> pointPositions, int first, int subdivision)
        {
            int points = GetPointCount(span, snapshot, pointPositions);
            int shapeCount = points + 2;
            if (shape.Length < shapeCount)
                shape = new Vector3[Mathf.NextPowerOfTwo(shapeCount)];

            int index = 0;
            shape[index++] = nodePositions[span];
            int pointStart = points > 0 ? snapshot.PointStarts[span] : 0;
            for (int k = 0; k < points; k++)
                shape[index++] = pointPositions[pointStart + k];
            shape[index++] = nodePositions[span + 1];

            int written = LineSmoothing.Smooth(shape, shapeCount, subdivision, positions, first);
            if (written == 0)
            {
                // 버퍼가 모자라면(EnsurePositions 가 맞추므로 일어나지 않아야 함) 물리 점을 그대로
                written = Mathf.Min(shapeCount, positions.Length - first);
                System.Array.Copy(shape, 0, positions, first, written);
            }

            spanPointCounts[span] = points;
            spanFirsts[span] = first;
            spanWrittens[span] = written;
            spanLengths[span] = GetLength(first, written);
            return written;
        }

        // 구간에 그릴 물리 줄 점 수 (값이 없거나 범위를 벗어나면 0)
        static int GetPointCount(int span, RigSnapshot snapshot, IReadOnlyList<Vector3> pointPositions)
        {
            if (pointPositions == null || span >= snapshot.PointCounts.Count || span >= snapshot.PointStarts.Count)
                return 0;
            int count = snapshot.PointCounts[span];
            int start = snapshot.PointStarts[span];
            return count > 0 && start >= 0 && start + count <= pointPositions.Count ? count : 0;
        }

        static float GetRestLength(int span, IReadOnlyList<float> restLengths, IReadOnlyList<Vector3> nodePositions)
        {
            float length = span < restLengths.Count ? restLengths[span] : 0f;
            return float.IsFinite(length) && length > 0f ? length : Vector3.Distance(nodePositions[span], nodePositions[span + 1]);
        }

        float GetLength(int first, int written)
        {
            float length = 0f;
            for (int k = 1; k < written; k++)
                length += Vector3.Distance(positions[first + k - 1], positions[first + k]);
            return length;
        }

        // 그리기 직전: 이번에 그린 점(positions[start] 부터 written 개)의 지금 위치 아래 지면을 재서, 지면 + offset 아래로 내려간 점을 올림 (구간 양 끝은 그대로)
        // 지난 프레임에 지면보다 SkipHeight 넘게 떠 있던 점은 다시 재지 않음
        // (지난 프레임 위치에서 잰 지면을 쓰면 줄을 땅에 댄 채 끌 때 한 프레임씩 지형 아래로 그려졌다 올라와 깜빡임)
        void ClampDrawnToGround(int span, int start, int written, float offset, RaycastFishingEnvironment environment)
        {
            if (written <= 0)
            {
                drawnCounts[span] = -1;
                return;
            }
            if (drawnGrounds[span].Length < written)
            {
                drawnGrounds[span] = new float[Mathf.NextPowerOfTwo(written)];
                drawnSamples[span] = new Vector2[drawnGrounds[span].Length];
                drawnCounts[span] = -1;
            }

            float[] grounds = drawnGrounds[span];
            Vector2[] samples = drawnSamples[span];
            bool isSameLayout = written == drawnCounts[span];
            offset = float.IsFinite(offset) ? Mathf.Max(offset, 0f) : 0f;
            for (int k = 0; k < written; k++)
            {
                // 다시 재지 않는 점: 같은 배치에서, 잰 자리 가까이 있고, 지면보다 SkipHeight 넘게 떠 있음 (지면이 없던 자리도 가까우면 그대로)
                Vector3 point = positions[start + k];
                Vector2 at = new Vector2(point.x, point.z);
                float ground = grounds[k];
                bool isNear = isSameLayout && (at - samples[k]).sqrMagnitude < ResampleDistance * ResampleDistance;
                bool isHigh = float.IsFinite(ground) == false || point.y - ground > SkipHeight;
                if (isNear == false || isHigh == false)
                {
                    ground = environment.TrySampleGround(point, out float height) ? height : float.NegativeInfinity;
                    samples[k] = at;
                }
                grounds[k] = ground;

                if (k > 0 && k < written - 1 && float.IsFinite(ground) && point.y < ground + offset)
                    positions[start + k].y = ground + offset;
            }
            drawnCounts[span] = written;
        }

        // 환경이 없을 때: 구간 양 끝 노드의 지면 높이를 직선으로 이은 높이 + offset 아래로 내려간 점을 올림 (양 끝은 그대로)
        void ClampToNodeGround(int span, int start, int written, float offset, RigSnapshot snapshot)
        {
            if (written < 3 || span + 1 >= snapshot.GroundHeights.Count)
                return;
            if (GetHeights(snapshot.GroundHeights[span], snapshot.GroundHeights[span + 1], out float upperGround, out float lowerGround) == false)
                return;

            offset = float.IsFinite(offset) ? Mathf.Max(offset, 0f) : 0f;
            for (int k = 1; k < written - 1; k++)
            {
                float ground = Mathf.LerpUnclamped(upperGround, lowerGround, (float)k / (written - 1)) + offset;
                if (positions[start + k].y < ground)
                    positions[start + k].y = ground;
            }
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

        // 구간을 그린 물리 줄 점 수 (0 이면 두 노드만 이음, 진단용)
        public int GetDrawnPointCount(int span)
        {
            return span >= 0 && span < spanPointCounts.Count ? spanPointCounts[span] : 0;
        }

        // 구간을 그린 꺾은선 길이 (m, 진단용)
        public float GetDrawnLength(int span)
        {
            return span >= 0 && span < spanLengths.Count ? spanLengths[span] : 0f;
        }

        static bool GetHeights(float upper, float lower, out float upperHeight, out float lowerHeight)
        {
            bool hasUpper = float.IsFinite(upper);
            bool hasLower = float.IsFinite(lower);
            upperHeight = hasUpper ? upper : lower;
            lowerHeight = hasLower ? lower : upper;
            return hasUpper || hasLower;
        }

        // 물리가 구간 끝 노드에 주는 힘의 방향 = 장력 × 구간 방향 + 하중 × 줄 길이 / 2 (휜 줄의 끝 접선 방향)와 그린 줄 끝 방향의 차
        void UpdateAngles(int span, IReadOnlyList<Vector3> nodePositions, IReadOnlyList<float> restLengths, RigSnapshot snapshot)
        {
            upperAngles[span] = -1f;
            lowerAngles[span] = -1f;

            int first = spanFirsts[span];
            int last = first + spanWrittens[span] - 1;
            Vector3 offset = nodePositions[span + 1] - nodePositions[span];
            float distance = offset.magnitude;
            if (distance < 1e-6f || span >= snapshot.Tensions.Count || last <= first)
                return;

            Vector3 load = span < snapshot.Loads.Count ? snapshot.Loads[span] : Vector3.zero;
            Vector3 pull = offset / distance * snapshot.Tensions[span];
            Vector3 halfLoad = load * (GetRestLength(span, restLengths, nodePositions) * 0.5f);
            upperAngles[span] = GetAngle(pull + halfLoad, positions[first + 1] - positions[first]);
            lowerAngles[span] = GetAngle(halfLoad - pull, positions[last - 1] - positions[last]);
        }

        static float GetAngle(Vector3 force, Vector3 tangent)
        {
            if (force.IsFinite() == false || force.magnitude < MinForce || tangent.sqrMagnitude < 1e-12f)
                return -1f;
            return Vector3.Angle(force, tangent);
        }
    }
}
