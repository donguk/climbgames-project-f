using System.Collections.Generic;
using System.Text;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 채비 물리 테스트 씬(rig_test)의 조작과 진단
    // - 조작: 채비 고르기, 릴 모드·드랙·감기, 로드 자동 흔들기, 바람·물살, 피칭·오버헤드 대기, 손 흔들기, 찌 위치, 던지기
    // - 진단: 노드 떨림, 구간 장력, 줄 길이, 로드 처짐, 스텝 시간, 화면 줄(길이, 끝 방향 차, 떨림, 갱신 시간), 던지기(계획·착수 오차·사건)
    // 로드는 씬 뷰에서 rodPivot 을 손으로 움직여도 됨
    public class RigTestDriver : MonoBehaviour
    {
        private const float JitterWindow = 1f;          // 떨림을 모으는 시간 (초)
        private const float SettleSpeed = 0.01f;        // 이 속력(m/s) 아래면 멈춘 것으로 봄
        private const float SettleHoldTime = 0.5f;      // 이 시간(초) 동안 계속 아래여야 멈춘 것
        private const float StopperReachTolerance = 0.005f;    // 구멍찌와 찌멈춤 사이 줄이 이보다 짧으면 닿은 것 (m)

        private const float EquipmentDistance = 0.8f;    // 장비를 하나씩 달 때 처음 거리 (m)

        [SerializeField] private FishingRig rig;
        [Tooltip("로드를 흔들 때 돌리는 트랜스폼 (로드의 부모)")]
        [SerializeField] private Transform rodPivot;
        [Tooltip("처음 줄 길이: 팁에서 바늘까지 (m)")]
        [SerializeField, Range(0.5f, 10f)] private float lineLength = 2.5f;
        [SerializeField] private bool showGui = true;

        [Header("Rod Swing")]
        [SerializeField] private bool isSwinging;
        [SerializeField, Range(0f, 60f)] private float swingAngle = 15f;        // 흔드는 폭 (deg, 한쪽)
        [SerializeField, Range(0.1f, 4f)] private float swingFrequency = 1f;    // 흔드는 빠르기 (Hz)

        [Header("Handling")]
        [Tooltip("피칭 대기에서 줄을 잡는 손 위치")]
        [SerializeField] private Transform handTarget;
        [Tooltip("던질 목표를 보여 주는 표시 (없어도 됨)")]
        [SerializeField] private Transform castMarker;
        [SerializeField, Range(1f, 30f)] private float castDistance = 10f;      // 던질 거리 (m, 채비에서 수평으로)
        [SerializeField, Range(5f, 80f)] private float castAngle = 40f;         // 던지는 각도 (deg)
        [SerializeField] private bool isHandSwinging;
        [SerializeField, Range(0f, 0.5f)] private float handSwingDistance = 0.1f;   // 손을 흔드는 폭 (m, 한쪽)
        [SerializeField, Range(0.1f, 4f)] private float handSwingFrequency = 1f;    // 손을 흔드는 빠르기 (Hz)

        private readonly List<Vector3> lastPositions = new List<Vector3>();     // 지난 스텝 노드 위치
        private readonly List<Vector3> olderPositions = new List<Vector3>();    // 그 전 스텝 노드 위치
        private readonly List<float> jitterSums = new List<float>();
        private readonly List<float> jitterPeaks = new List<float>();
        private readonly List<float> jitterAverages = new List<float>();        // 지난 창의 노드별 평균 (m)
        private readonly List<float> jitterMaximums = new List<float>();        // 지난 창의 노드별 최대 (m)
        private readonly List<Vector3> lastLinePoints = new List<Vector3>();    // 지난 프레임 화면 줄 점
        private readonly List<Vector3> olderLinePoints = new List<Vector3>();   // 그 전 프레임 화면 줄 점
        private readonly List<Vector3> linePoints = new List<Vector3>();        // 이번 프레임 화면 줄 점 (원줄 뒤에 목줄을 이어 붙임)
        private readonly StringBuilder builder = new StringBuilder(1024);
        private FishingGear gear;
        private RigSetup setup;
        private int setupIndex;
        private Quaternion pivotRotation;
        private float swingTime;
        private int seenStepCount;
        private int jitterSampleCount;
        private float jitterTime;
        private float stepSum;
        private float stepPeak;
        private float stepAverage;      // 지난 창의 스텝 시간 평균 (ms)
        private float stepMaximum;      // 지난 창의 스텝 시간 최대 (ms)
        private float lineJitterSum;
        private float lineJitterPeak;
        private float lineUpdateSum;
        private float lineUpdatePeak;
        private int lineSampleCount;
        private int lineFrameCount;
        private float lineTime;
        private float lineJitterAverage;    // 지난 창의 화면 줄 점 떨림 평균 (m)
        private float lineJitterMaximum;    // 지난 창의 화면 줄 점 떨림 최대 (m)
        private float lineUpdateAverage;    // 지난 창의 화면 줄 갱신 시간 평균 (ms)
        private float lineUpdateMaximum;    // 지난 창의 화면 줄 갱신 시간 최대 (ms)

        // 측정
        private float settleStart = -1f;        // 흔들기를 끈 시각
        private float settleQuietTime;
        private float settleTime = -1f;         // 흔들기를 끄고 멈출 때까지 걸린 시간 (초)
        private float waterEnterTime = -1f;     // 가장 무거운 노드가 수면에 닿은 시각
        private float sinkTime = -1f;           // 수면에서 바닥까지 걸린 시간 (초)
        private float sinkDepth;                // 그때 가라앉은 깊이 (m)
        private float sinkSpeed;                // 바닥에 닿기 직전 속력 (m/s)
        private float stopperTime = -1f;        // 수면에 닿은 뒤 구멍찌가 찌멈춤에 닿을 때까지 걸린 시간 (초, 반유동)

        // 낚시 동작
        private Vector3 handRestPosition;       // 손을 흔들기 전 위치
        private float handSwingTime;
        private float holdTensionPeak;          // 대기 자세를 바꾼 뒤 팁 쪽 구간 장력 최대 (N)
        private float holdPeakTime;             // 그 최대를 모으는 남은 시간 (초)
        private Vector3 castOrigin;             // 던진 순간 채비의 질량 중심
        private Vector3 castPoint;              // 던진 목표
        private bool hasCast;
        private float castError = float.NaN;    // 실제 착수 거리 − 목표 거리 (m)
        private int landedCount;                // 마지막으로 던진 뒤 받은 사건 수
        private int groundedCount;
        private int liftedCount;
        private string lastEvent = "-";
        private float equipmentDistance = EquipmentDistance;    // 장비를 하나씩 달 자리: 바늘에서의 거리 (m)

        public FishingRig Rig => rig;
        public bool IsSwinging => isSwinging;
        // 처음 줄 길이 (m): 다음 Rebuild 부터 적용
        public float LineLength
        {
            get => lineLength;
            set => lineLength = MathUtility.ClampFinite(value, 0.5f, 10f, lineLength);
        }
        public float SettleTime => settleTime;
        public float SinkTime => sinkTime;
        public float LineJitterAverage => lineJitterAverage;
        public float LineJitterMaximum => lineJitterMaximum;
        public float LineUpdateAverage => lineUpdateAverage;
        public float LineUpdateMaximum => lineUpdateMaximum;
        public float HoldTensionPeak => holdTensionPeak;
        public float CastError => castError;
        public int LandedCount => landedCount;
        public int GroundedCount => groundedCount;
        public int LiftedCount => liftedCount;

        void Start()
        {
            if (rodPivot != null)
                pivotRotation = rodPivot.localRotation;

            if (handTarget != null)
                handRestPosition = handTarget.position;

            gear = new FishingGear(0, 0, 0);
            SelectSetup(0);
        }

        void OnEnable()
        {
            if (rig == null)
                return;

            rig.RigLanded += OnRigLanded;
            rig.RigGrounded += OnRigGrounded;
            rig.RigLifted += OnRigLifted;
            rig.EquipmentChanged += OnEquipmentChanged;
        }

        void OnDisable()
        {
            if (rig == null)
                return;

            rig.RigLanded -= OnRigLanded;
            rig.RigGrounded -= OnRigGrounded;
            rig.RigLifted -= OnRigLifted;
            rig.EquipmentChanged -= OnEquipmentChanged;
        }

        void Update()
        {
            if (handTarget != null && isHandSwinging)
            {
                handSwingTime += Time.deltaTime;
                float offset = Mathf.Sin(handSwingTime * handSwingFrequency * 2f * Mathf.PI) * handSwingDistance;
                handTarget.position = handRestPosition + new Vector3(offset, offset * 0.5f, 0f);
            }

            if (rodPivot == null || isSwinging == false)
                return;

            swingTime += Time.deltaTime;
            float angle = Mathf.Sin(swingTime * swingFrequency * 2f * Mathf.PI) * swingAngle;
            rodPivot.localRotation = pivotRotation * Quaternion.Euler(angle, 0f, 0f);
        }

        void FixedUpdate()
        {
            if (rig == null || rig.IsBuilt == false || rig.StepCount == seenStepCount)
                return;

            seenStepCount = rig.StepCount;
            if (holdPeakTime > 0f)
            {
                holdPeakTime -= Time.fixedDeltaTime;
                holdTensionPeak = Mathf.Max(holdTensionPeak, rig.Snapshot.TensionPeaks[0]);
            }
            UpdateJitter();
            UpdateSettle();
            UpdateSink();
            UpdateStopper();
        }

        void LateUpdate()
        {
            if (rig != null && rig.IsBuilt && (rig.Line != null || rig.Leader != null))
                UpdateLineJitter();
        }

        // 채비 고르기: 0 찌 채비, 1 봉돌 채비, 2 도래 + 목줄, 3 반유동 (찌멈춤 2m), 4 전유동, 5 막대찌 반유동 (찌멈춤 2m)
        public void SelectSetup(int index)
        {
            setupIndex = Mathf.Clamp(index, 0, 5);
            setup = setupIndex switch
            {
                1 => RigSetup.CreateSinkerRig(),
                2 => RigSetup.CreateLeaderRig(),
                3 => RigSetup.CreateHalfSlidingRig(),
                4 => RigSetup.CreateFullSlidingRig(),
                5 => RigSetup.CreateStickHalfSlidingRig(),
                _ => RigSetup.CreateBobberRig(),
            };
            if (rig != null)
            {
                FishingEquipmentFactory.RemoveAll(rig);
                if (FishingEquipmentFactory.AttachAll(rig, gear, setup, rodPivot) == false)
                    Debug.LogWarning("[RigTestDriver] 달지 못한 장비가 있음 (장비 프리팹 주소 확인)");
            }
            Rebuild();
        }

        // 지금 달린 장비로 채비를 로드 끝에서 다시 늘어뜨림
        public void Rebuild()
        {
            if (rig == null)
                return;

            if (rig.Rebuild(lineLength) == false)
                Debug.LogWarning("[RigTestDriver] 채비를 만들지 못함 (로드·장비 데이터 확인)");

            lastPositions.Clear();
            olderPositions.Clear();
            ResetJitter();
            jitterAverages.Clear();
            jitterMaximums.Clear();
            lastLinePoints.Clear();
            olderLinePoints.Clear();
            ResetLineJitter();
            seenStepCount = 0;
            settleStart = -1f;
            settleTime = -1f;
            waterEnterTime = -1f;
            sinkTime = -1f;
            stopperTime = -1f;
            holdTensionPeak = 0f;
            holdPeakTime = 0f;
            hasCast = false;
            castError = float.NaN;
            landedCount = 0;
            groundedCount = 0;
            liftedCount = 0;
            lastEvent = "-";
        }

        // 로드 · 릴 · 줄을 새로 만들어 닮 (이미 있으면 false)
        public bool AddRod()
        {
            var rod = FishingEquipmentFactory.Create<FishingRod, RodData>(gear.Rod, rodPivot);
            if (rod != null)
                rod.transform.localPosition = Vector3.zero;
            return Keep(rod, rod != null && rig.Attach(rod));
        }

        public bool AddReel()
        {
            var reel = FishingEquipmentFactory.Create<FishingReel, ReelData>(gear.Reel, rig.transform);
            return Keep(reel, reel != null && rig.Attach(reel));
        }

        public bool AddLine(bool asLeader)
        {
            var line = FishingEquipmentFactory.Create<FishingLine, LineData>(asLeader ? new FishingLineSpec(1) : gear.Line, rig.transform);
            return Keep(line, line != null && rig.Attach(line, asLeader));
        }

        // 줄에 다는 장비 하나를 새로 만들어 닮. 찌는 비어 있는 첫 연결구에 매닮
        public bool AddItem(RigItemKind kind, float distance)
        {
            if (kind == RigItemKind.Connector)
            {
                var connector = FishingEquipmentFactory.Create<FishingConnector, ConnectorData>(new FishingConnectorSpec(0), rig.transform);
                return Keep(connector, connector != null && rig.Attach(connector, distance));
            }
            if (kind == RigItemKind.Bobber)
            {
                var bobber = FishingEquipmentFactory.Create<FishingBobber, BobberData>(new FishingBobberSpec(2), rig.transform);
                return Keep(bobber, bobber != null && rig.Attach(bobber, FindEmptyConnector()));
            }

            var item = FishingEquipmentFactory.Create<FishingItem, RigItemData>(new FishingItemSpec(kind, 0), rig.transform);
            return Keep(item, item != null && rig.Attach(item, distance));
        }

        // 장비 하나를 떼어 없앰 (연결구는 매달린 찌도)
        public bool RemoveEquipment(FishingEquipment equipment)
        {
            FishingLineItem child = rig.FindChild(equipment);
            if (rig.Detach(equipment) == false)
                return false;

            Destroy(equipment.gameObject);
            if (child != null)
                Destroy(child.gameObject);
            return true;
        }

        FishingConnector FindEmptyConnector()
        {
            for (int i = 0; i < rig.Equipments.Count; i++)
            {
                if (rig.Equipments[i] is FishingConnector connector && connector.Attachment.Child == null)
                    return connector;
            }
            return null;
        }

        static bool Keep(FishingEquipment equipment, bool isAttached)
        {
            if (equipment != null && isAttached == false)
                Destroy(equipment.gameObject);
            return isAttached;
        }

        // 장비마다 떼기 버튼, 종류마다 달기 버튼. 던지는 중 · 회수 중에는 잠김
        void DrawEquipment()
        {
            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            GUILayout.Label($"달 자리 {equipmentDistance:F2} m", GUILayout.Width(110f));
            equipmentDistance = GUILayout.HorizontalSlider(equipmentDistance, 0f, 2f);
            GUILayout.EndHorizontal();

            GUI.enabled = rig.CanChangeEquipment;
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("로드"))
                AddRod();
            if (GUILayout.Button("릴"))
                AddReel();
            if (GUILayout.Button("원줄"))
                AddLine(false);
            if (GUILayout.Button("목줄"))
                AddLine(true);
            if (GUILayout.Button("바늘"))
                AddItem(RigItemKind.Hook, 0f);
            GUILayout.EndHorizontal();
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("봉돌"))
                AddItem(RigItemKind.Sinker, equipmentDistance);
            if (GUILayout.Button("도래"))
                AddItem(RigItemKind.Swivel, equipmentDistance);
            if (GUILayout.Button("찌고무"))
                AddItem(RigItemKind.Connector, equipmentDistance);
            if (GUILayout.Button("찌"))
                AddItem(RigItemKind.Bobber, 0f);
            GUILayout.EndHorizontal();

            FishingEquipment removed = null;
            for (int i = 0; i < rig.Equipments.Count; i++)
            {
                FishingEquipment equipment = rig.Equipments[i];
                GUILayout.BeginHorizontal();
                GUILayout.Label(equipment is FishingLineItem item ? $"{item.GearData.name} ({item.Attachment.Distance:F2} m)" : equipment.GearData.name);
                if (GUILayout.Button("떼기", GUILayout.Width(60f)))
                    removed = equipment;
                GUILayout.EndHorizontal();
            }
            if (removed != null)
                RemoveEquipment(removed);
            GUI.enabled = true;
        }

        // 피칭 대기: 손이 줄을 잡음
        public bool SetPitching()
        {
            if (rig == null || rig.HoldByHand(handTarget) == false)
                return false;

            holdTensionPeak = 0f;
            holdPeakTime = 2f;
            return true;
        }

        // 오버헤드 대기: 손을 놓고 줄을 짧게 감음
        public void SetOverhead()
        {
            if (rig == null)
                return;

            rig.ReleaseHand();
            holdTensionPeak = 0f;
            holdPeakTime = 2f;
        }

        public void SetHandSwinging(bool value)
        {
            if (isHandSwinging == value)
                return;

            isHandSwinging = value;
            handSwingTime = 0f;
            if (value == false && handTarget != null)
                handTarget.position = handRestPosition;
        }

        // 찌 위치: 바늘에서의 거리 (m)
        public bool SetBobberDistance(float distance)
        {
            return rig != null && rig.SetItemDistance(RigItemKind.Bobber, distance);
        }

        // 로드가 향한 쪽으로 distance(m, 채비에서 수평으로) 떨어진 수면(없으면 땅)에 angle(deg)로 던짐
        public bool Cast(float distance, float angle)
        {
            if (rig == null || rig.IsBuilt == false)
                return false;

            castDistance = distance;
            castAngle = angle;

            // 던지는 기준 위치: 채비(장비 노드, 매달린 찌는 그 무게중심)의 질량 중심 (거리를 재는 기준. CastPlanner 는 먼저 닿을 아래쪽 장비를 맞춤)
            Vector3 sum = Vector3.zero;
            float mass = 0f;
            var nodes = rig.Simulation.Nodes;
            for (int i = 1; i < nodes.Count; i++)
            {
                if (nodes[i].IsKinematic)
                    continue;   // 손
                sum += nodes[i].Position * nodes[i].Mass;
                mass += nodes[i].Mass;
                RigHingedBody hinged = rig.Simulation.GetHingedBody(nodes[i]);
                if (hinged != null)
                {
                    sum += hinged.Position * hinged.Mass;
                    mass += hinged.Mass;
                }
            }
            if (mass <= 0f)
                return false;

            castOrigin = sum / mass;
            Vector3 forward = transform.forward;
            if (rig.Rod.Bender.GetRodPose(out Vector3 grip, out Vector3 axis, out _) && axis.TryFlatNormalize(out Vector3 flat))
                forward = flat;

            castPoint = castOrigin + forward.Flatten().normalized * distance;
            int mask = (1 << FishingLayer.Water) | (1 << FishingLayer.Ground);
            castPoint.y = Physics.Raycast(castPoint + Vector3.up * 50f, Vector3.down, out RaycastHit hit, 200f, mask, QueryTriggerInteraction.Collide) ? hit.point.y : 0f;
            if (castMarker != null)
                castMarker.position = castPoint;

            landedCount = 0;
            groundedCount = 0;
            liftedCount = 0;
            castError = float.NaN;
            hasCast = rig.Cast(castPoint, angle);
            lastEvent = hasCast ? "던짐" : "던지지 못함 (계획 실패)";
            return hasCast;
        }

        // 릴 · 원줄을 새로 달면 드랙 기본값 (게임에서는 PlayerModel 노브가 정함)
        void OnEquipmentChanged(FishingEquipment equipment, EquipmentChange change)
        {
            if (change == EquipmentChange.Attached && (equipment is FishingReel || equipment is FishingLine))
                rig.SetDrag(rig.DefaultDragKg * FishingPhysics.KgToNewton);
        }

        void OnRigLanded(RigContact contact)
        {
            landedCount++;
            RecordLanding(contact, "착수");
        }

        void OnRigGrounded(RigContact contact)
        {
            groundedCount++;
            RecordLanding(contact, "착지");
        }

        void OnRigLifted(RigContact contact)
        {
            liftedCount++;
            lastEvent = $"들림 {contact.Node.Name} ({Time.fixedTime:F2} s)";
        }

        void RecordLanding(RigContact contact, string label)
        {
            if (hasCast)
                castError = (contact.Position - castOrigin).Flatten().magnitude - (castPoint - castOrigin).Flatten().magnitude;
            lastEvent = $"{label} {contact.Node.Name} ({Time.fixedTime:F2} s)";
        }

        public void SetSwinging(bool value)
        {
            if (isSwinging == value)
                return;

            isSwinging = value;
            if (value)
            {
                swingTime = 0f;
                settleStart = -1f;
                settleTime = -1f;
                return;
            }

            // 흔들기를 끄면 로드를 처음 자세로 돌리고 멈출 때까지 시간을 잼
            if (rodPivot != null)
                rodPivot.localRotation = pivotRotation;
            settleStart = Time.fixedTime;
            settleQuietTime = 0f;
            settleTime = -1f;
        }

        // 릴 모드와 값 (드랙 N, 스풀 마찰 N, 감기 속도 m/s)
        public void SetReel(ReelMode mode, float dragForce, float spoolFriction, float retrieveSpeed)
        {
            ReelModel reel = rig != null ? rig.ReelModel : null;
            if (reel == null)
                return;

            reel.Mode = mode;
            rig.SetDrag(dragForce);
            reel.SetSpoolFriction(spoolFriction);
            reel.SetRetrieveSpeed(retrieveSpeed);
        }

        // 진단 값을 글로 (화면 표시, 자동 측정에서 읽음)
        public string GetReport()
        {
            builder.Clear();
            if (rig == null || rig.IsBuilt == false)
                return "채비 없음";

            RigSimulation simulation = rig.Simulation;
            RigSnapshot snapshot = rig.Snapshot;
            builder.Append("채비 ").Append(GetSetupName(setupIndex)).Append("  노드 ").Append(simulation.Nodes.Count)
                .Append("  스텝 ").Append(stepAverage.ToString("F3")).Append(" / ").Append(stepMaximum.ToString("F3")).Append(" ms (평균 / 최대)")
                .Append("  되돌림 ").Append(simulation.InvalidCount).AppendLine();

            ReelModel reel = simulation.Reel;
            builder.Append("줄 길이 ").Append(snapshot.LineLength.ToString("F3")).Append(" m  릴 ").Append(reel.Mode)
                .Append(snapshot.IsSlipping ? " (풀리는 중)" : "").Append("  풀림 속도 ").Append(reel.ReleaseSpeed.ToString("F2")).Append(" m/s").AppendLine();

            RodModel rod = simulation.Rod;
            builder.Append("로드 처짐 ").Append((snapshot.RodDeflection * 100f).ToString("F1")).Append(" cm  휨 힘 ").Append(snapshot.RodForce.ToString("F3"))
                .Append(" N  팁 질량 ").Append((rod.TipMass * 1000f).ToString("F0")).Append(" g  팁 진동수 ").Append(rod.Frequency.ToString("F2"))
                .Append(" Hz  로드 끝 틈 ").Append((rig.TipGap * 1000f).ToString("F1")).Append(" mm").AppendLine();
            builder.Append("로드 처음 강성 ").Append(rod.InitialStiffness.ToString("F2")).Append(" N/m  휨 곡선 ").Append(rod.UsesTable ? "힘 표" : "식");
            RodProfile profile = rig.Rod.Bender.Profile;
            if (profile != null)
            {
                builder.Append("  팁 / 손잡이 강성 비 ").Append(profile.StiffnessRatio.ToString("E2"))
                    .Append("  손잡이 쪽 강성 ").Append(profile.ButtStiffness.ToString("F0")).Append(" N·m/rad")
                    .Append("  두 기준점 ").Append(profile.IsSolved ? "풀림" : "풀리지 않음 (강성 비 한계)")
                    .Append("  처짐: 적정 채비 ").Append((profile.LightDeflection * 100f).ToString("F1")).Append(" cm, 파워 ")
                    .Append((profile.PowerDeflection * 100f).ToString("F1")).Append(" cm");
            }
            builder.AppendLine();

            builder.AppendLine("노드: 높이 m | 속력 m/s | 잠김 | 떨림 평균 / 최대 mm | 위 구간 장력 평균 / 최대 N (줄 길이 m)");
            for (int i = 0; i < simulation.Nodes.Count; i++)
            {
                RigNode node = simulation.Nodes[i];
                builder.Append("  ").Append(node.Name).Append(": ").Append(node.Position.y.ToString("F3"))
                    .Append(" | ").Append(node.Velocity.magnitude.ToString("F3"))
                    .Append(" | ").Append(node.Submersion.ToString("F2")).Append(node.IsOnGround ? " 바닥" : "");
                if (i < jitterAverages.Count)
                    builder.Append(" | ").Append((jitterAverages[i] * 1000f).ToString("F4")).Append(" / ").Append((jitterMaximums[i] * 1000f).ToString("F4"));
                if (i > 0 && i - 1 < snapshot.Tensions.Count)
                    builder.Append(" | ").Append(snapshot.Tensions[i - 1].ToString("F4")).Append(" / ").Append(snapshot.TensionPeaks[i - 1].ToString("F4"))
                        .Append(" (").Append(snapshot.RestLengths[i - 1].ToString("F3")).Append(")");
                builder.AppendLine();
            }

            AppendLineReport(snapshot);
            AppendHandlingReport();

            builder.Append("흔든 뒤 멈춘 시간 ").Append(settleTime >= 0f ? settleTime.ToString("F2") + " s" : settleStart >= 0f ? "재는 중" : "-")
                .Append("  수면 → 바닥 ").Append(sinkTime >= 0f ? $"{sinkTime:F2} s ({sinkDepth:F2} m, 끝 속력 {sinkSpeed:F3} m/s)" : waterEnterTime >= 0f ? "재는 중" : "-");
            return builder.ToString();
        }

        // 낚시 동작: 대기 자세, 장비 위치, 마지막 던지기
        void AppendHandlingReport()
        {
            builder.Append("자세 ").Append(rig.IsHeld ? "피칭 (손이 잡음)" : rig.IsOverhead ? "오버헤드" : rig.IsCasting ? "던짐" : "-")
                .Append("  목표 처짐 ").Append((rig.HoldDeflection * 100f).ToString("F1")).Append(" cm (계산 장력 ").Append(rig.HoldTension.ToString("F3")).Append(" N)")
                .Append("  전환 뒤 팁 구간 장력 최대 ").Append(holdTensionPeak.ToString("F2")).Append(" N")
                .Append("  줄 길이 ").Append(rig.LineLength.ToString("F3")).Append(" / 최소 ").Append(rig.MinLength.ToString("F3")).Append(" m")
                .Append(rig.IsFullyReeled ? " (다 감김)" : "")
                .Append("  찌 위치 ").Append(rig.GetItemDistance(RigItemKind.Bobber).ToString("F3")).Append(" m").AppendLine();

            // 유동 채비: 찌멈춤(수심) · 구멍찌 · 수중찌 자리, 매듭까지 남은 줄, 수면에서 찌멈춤에 닿기까지 시간
            if (IsBobberSliding())
            {
                float stopper = rig.GetItemWantedDistance(RigItemKind.Bobber);
                float bobber = rig.GetItemDistance(RigItemKind.Bobber);
                builder.Append("유동: 찌멈춤 ").Append(stopper >= 0f ? stopper.ToString("F3") + " m" : "없음 (전유동)")
                    .Append("  구멍찌 ").Append(bobber.ToString("F3"))
                    .Append("  수중찌 ").Append(rig.GetItemDistance(RigItemKind.UnderwaterFloat).ToString("F3")).Append(" m")
                    .Append("  매듭까지 ").Append(stopper >= 0f ? ((stopper - bobber) * 1000f).ToString("F1") + " mm" : "-")
                    .Append("  수면 → 찌멈춤 ").Append(stopperTime >= 0f ? stopperTime.ToString("F2") + " s" : waterEnterTime >= 0f && stopper >= 0f ? "재는 중" : "-").AppendLine();
            }

            CastPlan plan = rig.LastCast;
            CastGuideForce guide = rig.CastGuide;
            builder.Append("던지기: 계획 ").Append(plan.isValid ? "성공" : "없음 / 실패")
                .Append("  속력 ").Append(plan.velocity.magnitude.ToString("F2"))
                .Append(" m/s  예측 비행 ").Append(plan.flightTime.ToString("F2")).Append(" s  팁 → 목표 ").Append(plan.lineLength.ToString("F2"))
                .Append(" m  비행 중 보정 ").Append(guide != null ? $"{guide.Acceleration.magnitude:F1} (최대 {guide.PeakAcceleration:F1})" : "-")
                .Append(" m/s²  계획 시간 ").Append(rig.LastCastMilliseconds.ToString("F2")).Append(" ms").AppendLine();
            builder.Append("  실제 비행 ").Append(rig.LastFlightTime >= 0f ? rig.LastFlightTime.ToString("F2") + " s" : "-")
                .Append("  착수 오차 ").Append(float.IsNaN(castError) ? "-" : $"{castError:F3} m ({castError / Mathf.Max(0.01f, castDistance) * 100f:F1} %)")
                .Append("  사건: 착수 ").Append(landedCount).Append(" 착지 ").Append(groundedCount).Append(" 들림 ").Append(liftedCount)
                .Append("  마지막 ").Append(lastEvent).AppendLine();
        }

        // 화면 줄: 구간마다 그린 물리 줄 점 수(0 이면 포물선 · 직선), 화면 줄 길이 / 줄 길이, 끝 방향과 물리 힘 방향의 각도 차
        void AppendLineReport(RigSnapshot snapshot)
        {
            FishingLine line = rig.Line;
            FishingLine leader = rig.Leader;
            if (line == null && leader == null)
                return;

            builder.Append("화면 줄: 갱신 ").Append(lineUpdateAverage.ToString("F3")).Append(" / ").Append(lineUpdateMaximum.ToString("F3"))
                .Append(" ms (평균 / 최대)  점 ").Append(GetPositionCount(line) + GetPositionCount(leader))
                .Append("  점 떨림 ").Append((lineJitterAverage * 1000f).ToString("F4")).Append(" / ").Append((lineJitterMaximum * 1000f).ToString("F4"))
                .Append(" mm (평균 / 최대)").AppendLine();
            builder.AppendLine("  구간: 줄 점 수 | 화면 줄 길이 / 줄 길이 | 끝 방향 차 위 / 아래 °");
            for (int i = 0; i < snapshot.RestLengths.Count; i++)
            {
                FishingLine view = leader != null && leader.HasSpan(i) ? leader : line;
                if (view == null || view.HasSpan(i) == false)
                    continue;
                float restLength = i < snapshot.RestLengths.Count ? snapshot.RestLengths[i] : 0f;
                builder.Append("  ").Append(i).Append(": ").Append(view.GetDrawnPointCount(i))
                    .Append(" | ").Append(restLength > 0f ? (view.GetDrawnLength(i) / restLength).ToString("F4") : "-")
                    .Append(" | ").Append(FormatAngle(view.GetUpperAngle(i))).Append(" / ").Append(FormatAngle(view.GetLowerAngle(i)))
                    .AppendLine();
            }
        }

        static int GetPositionCount(FishingLine view)
        {
            return view != null ? view.PositionCount : 0;
        }

        static string FormatAngle(float angle)
        {
            return angle >= 0f ? angle.ToString("F1") : "-";
        }

        void ResetLineJitter()
        {
            lineJitterSum = 0f;
            lineJitterPeak = 0f;
            lineUpdateSum = 0f;
            lineUpdatePeak = 0f;
            lineSampleCount = 0;
            lineFrameCount = 0;
            lineTime = 0f;
        }

        // 화면 줄 점의 떨림: 노드 떨림과 같은 방법 (앞뒤 프레임 위치의 가운데에서 벗어난 거리)을 모든 점에 대해 (원줄 · 목줄을 이어서)
        void UpdateLineJitter()
        {
            linePoints.Clear();
            float updateMilliseconds = 0f;
            AddLinePoints(rig.Line, ref updateMilliseconds);
            AddLinePoints(rig.Leader, ref updateMilliseconds);
            int count = linePoints.Count;
            List<Vector3> points = linePoints;
            if (lastLinePoints.Count != count || olderLinePoints.Count != count)
            {
                olderLinePoints.Clear();
                olderLinePoints.AddRange(lastLinePoints);
                lastLinePoints.Clear();
                for (int i = 0; i < count; i++)
                    lastLinePoints.Add(points[i]);
                ResetLineJitter();
                return;
            }

            for (int i = 0; i < count; i++)
            {
                float jitter = (lastLinePoints[i] - (olderLinePoints[i] + points[i]) * 0.5f).magnitude;
                lineJitterSum += jitter;
                lineJitterPeak = Mathf.Max(lineJitterPeak, jitter);
                olderLinePoints[i] = lastLinePoints[i];
                lastLinePoints[i] = points[i];
            }

            lineSampleCount += count;
            lineFrameCount++;
            lineUpdateSum += updateMilliseconds;
            lineUpdatePeak = Mathf.Max(lineUpdatePeak, updateMilliseconds);
            lineTime += Time.deltaTime;
            if (lineTime < JitterWindow || lineSampleCount == 0)
                return;

            lineJitterAverage = lineJitterSum / lineSampleCount;
            lineJitterMaximum = lineJitterPeak;
            lineUpdateAverage = lineUpdateSum / lineFrameCount;
            lineUpdateMaximum = lineUpdatePeak;
            ResetLineJitter();
        }

        void AddLinePoints(FishingLine view, ref float updateMilliseconds)
        {
            if (view == null || view.SpanCount == 0)
                return;
            for (int i = 0; i < view.PositionCount; i++)
                linePoints.Add(view.Positions[i]);
            updateMilliseconds += view.UpdateMilliseconds;
        }

        static string GetSetupName(int index)
        {
            return index switch
            {
                1 => "봉돌",
                2 => "도래 + 목줄",
                3 => "반유동",
                4 => "전유동",
                5 => "막대찌 반유동",
                _ => "찌",
            };
        }

        void ResetJitter()
        {
            jitterSums.Clear();
            jitterPeaks.Clear();
            jitterSampleCount = 0;
            jitterTime = 0f;
            stepSum = 0f;
            stepPeak = 0f;
        }

        // 떨림: 노드 위치가 앞뒤 스텝 위치의 가운데에서 벗어난 거리 (2차 차분의 절반)
        // 고르게 움직이면 0 이고 스텝마다 좌우로 뒤집히면 커짐. 가속 중에는 가속도 × dt² / 2 가 섞이므로 멈춘 상태에서 봄.
        void UpdateJitter()
        {
            var nodes = rig.Simulation.Nodes;
            if (lastPositions.Count != nodes.Count || olderPositions.Count != nodes.Count)
            {
                // 노드 수가 바뀌면 처음부터
                olderPositions.Clear();
                olderPositions.AddRange(lastPositions);
                lastPositions.Clear();
                for (int i = 0; i < nodes.Count; i++)
                    lastPositions.Add(nodes[i].Position);
                ResetJitter();
                return;
            }

            while (jitterSums.Count < nodes.Count)
            {
                jitterSums.Add(0f);
                jitterPeaks.Add(0f);
            }

            for (int i = 0; i < nodes.Count; i++)
            {
                Vector3 position = nodes[i].Position;
                float jitter = (lastPositions[i] - (olderPositions[i] + position) * 0.5f).magnitude;
                jitterSums[i] += jitter;
                jitterPeaks[i] = Mathf.Max(jitterPeaks[i], jitter);
                olderPositions[i] = lastPositions[i];
                lastPositions[i] = position;
            }

            jitterSampleCount++;
            jitterTime += Time.fixedDeltaTime;
            stepSum += rig.StepMilliseconds;
            stepPeak = Mathf.Max(stepPeak, rig.StepMilliseconds);
            if (jitterTime < JitterWindow)
                return;

            jitterAverages.Clear();
            jitterMaximums.Clear();
            for (int i = 0; i < nodes.Count; i++)
            {
                jitterAverages.Add(jitterSums[i] / jitterSampleCount);
                jitterMaximums.Add(jitterPeaks[i]);
            }
            stepAverage = stepSum / jitterSampleCount;
            stepMaximum = stepPeak;
            ResetJitter();
        }

        // 흔들기를 끈 뒤 모든 노드가 SettleSpeed 아래로 SettleHoldTime 동안 머물 때까지의 시간
        void UpdateSettle()
        {
            if (settleStart < 0f || settleTime >= 0f)
                return;

            float speed = 0f;
            var nodes = rig.Simulation.Nodes;
            for (int i = 0; i < nodes.Count; i++)
                speed = Mathf.Max(speed, nodes[i].Velocity.magnitude);

            settleQuietTime = speed < SettleSpeed ? settleQuietTime + Time.fixedDeltaTime : 0f;
            if (settleQuietTime >= SettleHoldTime)
                settleTime = Time.fixedTime - settleStart - settleQuietTime;
        }

        // 반유동: 가장 무거운 장비가 수면에 닿은 때부터 구멍찌가 찌멈춤에 닿을 때(남은 줄 5mm 안)까지의 시간
        void UpdateStopper()
        {
            if (stopperTime >= 0f || waterEnterTime < 0f)
                return;

            float stopper = rig.GetItemWantedDistance(RigItemKind.Bobber);
            float bobber = rig.GetItemDistance(RigItemKind.Bobber);
            if (IsBobberSliding() && stopper >= 0f && bobber >= 0f && stopper - bobber <= StopperReachTolerance)
                stopperTime = Time.fixedTime - waterEnterTime;
        }

        // 찌가 줄을 따라 미끄러지는 구멍찌인지
        bool IsBobberSliding()
        {
            var equipments = rig.Equipments;
            for (int i = 0; i < equipments.Count; i++)
            {
                if (equipments[i] is FishingBobber bobber && bobber.Attachment != null)
                    return bobber.Attachment.IsSliding;
            }
            return false;
        }

        // 가라앉는 장비 가운데 가장 무거운 것이 수면에 닿은 때부터 바닥에 닿을 때까지의 시간
        void UpdateSink()
        {
            if (sinkTime >= 0f)
                return;

            // 물에 가라앉는 장비 가운데 가장 무거운 것 (찌처럼 뜨는 장비는 빼고)
            var nodes = rig.Simulation.Nodes;
            RigNode heavy = null;
            for (int i = 1; i < nodes.Count; i++)
            {
                bool sinks = nodes[i].Mass > nodes[i].Shape.Volume * RigFluid.WaterDensity;
                if (sinks && (heavy == null || nodes[i].Mass > heavy.Mass))
                    heavy = nodes[i];
            }
            if (heavy == null || heavy.HasWater == false)
                return;

            if (waterEnterTime < 0f)
            {
                if (heavy.Position.y <= heavy.WaterHeight)
                    waterEnterTime = Time.fixedTime;
                return;
            }

            if (heavy.IsOnGround)
            {
                sinkTime = Time.fixedTime - waterEnterTime;
                sinkDepth = heavy.WaterHeight - heavy.Position.y;
                return;
            }

            sinkSpeed = heavy.Velocity.magnitude;
        }

        void OnGUI()
        {
            if (showGui == false || rig == null)
                return;

            GUILayout.BeginArea(new Rect(10f, 10f, 430f, Screen.height - 20f), GUI.skin.box);

            GUILayout.Label("채비");
            int selected = GUILayout.SelectionGrid(setupIndex, new[] { "찌", "봉돌", "도래 + 목줄", "반유동", "전유동", "막대찌 반유동" }, 3);
            if (selected != setupIndex)
                SelectSetup(selected);

            GUILayout.BeginHorizontal();
            GUILayout.Label($"처음 줄 길이 {lineLength:F1} m", GUILayout.Width(150f));
            lineLength = GUILayout.HorizontalSlider(lineLength, 0.5f, 10f);
            if (GUILayout.Button("다시 놓기", GUILayout.Width(80f)))
                Rebuild();
            GUILayout.EndHorizontal();

            DrawEquipment();

            ReelModel reel = rig.ReelModel;
            if (reel != null && rig.Reel != null)
            {
                GUILayout.Space(6f);
                GUILayout.Label("릴");
                reel.Mode = (ReelMode)GUILayout.Toolbar((int)reel.Mode, new[] { "잠금", "드랙", "프리스풀 (풀기)" });

                float maxDrag = rig.MaxDragKg * FishingPhysics.KgToNewton;
                GUILayout.BeginHorizontal();
                GUILayout.Label($"드랙 {rig.DragForce / FishingPhysics.KgToNewton:F2} kg", GUILayout.Width(150f));
                rig.SetDrag(GUILayout.HorizontalSlider(rig.DragForce, 0f, maxDrag));
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                GUILayout.Label($"스풀 마찰 {reel.SpoolFriction:F3} N", GUILayout.Width(150f));
                reel.SetSpoolFriction(GUILayout.HorizontalSlider(reel.SpoolFriction, 0f, 0.2f));
                GUILayout.EndHorizontal();

                GUILayout.BeginHorizontal();
                GUILayout.Label($"감기 {reel.RetrieveSpeed:F2} m/s", GUILayout.Width(150f));
                reel.SetRetrieveSpeed(GUILayout.HorizontalSlider(reel.RetrieveSpeed, 0f, rig.Reel.Data.RetrieveSpeed));
                if (GUILayout.Button("멈춤", GUILayout.Width(80f)))
                    reel.SetRetrieveSpeed(0f);
                GUILayout.EndHorizontal();
            }

            GUILayout.Space(6f);
            SetSwinging(GUILayout.Toggle(isSwinging, " 로드 자동 흔들기"));
            GUILayout.BeginHorizontal();
            GUILayout.Label($"폭 {swingAngle:F0}°", GUILayout.Width(70f));
            swingAngle = GUILayout.HorizontalSlider(swingAngle, 0f, 60f);
            GUILayout.Label($"빠르기 {swingFrequency:F1} Hz", GUILayout.Width(100f));
            swingFrequency = GUILayout.HorizontalSlider(swingFrequency, 0.1f, 4f);
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.BeginHorizontal();
            if (GUILayout.Button("피칭 대기"))
                SetPitching();
            if (GUILayout.Button("오버헤드 대기"))
                SetOverhead();
            SetHandSwinging(GUILayout.Toggle(isHandSwinging, " 손 흔들기"));
            GUILayout.EndHorizontal();

            float bobberDistance = rig.GetItemDistance(RigItemKind.Bobber);
            if (bobberDistance >= 0f)
            {
                GUILayout.BeginHorizontal();
                // 구멍찌는 버튼이 찌멈춤(수심)을 옮김
                float wanted = rig.GetItemWantedDistance(RigItemKind.Bobber);
                GUILayout.Label(IsBobberSliding() ? $"찌 {bobberDistance:F2} / 멈춤 {(wanted >= 0f ? wanted.ToString("F2") : "-")} m" : $"찌 위치 {bobberDistance:F2} m", GUILayout.Width(150f));
                if (GUILayout.Button("0.5"))
                    SetBobberDistance(0.5f);
                if (GUILayout.Button("1.0"))
                    SetBobberDistance(1f);
                if (GUILayout.Button("1.5"))
                    SetBobberDistance(1.5f);
                if (GUILayout.Button("2.0"))
                    SetBobberDistance(2f);
                GUILayout.EndHorizontal();
            }

            GUILayout.BeginHorizontal();
            GUILayout.Label($"던질 거리 {castDistance:F0} m", GUILayout.Width(110f));
            castDistance = GUILayout.HorizontalSlider(castDistance, 1f, 30f);
            GUILayout.Label($"각도 {castAngle:F0}°", GUILayout.Width(70f));
            castAngle = GUILayout.HorizontalSlider(castAngle, 5f, 80f);
            if (GUILayout.Button("던지기", GUILayout.Width(80f)))
                Cast(castDistance, castAngle);
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            RaycastFishingEnvironment environment = rig.Environment;
            GUILayout.BeginHorizontal();
            GUILayout.Label($"바람 {environment.Wind.x:F1} m/s", GUILayout.Width(110f));
            environment.Wind = new Vector3(GUILayout.HorizontalSlider(environment.Wind.x, -10f, 10f), 0f, 0f);
            GUILayout.Label($"물살 {environment.Current.x:F2} m/s", GUILayout.Width(110f));
            environment.Current = new Vector3(GUILayout.HorizontalSlider(environment.Current.x, -1f, 1f), 0f, 0f);
            GUILayout.EndHorizontal();

            GUILayout.Space(6f);
            GUILayout.Label(GetReport());
            GUILayout.EndArea();
        }
    }
}
