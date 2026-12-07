using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 채비 물리(RigSimulation)를 씬에 연결
    // 1. 만들기: 장비 데이터(FishingGear)와 채비(RigSetup) → 노드·구간·힘·릴·로드
    // 2. 입력 수집 (FixedUpdate): 로드 자세를 로드 모델에 넘김. 릴 명령은 밖에서 Reel 로 넣음.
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

        [SerializeField] private FishingRodBender bender;
        [Tooltip("화면 줄 (없으면 그리지 않음)")]
        [SerializeField] private FishingLineView lineView;

        [Header("Views (종류별 장비 모델, 없으면 그리지 않음. 같은 종류가 여럿이면 팁에 가까운 것만)")]
        [SerializeField] private RigNodeView bobberView;
        [SerializeField] private RigNodeView sinkerView;
        [SerializeField] private RigNodeView swivelView;
        [SerializeField] private RigNodeView hookView;

        private readonly List<RigItemInfo> items = new List<RigItemInfo>();     // 팁에서 가까운 순
        private readonly List<RigNode> itemNodes = new List<RigNode>();         // items 와 같은 순서의 노드
        private readonly List<RigNodeView> itemViews = new List<RigNodeView>(); // items 와 같은 순서의 모델 (없으면 null)
        private readonly List<RigNodeView> nodeViews = new List<RigNodeView>(); // 노드 순서 (팁·손은 null)
        private readonly List<Vector3> renderPositions = new List<Vector3>();   // 이번 프레임에 보간한 노드 위치
        private readonly List<float> renderRestLengths = new List<float>();     // 이번 프레임에 보간한 구간 줄 길이
        private RigSimulation simulation;
        private RaycastFishingEnvironment environment;
        private RigSnapshot previous = new RigSnapshot();
        private RigSnapshot current = new RigSnapshot();
        private RigNode tip;
        private bool isTipKinematic;        // 로드 값이 맞지 않아 팁을 앵커에 고정해 움직임
        private Vector3 tipLocalPrevious;   // 스냅샷을 찍을 때의 로드 기준 팁 위치 (지난 것, 이번 것)
        private Vector3 tipLocalCurrent;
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

            if (bender.GetRodPose(out Vector3 grip, out Vector3 axis, out Vector3 anchor))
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
            tipLocalCurrent = ToRodLocal(tip.Position, grip);

            UpdateContacts();
        }

        void LateUpdate()
        {
            if (IsBuilt == false)
                return;

            Interpolate();
            bender.FollowTip(renderPositions[0]);

            Transform poleTip = bender.PoleTip;
            tipGap = poleTip != null ? Vector3.Distance(poleTip.position, renderPositions[0]) : 0f;

            ApplyViews(Time.deltaTime);
            if (lineView != null)
                lineView.Apply(renderPositions, renderRestLengths, current, Physics.gravity, Environment.Wind, Environment.Current, poleTip, Time.deltaTime);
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

            for (int i = 0; i < setup.items.Count; i++)
            {
                if (setup.items[i] != null)
                    items.Add(gear.GetItemInfo(setup.items[i]));
            }
            if (items.Count == 0)
                return false;

            // 팁에서 가까운 순 = 바늘에서 먼 순
            items.Sort(CompareByDistance);

            simulation = new RigSimulation();
            simulation.Environment = Environment;

            Vector3 gravity = Physics.gravity;
            simulation.AddForce(new GravityForce(gravity));
            simulation.AddForce(new BuoyancyForce(gravity));
            simulation.AddForce(new BodyDragForce());
            simulation.AddForce(new LineLoadForce(gravity));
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
                node.SetBody(item.Body);

                FishingGear lineGear = leaderStart >= 0 && i > leaderStart ? leaderGear : gear;
                RigSpan span = simulation.AddSpan(upper, node, upperDistance - item.Distance, lineGear.LineStiffness, LineAxialDamping);
                span.SetLineBody(lineGear.LineDiameter, lineGear.LineMaterialDensity);

                itemNodes.Add(node);
                itemViews.Add(TakeView(item.Kind));
                upper = node;
                upperDistance = item.Distance;
            }

            // 릴: 팁 쪽 구간의 줄 길이를 맡음. 처음엔 잠금.
            ReelModel reel = simulation.AttachReel(simulation.Spans[0]);
            reel.SetDrag(gear.DefaultDragKg * FishingPhysics.KgToNewton);
            reel.SetRetrieveSpeed(0f);
            reel.Mode = ReelMode.Locked;

            SetViewActive(bobberView, itemViews.Contains(bobberView));
            SetViewActive(sinkerView, itemViews.Contains(sinkerView));
            SetViewActive(swivelView, itemViews.Contains(swivelView));
            SetViewActive(hookView, itemViews.Contains(hookView));

            tipLocalCurrent = ToRodLocal(tip.Position, grip);
            tipLocalPrevious = tipLocalCurrent;
            stepCount = 0;
            stepMilliseconds = 0f;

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
            renderPositions.Clear();
            renderRestLengths.Clear();
            tipGap = 0f;

            SetViewActive(bobberView, false);
            SetViewActive(sinkerView, false);
            SetViewActive(swivelView, false);
            SetViewActive(hookView, false);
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

        int FindLastIndex(RigItemKind kind)
        {
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (items[i].Kind == kind)
                    return i;
            }

            return -1;
        }

        // 종류에 맞는 모델. 이미 다른 노드가 쓰고 있으면 null (같은 종류가 여럿일 때)
        RigNodeView TakeView(RigItemKind kind)
        {
            RigNodeView view = kind switch
            {
                RigItemKind.Bobber => bobberView,
                RigItemKind.Sinker => sinkerView,
                RigItemKind.Swivel => swivelView,
                _ => hookView,
            };
            if (view == null || itemViews.Contains(view))
                return null;

            view.Snap();
            return view;
        }

        // 노드·구간 목록이 바뀐 뒤 (만들기, 손 노드 넣고 빼기): 스냅샷·모델 연결·화면 줄을 새 목록에 맞춤
        // 두 스냅샷을 같은 상태로 다시 찍으므로 이 프레임의 보간은 지금 위치. 화면 줄은 체인을 다시 놓음.
        void OnTopologyChanged()
        {
            previous.Capture(simulation);
            current.Capture(simulation);

            nodeViews.Clear();
            var nodes = simulation.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                int index = itemNodes.IndexOf(nodes[i]);
                nodeViews.Add(index >= 0 ? itemViews[index] : null);
            }

            if (lineView != null)
                lineView.Build(simulation.Spans);
        }

        // 로드 기준 위치: 그립에서 본 위치를 로드 회전의 역으로 돌린 것
        Vector3 ToRodLocal(Vector3 position, Vector3 grip)
        {
            return Quaternion.Inverse(bender.transform.rotation) * (position - grip);
        }

        // 두 스냅샷 사이를 프레임 시간에 맞춰 보간
        // 팁은 로드 기준 위치로 보간해 지금 로드 자세에 붙임: 월드에서 보간하면 팁이 로드보다 한 스텝 늦어, 로드를 움직일 때 휨이 실제보다 크게 보임
        void Interpolate()
        {
            float ratio = Time.fixedDeltaTime > 0f ? Mathf.Clamp01((Time.time - Time.fixedTime) / Time.fixedDeltaTime) : 1f;
            var from = previous.Positions;
            var to = current.Positions;

            renderPositions.Clear();
            for (int i = 0; i < to.Count; i++)
                renderPositions.Add(i < from.Count ? Vector3.LerpUnclamped(from[i], to[i], ratio) : to[i]);

            // 줄 길이도 같은 비율로 보간: 위치만 보간하면 줄 길이가 빨리 바뀔 때(장비 미끄러짐, 릴) 화면 줄이
            // 한 스텝 앞선 줄 길이를 보고 팽팽한 구간을 늘어진 줄로 그림
            var lengthsFrom = previous.RestLengths;
            var lengthsTo = current.RestLengths;
            bool isSameCount = lengthsFrom.Count == lengthsTo.Count;
            renderRestLengths.Clear();
            for (int i = 0; i < lengthsTo.Count; i++)
                renderRestLengths.Add(isSameCount ? Mathf.LerpUnclamped(lengthsFrom[i], lengthsTo[i], ratio) : lengthsTo[i]);

            if (bender.GetRodPose(out Vector3 grip, out _, out _))
                renderPositions[0] = grip + bender.transform.rotation * Vector3.LerpUnclamped(tipLocalPrevious, tipLocalCurrent, ratio);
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
                view.Apply(position, toUpper, toLower, current.Submersions[i], current.Tensions[i - 1], deltaTime);
            }
        }
    }
}
