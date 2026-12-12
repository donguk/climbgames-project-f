using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 채비 물리(RigSimulation)를 씬에 연결
    // 1. 만들기: 장비 데이터(FishingGear)와 채비(RigSetup) → 노드·구간·힘·릴·로드
    // 2. 입력 수집 (FixedUpdate): 로드 자세를 로드 모델에 넘김. 릴 명령은 밖에서 Reel 로 넣음.
    //    로드·손 자세는 LateUpdate 마다 시각과 함께 기록하고, 스텝은 그 기록에서 스텝 시각의 값을 추정해 받음 (캐릭터는 프레임마다 움직임)
    // 3. 스텝: 고정 간격으로 한 번 풀고 결과를 스냅샷으로 찍음 (지난 것과 이번 것 두 개를 가짐)
    // 4. 배포 (LateUpdate): 두 스냅샷 사이를 프레임 시간에 맞춰 보간한 위치를 로드 휨, 장비 모델, 화면 줄(FishingLineView)에 줌
    // 낚시 동작(손으로 잡기, 장비 위치 조절, 던지기, 착수 사건, 물고기)은 FishingRig.Handling.cs
    // 실행 순서: 낚시 상태 머신(캐릭터 이동, 릴 입력) 뒤에 스텝하고, 물고기(HookedFish)는 그 결과를 읽음
    [DefaultExecutionOrder(100)]
    public partial class FishingRig : MonoBehaviour
    {
        private const string TipNodeName = "Tip";
        private const float TipNodeMass = 0.01f;        // 처음 값 (kg): 로드 모델이 로드 값으로 다시 정함
        private const float LineAxialDamping = 1f;      // 줄의 길이 방향 감쇠 (N·s)
        private const float MinTipLength = 0.1f;        // 처음 놓을 때 팁 ~ 첫 장비 줄 길이 하한 (m)
        private const float CarryBlendTime = 0.2f;      // 매달리기 시작할 때 carryWeight 를 0 → 1 로 올리는 시간 (초)
        private const float MaxCarryDistance = 0.5f;    // 화면에서 노드에 더하는 그립 이동의 상한 (m): 걷기·뛰기의 보간 지연분(0.1 ~ 0.2m)보다 넉넉히
        private const float PoseJumpAngle = 45f;        // 한 프레임에 로드가 이보다 크게 돌면(도) 순간 이동으로 보고 스텝 시각 자세를 내다보지 않음

        [SerializeField] private FishingRodBender bender;
        [Tooltip("화면 줄 (없으면 그리지 않음)")]
        [SerializeField] private FishingLineView lineView;

        [Header("Views (종류별 장비 모델, 없으면 그리지 않음. 같은 종류가 여럿이면 팁에 가까운 것만)")]
        [SerializeField] private RigNodeView bobberView;
        [SerializeField] private RigNodeView sinkerView;
        [SerializeField] private RigNodeView swivelView;
        [SerializeField] private RigNodeView hookView;
        [Tooltip("찌 연결구 (찌고무 · 스냅). 찌는 연결구에 붙은 경첩 몸체라 bobberView 가 따로 그림")]
        [SerializeField] private RigNodeView connectorView;

        [Header("Gizmos")]
        [Tooltip("채비 물리 노드 · 줄 점 · 구간을 그림 (마지막 물리 스텝 위치라 움직일 때 화면보다 최대 한 스텝(0.02초) 늦음). 게임 뷰는 Gizmos 버튼을 켜야 보임")]
        [SerializeField] private bool drawNodeGizmos = true;
        [Tooltip("장비 노드 구의 반지름 (m). 줄 점은 절반")]
        [SerializeField, Range(0.005f, 0.1f)] private float nodeGizmoRadius = 0.015f;
        [Tooltip("장비 노드 이름을 표시")]
        [SerializeField] private bool drawNodeLabels;

        private readonly List<RigItemInfo> items = new List<RigItemInfo>();     // 팁에서 가까운 순
        private readonly List<RigNode> itemNodes = new List<RigNode>();         // items 와 같은 순서의 노드
        private readonly List<RigNodeView> itemViews = new List<RigNodeView>(); // items 와 같은 순서의 모델 (없으면 null)
        private readonly List<RigNodeView> nodeViews = new List<RigNodeView>(); // 노드 순서 (팁·손은 null)
        private readonly List<RigNodeView> hingedViews = new List<RigNodeView>();      // items 와 같은 순서, 경첩 몸체 장비(찌) 모델 (없으면 null)
        private readonly List<RigNodeView> nodeHingedViews = new List<RigNodeView>();  // 노드 순서, 경첩 몸체 장비 모델 (없으면 null)
        private readonly List<Vector3> renderHingedDirections = new List<Vector3>();   // 노드 순서, 이번 프레임에 보간한 경첩 몸체 축 (없으면 zero)
        private readonly List<Vector3> renderPositions = new List<Vector3>();   // 이번 프레임에 보간한 노드 위치
        private readonly List<float> renderRestLengths = new List<float>();     // 이번 프레임에 보간한 구간 줄 길이
        private readonly List<Vector3> renderPointPositions = new List<Vector3>();  // 이번 프레임에 보간한 줄 점 위치 (current.PointStarts · PointCounts 배치)
        private readonly List<Vector3> interpolatedPositions = new List<Vector3>(); // 보정 전 보간 노드 위치 (줄 점에 노드 보정을 나눠 줄 때)
        private RigSimulation simulation;
        private RaycastFishingEnvironment environment;
        private RigSnapshot previous = new RigSnapshot();
        private RigSnapshot current = new RigSnapshot();
        private RigNode tip;
        private bool isTipKinematic;        // 로드 값이 맞지 않아 팁을 앵커에 고정해 움직임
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
        private float stepMilliseconds;
        private int stepCount;

        public bool IsBuilt => simulation != null;
        public RigSimulation Simulation => simulation;
        public ReelModel Reel => simulation?.Reel;
        public RodModel Rod => simulation?.Rod;
        public FishingRodBender Bender => bender;
        public FishingLineView LineView => lineView;
        // 바람·물살 값을 넣는 곳
        public RaycastFishingEnvironment Environment => environment ??= new RaycastFishingEnvironment();
        // 가장 최근 스텝의 결과
        public RigSnapshot Snapshot => current;
        // 팁에서 가까운 순의 장비 값과 그 노드 (손으로 잡는 동안에는 노드 목록에 손 노드가 끼므로 노드 번호로 찾지 않음)
        public IReadOnlyList<RigItemInfo> Items => items;
        public IReadOnlyList<RigNode> ItemNodes => itemNodes;
        // 이번 프레임에 보간한 노드 위치 (노드 순서)
        public IReadOnlyList<Vector3> RenderPositions => renderPositions;
        // 이번 프레임에 보간한 줄 점 위치 (구간 i 의 점은 Snapshot.PointStarts[i] 부터 Snapshot.PointCounts[i] 개)
        public IReadOnlyList<Vector3> RenderPointPositions => renderPointPositions;
        // 줄 끝 노드 (바늘, 바늘을 문 물고기)
        public RigNode EndNode => simulation?.EndNode;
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
            if (IsBuilt == false)
                return;

            if (GetStepPose(out Vector3 grip, out Vector3 axis, out Vector3 anchor, out Quaternion rodRotation))
            {
                if (isTipKinematic)
                    simulation.SetKinematicTarget(tip, anchor);
                else
                    simulation.Rod.SetPose(grip, axis, anchor);
            }

            UpdateHandling(Time.fixedDeltaTime);

            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            simulation.Step(Time.fixedDeltaTime);
            stepMilliseconds = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            stepCount++;

            (previous, current) = (current, previous);
            current.Capture(simulation);
            tipLocalPrevious = tipLocalCurrent;
            tipLocalCurrent = ToRodLocal(tip.Position, grip, rodRotation);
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
            bender.FollowTip(renderPositions[0]);

            Transform poleTip = bender.PoleTip;
            tipGap = poleTip != null ? Vector3.Distance(poleTip.position, renderPositions[0]) : 0f;

            ApplyViews(Time.deltaTime);
            if (lineView != null)
                lineView.Apply(renderPositions, renderRestLengths, current, poleTip, Environment, renderPointPositions);
        }

        void OnDisable()
        {
            Clear();
        }

        // 채비를 만들고 로드 끝에서 아래로 늘어뜨림. lineLength 는 팁에서 채비 끝(바늘)까지 줄 길이 (m).
        // 장비 데이터·채비·로드가 없거나 로드 본 정보가 없으면 false
        public bool Build(FishingGear gear, RigSetup setup, float lineLength)
        {
            Clear();
            if (gear == null || setup == null || setup.items == null || bender == null)
                return false;

            bender.SetPower(gear.RodReferenceForce, FishingPhysics.RodPowerBendAngle);
            bender.SetRodSpec(gear.RodLightForce, gear.RodReferenceForce);
            if (bender.GetRodPose(out Vector3 grip, out Vector3 axis, out Vector3 anchor) == false)
                return false;

            gear.GetItemInfos(setup, items);    // 줄 위 장비 (찌는 연결구에 붙은 경첩 몸체)
            if (items.Count == 0)
                return false;

            // 팁에서 가까운 순 = 바늘에서 먼 순
            items.Sort(CompareByDistance);

            simulation = new RigSimulation();
            simulation.Environment = Environment;
            simulation.LinePoints.Enabled = true;   // 줄 점을 항상 넣음 (화면 줄은 물리 점으로 그림, 코어 기본값은 꺼짐)

            Vector3 gravity = Physics.gravity;
            simulation.AddForce(new GravityForce(gravity));
            simulation.AddForce(new BuoyancyForce(gravity));
            simulation.AddForce(new BodyDragForce());
            simulation.AddForce(new LineLoadForce(gravity));
            simulation.AddForce(new HingedBodyForce(gravity));
            endPull = new EndPullForce();
            fishThrust = new FishThrustForce();
            simulation.AddForce(endPull);
            simulation.AddForce(fishThrust);

            // 로드: 팁 노드를 휘지 않은 팁 위치(앵커)에 놓고 스프링으로 묶음
            tip = simulation.AddNode(TipNodeName, TipNodeMass, anchor);
            RodModel rod = simulation.AttachRod(tip);
            isTipKinematic = rod.Configure(bender.GetRodSettings()) == false;
            if (isTipKinematic)
            {
                Debug.LogWarning("[FishingRig] 로드 값이 맞지 않아 팁을 앵커에 고정함 (로드 휨 없음)");
                tip.SetKinematic(true);
            }
            rod.Teleport(grip, axis, anchor);

            // 장비 노드와 구간: 도래 아래 구간은 목줄, 그 위는 원줄
            FishingGear leaderGear = gear.CreateLeaderGear(setup);
            int leaderStart = leaderGear != null ? FindLastIndex(RigItemKind.Swivel) : -1;
            float farthest = items[0].Distance;
            float tipLength = Mathf.Max(MinTipLength, MathUtility.OrDefault(lineLength, 0f) - farthest);
            Vector3 down = gravity.sqrMagnitude > 1e-6f ? gravity.normalized : Vector3.down;

            RigNode upper = tip;
            float upperDistance = farthest + tipLength;     // 위 노드에서 바늘까지 줄 길이
            for (int i = 0; i < items.Count; i++)
            {
                RigItemInfo item = items[i];
                Vector3 position = anchor + down * (farthest + tipLength - item.Distance);
                RigNode node = simulation.AddNode(item.Name, item.Mass, position);
                node.SetShape(item.Shape);
                node.SetMaterial(item.Material);

                FishingGear lineGear = leaderStart >= 0 && i > leaderStart ? leaderGear : gear;
                RigSpan span = simulation.AddSpan(upper, node, upperDistance - item.Distance, lineGear.LineStiffness, LineAxialDamping);
                span.SetLineBody(lineGear.LineDiameter, lineGear.LineMaterialDensity);

                itemNodes.Add(node);
                itemViews.Add(TakeView(item.Kind));
                RigNodeView hingedView = item.HasHinged ? TakeView(item.HingedKind) : null;
                hingedViews.Add(hingedView);
                if (item.HasHinged)
                    AttachHinged(node, item, hingedView, down);
                upper = node;
                upperDistance = item.Distance;
            }

            // 릴: 팁 쪽 구간의 줄 길이를 맡음. 처음엔 잠금.
            ReelModel reel = simulation.AttachReel(simulation.Spans[0]);
            reel.SetDrag(gear.DefaultDragKg * FishingPhysics.KgToNewton);
            reel.SetRetrieveSpeed(0f);
            reel.Mode = ReelMode.Locked;

            SetViewActive(bobberView, IsViewUsed(bobberView));
            SetViewActive(sinkerView, IsViewUsed(sinkerView));
            SetViewActive(swivelView, IsViewUsed(swivelView));
            SetViewActive(hookView, IsViewUsed(hookView));
            SetViewActive(connectorView, IsViewUsed(connectorView));

            tipLocalCurrent = ToRodLocal(tip.Position, grip);
            tipLocalPrevious = tipLocalCurrent;
            gripCurrent = grip;
            gripPrevious = grip;
            carryWeight = 0f;
            stepCount = 0;
            stepMilliseconds = 0f;
            ResetPoseSamples();

            InitializeHandling(reel.DragForce);
            OnTopologyChanged();
            return true;
        }

        // 채비를 없앰: 장비 모델과 줄을 숨기고 로드 휨을 풂
        public void Clear()
        {
            if (simulation == null)
                return;

            ClearHandling();
            simulation = null;
            tip = null;
            items.Clear();
            itemNodes.Clear();
            itemViews.Clear();
            nodeViews.Clear();
            hingedViews.Clear();
            nodeHingedViews.Clear();
            renderHingedDirections.Clear();
            renderPositions.Clear();
            renderRestLengths.Clear();
            renderPointPositions.Clear();
            interpolatedPositions.Clear();
            tipGap = 0f;
            ResetPoseSamples();

            SetViewActive(bobberView, false);
            SetViewActive(sinkerView, false);
            SetViewActive(swivelView, false);
            SetViewActive(hookView, false);
            SetViewActive(connectorView, false);
            if (lineView != null)
                lineView.Clear();
            if (bender != null)
                bender.ResetBend();
        }

        static int CompareByDistance(RigItemInfo a, RigItemInfo b)
        {
            return b.Distance.CompareTo(a.Distance);
        }

        static void SetViewActive(RigNodeView view, bool isActive)
        {
            if (view != null && view.gameObject.activeSelf != isActive)
                view.gameObject.SetActive(isActive);
        }

        // 경첩 몸체(찌)를 만들어 노드에 붙임. 찌 모델에 모양 컴포넌트가 있고 값이 맞으면 기하 · 무게중심은 모델 값 (없으면 장비 데이터)
        void AttachHinged(RigNode node, RigItemInfo item, RigNodeView view, Vector3 down)
        {
            RigHingedBodySettings settings = item.HingedSettings;
            if (view != null && view.TryGetComponent(out RigModelShape modelShape))
            {
                if (modelShape.GetShape(out float length, out float bodyStart, out float bodyLength, out float diameter, out float centerOfMass))
                    settings = settings.WithModelShape(length, bodyStart, bodyLength, diameter, centerOfMass);
                else
                    Debug.LogWarning($"[FishingRig] {view.name} 의 모델 모양(RigModelShape) 값이 범위 밖이라 장비 데이터 모양을 씀");
            }

            RigHingedBody body = settings.Create(item.HingedName);
            if (simulation.AttachHingedBody(node, body))
                body.SetDirection(-down);   // 처음엔 줄을 따라 위로 (곧 제 무게로 기욺)
        }

        int FindLastIndex(RigItemKind kind)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (items[i].Kind == kind)
                    return i;
            }

            return -1;
        }

        bool IsViewUsed(RigNodeView view)
        {
            return view != null && (itemViews.Contains(view) || hingedViews.Contains(view));
        }

        // 종류에 맞는 모델. 이미 다른 노드가 쓰고 있으면 null (같은 종류가 여럿일 때)
        RigNodeView TakeView(RigItemKind kind)
        {
            RigNodeView view = kind switch
            {
                RigItemKind.Bobber => bobberView,
                RigItemKind.Sinker => sinkerView,
                RigItemKind.Swivel => swivelView,
                RigItemKind.Connector => connectorView,
                _ => hookView,
            };
            if (view == null || IsViewUsed(view))
                return null;

            view.Snap();
            return view;
        }

        // 노드·구간 목록이 바뀐 뒤 (만들기, 손 노드 넣고 빼기): 스냅샷·모델 연결·화면 줄을 새 목록에 맞춤
        // 두 스냅샷을 같은 상태로 다시 찍으므로 이 프레임의 보간은 지금 위치. 화면 줄은 새 구간 수로 다시 준비함.
        void OnTopologyChanged()
        {
            previous.Capture(simulation);
            current.Capture(simulation);
            gripPrevious = gripCurrent;

            nodeViews.Clear();
            nodeHingedViews.Clear();
            var nodes = simulation.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                int index = itemNodes.IndexOf(nodes[i]);
                RigNodeView view = index >= 0 ? itemViews[index] : null;
                nodeViews.Add(view);
                nodeHingedViews.Add(index >= 0 ? hingedViews[index] : null);
            }

            if (lineView != null)
                lineView.Build(simulation.Spans);
        }

        // 로드 기준 위치: 그립에서 본 위치를 로드 회전의 역으로 돌린 것
        Vector3 ToRodLocal(Vector3 position, Vector3 grip)
        {
            return ToRodLocal(position, grip, bender.transform.rotation);
        }

        static Vector3 ToRodLocal(Vector3 position, Vector3 grip, Quaternion rodRotation)
        {
            return Quaternion.Inverse(rodRotation) * (position - grip);
        }

        // 이번 프레임의 로드 자세와 손 위치를 시각과 함께 기록 (애니메이션·캐릭터 이동이 끝난 LateUpdate 에서)
        void RecordPose(float time)
        {
            if (bender.GetRodPose(out Vector3 grip, out Vector3 axis, out Vector3 anchor))
            {
                gripSample.Record(grip, time);
                axisSample.Record(axis, time);
                anchorSample.Record(anchor, time);
                rodRotationSample.Record(bender.transform.rotation, time);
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
            bool hasPose = bender.GetRodPose(out grip, out axis, out anchor);
            rodRotation = bender.transform.rotation;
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

            if (bender.GetRodPose(out Vector3 grip, out _, out _))
            {
                // 순간 이동(포인트 이동 등)이나 멈춘 시간 동안의 이동이 그대로 더해지지 않게 상한을 둠
                Vector3 gripCarry = Vector3.ClampMagnitude((grip - Vector3.LerpUnclamped(gripPrevious, gripCurrent, ratio)) * carryWeight, MaxCarryDistance);
                if (gripCarry.IsFinite() == false)
                    gripCarry = Vector3.zero;
                CarryNodes(gripCarry, handIndex, hand);
                renderPositions[0] = grip + bender.transform.rotation * Vector3.LerpUnclamped(tipLocalPrevious, tipLocalCurrent, ratio);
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

        void ApplyViews(float deltaTime)
        {
            int count = Mathf.Min(renderPositions.Count, nodeViews.Count);
            for (int i = 1; i < count; i++)
            {
                RigNodeView view = nodeViews[i];
                if (view == null)
                    continue;

                Vector3 position = renderPositions[i];
                Vector3 toUpper = renderPositions[i - 1] - position;
                Vector3 toLower = i + 1 < renderPositions.Count ? renderPositions[i + 1] - position : Vector3.zero;
                view.Apply(position, toUpper, toLower, deltaTime);
            }

            // 경첩 몸체 장비(찌): 연결구 위치에 꼬리, 물리가 푼 축 방향
            count = Mathf.Min(renderPositions.Count, Mathf.Min(nodeHingedViews.Count, renderHingedDirections.Count));
            for (int i = 1; i < count; i++)
            {
                RigNodeView view = nodeHingedViews[i];
                if (view != null)
                    view.ApplyDirection(renderPositions[i], renderHingedDirections[i]);
            }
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
            if (drawNodeGizmos == false || simulation == null)
                return;

            var segments = simulation.Segments;
            for (int i = 0; i < segments.Count; i++)
            {
                RigSpan segment = segments[i];
                Gizmos.color = segment.IsTaut ? Color.red : Color.green;
                Gizmos.DrawLine(segment.Upper.Position, segment.Lower.Position);
            }

            Color orange = new Color(1f, 0.5f, 0f);
            var bodies = simulation.Bodies;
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

                if (node == tip)
                    Gizmos.color = Color.white;
                else if (node.IsKinematic)
                    Gizmos.color = Color.cyan;
                else if (node.IsOnGround)
                    Gizmos.color = orange;
                else if (simulation.IsInWater(node))
                    Gizmos.color = Color.blue;
                else
                    Gizmos.color = Color.yellow;
                Gizmos.DrawWireSphere(position, nodeGizmoRadius);

                // 경첩 몸체: 꼬리 ~ 머리 축(물에 잠기면 파랑), 무게중심 점
                RigHingedBody hinged = simulation.GetHingedBody(node);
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
