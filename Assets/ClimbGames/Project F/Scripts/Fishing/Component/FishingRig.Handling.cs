using System;
using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // FishingRig 의 낚시 동작
    // - 피칭 대기 (HoldByHand): 바늘 바로 위 줄을 손이 잡음. 위치 고정 손 노드를 넣고, 로드가 목표 처짐만큼 휘게 팁 ~ 손 줄 길이를 맞춤
    // - 오버헤드 대기 (ReleaseHand): 손을 놓고 팁 ~ 첫 장비 줄을 짧게 감음
    // - 장비 위치 조절 (SetItemDistance): 장비가 줄을 따라 미끄러짐 (위·아래 구간 사이에서 줄 길이를 옮김)
    // - 던지기 (Cast): CastPlanner 가 구한 속도로 채비를 날리고 릴은 프리스풀
    // - 사건: 던진 채비의 착수(RigLanded)·착지(RigGrounded), 물에 있던 채비가 들림(RigLifted)
    // - 회수 (ReelIn): 릴을 잠그고 정한 시간에 나눠 줄을 감아 채비를 들어 올림
    // - 입질 당김 (SetEndPull), 물고기 (AttachFish): 줄 끝 노드에 힘을 주거나 질량·몸체를 물고기 것으로 바꿈
    public partial class FishingRig
    {
        private const string HandNodeName = "Hand";
        private const float HandNodeMass = 0.001f;          // 위치 고정 노드라 값은 쓰이지 않음 (kg)
        private const float MinTipSpanLength = 0.05f;       // 감을 때 남기는 팁 ~ 첫 장비 줄 길이 (m)
        private const float FullyReeledMargin = 0.01f;      // 다 감긴 것으로 보는 여유 (m)
        private const float SlideTolerance = 1e-5f;         // 이보다 작은 위치 차(m)는 맞은 것으로 봄

        [Header("Handling (값은 옛 줄 프리팹에서 가져옴)")]
        [Tooltip("오버헤드 대기: 팁 ~ 첫 장비 줄 길이 (m)")]
        [SerializeField, Range(0.05f, 2f)] private float overheadTipLength = 0.25f;
        [Tooltip("피칭 대기: 장비를 이 길이(m) 안으로 모음. 장비 위치 = 이 길이 × (바늘에서의 거리 / 최대 설치 거리)")]
        [SerializeField, Range(0.2f, 3f)] private float pitchingLineLength = 1f;
        [Tooltip("장비를 달 수 있는 바늘에서의 최대 거리 (m)")]
        [SerializeField, Range(0.5f, 10f)] private float maxAttachDistance = 2f;
        [Tooltip("손이 잡는 위치: 바늘에서의 거리 (m, 피칭에서는 위 비율로 줄어듦)")]
        [SerializeField, Range(0.02f, 1f)] private float handDistance = 0.1f;
        [Tooltip("장비가 줄을 따라 미끄러지는 속도 (m/s)")]
        [SerializeField, Range(0.1f, 10f)] private float itemSlideSpeed = 2f;
        [Tooltip("피칭 대기: 줄을 잡아 로드가 휘는 양 = 팁 처짐 / 로드 길이")]
        [SerializeField, Range(0f, 0.3f)] private float pitchingHoldDeflection = 0.06f;
        [Tooltip("피칭 ↔ 오버헤드 전환 시간 (초)")]
        [SerializeField, Range(0.02f, 3f)] private float castingTypeTransitionTime = 0.5f;
        [Tooltip("던진 뒤 프리스풀의 스풀 마찰 (N)")]
        [SerializeField, Range(0f, 1f)] private float castSpoolFriction = 0.002f;
        [Tooltip("던질 때 줄 길이 상한: 예측한 착수 때 줄 길이에 더하는 비율")]
        [SerializeField, Range(0f, 0.5f)] private float castLengthMargin = 0.05f;
        [Tooltip("착수한 뒤 프리스풀을 유지하는 시간 (초)")]
        [SerializeField, Range(0f, 5f)] private float landingReleaseTime = 1f;
        [Tooltip("물에 있던 채비가 들린 것으로 보는 높이 (m, 수면 위)")]
        [SerializeField, Range(0f, 2f)] private float liftHeight = 0.25f;

        private readonly List<float> itemDistances = new List<float>();     // items 와 같은 순서: 바늘에서의 목표 거리 (m)
        private readonly RigContactTracker contactTracker = new RigContactTracker();
        private RigNode handNode;
        private Transform handTarget;
        private TimedSample handSample = new TimedSample(MaxCarryDistance);    // 프레임마다 기록한 손 위치: 스텝은 스텝 시각의 값을 추정해 받음
        private float handTimer;            // 손이 줄을 잡으러 가는 남은 시간 (초): 이 동안 줄 길이를 목표 장력 길이로 맞춤
        private bool isOverhead;            // 오버헤드 대기: 팁 ~ 첫 장비 줄 길이를 overheadTipLength 로 유지
        private float overheadTimer;
        private float reelDrag;             // 낚시 중 릴 드랙 (N): 대기 자세(릴 잠금)·던지기(프리스풀) 뒤에 릴에 다시 넣는 값
        private bool isCasting;             // 던진 뒤 착수 처리가 끝나기 전
        private bool hasLanded;
        private float landingTimer;
        private float castTime;             // 던진 시각 (Time.fixedTime)
        private CastPlan lastCast;
        private float lastCastMilliseconds;
        private float lastFlightTime = -1f;
        private Vector3 lastLanding;
        private float holdTension;
        private float reelInLength;         // 회수: 목표 줄 길이 (m)
        private float reelInTimer;          // 회수: 남은 시간 (초, 0 이하면 회수 중 아님)
        private EndPullForce endPull;
        private FishThrustForce fishThrust;
        private bool hasFish;               // 줄 끝 노드가 물고기 질량·몸체를 가짐
        private float hookMass;             // 물고기를 붙이기 전 줄 끝 노드의 질량 (kg)
        private RigShape hookShape;         // 물고기를 붙이기 전 줄 끝 노드의 모양
        private RigMaterial hookMaterial;   // 물고기를 붙이기 전 줄 끝 노드의 재질

        // 던진 채비가 처음 물에 닿음 (던질 때마다 RigLanded · RigGrounded 중 하나가 한 번)
        public event Action<RigContact> RigLanded;
        // 던진 채비가 처음 닿은 곳이 땅
        public event Action<RigContact> RigGrounded;
        // 물에 있던 채비(팁에 가장 가까운 장비)가 수면 위 liftHeight 로 들림
        public event Action<RigContact> RigLifted;

        // 손이 줄을 잡고 있음 (피칭 대기)
        public bool IsHeld => handNode != null;
        public bool IsOverhead => isOverhead;
        public bool IsCasting => isCasting;
        public bool IsReelingIn => reelInTimer > 0f;
        public bool HasFish => hasFish;
        // 물고기 추진 힘 모듈 (채비를 만든 뒤에만 있음). AttachFish 뒤 Activate · SetInput 으로 씀.
        public FishThrustForce FishThrust => fishThrust;
        // 채비가 물에 있음: 찌가 있으면 찌, 없으면 줄 끝(바늘)이 물에 닿아 있음
        public bool IsInWater
        {
            get
            {
                if (simulation == null)
                    return false;

                int index = FindItem(RigItemKind.Bobber);
                RigNode node = index >= 0 ? itemNodes[index] : simulation.EndNode;
                return node != null && simulation.IsInWater(node);
            }
        }
        public RigNode HandNode => handNode;
        // 피칭 대기의 목표 팁 처짐 (m). 로드 값이 맞지 않아 팁을 고정했으면 0.
        public float HoldDeflection => GetHoldDeflection(float.PositiveInfinity);
        // 목표 처짐이 되게 줄 길이를 정할 때 계산한 팁 ~ 손 줄 장력 (N). 손이 잡고 있지 않거나 계산하지 못했으면 0.
        public float HoldTension => handNode != null ? holdTension : 0f;
        // 풀린 줄 전체 길이 (m)
        public float LineLength => simulation != null ? simulation.TotalLength : 0f;
        // 더 감을 수 없는 줄 길이 (m): 팁에 가장 가까운 장비의 바늘에서의 거리 + 남기는 길이
        public float MinLength => simulation != null && itemNodes.Count > 0 ? GetDistance(simulation, itemNodes[0]) + MinTipSpanLength : 0f;
        public bool IsFullyReeled => simulation != null && LineLength <= MinLength + FullyReeledMargin;
        // 마지막 던지기: 계획 결과(실패했으면 isValid false), 계획에 걸린 시간(ms), 실제 비행 시간(초, 착수 전이면 음수), 실제 착수 지점
        public CastPlan LastCast => lastCast;
        public float LastCastMilliseconds => lastCastMilliseconds;
        public float LastFlightTime => lastFlightTime;
        public Vector3 LastLanding => lastLanding;

        // 피칭 대기: hand 가 바늘 바로 위 줄을 잡음. transitionTime(초) 동안 손 노드가 줄 위에서 손 위치로 옮겨가고 줄 길이를 맞춤 (음수면 설정 값)
        // 채비가 없거나 손이 없으면 false
        public bool HoldByHand(Transform hand, float transitionTime = -1f)
        {
            if (IsBuilt == false || hand == null)
                return false;

            EndCast();
            reelInTimer = 0f;
            isOverhead = false;
            if (handTarget != hand)
                handSample.Reset();
            handTarget = hand;

            // 잡는 동안 릴은 잠금: 전환 뒤 줄 길이는 고정이고, 손이 움직이면 로드가 휘면서 받음
            ReelModel reel = simulation.Reel;
            reel.Mode = ReelMode.Locked;
            reel.SetDrag(reelDrag);
            reel.SetRetrieveSpeed(0f);

            float duration = float.IsFinite(transitionTime) && transitionTime >= 0f ? transitionTime : castingTypeTransitionTime;
            handTimer = Mathf.Max(Time.fixedDeltaTime, duration);
            if (handNode != null)
                return true;

            // 손 노드는 바늘 위 구간의, 바늘에서 잡는 거리만큼 떨어진 줄 위에서 시작
            var spans = simulation.Spans;
            RigSpan span = spans[spans.Count - 1];
            float holdDistance = pitchingLineLength * Mathf.Clamp01(handDistance / maxAttachDistance);
            handNode = simulation.InsertNode(span, HandNodeName, HandNodeMass, span.RestLength - holdDistance, true);
            if (handNode == null)
            {
                handTimer = 0f;
                return false;
            }

            OnTopologyChanged();
            return true;
        }

        // 오버헤드 대기: 손을 놓고 팁 ~ 첫 장비 줄을 overheadTipLength 로 감음 (전환 시간 동안). 릴은 잠금.
        public void ReleaseHand()
        {
            if (IsBuilt == false)
                return;

            EndCast();
            reelInTimer = 0f;
            DropHand();

            ReelModel reel = simulation.Reel;
            reel.Mode = ReelMode.Locked;
            reel.SetDrag(reelDrag);
            reel.SetRetrieveSpeed(0f);

            isOverhead = true;
            overheadTimer = Mathf.Max(Time.fixedDeltaTime, castingTypeTransitionTime);
        }

        // 장비 위치: kind 장비(같은 종류가 여럿이면 팁에 가까운 것)의 바늘에서의 거리 (m). 장비는 itemSlideSpeed 로 줄을 따라 미끄러짐.
        // 바늘, 없는 장비, 유한하지 않은 값은 false
        public bool SetItemDistance(RigItemKind kind, float distance)
        {
            int index = FindItem(kind);
            if (index < 0 || kind == RigItemKind.Hook || float.IsFinite(distance) == false)
                return false;

            itemDistances[index] = Mathf.Clamp(distance, RigSpan.MinLength, maxAttachDistance);
            return true;
        }

        // kind 장비의 지금 바늘에서의 거리 (m). 없으면 음수.
        public float GetItemDistance(RigItemKind kind)
        {
            int index = FindItem(kind);
            return index >= 0 && simulation != null ? GetDistance(simulation, itemNodes[index]) : -1f;
        }

        // 채비를 target 으로 던짐 (angle: 수평 위로 던지는 각도, deg). 속도를 구하지 못하면 던지지 않고 false (채비 상태 그대로)
        // 손이 잡고 있었으면 놓음. 릴은 프리스풀, 줄 길이 상한 = 예측한 착수 때 줄 길이 × (1 + castLengthMargin)
        public bool Cast(Vector3 target, float angle)
        {
            if (IsBuilt == false)
                return false;

            // 복제본으로 던질 준비를 하고 계획: 실패하면 실제 채비는 건드리지 않음
            long start = System.Diagnostics.Stopwatch.GetTimestamp();
            RigSimulation clone = simulation.Clone();
            PrepareCast(clone, handNode != null ? clone.Nodes[IndexOfNode(handNode)] : null);
            bool isPlanned = CastPlanner.TryPlan(clone, target, angle, out lastCast);
            lastCastMilliseconds = (float)((System.Diagnostics.Stopwatch.GetTimestamp() - start) * 1000.0 / System.Diagnostics.Stopwatch.Frequency);
            lastFlightTime = -1f;
            if (isPlanned == false)
                return false;

            bool hadHand = handNode != null;
            PrepareCast(simulation, handNode);
            handNode = null;
            handTarget = null;
            handSample.Reset();
            handTimer = 0f;
            isOverhead = false;
            reelInTimer = 0f;
            if (hadHand)
                OnTopologyChanged();

            simulation.Reel.SetDrag(reelDrag);
            simulation.Reel.SetMaxLength(lastCast.lineLength * (1f + castLengthMargin));
            CastPlanner.Launch(simulation, lastCast.velocity);

            contactTracker.Arm(simulation);
            isCasting = true;
            hasLanded = false;
            landingTimer = 0f;
            castTime = Time.fixedTime;
            return true;
        }

        // 던진 뒤의 프리스풀을 끝냄 (릴은 드랙 모드, 줄 길이 상한 없음). 던진 상태가 아니면 아무것도 하지 않음.
        public void StopCast()
        {
            if (IsBuilt)
                EndCast();
        }

        // 감기 속도 (m/s, 0 이면 멈춤). 던진 뒤 프리스풀 중에 감으면 프리스풀을 끝냄.
        public void SetRetrieveSpeed(float speed)
        {
            if (IsBuilt == false)
                return;

            speed = MathUtility.NonNegative(speed);
            if (speed > 0f)
            {
                if (isCasting)
                    EndCast();
                if (IsFullyReeled)
                    speed = 0f;
            }
            simulation.Reel.SetRetrieveSpeed(speed);
        }

        // 낚시 중 릴 드랙 (N): 드랙 모드에서 줄 장력이 이 값을 넘으면 풀림. 대기 자세(릴 잠금)에서는 값만 기억함.
        public void SetDrag(float force)
        {
            if (IsBuilt == false || float.IsFinite(force) == false)
                return;

            reelDrag = MathUtility.NonNegative(force);
            simulation.Reel.SetDrag(reelDrag);
        }

        // 회수: 손을 놓고 릴을 잠근 채 duration(초)에 나눠 줄 길이를 lineLength(m)까지 감아 채비를 들어 올림
        // 더 감을 수 없는 길이(MinLength) 아래로는 감지 않음. 이미 그보다 짧으면 줄 길이는 그대로.
        public void ReelIn(float lineLength, float duration)
        {
            if (IsBuilt == false || float.IsFinite(lineLength) == false)
                return;

            EndCast();
            DropHand();
            isOverhead = false;

            ReelModel reel = simulation.Reel;
            reel.Mode = ReelMode.Locked;
            reel.SetDrag(reelDrag);
            reel.SetRetrieveSpeed(0f);

            reelInLength = Mathf.Max(MinLength, lineLength);
            reelInTimer = Mathf.Max(Time.fixedDeltaTime, MathUtility.OrDefault(duration, 0f));
        }

        // 입질: 줄 끝(바늘)을 direction 으로 force(N) 만큼 당김 (음수면 반대로)
        public void SetEndPull(Vector3 direction, float force)
        {
            if (endPull != null)
                endPull.Set(direction, force);
        }

        public void ClearEndPull()
        {
            if (endPull != null)
                endPull.Clear();
        }

        // 물고기를 줄 끝 노드에 붙임: 노드 질량 = 바늘 + mass, 모양 · 재질 = shape · material. position 이 유한하면 노드를 그 자리로 (속도 0).
        // 추진은 FishThrust.Activate 로 따로 켬. 채비가 없으면 false.
        public bool AttachFish(float mass, RigShape shape, RigMaterial material, Vector3 position)
        {
            if (IsBuilt == false || simulation.EndNode == null)
                return false;

            DetachFish();
            ClearEndPull();

            RigNode node = simulation.EndNode;
            hookMass = node.Mass;
            hookShape = node.Shape;
            hookMaterial = node.Material;
            hasFish = true;
            node.SetMass(hookMass + MathUtility.NonNegative(mass));
            node.SetShape(shape);
            node.SetMaterial(material);
            if (position.IsFinite())
                simulation.Teleport(node, position);
            return true;
        }

        // 붙은 물고기의 질량 · 모양 · 재질을 바꿈 (잠긴 만큼 함께 끌리는 물, 땅 마찰)
        public void SetFish(float mass, RigShape shape, RigMaterial material)
        {
            if (hasFish == false || simulation == null || simulation.EndNode == null)
                return;

            simulation.EndNode.SetMass(hookMass + MathUtility.NonNegative(mass));
            simulation.EndNode.SetShape(shape);
            simulation.EndNode.SetMaterial(material);
        }

        // 물고기를 풂: 줄 끝 노드를 바늘의 질량 · 모양 · 재질로 되돌리고 추진을 끔
        public void DetachFish()
        {
            if (fishThrust != null)
                fishThrust.Deactivate();
            if (hasFish == false)
                return;

            hasFish = false;
            if (simulation == null || simulation.EndNode == null)
                return;

            simulation.EndNode.SetMass(hookMass);
            simulation.EndNode.SetShape(hookShape);
            simulation.EndNode.SetMaterial(hookMaterial);
        }

        void InitializeHandling(float drag)
        {
            reelDrag = drag;
            itemDistances.Clear();
            for (int i = 0; i < items.Count; i++)
                itemDistances.Add(items[i].Distance);

            contactTracker.LiftHeight = liftHeight;
            contactTracker.Sync(simulation);
        }

        void ClearHandling()
        {
            handNode = null;
            handTarget = null;
            handSample.Reset();
            handTimer = 0f;
            isOverhead = false;
            overheadTimer = 0f;
            reelInTimer = 0f;
            hasFish = false;
            endPull = null;
            fishThrust = null;
            isCasting = false;
            hasLanded = false;
            landingTimer = 0f;
            lastCast = default;
            lastCastMilliseconds = 0f;
            lastFlightTime = -1f;
            itemDistances.Clear();
            contactTracker.Clear();
        }

        // 손 노드의 화면 위치: 줄을 잡으러 가는 중이 아니면 지금 손 위치 (보간한 위치는 물리 스텝만큼 늦어 손에서 떨어져 보임)
        bool TryGetHandRenderPosition(out Vector3 position)
        {
            position = default;
            if (handNode == null || handTarget == null || handTimer > 0f)
                return false;

            position = handTarget.position;
            return position.IsFinite();
        }

        // 이번 프레임의 손 위치를 시각과 함께 기록 (손이 없으면 기록하지 않음)
        void RecordHand(float time)
        {
            if (handTarget != null)
                handSample.Record(handTarget.position, time);
        }

        void ResetHandSample()
        {
            handSample.Reset();
        }

        // 스텝 전: 손 노드 이동, 장비 미끄러짐, 대기 자세의 줄 길이, 착수 뒤 프리스풀 끝내기
        void UpdateHandling(float deltaTime)
        {
            if (handNode != null && handTarget != null)
            {
                // 손 노드는 남은 전환 시간에 나눠 손 위치로 감, 전환 뒤에는 손을 그대로 따라감
                // 손 위치는 프레임마다 기록한 값에서 스텝 시각의 값을 추정 (기록이 없으면 지금 위치)
                Vector3 position = handSample.HasValue ? handSample.Evaluate(Time.fixedTime) : handTarget.position;
                if (handTimer > deltaTime)
                    position = Vector3.Lerp(handNode.Position, position, deltaTime / handTimer);
                simulation.SetKinematicTarget(handNode, position);
            }

            bool hasSlid = SlideItems(deltaTime);

            if (handNode != null && (handTimer > 0f || hasSlid))
                FitHoldLength(deltaTime);
            else if (isOverhead)
                FitOverheadLength(deltaTime);
            else if (reelInTimer > 0f)
                FitReelInLength(deltaTime);

            if (handTimer > 0f)
                handTimer -= deltaTime;

            if (isCasting && hasLanded)
            {
                landingTimer -= deltaTime;
                if (landingTimer <= 0f)
                    EndCast();
            }

            // 다 감기면 감기를 멈춤
            ReelModel reel = simulation.Reel;
            if (reel.RetrieveSpeed > 0f && simulation.Spans[0].RestLength <= MinTipSpanLength)
                reel.SetRetrieveSpeed(0f);
        }

        // 스텝 뒤: 접촉 사건
        void UpdateContacts()
        {
            contactTracker.LiftHeight = liftHeight;
            contactTracker.Update(simulation);

            var contacts = contactTracker.Contacts;
            for (int i = 0; i < contacts.Count; i++)
            {
                RigContact contact = contacts[i];
                if (contact.Kind == RigContactKind.LeftWater)
                {
                    if (itemNodes.Count > 0 && contact.Node == itemNodes[0])
                        RigLifted?.Invoke(contact);
                    continue;
                }

                // 던진 채비가 처음 닿은 것만 착수·착지 (그 뒤 다른 장비가 닿거나 가라앉아 바닥에 닿는 것은 사건이 아님)
                if (isCasting == false || hasLanded)
                    continue;

                hasLanded = true;
                landingTimer = landingReleaseTime;
                lastFlightTime = Time.fixedTime - castTime;
                lastLanding = contact.Position;
                if (contact.Kind == RigContactKind.EnteredWater)
                    RigLanded?.Invoke(contact);
                else
                    RigGrounded?.Invoke(contact);
            }
        }

        // 던지기를 끝냄: 프리스풀을 닫고(드랙 모드) 줄 길이 상한을 풂
        void EndCast()
        {
            if (isCasting == false)
                return;

            isCasting = false;
            hasLanded = false;
            ReelModel reel = simulation.Reel;
            reel.Mode = ReelMode.Drag;
            reel.SetDrag(reelDrag);
            reel.SetMaxLength(float.PositiveInfinity);
        }

        // 던질 준비 (실제 채비와 계획용 복제본에 같은 처리): 손을 놓고, 피칭으로 모아 둔 장비 사이 줄을 원래 길이로 풀고, 늘어난 줄을 풀고, 릴을 프리스풀로
        void PrepareCast(RigSimulation target, RigNode hand)
        {
            RemoveHand(target, hand);

            // 손 노드가 빠지면 Spans[k] (k ≥ 1) 는 items[k − 1] ~ items[k] 사이 줄
            // 미끄러짐을 기다리지 않고 바로 늘림: 비행 중 줄 길이가 바뀌면 계획한 궤적과 달라짐
            var spans = target.Spans;
            for (int i = 1; i < spans.Count && i < itemDistances.Count; i++)
            {
                float length = itemDistances[i - 1] - itemDistances[i];
                if (length > spans[i].RestLength)
                    spans[i].SetRestLength(length);
            }

            CastPlanner.Prepare(target, castSpoolFriction);
        }

        // 손 노드를 뺌: 잡혀서 늘어난 줄을 먼저 풂 (놓는 순간 고무줄처럼 채비를 튕기지 않게)
        static void RemoveHand(RigSimulation target, RigNode hand)
        {
            if (hand == null)
                return;

            target.RelaxStretch(target.Nodes[0], hand);
            target.RemoveNode(hand);
        }

        // 장비를 목표 위치로 미끄러뜨림. 하나라도 움직였으면 true.
        // 피칭 대기에서는 장비를 pitchingLineLength 안으로 모은 위치가 목표
        bool SlideItems(float deltaTime)
        {
            bool hasSlid = false;
            float step = itemSlideSpeed * deltaTime;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Kind == RigItemKind.Hook)
                    continue;

                float wanted = itemDistances[i];
                if (handNode != null)
                    wanted = pitchingLineLength * Mathf.Clamp01(wanted / maxAttachDistance);

                // 바늘에서의 거리가 줄어드는 쪽이 ShiftLength 의 양수 (노드가 바늘 쪽으로)
                float difference = GetDistance(simulation, itemNodes[i]) - wanted;
                if (Mathf.Abs(difference) <= SlideTolerance)
                    continue;

                // 손이 잡고 있으면 줄이 팽팽하므로 노드도 줄을 따라 함께 옮김 (줄 길이만 옮기면 장비가 끌려가다 지나쳐 줄이 남음)
                // 그 밖에는 줄 길이만: 어느 쪽이 움직일지는 무게·부력이 정함 (물에 뜬 찌는 그대로 있고 봉돌이 오르내림)
                float amount = Mathf.Clamp(difference, -step, step);
                float moved = handNode != null ? simulation.SlideNode(itemNodes[i], amount) : simulation.ShiftLength(itemNodes[i], amount);
                hasSlid |= moved != 0f;
            }
            return hasSlid;
        }

        // 피칭 대기: 로드가 목표 처짐만큼 휘는 줄 길이로 팁 쪽 구간을 맞춤
        // 손에서 당겨 목표 처짐이 되는 팁 자리와 그때 줄 장력을 로드에서 구해(RodModel.TryGetPulledTip) 길이를 한 번에 계산
        // 팁 ~ 손 줄 길이 = (그 팁 자리 ~ 손 거리) / (1 + 줄 장력 / 줄 강성)
        // - 지금 휜 팁 위치는 쓰지 않음: 휜 팁으로 재면 휠수록 짧게 재어져 줄이 짧아지고 다시 더 휘는 되먹임이 생김
        // - 팁 자리를 구하지 못하면(손이 로드 축 위에 있는 등) 앵커 ~ 손 거리로: 느슨함만 없앰
        // - 장비 무게로 줄이 처지는 것은 넣지 않으므로 처짐은 목표와 조금 다름
        // - 줄이 모자라면 바로 풀고 (늦으면 장력이 튐), 남으면 남은 전환 시간에 나눠 감음
        void FitHoldLength(float deltaTime)
        {
            var spans = simulation.Spans;
            RigSpan tipSpan = spans[0];
            float others = 0f;      // 팁 쪽 구간을 뺀, 첫 장비 ~ 손 사이 줄 길이
            for (int i = 1; i < spans.Count; i++)
            {
                others += spans[i].RestLength;
                if (spans[i].Lower == handNode)
                    break;
            }
            if (tipSpan.Lower == handNode)
                others = 0f;

            Vector3 anchor = isTipKinematic ? tip.Position : simulation.Rod.Anchor;
            Vector3 hand = handNode.Position;
            float distance = Vector3.Distance(anchor, hand);
            holdTension = 0f;
            if (isTipKinematic == false && simulation.Rod.TryGetPulledTip(hand, GetHoldDeflection(distance), out Vector3 pulledTip, out float tension))
            {
                distance = Vector3.Distance(pulledTip, hand);
                holdTension = tension;
            }

            float stiffness = Mathf.Max(0.0001f, tipSpan.Stiffness);
            float wanted = Mathf.Max(MinTipSpanLength, distance / (1f + holdTension / stiffness) - others);
            if (float.IsFinite(wanted) == false)
                return;

            float length = tipSpan.RestLength;
            if (wanted < length)
                wanted = Mathf.MoveTowards(length, wanted, (length - wanted) / Mathf.Max(handTimer, deltaTime) * deltaTime);
            tipSpan.SetRestLength(wanted);
        }

        // 피칭 대기의 목표 팁 처짐 (m) = 비율 × 로드 길이(그립 ~ 앵커). 로드의 최대 처짐과 reach(앵커 ~ 손 거리)를 넘지 않음
        float GetHoldDeflection(float reach)
        {
            if (simulation == null || isTipKinematic)
                return 0f;

            RodModel rod = simulation.Rod;
            float deflection = pitchingHoldDeflection * Vector3.Distance(rod.Grip, rod.Anchor);
            float limit = Mathf.Min(rod.Settings.maxDeflection, reach);
            return MathUtility.ClampFinite(deflection, 0f, Mathf.Max(0f, limit), 0f);
        }

        // 오버헤드 대기: 팁 쪽 구간을 overheadTipLength 로. 전환 시간 동안은 남은 시간에 나눠, 그 뒤는 장비가 미끄러지는 속도로 따라감
        void FitOverheadLength(float deltaTime)
        {
            RigSpan tipSpan = simulation.Spans[0];
            float length = tipSpan.RestLength;
            float speed = itemSlideSpeed;
            if (overheadTimer > 0f)
            {
                speed = Mathf.Abs(length - overheadTipLength) / Mathf.Max(overheadTimer, deltaTime);
                overheadTimer -= deltaTime;
            }

            float wanted = Mathf.MoveTowards(length, overheadTipLength, speed * deltaTime);
            if (wanted != length)
                tipSpan.SetRestLength(wanted);
        }

        // 회수: 팁 쪽 구간을 남은 시간에 나눠 감아 전체 줄 길이를 reelInLength 로 (이미 짧으면 그대로)
        void FitReelInLength(float deltaTime)
        {
            RigSpan tipSpan = simulation.Spans[0];
            float length = tipSpan.RestLength;
            float wanted = Mathf.Max(MinTipSpanLength, length - (simulation.TotalLength - reelInLength));
            if (wanted < length)
                tipSpan.SetRestLength(Mathf.MoveTowards(length, wanted, (length - wanted) / Mathf.Max(reelInTimer, deltaTime) * deltaTime));

            reelInTimer -= deltaTime;
        }

        // 손을 놓음 (손 노드를 뺌)
        void DropHand()
        {
            RemoveHand(simulation, handNode);
            if (handNode != null)
            {
                handNode = null;
                OnTopologyChanged();
            }
            handTarget = null;
            handSample.Reset();
            handTimer = 0f;
        }

        int FindItem(RigItemKind kind)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Has(kind))    // 경첩 몸체 장비(찌)는 그 연결구 항목
                    return i;
            }

            return -1;
        }

        int IndexOfNode(RigNode node)
        {
            var nodes = simulation.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i] == node)
                    return i;
            }

            return -1;
        }

        // node 에서 줄 끝(바늘)까지 줄 길이 (m)
        static float GetDistance(RigSimulation target, RigNode node)
        {
            float distance = 0f;
            bool isBelow = false;
            var spans = target.Spans;
            for (int i = 0; i < spans.Count; i++)
            {
                isBelow |= spans[i].Upper == node;
                if (isBelow)
                    distance += spans[i].RestLength;
            }
            return distance;
        }
    }
}
