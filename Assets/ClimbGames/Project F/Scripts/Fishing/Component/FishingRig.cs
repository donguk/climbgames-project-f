using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 채비 물리(RigSimulation)를 씬에 연결
    // 1. 장비: 로드 · 릴 · 줄 · 찌 등을 하나씩 달고 뗌 (FishingRig.Equipment.cs). 달린 장비와 시뮬레이션의 주인은 RigTackle
    // 2. 입력 수집 (FixedUpdate): 로드 자세를 로드 모델에 넘김. 릴 명령은 밖에서 SetReeling · SetDrag 로 넣음.
    //    로드·손 자세는 LateUpdate 마다 시각과 함께 기록하고, 스텝은 그 기록에서 스텝 시각의 값을 추정해 받음 (캐릭터는 프레임마다 움직임)
    // 3. 스텝: 고정 간격으로 한 번 풀고 결과를 스냅샷으로 찍음 (지난 것과 이번 것 두 개를 가짐)
    // 4. 배포 (LateUpdate): 두 스냅샷 사이를 프레임 시간에 맞춰 보간한 위치를 로드 휨, 장비 모델, 화면 줄(원줄 · 목줄 FishingLine, 자기 구간을 그림)에 줌
    // 낚시 동작(손으로 잡기, 장비 위치 조절, 던지기, 착수 사건, 물고기)은 FishingRig.Handling.cs
    // 실행 순서: 낚시 상태 머신(캐릭터 이동, 릴 입력) 뒤에 스텝하고, 물고기(HookedFish)는 그 결과를 읽음
    [DefaultExecutionOrder(100)]
    public partial class FishingRig : MonoBehaviour
    {
        private const float CarryBlendTime = 0.2f;      // 매달리기 시작할 때 carryWeight 를 0 → 1 로 올리는 시간 (초)
        private const float MaxCarryDistance = 0.5f;    // 화면에서 노드에 더하는 그립 이동의 상한 (m): 걷기·뛰기의 보간 지연분(0.1 ~ 0.2m)보다 넉넉히
        private const float PoseJumpAngle = 45f;        // 한 프레임에 로드가 이보다 크게 돌면(도) 순간 이동으로 보고 스텝 시각 자세를 내다보지 않음

        [Header("Gizmos")]
        [Tooltip("채비 물리 노드 · 줄 점 · 구간을 그림 (마지막 물리 스텝 위치라 움직일 때 화면보다 최대 한 스텝(0.02초) 늦음). 게임 뷰는 Gizmos 버튼을 켜야 보임")]
        [SerializeField] private bool drawNodeGizmos = true;
        [Tooltip("장비 노드 구의 반지름 (m). 줄 점은 절반")]
        [SerializeField, Range(0.005f, 0.1f)] private float nodeGizmoRadius = 0.015f;
        [Tooltip("장비 노드 이름을 표시")]
        [SerializeField] private bool drawNodeLabels;

        private readonly List<(FishingLineItem item, int node)> nodeItems = new List<(FishingLineItem item, int node)>();  // 줄에 다는 장비와 그 노드 번호 (찌는 연결구와 같은 노드)
        private readonly List<FishingStopper> stopperItems = new List<FishingStopper>();    // 노드 없이 줄 위 표시에 놓는 찌멈춤

        private readonly List<Vector3> renderHingedDirections = new List<Vector3>();   // 노드 순서, 이번 프레임에 보간한 경첩 몸체 축 (없으면 zero)
        private readonly List<Vector3> renderPositions = new List<Vector3>();   // 이번 프레임에 보간한 노드 위치
        private readonly List<float> renderRestLengths = new List<float>();     // 이번 프레임에 보간한 구간 줄 길이
        private readonly List<Vector3> renderPointPositions = new List<Vector3>();  // 이번 프레임에 보간한 줄 점 위치 (current.PointStarts · PointCounts 배치)
        private readonly List<Vector3> interpolatedPositions = new List<Vector3>(); // 보정 전 보간 노드 위치 (줄 점에 노드 보정을 나눠 줄 때)
        private readonly List<Vector3> lineUpperEnds = new List<Vector3>();     // 구간 순서, 화면 줄 위 끝 (위 장비의 바늘 쪽 고리, 없으면 노드)
        private readonly List<Vector3> lineLowerEnds = new List<Vector3>();     // 구간 순서, 화면 줄 아래 끝 (아래 장비의 로드 쪽 고리, 없으면 노드)
        private readonly List<int> lineBreakNodes = new List<int>();            // 화면 줄을 끊는 노드 (로드 쪽 · 바늘 쪽 고리가 다른 장비)
        private int leaderSpan;                                                 // 목줄이 그리는 첫 구간 (가장 아래 도래 아래 구간, 목줄이나 도래가 없으면 구간 수)
        private readonly List<Vector3> guidePoints = new List<Vector3>();       // 로드 안 화면 줄 점 (릴 롤러 → 가이드 → 끝 가이드 링)

        private RaycastFishingEnvironment environment;
        private RigSnapshot previous = new RigSnapshot();
        private RigSnapshot current = new RigSnapshot();
        private Vector3 tipLocalPrevious;   // 스냅샷을 찍을 때의 로드 기준 팁 위치 (지난 것, 이번 것)
        private Vector3 tipLocalCurrent;
        private Vector3 gripPrevious;       // 스냅샷을 찍을 때의 로드 그립 위치 (지난 것, 이번 것)
        private Vector3 gripCurrent;
        private float carryWeight;          // 채비가 캐릭터에 매달린 정도 (0 ~ 1): 화면에서 보간 지연 동안의 그립 이동을 노드에 더하는 비율
        // 프레임마다 기록한 로드 자세 (그립, 축, 앵커, 로드 회전): 고정 스텝은 이 기록에서 스텝 시각의 자세를 추정해 받음
        // (캐릭터는 프레임마다 움직이므로, 스텝에서 그 순간 자세를 읽으면 스텝 사이 프레임 수(1 또는 2)에 따라 스텝당 이동이 두 배로 튐)
        private TimedSample gripSample = new TimedSample(MaxCarryDistance);
        private TimedSample axisSample = new TimedSample(0f);
        private TimedSample anchorSample = new TimedSample(0f);
        private TimedRotation rodRotationSample = new TimedRotation(PoseJumpAngle);
        private float tipGap;
        private float reelRetrieved;            // 지난 LateUpdate 뒤 스텝마다 감은 길이 합 (m, 릴 회전 화면용)
        private float reelReleased;             // 지난 LateUpdate 뒤 드랙으로 풀린 길이 합 (m)
        private float stepMilliseconds;
        private int stepCount;

        public bool IsBuilt => tackle.Simulation != null;
        // 채비 물리 (로드나 줄이 없으면 null)
        public RigSimulation Simulation => tackle.Simulation;
        public ReelModel ReelModel => Simulation?.Reel;
        public RodModel RodModel => Simulation?.Rod;
        // 바람·물살 값을 넣는 곳
        public RaycastFishingEnvironment Environment => environment ??= new RaycastFishingEnvironment();
        // 가장 최근 스텝의 결과
        public RigSnapshot Snapshot => current;
        // 이번 프레임에 보간한 노드 위치 (노드 순서)
        public IReadOnlyList<Vector3> RenderPositions => renderPositions;
        // 이번 프레임에 보간한 줄 점 위치 (구간 i 의 점은 Snapshot.PointStarts[i] 부터 Snapshot.PointCounts[i] 개)
        public IReadOnlyList<Vector3> RenderPointPositions => renderPointPositions;
        // 줄 끝 노드 (바늘, 바늘을 문 물고기)
        public RigNode EndNode => Simulation?.EndNode;
        // 줄 끝의 화면 위치 (이번 프레임에 보간한 위치, 아직 없으면 노드 위치)
        public Vector3 EndPosition
        {
            get
            {
                if (renderPositions.Count > 0)
                    return renderPositions[renderPositions.Count - 1];

                RigNode end = EndNode;
                return end != null ? end.Position : transform.position;
            }
        }
        // 줄 끝에서 위쪽 줄(로드 쪽)을 향하는 방향 (정규화하지 않음, 없으면 zero)
        public Vector3 EndUpperDirection
        {
            get
            {
                int count = renderPositions.Count;
                return count > 1 ? renderPositions[count - 2] - renderPositions[count - 1] : Vector3.zero;
            }
        }
        // 줄 끝 구간의 장력 (N, 가장 최근 스텝의 최대값): 팁 장력과 달리 줄의 물 저항·로드 흔듦이 덜 섞임
        public float EndTension
        {
            get
            {
                var peaks = current.TensionPeaks;
                return peaks.Count > 0 ? peaks[peaks.Count - 1] : 0f;
            }
        }
        // 로드 모델 끝과 팁 노드 사이 거리 (m): 로드 휨이 팁을 따라가지 못한 만큼
        public float TipGap => tipGap;
        // 마지막 스텝에 걸린 시간 (ms, 환경 조회 포함)
        public float StepMilliseconds => stepMilliseconds;
        // 만든 뒤 지금까지 푼 스텝 수
        public int StepCount => stepCount;

        void FixedUpdate()
        {
            ApplyChanges();
            if (IsBuilt == false)
                return;

            if (GetStepPose(out Vector3 grip, out Vector3 axis, out Vector3 anchor, out Quaternion rodRotation))
            {
                if (tackle.IsTipFixed)
                    Simulation.SetKinematicTarget(tackle.Tip, anchor);
                else
                    Simulation.Rod.SetPose(grip, axis, anchor);
            }

            UpdateHandling(Time.fixedDeltaTime);

            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            Simulation.Step(Time.fixedDeltaTime);
            stepMilliseconds = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            stepCount++;

            (previous, current) = (current, previous);
            current.Capture(Simulation);
            // 릴 회전(화면)에 넘길 길이: 감은 길이, 드랙으로 풀린 길이 (캐스팅의 프리스풀은 베일이 열려 아무것도 돌지 않음)
            reelRetrieved += current.RetrievedLength;
            if (Simulation.Reel != null && Simulation.Reel.Mode == ReelMode.Drag)
                reelReleased += current.ReleasedLength;
            tipLocalPrevious = tipLocalCurrent;
            tipLocalCurrent = ToRodLocal(tackle.Tip.Position, grip, rodRotation);
            gripPrevious = gripCurrent;
            gripCurrent = grip;

            UpdateContacts();
        }

        void LateUpdate()
        {
            if (IsBuilt == false)
                return;

            RecordPose(Time.time);
            Interpolate();
            Bender.FollowTip(renderPositions[0]);

            Transform poleTip = Bender.PoleTip;
            tipGap = poleTip != null ? Vector3.Distance(poleTip.position, renderPositions[0]) : 0f;
            Transform lineTip = rod != null && rod.LineTip != null ? rod.LineTip : poleTip;

            ApplyItems(Time.deltaTime);
            UpdateReel();
            if (line != null || leader != null)
            {
                UpdateLineEnds();
                ApplyStoppers(Time.deltaTime);
                if (line != null)
                {
                    line.Apply(renderPositions, renderRestLengths, current, lineTip, Environment, renderPointPositions, lineUpperEnds, lineLowerEnds);
                    UpdateGuidePoints(lineTip);
                    line.ApplyGuides(guidePoints);
                }
                if (leader != null)
                    leader.Apply(renderPositions, renderRestLengths, current, lineTip, Environment, renderPointPositions, lineUpperEnds, lineLowerEnds);
            }
        }

        // 릴 모델을 릴시트에 놓고(롤러 점이 이번 프레임 위치가 되게) 모은 길이만큼 돌림
        void UpdateReel()
        {
            if (reel != null)
            {
                reel.FollowSeat();
                reel.Spin(reelRetrieved, reelReleased);
            }
            reelRetrieved = 0f;
            reelReleased = 0f;
        }

        // 로드 안 줄의 점: 릴 롤러 → 로드 가이드 (손잡이 → 끝). 마지막은 끝 가이드 링 lineTip (바깥 줄 첫 점). 로드나 줄이 없으면 비움 (숨김)
        void UpdateGuidePoints(Transform lineTip)
        {
            guidePoints.Clear();
            if (rod == null || line == null || lineTip == null)
                return;

            Transform exit = reel != null ? reel.LineExit : null;
            if (exit != null && exit.position.IsFinite())
                guidePoints.Add(exit.position);

            IReadOnlyList<Transform> guides = rod.LineGuides;
            for (int i = 0; i < guides.Count; i++)
            {
                if (guides[i] != null && guides[i] != lineTip && guides[i].position.IsFinite())
                    guidePoints.Add(guides[i].position);
            }
            guidePoints.Add(lineTip.position);
        }

        void OnDisable()
        {
            Clear();
        }

        // 달려 있는 장비로 채비 물리를 새로 만들고 로드 끝에서 아래로 늘어뜨림. lineLength 는 팁에서 줄 끝(바늘)까지 줄 길이 (m)
        // 대기 자세는 풀림. 로드나 줄이 없으면 false (둘 다 달리는 때 이 길이로 만들어짐)
        public bool Rebuild(float lineLength)
        {
            ApplyChanges();
            Clear();
            isRunning = true;
            resumeLength = lineLength;
            return BuildSimulation(lineLength);
        }

        // 채비 물리를 없앰: 장비 모델과 줄을 숨기고 로드 휨을 풂. 달린 장비와 고친 값은 그대로 (Rebuild 로 다시 만듦)
        public void Clear()
        {
            isRunning = false;
            resumeHand = null;
            isResumeOverhead = false;
            resumeReelMode = ReelMode.Locked;
            ClearSimulation();
        }

        bool BuildSimulation(float lineLength)
        {
            if (tackle.HasFrame == false)
                return false;

            // 휨 표는 지금 로드 크기로 만듦 (단 뒤에 크기가 바뀌었을 수 있음)
            ApplyRod();
            if (Bender.GetRodPose(out Vector3 grip, out Vector3 axis, out Vector3 anchor) == false)
                return false;
            if (tackle.Build(Environment, Physics.gravity, grip, axis, anchor, lineLength) == false)
                return false;
            if (tackle.IsTipFixed)
                Debug.LogWarning("[FishingRig] 로드 값이 맞지 않아 팁을 앵커에 고정함 (로드 휨 없음)");

            for (int i = 0; i < equipments.Count; i++)
            {
                if (equipments[i] is FishingLineItem item)
                {
                    item.Snap();
                    SetItemActive(item, true);
                }
            }

            tipLocalCurrent = ToRodLocal(tackle.Tip.Position, grip);
            tipLocalPrevious = tipLocalCurrent;
            gripCurrent = grip;
            gripPrevious = grip;
            carryWeight = 0f;
            stepCount = 0;
            stepMilliseconds = 0f;
            ResetPoseSamples();

            InitializeHandling();
            OnTopologyChanged();
            return true;
        }

        void ClearSimulation()
        {
            if (IsBuilt == false)
                return;

            ClearHandling();
            tackle.ClearSimulation();
            nodeItems.Clear();
            stopperItems.Clear();
            renderHingedDirections.Clear();
            renderPositions.Clear();
            renderRestLengths.Clear();
            renderPointPositions.Clear();
            interpolatedPositions.Clear();
            tipGap = 0f;
            ResetPoseSamples();

            for (int i = 0; i < equipments.Count; i++)
            {
                if (equipments[i] is FishingLineItem item)
                    SetItemActive(item, false);
            }
            if (line != null)
                line.Clear();
            if (leader != null)
                leader.Clear();
            if (rod != null && Bender != null)
                Bender.ResetBend();
        }

        // 줄에 다는 장비는 물리가 있을 때만 보임
        static void SetItemActive(FishingLineItem item, bool isActive)
        {
            if (item != null && item.gameObject.activeSelf != isActive)
                item.gameObject.SetActive(isActive);
        }

        // 노드·구간 목록이 바뀐 뒤 (만들기, 장비 달고 떼기, 손 노드 넣고 빼기): 스냅샷·모델 연결·화면 줄을 새 목록에 맞춤
        // 두 스냅샷을 같은 상태로 다시 찍으므로 이 프레임의 보간은 지금 위치. 화면 줄은 새 구간 수로 다시 준비함.
        void OnTopologyChanged()
        {
            previous.Capture(Simulation);
            current.Capture(Simulation);
            gripPrevious = gripCurrent;

            int spanCount = Simulation.Spans.Count;
            nodeItems.Clear();
            stopperItems.Clear();
            lineBreakNodes.Clear();
            leaderSpan = spanCount;
            for (int i = 0; i < equipments.Count; i++)
            {
                if (equipments[i] is FishingStopper stopper)
                {
                    stopperItems.Add(stopper);
                    continue;
                }

                if (equipments[i] is FishingLineItem item)
                {
                    int node = IndexOfNode(item.Attachment.Node);
                    nodeItems.Add((item, node));
                    // 구멍찌도 끊음: 로드 쪽 줄은 위 구멍에서 끝나고 바늘 쪽 줄은 꼬리(노드)에서 시작
                    bool splits = item.SplitsLine || (item is FishingBobber bobber && bobber.IsLinePassing);
                    if (splits && node > 0 && lineBreakNodes.Contains(node) == false)
                        lineBreakNodes.Add(node);
                    // 목줄은 가장 아래 도래 아래 구간부터 (물리의 RigTackle.ApplyLines 와 같은 규칙)
                    if (leader != null && item is FishingItem swivel && swivel.Data.kind == RigItemKind.Swivel && node >= 1 && node < spanCount)
                        leaderSpan = leaderSpan == spanCount ? node : Mathf.Max(leaderSpan, node);
                }
            }

            // 줄마다 자기 구간: 원줄은 팁 ~ 목줄 앞, 목줄은 그 뒤 ~ 바늘 (도래가 없으면 목줄은 그리지 않음)
            if (line != null)
                line.Build(Simulation.Spans, lineBreakNodes, 0, leaderSpan);
            if (leader != null)
                leader.Build(Simulation.Spans, lineBreakNodes, leaderSpan, spanCount - leaderSpan);
        }

        // 로드 기준 위치: 그립에서 본 위치를 로드 회전의 역으로 돌린 것
        Vector3 ToRodLocal(Vector3 position, Vector3 grip)
        {
            return ToRodLocal(position, grip, Bender.transform.rotation);
        }

        static Vector3 ToRodLocal(Vector3 position, Vector3 grip, Quaternion rodRotation)
        {
            return Quaternion.Inverse(rodRotation) * (position - grip);
        }

        // 이번 프레임의 로드 자세와 손 위치를 시각과 함께 기록 (애니메이션·캐릭터 이동이 끝난 LateUpdate 에서)
        void RecordPose(float time)
        {
            if (Bender.GetRodPose(out Vector3 grip, out Vector3 axis, out Vector3 anchor))
            {
                gripSample.Record(grip, time);
                axisSample.Record(axis, time);
                anchorSample.Record(anchor, time);
                rodRotationSample.Record(Bender.transform.rotation, time);
            }
            RecordHand(time);
        }

        void ResetPoseSamples()
        {
            gripSample.Reset();
            axisSample.Reset();
            anchorSample.Reset();
            rodRotationSample.Reset();
            ResetHandSample();
        }

        // 고정 스텝이 받는 로드 자세: 프레임마다 기록한 자세에서 스텝 시각(Time.fixedTime)의 값을 추정. 기록이 없으면 지금 자세.
        // 로드 본 정보가 없으면 false (값은 GetRodPose 의 대체 값)
        bool GetStepPose(out Vector3 grip, out Vector3 axis, out Vector3 anchor, out Quaternion rodRotation)
        {
            bool hasPose = Bender.GetRodPose(out grip, out axis, out anchor);
            rodRotation = Bender.transform.rotation;
            if (hasPose == false)
                return false;

            // 그립이나 로드 회전이 순간 이동했으면 자세 전체를 마지막 기록으로 (앵커·축이 그립과 다른 시각을 보지 않게)
            // 앵커·축은 로드 길이만큼 떨어져 있어 보통 돌기에도 크게 움직이므로 자체 한계를 두지 않음
            float time = Time.fixedTime;
            bool jumping = gripSample.IsJumping || rodRotationSample.IsJumping;
            if (gripSample.HasValue)
                grip = jumping ? gripSample.Last : gripSample.Evaluate(time);
            if (anchorSample.HasValue)
                anchor = jumping ? anchorSample.Last : anchorSample.Evaluate(time);
            if (axisSample.HasValue)
            {
                Vector3 direction = jumping ? axisSample.Last : axisSample.Evaluate(time);
                if (direction.sqrMagnitude > 1e-8f)
                    axis = direction.normalized;
            }
            if (rodRotationSample.HasValue)
                rodRotation = jumping ? rodRotationSample.Last : rodRotationSample.Evaluate(time);
            return true;
        }

        // 두 스냅샷 사이를 프레임 시간에 맞춰 보간
        // 팁은 로드 기준 위치로 보간해 지금 로드 자세에 붙임: 월드에서 보간하면 팁이 로드보다 한 스텝 늦어, 로드를 움직일 때 휨이 실제보다 크게 보임
        void Interpolate()
        {
            float ratio = GetRenderRatio();
            var from = previous.Positions;
            var to = current.Positions;

            renderPositions.Clear();
            for (int i = 0; i < to.Count; i++)
                renderPositions.Add(i < from.Count ? Vector3.LerpUnclamped(from[i], to[i], ratio) : to[i]);
            interpolatedPositions.Clear();
            interpolatedPositions.AddRange(renderPositions);

            // 경첩 몸체 축: 두 스냅샷 사이 구면 보간 (노드 수가 다르거나 한쪽이 없으면 이번 값)
            var directionsFrom = previous.HingedDirections;
            var directionsTo = current.HingedDirections;
            renderHingedDirections.Clear();
            for (int i = 0; i < directionsTo.Count; i++)
            {
                Vector3 direction = directionsTo[i];
                if (directionsFrom.Count == directionsTo.Count && directionsFrom[i] != Vector3.zero && direction != Vector3.zero)
                    direction = Vector3.Slerp(directionsFrom[i], direction, ratio);
                renderHingedDirections.Add(direction);
            }

            // 줄 길이도 같은 비율로 보간: 위치만 보간하면 줄 길이가 빨리 바뀔 때(장비 미끄러짐, 릴) 화면 줄이
            // 한 스텝 앞선 줄 길이를 보고 팽팽한 구간을 늘어진 줄로 그림
            var lengthsFrom = previous.RestLengths;
            var lengthsTo = current.RestLengths;
            bool isSameCount = lengthsFrom.Count == lengthsTo.Count;
            renderRestLengths.Clear();
            for (int i = 0; i < lengthsTo.Count; i++)
                renderRestLengths.Add(isSameCount ? Mathf.LerpUnclamped(lengthsFrom[i], lengthsTo[i], ratio) : lengthsTo[i]);

            // 채비가 캐릭터에 매달린 동안(피칭·오버헤드 대기, 회수): 보간 지연 동안 그립이 더 간 만큼 노드도 함께 옮김
            // (그렇지 않으면 걸을 때 채비가 한 물리 스텝 남짓 뒤처져 보임. 물에 있는 채비는 옮기지 않음)
            // 매달리기 시작할 때만 천천히 섞음. 놓을 때(던지기)는 바로 끔: 스윙 중 빠른 그립 이동이 날아가는 채비에 더해지지 않게
            bool isCarried = IsHeld || IsOverhead || IsReelingIn;
            carryWeight = isCarried ? Mathf.MoveTowards(carryWeight, 1f, Time.deltaTime / CarryBlendTime) : 0f;

            // 손이 줄을 잡고 있으면 손 노드는 지금 손 위치 (팁처럼 지금 자세에 붙임)
            int handIndex = TryGetHandRenderPosition(out Vector3 hand) ? IndexOfNode(handNode) : -1;
            if (handIndex <= 0 || handIndex >= renderPositions.Count)
                handIndex = -1;

            if (Bender.GetRodPose(out Vector3 grip, out _, out _))
            {
                // 순간 이동(포인트 이동 등)이나 멈춘 시간 동안의 이동이 그대로 더해지지 않게 상한을 둠
                Vector3 gripCarry = Vector3.ClampMagnitude((grip - Vector3.LerpUnclamped(gripPrevious, gripCurrent, ratio)) * carryWeight, MaxCarryDistance);
                if (gripCarry.IsFinite() == false)
                    gripCarry = Vector3.zero;
                CarryNodes(gripCarry, handIndex, hand);
                renderPositions[0] = grip + Bender.transform.rotation * Vector3.LerpUnclamped(tipLocalPrevious, tipLocalCurrent, ratio);
            }

            if (handIndex > 0)
                renderPositions[handIndex] = hand;

            InterpolatePoints(ratio);
        }

        // 줄 점: 지난 · 이번 스냅샷에서 그 구간 점 수가 같으면 보간, 다르면(점이 생기거나 빠짐) 이번 값
        // 노드에 더한 보정(팁 · 손을 지금 자세에 붙임, 그립 이동)은 양 끝 노드의 보정을 점 순서 비율로 섞어 더함
        void InterpolatePoints(float ratio)
        {
            renderPointPositions.Clear();
            var to = current.PointPositions;
            var starts = current.PointStarts;
            var counts = current.PointCounts;
            if (to.Count == 0)
                return;

            var from = previous.PointPositions;
            var fromStarts = previous.PointStarts;
            var fromCounts = previous.PointCounts;
            for (int i = 0; i < counts.Count; i++)
            {
                int count = counts[i];
                bool isSame = i < fromCounts.Count && fromCounts[i] == count;
                Vector3 upperShift = GetRenderShift(i);
                Vector3 lowerShift = GetRenderShift(i + 1);
                for (int k = 0; k < count; k++)
                {
                    Vector3 position = to[starts[i] + k];
                    if (isSame)
                        position = Vector3.LerpUnclamped(from[fromStarts[i] + k], position, ratio);
                    Vector3 shift = Vector3.LerpUnclamped(upperShift, lowerShift, (k + 1f) / (count + 1f));
                    renderPointPositions.Add(shift.IsFinite() ? position + shift : position);
                }
            }
        }

        // 노드에 더한 화면 보정 (보정 뒤 위치 − 보간 위치)
        Vector3 GetRenderShift(int index)
        {
            return index < renderPositions.Count && index < interpolatedPositions.Count ? renderPositions[index] - interpolatedPositions[index] : Vector3.zero;
        }

        // 보간 지연 동안 캐릭터가 더 간 만큼 팁 밖의 노드를 옮김
        // 손이 줄을 잡고 있으면(handIndex > 0): 손 아래 노드(바늘 쪽)는 손 이동량(지금 손 − 보간한 손 노드),
        // 팁 ~ 손 사이 노드는 팁에서의 줄 길이 비율로 그립 이동량과 손 이동량을 섞음.
        // (왼손과 그립(오른손)은 걷거나 돌 때 따로 움직이므로, 모두 그립 이동량으로 옮기면 손 아래 짧은 구간의 두 끝이 프레임마다 어긋나 접힘)
        void CarryNodes(Vector3 gripCarry, int handIndex, Vector3 hand)
        {
            Vector3 handCarry = gripCarry;
            float handLength = 0f;     // 팁에서 손까지 줄 길이 (m)
            if (handIndex > 0)
            {
                Vector3 carry = Vector3.ClampMagnitude(hand - renderPositions[handIndex], MaxCarryDistance);
                if (carry.IsFinite())
                    handCarry = carry;
                for (int i = 0; i < handIndex && i < renderRestLengths.Count; i++)
                    handLength += renderRestLengths[i];
            }

            float length = 0f;         // 팁에서 노드 i 까지 줄 길이 (m)
            for (int i = 1; i < renderPositions.Count; i++)
            {
                if (i - 1 < renderRestLengths.Count)
                    length += renderRestLengths[i - 1];

                Vector3 carry = gripCarry;
                if (handIndex > 0)
                    carry = i >= handIndex ? handCarry : Vector3.LerpUnclamped(gripCarry, handCarry, handLength > 0f ? Mathf.Clamp01(length / handLength) : 1f);
                if (carry.IsFinite())
                    renderPositions[i] += carry;
            }
        }

        void ApplyItems(float deltaTime)
        {
            for (int i = 0; i < nodeItems.Count; i++)
            {
                (FishingLineItem item, int node) = nodeItems[i];
                if (item == null || node < 1 || node >= renderPositions.Count)
                    continue;

                // 미끄러지는 장비의 거리는 물리가 정한 지금 자리: 인스펙터에 보임 (고친 값이 있으면 그대로)
                if (item.IsChanged == false && item.Attachment != null && item.Attachment.IsSliding)
                    item.Distance = item.Attachment.Distance;

                Vector3 position = renderPositions[node];
                Vector3 toUpper = renderPositions[node - 1] - position;
                Vector3 toLower = node + 1 < renderPositions.Count ? renderPositions[node + 1] - position : Vector3.zero;
                Vector3 bodyAxis = node < renderHingedDirections.Count ? renderHingedDirections[node] : Vector3.zero;
                item.Follow(position, toUpper, toLower, bodyAxis, deltaTime);
            }
        }

        // 구간마다 화면 줄 양 끝: 노드 위치, 장비에 고리가 있으면 그 고리 (ApplyItems 로 모델을 놓은 뒤라 이번 프레임 위치)
        // 위 끝은 위 장비의 바늘 쪽 고리(lowerTie), 아래 끝은 아래 장비의 로드 쪽 고리(upperTie). 물리 노드는 그대로
        void UpdateLineEnds()
        {
            int spanCount = Mathf.Max(0, renderPositions.Count - 1);
            lineUpperEnds.Clear();
            lineLowerEnds.Clear();
            for (int i = 0; i < spanCount; i++)
            {
                lineUpperEnds.Add(renderPositions[i]);
                lineLowerEnds.Add(renderPositions[i + 1]);
            }

            for (int i = 0; i < nodeItems.Count; i++)
            {
                (FishingLineItem item, int node) = nodeItems[i];
                if (item == null || node < 1 || node > spanCount)
                    continue;

                if (item.LowerTie != null && node < spanCount && item.LowerTie.position.IsFinite())
                    lineUpperEnds[node] = item.LowerTie.position;
                if (item.UpperTie != null && item.UpperTie.position.IsFinite())
                    lineLowerEnds[node - 1] = item.UpperTie.position;
                // 구멍찌: 로드 쪽 줄이 위 구멍으로 들어가 몸통을 지나 꼬리(노드)로 나옴 (몸통 안 줄은 가려짐)
                if (item is FishingBobber bobber && bobber.IsLinePassing && bobber.LineHole.position.IsFinite())
                    lineLowerEnds[node - 1] = bobber.LineHole.position;
            }
        }

        // 찌멈춤: 표시 거리(바늘에서의 줄 길이)의 화면 줄 위 자리에 놓음. 풀린 줄보다 멀면(로드 안 · 스풀 위) 숨김
        void ApplyStoppers(float deltaTime)
        {
            for (int i = 0; i < stopperItems.Count; i++)
            {
                FishingStopper stopper = stopperItems[i];
                if (stopper == null || stopper.Attachment == null)
                    continue;

                bool isOnLine = FindLinePoint(tackle.GetCurrentDistance(stopper.Attachment), out Vector3 position, out Vector3 toUpper);
                stopper.SetVisible(isOnLine);
                if (isOnLine)
                    stopper.Follow(position, toUpper, Vector3.zero, Vector3.zero, deltaTime);
            }
        }

        // 바늘에서 줄 길이 distance(m) 인 화면 줄 위 점과 그 자리의 로드 쪽 방향. 풀린 줄보다 멀면 false
        // 구간 안에서는 화면 줄 꺾은선(아래 끝 → 줄 점 → 위 끝)의 길이 비율로 (줄 점 사이 조각 줄 길이는 거의 같음)
        bool FindLinePoint(float distance, out Vector3 position, out Vector3 toUpper)
        {
            position = Vector3.zero;
            toUpper = Vector3.zero;
            int spanCount = Mathf.Min(renderRestLengths.Count, Mathf.Min(lineUpperEnds.Count, lineLowerEnds.Count));
            if (float.IsFinite(distance) == false || distance < 0f || spanCount == 0)
                return false;

            var starts = current.PointStarts;
            var counts = current.PointCounts;
            var holes = current.HoleLengths;
            float below = 0f;      // 구간 i 아래 끝에서 바늘까지 줄 길이 (m)
            for (int i = spanCount - 1; i >= 0; i--)
            {
                // 구간 아래 끝이 구멍찌면 몸통 안 줄까지 (화면 줄은 위 구멍에서 시작)
                below += i < holes.Count ? holes[i] : 0f;
                float length = Mathf.Max(0f, renderRestLengths[i]);
                if (distance > below + length && i > 0)
                {
                    below += length;
                    continue;
                }
                if (distance > below + length)
                    return false;

                int start = i < starts.Count ? starts[i] : 0;
                int count = i < counts.Count && start + counts[i] <= renderPointPositions.Count ? counts[i] : 0;
                float ratio = length > 1e-6f ? Mathf.Clamp01((distance - below) / length) : 0f;
                return FindPolylinePoint(lineLowerEnds[i], start, count, lineUpperEnds[i], ratio, out position, out toUpper);
            }
            return false;
        }

        // 아래 끝 → 줄 점(뒤에서부터) → 위 끝 꺾은선에서 길이 비율 ratio 인 점
        bool FindPolylinePoint(Vector3 lower, int start, int count, Vector3 upper, float ratio, out Vector3 position, out Vector3 toUpper)
        {
            float total = 0f;
            Vector3 from = lower;
            for (int k = count; k >= 0; k--)
            {
                Vector3 to = k > 0 ? renderPointPositions[start + k - 1] : upper;
                total += Vector3.Distance(from, to);
                from = to;
            }

            position = lower;
            toUpper = upper - lower;
            if (total <= 1e-6f || float.IsFinite(total) == false)
                return position.IsFinite();

            float remain = ratio * total;
            from = lower;
            for (int k = count; k >= 0; k--)
            {
                Vector3 to = k > 0 ? renderPointPositions[start + k - 1] : upper;
                float piece = Vector3.Distance(from, to);
                if (remain <= piece || k == 0)
                {
                    position = piece > 1e-6f ? Vector3.Lerp(from, to, Mathf.Clamp01(remain / piece)) : from;
                    toUpper = to - from;
                    return position.IsFinite();
                }
                remain -= piece;
                from = to;
            }
            return position.IsFinite();
        }

        static float GetRenderRatio()
        {
            return Time.fixedDeltaTime > 0f ? Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime) : 1f;
        }

#if UNITY_EDITOR
        // 채비 물리 노드 · 줄 점 · 구간 (마지막 물리 스텝 위치)
        // 장비 노드: 팁 흰색, 위치 고정(손) 하늘색, 그 밖 노랑, 지면에 닿으면 주황, 물에 잠기면 파랑 (와이어 구)
        // 줄 점: 자홍색, 지면에 닿으면 주황 (절반 크기 채운 구). 구간: 펴졌으면 빨강, 늘어졌으면 초록
        void OnDrawGizmos()
        {
            if (drawNodeGizmos == false || Simulation == null)
                return;

            var segments = Simulation.Segments;
            for (int i = 0; i < segments.Count; i++)
            {
                RigSpan segment = segments[i];
                Gizmos.color = segment.IsTaut ? Color.red : Color.green;
                Gizmos.DrawLine(segment.Upper.Position, segment.LowerPosition);     // 구멍찌면 위 구멍까지
            }

            Color orange = new Color(1f, 0.5f, 0f);
            var bodies = Simulation.Bodies;
            for (int i = 0; i < bodies.Count; i++)
            {
                RigNode node = bodies[i];
                Vector3 position = node.Position;
                if (node.IsLinePoint)
                {
                    Gizmos.color = node.IsOnGround ? orange : Color.magenta;
                    Gizmos.DrawSphere(position, nodeGizmoRadius * 0.5f);
                    continue;
                }

                if (node == tackle.Tip)
                    Gizmos.color = Color.white;
                else if (node.IsKinematic)
                    Gizmos.color = Color.cyan;
                else if (node.IsOnGround)
                    Gizmos.color = orange;
                else if (Simulation.IsInWater(node))
                    Gizmos.color = Color.blue;
                else
                    Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(position, nodeGizmoRadius);

                // 경첩 몸체: 꼬리 ~ 머리 축(물에 잠기면 파랑), 무게중심 점
                RigHingedBody hinged = Simulation.GetHingedBody(node);
                if (hinged != null)
                {
                    Gizmos.color = hinged.IsInWater ? Color.blue : Color.yellow;
                    Gizmos.DrawLine(hinged.Tail, hinged.Head);
                    Gizmos.DrawSphere(hinged.Position, nodeGizmoRadius * 0.4f);
                    if (hinged.HasGround)
                        DrawHingedGround(hinged, orange);
                }

                if (drawNodeLabels)
                    UnityEditor.Handles.Label(position + Vector3.up * nodeGizmoRadius * 2f, node.Name);
            }
        }

        // 경첩 몸체의 머리 땅 (RigHingedSolver): 머리 자리에서 조회한 지면 점과 머리 끝의 구(반지름 = 지름 / 2)
        // 조회 점 → 머리 (회색): 레이캐스트가 엉뚱한 면을 잡았는지 봄
        // 머리 구: 땅에 닿으면 주황 (정지 마찰로 붙잡히면 채운 구), 없으면 회색
        static void DrawHingedGround(RigHingedBody hinged, Color touch)
        {
            Vector3 head = hinged.Head;
            Vector3 point = hinged.GroundPoint;
            float radius = hinged.Shape.Diameter * 0.5f;

            Gizmos.color = Color.gray;
            Gizmos.DrawLine(head, point);
            Gizmos.DrawSphere(point, radius * 0.3f);

            Gizmos.color = hinged.IsHeadOnGround ? touch : Color.gray;
            Gizmos.DrawWireSphere(head, radius);
            if (hinged.IsHeadHeld)
                Gizmos.DrawSphere(head, radius * 0.5f);
        }
#endif
    }
}
