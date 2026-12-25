using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 줄 장비의 화면 줄 (FishingLine 이 상속): 채비 물리가 가진 점(장비 노드 · 줄 점)만으로 자기 구간을 그림. 스스로 움직이는 상태가 없어 노드 · 줄 점이 멈추면 줄도 멈춤.
    // - 줄마다 자기 구간 범위만 그림 (원줄: 팁 ~ 가장 아래 도래, 목줄: 그 아래 ~ 바늘. 범위는 FishingRig 이 Build 로 줌). 색 · 굵기는 자기 데이터(Data)
    // - 가닥 LineRenderer 는 이 오브젝트의 것과 그 자식 (도래에서 끊긴 가닥, 로드 안 줄)
    // - 구간(노드 ~ 노드)마다 [위 노드, 줄 점들, 아래 노드] 를 구심 Catmull-Rom(LineSmoothing.Smooth) 곡선 하나로 이음
    // - 이웃 구간은 함께 쓰는 노드에서 만나 물리대로 꺾임 (찌는 연결구에 따로 매달려 줄 위에 없으므로 이어 그릴 장비가 없음)
    // - 줄 점이 없는 구간(짧은 구간, 줄 굵기 0, 순간 이동 직후)은 두 노드를 직선으로 이음. 모양을 추측해 더하지 않음(처진 포물선 없음)
    // 물리에 영향을 주지 않음. FishingRig 이 LateUpdate 에 보간한 노드 · 줄 점 위치와 스냅샷을 넘김.
    // 지면 높이는 환경이 있으면 그리기 직전 그린 점마다 지금 위치에서 조회 (레이캐스트 1번, 지면보다 SkipHeight 넘게 떠 있던 점은 지난 값을 씀).
    // 코어의 줄은 지형을 통과하므로(직선으로 장력 전달), 화면 줄만 지형 위로 휘어 그려짐
    [RequireComponent(typeof(LineRenderer))]
    public abstract class FishingLineView : FishingSlotEquipment<LineData>
    {
        private const float MinForce = 1e-7f;   // 이보다 작은 힘(N)은 방향을 알 수 없는 것으로 봄
        private const float SkipHeight = 0.5f;  // 지면보다 이만큼(m) 넘게 떠 있는 점은 지면을 다시 재지 않음
        private const float ResampleDistance = 0.25f;   // 지면을 잰 자리에서 옆으로 이만큼(m) 넘게 움직였으면 떠 있어도 다시 잼
        private const int MaxWidthKeys = 16;            // 가닥 굵기 곡선의 키 수 상한 (LineRenderer 는 점마다 굵기를 받지 못해 곡선으로 줌)
        private const int MaxColorKeys = 8;             // 가닥 색 Gradient 의 키 수 상한 (Unity Gradient 상한)

        [Tooltip("물리 점 사이를 곡선으로 나누는 수 (1 이면 직선으로 이음)")]
        [SerializeField, Range(LineSmoothing.MinSubdivision, LineSmoothing.MaxSubdivision)] private int curveSubdivision = 4;
        [Tooltip("굵기를 화면 픽셀로 잴 카메라 (비우면 Camera.main)")]
        [SerializeField] private Camera targetCamera;
        [Tooltip("화면 줄 최소 굵기 (픽셀): 가까이서는 줄 스펙 굵기, 멀어져 이보다 가늘어지면 이 굵기")]
        [SerializeField, Range(0.5f, 5f)] private float minPixelWidth = 1.5f;
        [Tooltip("이 거리(m) 안의 줄은 또렷하게 (불투명도 1)")]
        [SerializeField, Range(0f, 50f)] private float fadeNearDistance = 0.5f;
        [Tooltip("이 거리(m)부터 줄 불투명도가 farAlpha. 1px 보다 가는 실제 줄은 카메라에 옅은 1px 줄로 찍히므로 굵기 대신 진하기를 낮춤")]
        [SerializeField, Range(0.1f, 200f)] private float fadeFarDistance = 5f;
        [Tooltip("먼 줄의 불투명도")]
        [SerializeField, Range(0f, 1f)] private float farAlpha = 0.3f;
        [Tooltip("줄 재질이 premultiplied 알파인지 (Default-Line: Particles/Alpha Blended Premultiply). 켜면 색에도 불투명도를 곱함")]
        [SerializeField] private bool isPremultipliedMaterial = true;

        private readonly List<float> upperAngles = new List<float>();
        private readonly List<float> lowerAngles = new List<float>();
        private readonly List<float[]> drawnGrounds = new List<float[]>();      // 구간 순서, 그린 점마다 아래 지면 높이 (m, 없으면 −무한대)
        private readonly List<Vector2[]> drawnSamples = new List<Vector2[]>();  // 구간 순서, 그린 점마다 지면을 잰 자리 (x, z)
        private readonly List<int> drawnCounts = new List<int>();               // 구간마다 지난 프레임에 그린 점 수 (다르면 drawnGrounds 를 다시 씀)
        private readonly List<int> spanFirsts = new List<int>();                // 구간 순서, 이번 프레임에 그린 첫 점 (positions 번호)
        private readonly List<int> spanWrittens = new List<int>();              // 구간 순서, 이번 프레임에 그린 점 수
        private readonly List<float> spanLengths = new List<float>();           // 구간 순서, 이번 프레임에 그린 꺾은선 길이 (m)
        private readonly List<int> spanPointCounts = new List<int>();           // 구간 순서, 이번 프레임에 그린 물리 줄 점 수 (0 이면 두 노드만 이음)
        private readonly List<int> spanStrands = new List<int>();               // 구간 순서, 그 구간을 그리는 가닥 번호 (끊는 노드마다 하나씩 늘어남)
        private readonly List<LineRenderer> strands = new List<LineRenderer>(); // 가닥별 LineRenderer (0 번은 이 오브젝트의 것, 나머지는 자식으로 만듦)
        private Vector3[] strandPositions = new Vector3[0];                     // 가닥 하나에 넣을 점 (positions 에서 잘라 옮김)
        private readonly List<AnimationCurve> strandWidths = new List<AnimationCurve>();   // 가닥별 굵기 곡선 (다시 씀)
        private readonly Keyframe[][] widthKeys = new Keyframe[MaxWidthKeys + 1][];         // 키 수별 키 배열 (AnimationCurve.keys 가 정확한 길이를 받으므로 길이마다 하나)
        private readonly Keyframe[] widthKeyBuffer = new Keyframe[MaxWidthKeys];
        private readonly AnimationCurve guideWidth = new AnimationCurve();      // 로드 안 줄 굵기 곡선 (다시 씀)
        private readonly List<Gradient> strandColors = new List<Gradient>();    // 가닥별 색 (다시 씀)
        private readonly Gradient guideColor = new Gradient();                  // 로드 안 줄 색
        private readonly GradientColorKey[][] gradientColorKeys = new GradientColorKey[MaxColorKeys + 1][];   // 키 수별 배열 (SetKeys 가 정확한 길이를 받음)
        private readonly GradientAlphaKey[][] gradientAlphaKeys = new GradientAlphaKey[MaxColorKeys + 1][];
        private readonly float[] colorKeyTimes = new float[MaxColorKeys];
        private readonly float[] colorKeyAlphas = new float[MaxColorKeys];
        private LineRenderer guideStrand;                                       // 로드 안 줄 (릴 롤러 → 가이드 → 로드 끝, 자식 LineGuideStrand)
        private Vector3[] guidePositions = new Vector3[0];
        private float guideMilliseconds;
        private Vector3[] shape = new Vector3[0];                               // 구간 하나의 [위 끝, 줄 점들, 아래 끝]
        private LineRenderer lineRenderer;
        private int strandCount;
        private float baseWidth;            // 줄 데이터가 없을 때 쓰는 LineRenderer 원래 굵기 (m)
        private bool hasCamera;             // 이번 Apply 에 굵기를 잴 카메라가 있음
        private bool isOrthographic;
        private Vector3 cameraPosition;
        private float pixelScale;           // 최소 굵기: 원근이면 카메라 거리 1m 당 (m), 직교면 그대로 (m)
        private Vector3[] positions = new Vector3[0];
        private int positionCount;
        private int spanCount;              // 채비 전체 구간 수 (안의 구간별 목록은 전체 구간 번호로 씀)
        private int firstSpan;              // 이 줄이 그리는 첫 구간
        private bool isFading = true;
        private int endSpan;                // 이 줄이 그리는 마지막 구간 + 1 (firstSpan 과 같으면 그리지 않음)
        private float updateMilliseconds;

        // 이 줄이 그리는 구간 수
        public int SpanCount => endSpan - firstSpan;
        // 이 줄이 그리는 첫 구간 (채비 전체 구간 번호)
        public int FirstSpan => firstSpan;
        // 화면 줄 가닥 수 (끊는 노드 수 + 1)
        public int StrandCount => strandCount;
        // 이번 프레임에 그린 점 (PositionCount 개, 팁에서 바늘 순서, 가닥이 여럿이면 이어 붙인 것)
        public Vector3[] Positions => positions;
        public int PositionCount => positionCount;
        // 마지막 Apply 에 걸린 시간 (ms)
        public float UpdateMilliseconds => updateMilliseconds;
        // 마지막 ApplyGuides(로드 안 줄)에 걸린 시간 (ms)
        public float GuideMilliseconds => guideMilliseconds;
        // 로드 안 줄 (만들기 전이면 null)
        public LineRenderer GuideStrand => guideStrand;

        void Awake()
        {
            lineRenderer = GetComponent<LineRenderer>();
            lineRenderer.useWorldSpace = true;
            baseWidth = lineRenderer.widthMultiplier;
            if (SpanCount == 0)
                lineRenderer.enabled = false;
        }

        // 구간에 맞춰 준비: 채비 구간 중 first 부터 count 개를 이 줄이 그림 (count 가 0 이하면 숨김)
        // breakNodes 화면 줄을 끊는 노드 번호 (그 노드 위 구간과 아래 구간을 다른 가닥으로 그림, 도래의 위 · 아래 고리). null 이면 끊지 않음
        public void Build(IReadOnlyList<RigSpan> spans, IReadOnlyList<int> breakNodes, int first, int count)
        {
            spanCount = spans != null ? spans.Count : 0;
            firstSpan = Mathf.Clamp(first, 0, spanCount);
            endSpan = Mathf.Clamp(first + Mathf.Max(0, count), firstSpan, spanCount);
            spanStrands.Clear();
            strandCount = SpanCount > 0 ? 1 : 0;
            for (int i = 0; i < spanCount; i++)
            {
                // 노드 i 는 구간 i 의 위 노드: 끊는 노드면 구간 i 부터 새 가닥. 범위 밖 구간은 가닥이 없음 (−1)
                if (i < firstSpan || i >= endSpan)
                {
                    spanStrands.Add(-1);
                    continue;
                }
                if (i > firstSpan && breakNodes != null && Contains(breakNodes, i))
                    strandCount++;
                spanStrands.Add(strandCount - 1);
            }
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

            EnsureStrands(strandCount);
            for (int i = 0; i < strands.Count; i++)
            {
                strands[i].positionCount = 0;
                strands[i].enabled = i < strandCount;
            }
        }

        // 줄을 숨김
        public void Clear()
        {
            spanCount = 0;
            firstSpan = 0;
            endSpan = 0;
            strandCount = 0;
            positionCount = 0;
            for (int i = 0; i < strands.Count; i++)
            {
                if (strands[i] == null)
                    continue;
                strands[i].positionCount = 0;
                strands[i].enabled = false;
            }
            HideGuides();
        }

        // 채비에서 떼면 숨김
        internal override void OnDetached()
        {
            base.OnDetached();
            Clear();
        }

        // 가닥 LineRenderer 를 count 개까지 준비: 0 번은 이 오브젝트의 것, 나머지는 자식으로 만들고 재질 · 굵기 · 색을 0 번에서 복사
        void EnsureStrands(int count)
        {
            if (lineRenderer == null)
                lineRenderer = GetComponent<LineRenderer>();
            if (strands.Count == 0)
                strands.Add(lineRenderer);

            for (int i = strands.Count; i < count; i++)
                strands.Add(CreateStrand($"LineStrand_{i}"));
        }

        // 자식 LineRenderer 하나를 만들고 재질 · 굵기 · 색을 이 오브젝트의 것에서 복사 (숨긴 채로)
        LineRenderer CreateStrand(string name)
        {
            if (lineRenderer == null)
                lineRenderer = GetComponent<LineRenderer>();

            var child = new GameObject(name);
            child.transform.SetParent(transform, false);
            var strand = child.AddComponent<LineRenderer>();
            strand.useWorldSpace = true;
            strand.sharedMaterials = lineRenderer.sharedMaterials;
            strand.widthMultiplier = lineRenderer.widthMultiplier;
            strand.widthCurve = lineRenderer.widthCurve;
            strand.colorGradient = lineRenderer.colorGradient;
            strand.numCornerVertices = lineRenderer.numCornerVertices;
            strand.numCapVertices = lineRenderer.numCapVertices;
            strand.alignment = lineRenderer.alignment;
            strand.textureMode = lineRenderer.textureMode;
            strand.shadowCastingMode = lineRenderer.shadowCastingMode;
            strand.receiveShadows = lineRenderer.receiveShadows;
            strand.positionCount = 0;
            strand.enabled = false;
            return strand;
        }

        static bool Contains(IReadOnlyList<int> values, int value)
        {
            for (int i = 0; i < values.Count; i++)
            {
                if (values[i] == value)
                    return true;
            }
            return false;
        }

        // 한 프레임: 이 줄의 구간(FirstSpan 부터 SpanCount 개)마다 물리 점(노드 · 줄 점)을 곡선 하나로 이어 그림. 색 · 굵기는 이 줄의 데이터
        // nodePositions 보간한 노드 위치 (노드 순서), restLengths 같은 비율로 보간한 구간 줄 길이 (구간 순서, null 이면 snapshot 값, 진단 각도에만 씀),
        // snapshot 가장 최근 스텝 결과, lineTip 줄이 로드에서 나오는 점 (끝 가이드 링, 구간 0 부터 그리는 줄의 첫 점, 없으면 팁 노드)
        // environment 그린 점마다 지면을 조회할 환경 (null 이면 구간 양 끝 노드의 지면 높이를 직선으로 이음)
        // pointPositions 보간한 물리 줄 점 위치 (구간 i 의 점은 snapshot.PointStarts[i] 부터 snapshot.PointCounts[i] 개, null 이면 없음)
        // upperEnds · lowerEnds 구간마다 그릴 위 끝 · 아래 끝 (장비 고리, 채비 전체 구간 순서, null 이거나 모자라면 노드 위치). 곡선의 첫 · 마지막 점만 바뀜
        public void Apply(IReadOnlyList<Vector3> nodePositions, IReadOnlyList<float> restLengths, RigSnapshot snapshot, Transform lineTip, RaycastFishingEnvironment environment,
            IReadOnlyList<Vector3> pointPositions = null, IReadOnlyList<Vector3> upperEnds = null, IReadOnlyList<Vector3> lowerEnds = null)
        {
            if (SpanCount == 0 || nodePositions == null || snapshot == null)
                return;

            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            PrepareWidth();

            int end = Mathf.Min(endSpan, nodePositions.Count - 1);
            restLengths ??= snapshot.RestLengths;
            int subdivision = Mathf.Clamp(curveSubdivision, LineSmoothing.MinSubdivision, LineSmoothing.MaxSubdivision);
            EnsurePositions(end, snapshot, pointPositions, subdivision);

            positionCount = 0;
            for (int span = firstSpan; span < end; span++)
            {
                // 같은 가닥이면 앞 구간과 함께 쓰는 노드 자리부터 다시 씀 (같은 위치), 새 가닥이면 이어서 씀
                int first = span > firstSpan && IsStrandStart(span) == false ? positionCount - 1 : positionCount;
                positionCount = first + WriteSpan(span, nodePositions, snapshot, pointPositions, upperEnds, lowerEnds, first, subdivision);
            }
            for (int i = firstSpan; i < end; i++)
                UpdateAngles(i, nodePositions, restLengths, snapshot);

            // 지면 보정 (구간마다 따로, 구간 양 끝 노드는 그대로). 그린 점이 지면 위로 그 점 굵기의 절반만큼 뜸
            float diameter = Data.Diameter;
            for (int i = firstSpan; i < end; i++)
            {
                if (environment != null)
                    ClampDrawnToGround(i, spanFirsts[i], spanWrittens[i], diameter, environment);
                else
                    ClampToNodeGround(i, spanFirsts[i], spanWrittens[i], diameter, snapshot);
            }

            // 줄은 끝 가이드 링에서 시작 (팁 노드는 로드 막대 끝이라 몇 mm 떨어짐)
            if (firstSpan == 0 && lineTip != null && positionCount > 0)
                positions[0] = lineTip.position;

            ApplyStrands(end);

            updateMilliseconds = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        }

        // 구간 span 이 이 줄 안에서 새 가닥의 첫 구간인지
        bool IsStrandStart(int span)
        {
            return span > firstSpan && span < spanStrands.Count && spanStrands[span] != spanStrands[span - 1];
        }

        // 이 줄이 그리는 구간인지 (채비 전체 구간 번호)
        public bool HasSpan(int span)
        {
            return span >= firstSpan && span < endSpan;
        }

        // 그린 점(positions)을 가닥별 LineRenderer 에 나눠 넣음 (가닥이 하나면 지금처럼 전부 0 번에). end 그린 마지막 구간 + 1
        // 가닥 색 · 굵기는 이 줄의 데이터
        void ApplyStrands(int end)
        {
            if (strands.Count == 0)
                EnsureStrands(Mathf.Max(1, strandCount));

            int span = firstSpan;
            for (int strand = 0; strand < strands.Count; strand++)
            {
                LineRenderer renderer = strands[strand];
                if (strand >= strandCount || span >= end)
                {
                    renderer.positionCount = 0;
                    continue;
                }

                // 이 가닥의 구간 범위: span ~ last
                int last = span;
                while (last + 1 < end && last + 1 < spanStrands.Count && spanStrands[last + 1] == strand)
                    last++;
                int first = spanFirsts[span];
                int written = spanFirsts[last] + spanWrittens[last] - first;
                LineData line = Data;
                span = last + 1;

                if (strandCount == 1 && first == 0)
                {
                    renderer.positionCount = written;
                    renderer.SetPositions(positions);
                }
                else
                {
                    if (strandPositions.Length < written)
                        strandPositions = new Vector3[Mathf.NextPowerOfTwo(written)];
                    System.Array.Copy(positions, first, strandPositions, 0, written);
                    renderer.positionCount = written;
                    renderer.SetPositions(strandPositions);
                }

                while (strandWidths.Count <= strand)
                    strandWidths.Add(new AnimationCurve());
                while (strandColors.Count <= strand)
                    strandColors.Add(new Gradient());
                ApplyLook(renderer, strandWidths[strand], strandColors[strand], line, positions, first, written);
            }
        }

        // 로드 안 줄: 릴 롤러 → 가이드 → 로드 끝을 직선으로 이어 전용 가닥에 그림 (가이드 사이 줄은 팽팽하면 곧고 고리에 걸림)
        // 처짐 · 지면 보정 없음. Positions · SpanCount · 진단 값에 넣지 않음. 점이 2개 미만이면 숨김
        // 색 · 굵기는 바깥 줄과 같은 규칙 (이 줄 데이터의 색, 스펙 굵기, 멀면 최소 픽셀). 원줄만 부름
        public void ApplyGuides(IReadOnlyList<Vector3> points)
        {
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            int count = points != null ? points.Count : 0;
            if (count < 2)
            {
                HideGuides();
                guideMilliseconds = 0f;
                return;
            }

            if (guideStrand == null)
                guideStrand = CreateStrand("LineGuideStrand");
            if (guidePositions.Length < count)
                guidePositions = new Vector3[Mathf.NextPowerOfTwo(count)];
            for (int i = 0; i < count; i++)
                guidePositions[i] = points[i];

            PrepareWidth();
            guideStrand.enabled = true;
            guideStrand.positionCount = count;
            guideStrand.SetPositions(guidePositions);
            ApplyLook(guideStrand, guideWidth, guideColor, Data, guidePositions, 0, count);

            guideMilliseconds = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
        }

        void HideGuides()
        {
            if (guideStrand == null)
                return;
            guideStrand.positionCount = 0;
            guideStrand.enabled = false;
        }

        // 가닥 하나의 색 · 굵기: 줄 데이터 색에 거리로 흐리게 한 불투명도(가닥을 따라 고른 점 최대 MaxColorKeys 개),
        // 굵기는 가닥을 따라 고른 점(최대 MaxWidthKeys 개)의 굵기를 길이 비율 곡선으로
        void ApplyLook(LineRenderer renderer, AnimationCurve curve, Gradient gradient, LineData line, Vector3[] points, int first, int written)
        {
            if (line == null)
            {
                // 줄 데이터가 없으면 원래 굵기 (색은 그대로)
                if (renderer.widthMultiplier != baseWidth)
                {
                    renderer.widthMultiplier = baseWidth;
                    renderer.widthCurve = AnimationCurve.Constant(0f, 1f, 1f);
                }
                return;
            }

            // 길이 합 (곡선 시간 = 가닥 시작부터의 길이 비율)
            float total = 0f;
            for (int k = 1; k < written; k++)
                total += Vector3.Distance(points[first + k - 1], points[first + k]);

            ApplyColor(renderer, gradient, line.color, points, first, written, total);

            float diameter = line.Diameter;
            if (written < 2)
                return;

            int keys = Mathf.Min(MaxWidthKeys, written);
            int count = 0;
            float length = 0f;
            int at = 0;
            for (int key = 0; key < keys; key++)
            {
                int index = keys > 1 ? Mathf.RoundToInt((float)key * (written - 1) / (keys - 1)) : 0;
                for (; at < index; at++)
                    length += Vector3.Distance(points[first + at], points[first + at + 1]);
                float time = total > 1e-6f ? Mathf.Clamp01(length / total) : (float)key / Mathf.Max(1, keys - 1);
                if (count > 0 && time <= widthKeyBuffer[count - 1].time + 1e-5f)
                    continue;   // 길이가 0 인 점은 건너뜀 (곡선 시간은 늘어나야 함)
                widthKeyBuffer[count++] = new Keyframe(time, GetWidth(points[first + index], diameter));
            }

            // 점 사이를 직선으로 잇는 기울기
            for (int k = 0; k < count; k++)
            {
                float inSlope = k > 0 ? Slope(widthKeyBuffer[k - 1], widthKeyBuffer[k]) : 0f;
                float outSlope = k + 1 < count ? Slope(widthKeyBuffer[k], widthKeyBuffer[k + 1]) : inSlope;
                widthKeyBuffer[k].inTangent = k > 0 ? inSlope : outSlope;
                widthKeyBuffer[k].outTangent = outSlope;
            }

            Keyframe[] array = widthKeys[count] ??= new Keyframe[count];
            System.Array.Copy(widthKeyBuffer, array, count);
            curve.keys = array;
            renderer.widthMultiplier = 1f;
            renderer.widthCurve = curve;
        }

        // 가닥 색: 가닥을 따라 길이 비율로 고르게 고른 점(최대 MaxColorKeys 개, Gradient 키 상한)마다 거리 불투명도를 곱함
        // premultiplied 재질은 색에도 불투명도를 곱해야 흐려짐 (곱하지 않으면 더해지는 빛처럼 그대로 보임)
        void ApplyColor(LineRenderer renderer, Gradient gradient, Color color, Vector3[] points, int first, int written, float total)
        {
            int keys = Mathf.Clamp(written, 1, MaxColorKeys);
            int count = 0;
            float length = 0f;
            int at = 0;
            for (int key = 0; key < keys; key++)
            {
                int index = keys > 1 ? Mathf.RoundToInt((float)key * (written - 1) / (keys - 1)) : 0;
                for (; at < index; at++)
                    length += Vector3.Distance(points[first + at], points[first + at + 1]);
                float time = total > 1e-6f ? Mathf.Clamp01(length / total) : (float)key / Mathf.Max(1, keys - 1);
                if (count > 0 && time <= colorKeyTimes[count - 1] + 1e-5f)
                    continue;   // 길이가 0 인 점은 건너뜀
                colorKeyTimes[count] = time;
                colorKeyAlphas[count] = GetAlpha(points[first + index]);
                count++;
            }

            GradientColorKey[] colorKeys = gradientColorKeys[count] ??= new GradientColorKey[count];
            GradientAlphaKey[] alphaKeys = gradientAlphaKeys[count] ??= new GradientAlphaKey[count];
            for (int k = 0; k < count; k++)
            {
                float alpha = colorKeyAlphas[k];
                Color rgb = isPremultipliedMaterial ? color * alpha : color;
                colorKeys[k] = new GradientColorKey(new Color(rgb.r, rgb.g, rgb.b, 1f), colorKeyTimes[k]);
                alphaKeys[k] = new GradientAlphaKey(color.a * alpha, colorKeyTimes[k]);
            }
            gradient.SetKeys(colorKeys, alphaKeys);
            renderer.colorGradient = gradient;
        }

        // 거리에 따라 흐리게 할지 (낚시 화면용). 멀리서 채비 전체를 보는 화면은 끔
        public void SetFading(bool value)
        {
            isFading = value;
        }

        // 점 하나의 불투명도: fadeNearDistance 안은 1, fadeFarDistance 부터 farAlpha, 사이는 거리로 잇기 (카메라가 없으면 1)
        float GetAlpha(Vector3 point)
        {
            if (hasCamera == false || isFading == false)
                return 1f;
            float near = Mathf.Max(0f, fadeNearDistance);
            float far = Mathf.Max(near + 0.01f, fadeFarDistance);
            float t = Mathf.InverseLerp(near, far, Vector3.Distance(cameraPosition, point));
            float alpha = Mathf.Lerp(1f, Mathf.Clamp01(farAlpha), t);
            return float.IsFinite(alpha) ? alpha : 1f;
        }

        static float Slope(Keyframe from, Keyframe to)
        {
            float duration = to.time - from.time;
            return duration > 1e-6f ? (to.value - from.value) / duration : 0f;
        }

        // 이번 프레임에 굵기를 잴 카메라 값 (카메라가 없으면 굵기 = 줄 지름)
        void PrepareWidth()
        {
            Camera camera = targetCamera != null ? targetCamera : Camera.main;
            hasCamera = camera != null && camera.pixelHeight > 0;
            if (hasCamera == false)
                return;

            float pixels = Mathf.Clamp(minPixelWidth, 0.5f, 5f);
            isOrthographic = camera.orthographic;
            cameraPosition = camera.transform.position;
            pixelScale = isOrthographic
                ? pixels * 2f * camera.orthographicSize / camera.pixelHeight
                : pixels * 2f * Mathf.Tan(camera.fieldOfView * 0.5f * Mathf.Deg2Rad) / camera.pixelHeight;
        }

        // 점 하나의 화면 줄 굵기 (m): 줄 지름, 카메라에서 멀어 그보다 가늘게 보이면 최소 픽셀 굵기
        float GetWidth(Vector3 point, float diameter)
        {
            if (hasCamera == false)
                return diameter;
            float minimum = isOrthographic ? pixelScale : pixelScale * Vector3.Distance(cameraPosition, point);
            return float.IsFinite(minimum) ? Mathf.Max(diameter, minimum) : diameter;
        }

        // 지면 보정에 쓰는 그 점 굵기의 절반 (m)
        float GetHalfWidth(Vector3 point, float diameter)
        {
            return (float.IsFinite(diameter) ? GetWidth(point, diameter) : baseWidth) * 0.5f;
        }

        // 이번 프레임에 쓸 점 수만큼 positions 를 늘림 (줄 점 수는 실행 중 바뀜): 가닥 수 + (구간 수 + 줄 점 합) × 나눔 수. end 그릴 마지막 구간 + 1
        void EnsurePositions(int end, RigSnapshot snapshot, IReadOnlyList<Vector3> pointPositions, int subdivision)
        {
            int total = Mathf.Max(1, strandCount);
            for (int i = firstSpan; i < end; i++)
                total += (GetPointCount(i, snapshot, pointPositions) + 1) * subdivision;
            if (positions.Length < total)
                positions = new Vector3[Mathf.NextPowerOfTwo(total)];
        }

        // 구간 하나를 곡선으로 positions[first] 부터 쓰고 쓴 개수를 돌려줌. 그린 범위(spanFirsts · spanWrittens)도 채움
        // 양 끝은 upperEnds · lowerEnds 가 있으면 그 점(장비 고리), 없으면 노드
        int WriteSpan(int span, IReadOnlyList<Vector3> nodePositions, RigSnapshot snapshot, IReadOnlyList<Vector3> pointPositions,
            IReadOnlyList<Vector3> upperEnds, IReadOnlyList<Vector3> lowerEnds, int first, int subdivision)
        {
            int points = GetPointCount(span, snapshot, pointPositions);
            int shapeCount = points + 2;
            if (shape.Length < shapeCount)
                shape = new Vector3[Mathf.NextPowerOfTwo(shapeCount)];

            int index = 0;
            shape[index++] = upperEnds != null && span < upperEnds.Count ? upperEnds[span] : nodePositions[span];
            int pointStart = points > 0 ? snapshot.PointStarts[span] : 0;
            for (int k = 0; k < points; k++)
                shape[index++] = pointPositions[pointStart + k];
            shape[index++] = lowerEnds != null && span < lowerEnds.Count ? lowerEnds[span] : nodePositions[span + 1];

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

        // 그리기 직전: 이번에 그린 점(positions[start] 부터 written 개)의 지금 위치 아래 지면을 재서, 지면 + 그 점 굵기 절반 아래로 내려간 점을 올림 (구간 양 끝은 그대로)
        // diameter 구간의 줄 지름 (m, NaN 이면 LineRenderer 원래 굵기)
        // 지난 프레임에 지면보다 SkipHeight 넘게 떠 있던 점은 다시 재지 않음
        // (지난 프레임 위치에서 잰 지면을 쓰면 줄을 땅에 댄 채 끌 때 한 프레임씩 지형 아래로 그려졌다 올라와 깜빡임)
        void ClampDrawnToGround(int span, int start, int written, float diameter, RaycastFishingEnvironment environment)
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

                if (k > 0 && k < written - 1 && float.IsFinite(ground))
                {
                    float lift = ground + GetHalfWidth(point, diameter);
                    if (point.y < lift)
                        positions[start + k].y = lift;
                }
            }
            drawnCounts[span] = written;
        }

        // 환경이 없을 때: 구간 양 끝 노드의 지면 높이를 직선으로 이은 높이 + 그 점 굵기 절반 아래로 내려간 점을 올림 (양 끝은 그대로)
        void ClampToNodeGround(int span, int start, int written, float diameter, RigSnapshot snapshot)
        {
            if (written < 3 || span + 1 >= snapshot.GroundHeights.Count)
                return;
            if (GetHeights(snapshot.GroundHeights[span], snapshot.GroundHeights[span + 1], out float upperGround, out float lowerGround) == false)
                return;

            for (int k = 1; k < written - 1; k++)
            {
                float ground = Mathf.LerpUnclamped(upperGround, lowerGround, (float)k / (written - 1)) + GetHalfWidth(positions[start + k], diameter);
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
