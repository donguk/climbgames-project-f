using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 지금 달려 있는 장비 한 벌과 그것으로 만든 시뮬레이션: 장비를 하나씩 달고, 떼고, 값을 바꿈
    // (RigSetup 은 저장하는 채비 조합, RigTackle 은 지금 달려 있는 상태)
    // - Unity 객체를 쓰지 않음: GameObject 없이 코드만으로 채비를 만들고 돌릴 수 있음
    // - 뼈대는 로드 + 줄: 둘 다 있을 때만 Build 로 시뮬레이션(팁 — 줄 끝)이 생기고, 하나를 떼면 사라짐. 나머지 장비 목록은 남음
    // - 줄 끝 노드는 늘 있음: 값 = 바늘(없으면 맨줄 끝) + 물고기. 바늘과 물고기가 같은 노드 값을 서로 덮지 않게 ApplyEnd 한 곳에서만 정함
    // - 줄 위 장비는 목표 거리를 가지며 순서가 바뀌지 않음 (이웃을 넘지 않게 자름). 달 때 줄 길이는 늘리지 않고, 목표 자리까지는 Slide 로 미끄러짐
    // - 미끄러지는 장비(구멍찌 연결구 · 수중찌)는 목표 거리가 없음: 자리는 장력 · 마찰 · 찌멈춤이 정하고(RigSlider), 거리는 Slide 가 지금 자리로 맞춤
    //   고정 장비가 바늘에서 멀어지는데 바로 위 미끄러지는 장비에 막히면 그 장비를 밀어 올림
    // - 찌멈춤은 노드가 아니라 줄 위 표시 (stoppers, RigLineMark): 거리 = 표시 자리, 줄 길이 · 장비 순서와 상관없음
    // 데이터는 복사해서 가지므로, 넘긴 쪽이 값을 바꾸면 Set... 을 다시 불러야 함
    public class RigTackle
    {
        public const float BareEndMass = 0.00005f;      // 바늘이 없을 때 줄 끝 질량 (kg): 바늘(0.05g)과 같은 값. 줄 끝 매듭 정도
        public const float MaxItemDistance = 100f;      // 바늘에서 장비까지 거리 상한 (m)
        public const float MinTipLength = 0.1f;         // 만들 때 팁 ~ 첫 장비 줄 길이 하한 (m)
        private const string TipNodeName = "Tip";
        private const string EndNodeName = "줄 끝";
        private const float TipNodeMass = 0.01f;        // 처음 값 (kg): 로드 모델이 로드 값으로 다시 정함
        private const float LineAxialDamping = 1f;      // 줄의 길이 방향 감쇠 (N·s)
        private const float MinGatherDistance = 0.05f;  // 모을 때도 바늘에서 이만큼(m)은 떨어뜨림: 더 가까우면 손이 바늘 위 줄을 잡지 못함
        private const float SlideTolerance = 1e-5f;     // 이보다 작은 위치 차(m)는 맞은 것으로 봄
        private const float StopperTolerance = 1e-3f;   // 미끄러지는 장비가 찌멈춤보다 이만큼(m) 넘어와 있어도 그 찌멈춤을 위 멈춤으로 봄 (RigSlider 와 같은 값)

        private readonly List<RigAttachment> attachments = new List<RigAttachment>();     // 줄 위 장비 (팁에서 가까운 순 = 목표 거리가 큰 순). 바늘 · 찌 · 찌멈춤은 없음
        private readonly List<RigAttachment> stoppers = new List<RigAttachment>();        // 찌멈춤 (단 순서)
        private RigAttachment hook;
        private RodSettings rod;
        private bool hasRod;
        private LineData line;
        private LineData leader;
        private ReelData reel;

        private RigSimulation simulation;
        private RigNode tip;
        private bool isTipFixed;                // 로드 값이 맞지 않아 팁을 위치 고정 노드로 둠
        private EndPullForce endPull;
        private FishThrustForce fishThrust;
        private CastGuideForce castGuide;

        private bool hasLoad;                   // 줄 끝에 물고기가 걸림
        private float loadMass;
        private RigShape loadShape;
        private RigMaterial loadMaterial;

        private float gatherLength;             // 장비를 바늘에서 이 길이(m) 안으로 모음 (0 이면 모으지 않음)

        // 시뮬레이션 (로드나 줄이 없거나 아직 만들지 않았으면 null)
        public RigSimulation Simulation => simulation;
        public RigNode Tip => tip;
        public RigNode EndNode => simulation?.EndNode;
        public bool IsTipFixed => isTipFixed;
        // 시뮬레이션이 있는 동안만 있음
        public EndPullForce EndPull => endPull;
        public FishThrustForce FishThrust => fishThrust;
        public CastGuideForce CastGuide => castGuide;
        // 줄 위 장비 (팁에서 가까운 순). 바늘은 Hook, 찌는 연결구의 Child
        public IReadOnlyList<RigAttachment> Attachments => attachments;
        // 찌멈춤 (줄 위 표시, 단 순서)
        public IReadOnlyList<RigAttachment> Stoppers => stoppers;
        public RigAttachment Hook => hook;
        public bool HasRod => hasRod;
        public bool HasReel => reel != null;
        public bool HasLine => line != null;
        // 시뮬레이션을 만들 수 있는지
        public bool HasFrame => hasRod && line != null;
        public LineData Line => line;
        public LineData Leader => leader;
        public ReelData Reel => reel;
        public bool HasLoad => hasLoad;
        // 가장 먼 장비의 바늘에서의 목표 거리 (m)
        public float FarthestDistance => attachments.Count > 0 ? attachments[0].distance : 0f;

        // 뼈대: 로드, 줄, 릴 --------------------------------------------------

        // 로드를 달거나 값을 바꿈 (시뮬레이션이 있으면 바로 적용). 시뮬레이션은 Build 로 만듦
        public void SetRod(RodSettings settings)
        {
            rod = settings;
            hasRod = true;
            if (simulation != null)
                ApplyRod();
        }

        public void RemoveRod()
        {
            hasRod = false;
            rod = default;
            ClearSimulation();
        }

        // 원줄을 달거나 값을 바꿈
        public void SetLine(LineData data)
        {
            if (data == null)
                return;

            line = (LineData)data.Clone();
            ApplyLines();
        }

        public void RemoveLine()
        {
            line = null;
            ClearSimulation();
        }

        // 목줄: 가장 아래 도래 밑 구간에 씀 (도래가 없으면 쓰는 곳이 없음). null 이면 뗌
        public void SetLeader(LineData data)
        {
            leader = (LineData)data?.Clone();
            ApplyLines();
        }

        // 릴을 달거나 값을 바꿈. 드랙 · 모드 · 감기는 시뮬레이션의 ReelModel 에 넣음
        public void SetReel(ReelData data)
        {
            if (data != null)
                reel = (ReelData)data.Clone();
        }

        // 릴을 뗌: 줄 길이가 고정됨 (ReelModel 은 잠근 채 남음)
        public void RemoveReel()
        {
            reel = null;
            ReelModel model = simulation?.Reel;
            if (model == null)
                return;

            model.Mode = ReelMode.Locked;
            model.SetRetrieveSpeed(0f);
            model.SetMaxLength(float.PositiveInfinity);
        }

        // 시뮬레이션 ----------------------------------------------------------

        // 달려 있는 장비로 시뮬레이션을 새로 만들어 앵커에서 중력 방향으로 늘어뜨림. 로드나 줄이 없으면 false
        // grip 그립, axis 로드 축, anchor 로드가 휘지 않았을 때의 팁 위치, lineLength 팁에서 줄 끝까지 줄 길이 (m, 장비가 들어갈 길이보다 짧으면 늘림)
        public bool Build(IFishingEnvironment environment, Vector3 gravity, Vector3 grip, Vector3 axis, Vector3 anchor, float lineLength)
        {
            ClearSimulation();
            if (HasFrame == false || grip.IsFinite() == false || axis.IsFinite() == false || anchor.IsFinite() == false || gravity.IsFinite() == false)
                return false;

            simulation = new RigSimulation();
            simulation.Environment = environment;
            simulation.LinePoints.Enabled = true;   // 줄 점을 항상 넣음 (화면 줄은 물리 점으로 그림, 코어 기본값은 꺼짐)

            simulation.AddForce(new GravityForce(gravity));
            simulation.AddForce(new BuoyancyForce(gravity));
            simulation.AddForce(new BodyDragForce());
            simulation.AddForce(new LineLoadForce(gravity));
            simulation.AddForce(new HingedBodyForce(gravity));
            endPull = new EndPullForce();
            fishThrust = new FishThrustForce();
            castGuide = new CastGuideForce(gravity);
            simulation.AddForce(endPull);
            simulation.AddForce(fishThrust);
            simulation.AddForce(castGuide);

            // 로드: 팁 노드를 휘지 않은 팁 위치(앵커)에 놓고 스프링으로 묶음
            tip = simulation.AddNode(TipNodeName, TipNodeMass, anchor);
            simulation.AttachRod(tip);
            ApplyRod();
            simulation.Rod.Teleport(grip, axis, anchor);

            // 팁 → 장비 → 줄 끝
            Vector3 down = gravity.sqrMagnitude > 1e-6f ? gravity.normalized : Vector3.down;
            // 가장 위 장비가 구멍찌면 팁 구간에 몸통 안에 들어갈 줄까지 있어야 함
            float tipLength = MinTipLength + (attachments.Count > 0 ? GetHoleLength(attachments[0]) : 0f);
            float length = FarthestDistance + Mathf.Max(tipLength, MathUtility.OrDefault(lineLength, 0f) - FarthestDistance);
            RigNode upper = tip;
            float upperDistance = length;           // 위 노드에서 줄 끝까지 줄 길이
            for (int i = 0; i < attachments.Count; i++)
            {
                RigAttachment attachment = attachments[i];
                attachment.node = simulation.AddNode(attachment.Name, BareEndMass, anchor + down * (length - attachment.distance));
                simulation.AddSpan(upper, attachment.node, upperDistance - attachment.distance, line.Stiffness, LineAxialDamping);
                ApplyNode(attachment);
                upper = attachment.node;
                upperDistance = attachment.distance;
            }
            RigNode end = simulation.AddNode(EndNodeName, BareEndMass, anchor + down * length);
            simulation.AddSpan(upper, end, upperDistance, line.Stiffness, LineAxialDamping);
            for (int i = 0; i < stoppers.Count; i++)
                stoppers[i].mark = simulation.AddMark(stoppers[i].distance);

            ApplyEnd();
            ApplyLines();
            for (int i = 0; i < attachments.Count; i++)
            {
                if (attachments[i].child != null)
                    CreateBody(attachments[i].child, -down);     // 처음엔 줄을 따라 위로 (곧 제 무게로 기욺)
            }

            // 릴: 팁 쪽 구간의 줄 길이를 맡음. 처음엔 잠금.
            ReelModel model = simulation.AttachReel(simulation.Spans[0]);
            model.SetRetrieveSpeed(0f);
            model.Mode = ReelMode.Locked;
            return true;
        }

        // 시뮬레이션만 지움: 달린 장비는 그대로 (물고기는 풀림)
        public void ClearSimulation()
        {
            // 찌멈춤이 장비를 밀던 중이면 다 밀린 자리로 기억: 다시 만들 때 표시보다 위에 놓이면 멈춤이 없어짐
            // 아래 찌멈춤에 앉은 장비는 그 조금 위로: 같은 자리면 다시 만들 때 위 멈춤으로 보임. 표시는 모은 자리가 아니라 정한 거리에 다시 놓이므로 그 거리로
            for (int i = 0; i < attachments.Count; i++)
            {
                RigAttachment lowStopper = attachments[i].IsSliding ? FindLowStopper(attachments[i]) : null;
                if (lowStopper != null)
                    attachments[i].distance = Mathf.Max(attachments[i].distance, lowStopper.distance + StopperTolerance * 2f);
                RigAttachment stopper = attachments[i].IsSliding ? FindStopperAbove(attachments[i]) : null;
                if (stopper != null)
                    LimitSliding(i, stopper.distance);
            }

            simulation = null;
            tip = null;
            isTipFixed = false;
            endPull = null;
            fishThrust = null;
            castGuide = null;
            hasLoad = false;
            gatherLength = 0f;
            for (int i = 0; i < attachments.Count; i++)
            {
                attachments[i].node = null;
                if (attachments[i].child != null)
                    attachments[i].child.body = null;
            }
            for (int i = 0; i < stoppers.Count; i++)
                stoppers[i].mark = null;
            if (hook != null)
                hook.node = null;
        }

        // 장비 달고 떼기 ------------------------------------------------------

        // 줄 위 장비(봉돌 · 도래 · 연결구 · 수중찌), 찌멈춤이나 바늘을 닮. distance 바늘에서의 목표 거리 (m, 바늘은 무시)
        // 미끄러지는 장비는 그 자리에 처음 놓이고, 찌멈춤은 그 자리에 줄 표시를 둠
        // 이미 바늘이 있는데 바늘을 달거나, 찌를 달거나(AttachBobber), 값이 없으면 null
        public RigAttachment Attach(RigItemData data, float distance)
        {
            if (data == null || data.kind == RigItemKind.Bobber)
                return null;

            if (data.kind == RigItemKind.Stopper)
            {
                var stopper = new RigAttachment(data.kind, data.Clone()) { isAttached = true };
                stopper.distance = MathUtility.ClampFinite(distance, 0f, MaxItemDistance, 0f);
                if (simulation != null)
                    stopper.mark = simulation.AddMark(stopper.distance);
                stoppers.Add(stopper);
                return stopper;
            }

            if (data.kind == RigItemKind.Hook)
            {
                if (hook != null)
                    return null;

                hook = new RigAttachment(data.kind, data.Clone()) { isAttached = true };
                ApplyEnd();
                return hook;
            }

            // 목표 거리가 같으면 먼저 달린 장비의 아래(바늘 쪽)로
            distance = MathUtility.ClampFinite(distance, 0f, MaxItemDistance, 0f);
            int index = 0;
            while (index < attachments.Count && attachments[index].distance >= distance)
                index++;

            var attachment = new RigAttachment(data.kind, data.Clone());
            if (simulation != null)
            {
                attachment.node = InsertNode(attachment, index, distance);
                if (attachment.node == null)
                    return null;
            }

            attachment.isAttached = true;
            attachments.Insert(index, attachment);
            attachment.distance = ClampDistance(index, distance);
            ApplyNode(attachment);
            ApplyLines();
            return attachment;
        }

        // 찌를 연결구에 매닮. 연결구가 달려 있지 않거나 이미 찌가 있으면 null
        public RigAttachment AttachBobber(BobberData data, RigAttachment connector)
        {
            if (data == null || connector == null || connector.isAttached == false || (connector.data is ConnectorData) == false || connector.child != null)
                return null;

            var attachment = new RigAttachment(RigItemKind.Bobber, data.Clone()) { isAttached = true, parent = connector };
            connector.child = attachment;
            if (simulation != null)
                CreateBody(attachment, GetUpDirection());
            return attachment;
        }

        // 장비를 뗌. 연결구를 떼면 매달린 찌도 떨어짐. 줄 길이 합과 다른 장비의 움직임은 그대로
        public bool Detach(RigAttachment attachment)
        {
            if (attachment == null || attachment.isAttached == false)
                return false;

            if (attachment == hook)
            {
                if (hasLoad)
                    return false;       // 물고기를 먼저 풀어야 함

                hook = null;
                attachment.node = null;
                attachment.isAttached = false;
                ApplyEnd();
                return true;
            }

            if (attachment.parent != null)
            {
                if (simulation != null)
                    simulation.DetachHingedBody(attachment.body);
                ReleaseChild(attachment.parent);
                return true;
            }

            if (attachment.IsMark)
            {
                if (stoppers.Remove(attachment) == false)
                    return false;
                simulation?.RemoveMark(attachment.mark);
                attachment.mark = null;
                attachment.isAttached = false;
                return true;
            }

            if (attachments.Contains(attachment) == false || (simulation != null && simulation.RemoveNode(attachment.node) == false))
                return false;

            ReleaseChild(attachment);
            attachments.Remove(attachment);
            attachment.node = null;
            attachment.isAttached = false;
            ApplyLines();
            return true;
        }

        // 달린 장비의 값을 바꿈 (위치 · 속도는 그대로). 장비 종류와 데이터가 맞지 않으면 false
        public bool SetData(RigAttachment attachment, RigGearData data)
        {
            if (attachment == null || attachment.isAttached == false || data == null || data.GetType() != attachment.data.GetType())
                return false;
            if (data is RigItemData item && item.kind != attachment.Kind)
                return false;

            attachment.data = data.Clone();
            if (attachment == hook)
                ApplyEnd();
            else if (attachment.parent != null)
                ApplyBody(attachment);
            else
                ApplyNode(attachment);
            return true;
        }

        // 바늘에서의 목표 거리 (m): 이웃 장비를 넘지 않게 자름. 찌는 연결구의 거리를 바꿈, 찌멈춤은 줄 표시를 옮김
        // 찌멈춤을 거기 걸리는 찌보다 바늘 쪽으로 옮기면 찌가 줄을 따라 함께 밀림 (RigSlider). 아래 고정 장비 위에 미끄러지는 장비가 앉을 자리는 남김
        // 바늘, 미끄러지는 장비(자리는 물리가 정함: 수심은 찌멈춤을 옮김), 유한하지 않은 값은 false
        public bool SetDistance(RigAttachment attachment, float distance)
        {
            if (attachment != null && attachment.parent != null)
                attachment = attachment.parent;
            if (attachment == null || float.IsFinite(distance) == false)
                return false;

            if (attachment.IsMark)
            {
                if (stoppers.Contains(attachment) == false)
                    return false;
                attachment.distance = Mathf.Clamp(distance, HoldStopped(attachment, out int top), MaxItemDistance);
                attachment.mark?.SetDistance(GetWantedDistance(attachment));
                if (simulation == null && top >= 0)
                    LimitSliding(top, attachment.distance);     // 물리가 없으면 밀 노드가 없으므로 자리를 바로 맞춤
                return true;
            }

            int index = attachments.IndexOf(attachment);
            if (index < 0 || attachment.IsSliding)
                return false;

            attachment.distance = ClampDistance(index, distance);
            return true;
        }

        // 종류로 찾음 (같은 종류가 여럿이면 팁에 가까운 것, 없으면 null)
        public RigAttachment Find(RigItemKind kind)
        {
            if (kind == RigItemKind.Hook)
                return hook;

            if (kind == RigItemKind.Stopper)
                return stoppers.Count > 0 ? FindStopper(-1f) : null;

            for (int i = 0; i < attachments.Count; i++)
            {
                if (attachments[i].Kind == kind)
                    return attachments[i];
                if (attachments[i].child != null && attachments[i].child.Kind == kind)
                    return attachments[i].child;
            }
            return null;
        }

        // 미끄러지는 장비의 위 멈춤: 장비 지금 자리 위(바늘에서 더 먼 쪽) 가장 가까운 찌멈춤 (없으면 null)
        // 바늘 쪽으로 옮겨져 장비를 밀고 있는 찌멈춤(RigNode.stopMark)도 봄
        public RigAttachment FindStopperAbove(RigAttachment attachment)
        {
            if (attachment == null)
                return null;

            RigAttachment nearest = FindStopper(GetCurrentDistance(attachment) - StopperTolerance, attachment.Node?.lowMark);
            RigLineMark stopMark = attachment.Node?.stopMark;
            for (int i = 0; i < stoppers.Count && stopMark != null; i++)
            {
                if (stoppers[i].mark == stopMark && (nearest == null || GetCurrentDistance(stoppers[i]) < GetCurrentDistance(nearest)))
                    nearest = stoppers[i];
            }
            return nearest;
        }

        // 물고기 --------------------------------------------------------------

        // 줄 끝에 물고기를 걺 (걸려 있으면 값만 바꿈): 줄 끝 질량 = 바늘 + mass(kg), 모양 · 재질은 물고기 것
        // 시뮬레이션이나 바늘이 없으면 false
        public bool SetLoad(float mass, RigShape shape, RigMaterial material)
        {
            if (simulation == null || hook == null)
                return false;

            hasLoad = true;
            loadMass = MathUtility.NonNegative(mass);
            loadShape = shape;
            loadMaterial = material;
            ApplyEnd();
            return true;
        }

        // 물고기를 풂
        public void ClearLoad()
        {
            hasLoad = false;
            ApplyEnd();
        }

        // 장비 자리 ------------------------------------------------------------

        // 장비를 바늘에서 length(m) 안으로 모음 (피칭 · 오버헤드 대기에서 씀). 0 이하면 모으지 않음
        // 가장 먼 고정 장비(미끄러지는 장비가 앉는 아래 찌멈춤도)가 length 보다 멀 때만, 그 장비가 length 에 오도록 모두 같은 비율로 줄임. 그보다 짧은 채비는 목표 거리 그대로. 바늘 가까이는 MinGatherDistance 까지만
        public void SetGather(float length)
        {
            gatherLength = MathUtility.NonNegative(length);
        }

        // 지금 장비가 있을 자리: 바늘에서의 거리 (m). 모으는 중이면 모은 자리
        // 찌멈춤은 가장 먼 고정 장비 · 미끄러지는 장비가 앉는 아래 찌멈춤보다 멀지 않은 것만 모음 (순서가 뒤집히지 않게 모두 같은 비율로)
        // 그보다 먼 위 찌멈춤(수심)은 채비를 받치지 않으므로 그대로
        public float GetWantedDistance(RigAttachment attachment)
        {
            if (attachment.IsMark == false)
                return GetWantedDistance(attachment.Distance);
            if ((gatherLength > 0f) == false || attachment.distance > GetFarthestSupportDistance())
                return attachment.distance;
            return Mathf.Min(attachment.distance, Mathf.Max(GetWantedDistance(attachment.distance), GetGatherLimit(attachment)));
        }

        // 지금 바늘에서의 줄 길이 (m). 물리가 없으면 목표 거리, 찌멈춤은 표시 자리
        public float GetCurrentDistance(RigAttachment attachment)
        {
            if (attachment.IsMark)
                return attachment.mark != null ? attachment.mark.Distance : attachment.distance;
            return simulation != null && attachment.Node != null ? GetLengthBelow(simulation, attachment.Node) : attachment.Distance;
        }

        // 장비를 있을 자리로 최대 step(m) 만큼 미끄러뜨림. 하나라도 움직였으면 true
        // keepTaut: 손이 잡아 줄이 팽팽할 때. 노드도 줄을 따라 함께 옮김 (줄 길이만 옮기면 장비가 끌려가다 지나쳐 줄이 남음)
        // 아니면 줄 길이만: 어느 쪽이 움직일지는 무게 · 부력이 정함 (물에 뜬 찌는 그대로 있고 봉돌이 오르내림)
        // 미끄러지는 장비는 옮기지 않고 거리를 지금 자리로 맞춤 (고정 장비가 바늘에서 멀어지다 막히면 밀어 올림: MakeRoom)
        // 찌멈춤은 표시만 옮김: 그 위에 앉은 장비는 무게로 따라 내려오고, 표시가 멀어지면 밀려 올라감 (RigSlider)
        public bool Slide(float step, bool keepTaut)
        {
            if (simulation == null || MathUtility.IsPositive(step) == false)
                return false;

            bool hasSlid = false;
            for (int i = 0; i < attachments.Count; i++)
            {
                if (attachments[i].IsSliding)
                    continue;

                // 바늘에서의 거리가 줄어드는 쪽이 ShiftLength 의 양수 (노드가 바늘 쪽으로)
                RigNode node = attachments[i].node;
                float difference = GetLengthBelow(simulation, node) - GetWantedDistance(attachments[i]);
                if (Mathf.Abs(difference) <= SlideTolerance)
                    continue;

                float amount = Mathf.Clamp(difference, -step, step);
                if (amount < 0f)
                    MakeRoom(i, -amount);
                float moved = keepTaut ? simulation.SlideNode(node, amount) : simulation.ShiftLength(node, amount);
                hasSlid |= moved != 0f;
            }

            for (int i = 0; i < stoppers.Count; i++)
            {
                RigLineMark mark = stoppers[i].mark;
                float wanted = GetWantedDistance(stoppers[i]);
                if (mark == null || Mathf.Abs(mark.Distance - wanted) <= SlideTolerance)
                    continue;

                mark.SetDistance(Mathf.MoveTowards(mark.Distance, wanted, step));
                hasSlid = true;
            }

            SyncSliding();
            return hasSlid;
        }

        // 팁에 가장 가까운 장비의 위 끝에서 바늘까지 줄 길이 (m). 미끄러지는 장비는 아래 고정 장비 · 아래 찌멈춤(없으면 줄 끝) 위에 다 앉았을 때 길이. 장비가 없으면 0
        // 매달린 채비는 이 자세로 멈춤 (오버헤드 대기의 줄 길이를 정함)
        public float GetSeatedLength()
        {
            if (simulation == null || attachments.Count == 0)
                return 0f;

            int below = 0;
            while (below < attachments.Count && attachments[below].IsSliding)
                below++;
            return GetSeatedLength(0, below, below < attachments.Count ? GetCurrentDistance(attachments[below]) : 0f);
        }

        // 미끄러지는 장비의 거리를 지금 자리로 (이웃 장비 자르기 · 다는 순서 · 가장 먼 거리가 지금 자리를 봄)
        public void SyncSliding()
        {
            if (simulation == null)
                return;

            for (int i = 0; i < attachments.Count; i++)
            {
                if (attachments[i].IsSliding && attachments[i].node != null)
                    attachments[i].distance = GetLengthBelow(simulation, attachments[i].node);
            }
        }

        // 장비 사이 줄을 목표 거리 차이만큼 풂 (모아 둔 장비를 던지기 전). 미끄러짐을 기다리지 않고 바로 늘림: 비행 중 줄 길이가 바뀌면 계획한 궤적과 달라짐
        // target 은 이 채비의 시뮬레이션이나 그 복제본. 손 노드를 뺀 뒤에 불러야 함 (Spans[k] (k ≥ 1) 가 k 번째 장비 위 · 아래 사이 줄)
        // 미끄러지는 장비에 붙은 구간은 그대로 (반유동 채비는 장비가 모인 채 날아가고, 착수 뒤 수중찌가 줄을 끌어내림)
        // 모아 둔 아래 찌멈춤은 정한 거리로 되돌리고, 그보다 바늘 쪽에 있게 되는 장비도 아래 줄을 늘려 함께 옮김: 비행 중에 표시가 장비를 밀어 올리지 않게
        public void SpreadAttachments(RigSimulation target)
        {
            if (target == null || target.Spans.Count != attachments.Count + 1)
                return;

            var spans = target.Spans;
            for (int i = 1; i < spans.Count; i++)
            {
                if (attachments[i - 1].IsSliding || (i < attachments.Count && attachments[i].IsSliding))
                    continue;

                float lower = i < attachments.Count ? attachments[i].distance : 0f;
                float length = attachments[i - 1].distance - lower;
                if (length > spans[i].RestLength)
                    spans[i].SetRestLength(length);
            }

            // 바늘 쪽부터: 아래 장비를 다 옮긴 뒤의 자리에서 모자란 만큼
            for (int i = attachments.Count - 1; i >= 0; i--)
            {
                RigAttachment stopper = attachments[i].IsSliding ? FindLowStopper(attachments[i]) : null;
                if (stopper == null)
                    continue;

                float lack = stopper.distance - GetLengthBelow(target, target.Nodes[i + 1]);
                if (lack > 0f)
                    spans[i + 1].SetRestLength(spans[i + 1].RestLength + lack);
            }
            for (int i = 0; i < stoppers.Count && target.Marks.Count == stoppers.Count; i++)
                target.Marks[i].SetDistance(stoppers[i].distance);
        }

        // node 에서 줄 끝까지 줄 길이 (m). 사이에 줄이 몸통을 지나는 찌가 있으면 몸통 안 줄까지
        public static float GetLengthBelow(RigSimulation target, RigNode node)
        {
            float length = 0f;
            bool isBelow = false;
            var spans = target.Spans;
            for (int i = 0; i < spans.Count; i++)
            {
                isBelow |= spans[i].Upper == node;
                if (isBelow)
                    length += spans[i].RestLength + spans[i].Lower.HoleLength;
            }
            return length;
        }

        // 값 적용 --------------------------------------------------------------

        // 로드 값. 맞지 않으면 팁을 위치 고정 노드로 둠 (로드 휨 없음)
        void ApplyRod()
        {
            isTipFixed = simulation.Rod.Configure(rod) == false;
            if (tip.IsKinematic != isTipFixed)
                tip.SetKinematic(isTipFixed);
        }

        // 줄 값을 모든 구간에: 가장 아래 도래 밑은 목줄, 그 위는 원줄
        // (장비를 떼면 합친 구간 안에 다른 줄 값 조각이 남으므로 달고 뗄 때마다 다시 넣음)
        void ApplyLines()
        {
            if (simulation == null || line == null)
                return;

            RigNode swivel = null;
            for (int i = attachments.Count - 1; i >= 0 && leader != null && swivel == null; i--)
            {
                if (attachments[i].Kind == RigItemKind.Swivel)
                    swivel = attachments[i].node;
            }

            LineData current = line;
            var spans = simulation.Spans;
            for (int i = 0; i < spans.Count; i++)
            {
                if (swivel != null && spans[i].Upper == swivel)
                    current = leader;
                spans[i].SetLine(current.Stiffness, LineAxialDamping);
                spans[i].SetLineBody(current.Diameter, current.MaterialDensity);
            }
        }

        void ApplyNode(RigAttachment attachment)
        {
            if (attachment.node == null)
                return;

            var data = (RigItemData)attachment.data;
            attachment.node.Name = data.name;
            attachment.node.SetMass(data.Mass);
            attachment.node.SetShape(data.Shape);
            attachment.node.SetMaterial(data.Material);
            attachment.node.SetSliding(data.isSliding, data.SlideFriction);
            if (attachment.child != null)
                ApplyBody(attachment.child);     // 연결 굽힘 값은 연결구가 가짐
        }

        // 줄 끝 노드 = 바늘(없으면 맨줄 끝) + 물고기
        void ApplyEnd()
        {
            if (simulation == null)
                return;

            RigNode end = simulation.EndNode;
            var data = hook?.data as RigItemData;
            if (hook != null)
                hook.node = end;

            end.Name = data != null ? data.name : EndNodeName;
            end.SetMass((data != null ? data.Mass : BareEndMass) + (hasLoad ? loadMass : 0f));
            end.SetShape(hasLoad ? loadShape : data != null ? data.Shape : default);
            end.SetMaterial(hasLoad ? loadMaterial : data != null ? data.Material : new RigMaterial(RigNode.LinePointGroundFriction));
        }

        void CreateBody(RigAttachment attachment, Vector3 direction)
        {
            var data = (BobberData)attachment.data;
            var connector = (ConnectorData)attachment.parent.data;
            float link = connector.LinkLength;
            attachment.body = new RigHingedBody(data.name, data.Mass, link + data.CenterOfMass, data.GetShape(link), data.Material, data.BendStiffness, data.BendDamping, connector.IsLinePassing);
            if (simulation.AttachHingedBody(attachment.parent.node, attachment.body))
                attachment.body.SetDirection(direction);
        }

        void ApplyBody(RigAttachment attachment)
        {
            if (attachment.body == null)
                return;

            var data = (BobberData)attachment.data;
            var connector = (ConnectorData)attachment.parent.data;
            float link = connector.LinkLength;
            attachment.body.Configure(data.Mass, link + data.CenterOfMass, data.GetShape(link), data.Material, data.BendStiffness, data.BendDamping, connector.IsLinePassing);
        }

        // parent 에 매달린 장비를 놓음 (없으면 그대로)
        static void ReleaseChild(RigAttachment parent)
        {
            RigAttachment child = parent.child;
            if (child == null)
                return;

            parent.child = null;
            child.parent = null;
            child.body = null;
            child.isAttached = false;
        }

        // 자리 계산 ------------------------------------------------------------

        // 위 이웃 장비(없으면 팁) 바로 아래 구간에 노드를 넣음. 손이 줄을 잡고 있으면 그 구간은 손 위쪽에서 끝나므로 늘 손 위에 들어감
        // 줄 길이는 늘리지 않음: 자리가 구간 밖이면 구간 끝에 두고 Slide 가 옮김. 구간이 노드를 넣을 수 없을 만큼 짧을 때만 하한의 2배로 늘림
        RigNode InsertNode(RigAttachment attachment, int index, float distance)
        {
            RigNode upper = index > 0 ? attachments[index - 1].node : tip;
            RigSpan span = null;
            for (int i = 0; i < simulation.Spans.Count; i++)
            {
                if (simulation.Spans[i].Upper == upper)
                    span = simulation.Spans[i];
            }
            if (span == null)
                return null;

            if (span.RestLength < RigSpan.MinLength * 2f)
                span.SetRestLength(RigSpan.MinLength * 2f + SlideTolerance);
            float upperLength = GetLengthBelow(simulation, upper) - GetWantedDistance(distance);
            return simulation.InsertNode(span, attachment.Name, BareEndMass, upperLength);
        }

        // index 장비를 바늘에서 need(m) 만큼 멀리 옮길 자리를 위 구간에 만듦: 위 구간에 자리가 모자라고 위 이웃이 미끄러지는 장비면
        // 모자란 만큼 그 장비를 줄을 따라 밀어 올림 (그 장비도 막히면 그 위 미끄러지는 장비부터). 도래를 올리면 그 위에 앉은 수중찌 · 찌가 함께 올라감
        void MakeRoom(int index, float need)
        {
            if (index <= 0 || (need > 0f) == false)
                return;

            RigAttachment upper = attachments[index - 1];
            RigSpan span = FindSpanBelow(upper.node);
            if (upper.IsSliding == false || span == null)
                return;

            float push = need - (span.RestLength - RigSpan.MinLength);
            // 찌멈춤을 넘어 밀지 않음 (매듭은 찌 구멍을 지나지 못함)
            RigAttachment stopper = FindStopperAbove(upper);
            if (stopper != null)
                push = Mathf.Min(push, GetCurrentDistance(stopper) - GetCurrentDistance(upper) - upper.node.HoleLength);
            if ((push > 0f) == false)
                return;

            MakeRoom(index - 1, push);
            simulation.ShiftLength(upper.node, -push);
        }

        // 찌멈춤을 옮기기 전: 거기 걸리는 미끄러지는 장비가 이 찌멈춤을 위 멈춤으로 기억하게 하고, 찌멈춤이 갈 수 있는 가장 가까운 거리(m)를 돌려줌
        // = 그 장비들 아래 첫 고정 장비(없으면 줄 끝) + 사이에 앉을 장비마다 줄 길이 하한. 걸리는 장비가 없으면 0
        // 고정 장비가 아직 올라가는 중이면 목표 거리를 봄. 그래도 지금 자리보다 깊게 밀어내지는 않음. top 걸리는 장비 가운데 가장 위 (없으면 -1)
        float HoldStopped(RigAttachment stopper, out int top)
        {
            top = -1;
            for (int i = 0; i < attachments.Count; i++)
            {
                if (attachments[i].IsSliding == false || FindStopperAbove(attachments[i]) != stopper)
                    continue;

                if (attachments[i].node != null)
                    attachments[i].node.stopMark = stopper.mark;
                if (top < 0)
                    top = i;
            }
            if (top < 0)
                return 0f;

            int below = top + 1;
            while (below < attachments.Count && attachments[below].IsSliding)
                below++;
            float lower = below < attachments.Count ? Mathf.Max(attachments[below].distance, GetCurrentDistance(attachments[below])) : 0f;
            return Mathf.Min(GetSeatedLength(top, below, lower, true), stopper.distance);
        }

        // top ~ below 앞까지 이어진 미끄러지는 장비가 below 장비(바늘에서 lower(m), 없으면 줄 끝) 위에 다 앉았을 때 top 장비 위 끝까지 줄 길이 (m)
        // = lower + 장비마다 줄 길이 하한 + 몸통 길이 (줄이 몸통을 지나는 찌는 위 구멍이 위 끝). 장비 아래에 찌멈춤이 있으면 거기부터
        // isWanted: 아래 찌멈춤을 지금 표시 자리(모은 자리) 대신 정한 거리로 봄
        float GetSeatedLength(int top, int below, float lower, bool isWanted = false)
        {
            float length = lower + (below < attachments.Count ? GetHoleLength(attachments[below]) : 0f);
            for (int i = below - 1; i >= top; i--)
                length = Mathf.Max(length + RigSpan.MinLength, GetLowStop(attachments[i], length, isWanted)) + GetHoleLength(attachments[i]);
            return length;
        }

        // 미끄러지는 장비의 아래 멈춤 거리 (m): 아래 장비 위 끝(lower)과 장비 사이의 찌멈춤 가운데 장비에 가장 가까운 것. 없으면 lower
        float GetLowStop(RigAttachment attachment, float lower, bool isWanted)
        {
            float current = GetCurrentDistance(attachment);
            RigLineMark lowMark = attachment.node?.lowMark;
            RigLineMark stopMark = attachment.node?.stopMark;
            for (int i = 0; i < stoppers.Count; i++)
            {
                RigLineMark mark = stoppers[i].mark;
                if (mark != null && mark == stopMark)
                    continue;

                float distance = GetCurrentDistance(stoppers[i]);
                bool isBelow = lowMark != null ? mark == lowMark : distance < current - StopperTolerance;
                if (isWanted)
                    distance = stoppers[i].distance;
                if (isBelow && distance > lower)
                    lower = distance;
            }
            return lower;
        }

        // 줄이 몸통을 지나는 찌를 매단 연결구면 몸통 안에 들어가는 줄 길이 (m), 아니면 0
        static float GetHoleLength(RigAttachment attachment)
        {
            return attachment.IsLinePassing && attachment.child != null && attachment.child.data is BobberData bobber ? bobber.Shape.Length : 0f;
        }

        // index 부터 이어진 미끄러지는 장비의 기억한 자리를 limit(m, 바늘에서) 안으로. 아래 장비는 줄 길이 하한만큼씩 더 아래
        void LimitSliding(int index, float limit)
        {
            for (int i = index; i < attachments.Count && attachments[i].IsSliding; i++)
            {
                attachments[i].distance = Mathf.Min(attachments[i].distance, limit);
                limit = attachments[i].distance - RigSpan.MinLength;
            }
        }

        // node 가 위 끝인 구간 (없으면 null)
        RigSpan FindSpanBelow(RigNode node)
        {
            if (node == null)
                return null;

            var spans = simulation.Spans;
            for (int i = 0; i < spans.Count; i++)
            {
                if (spans[i].Upper == node)
                    return spans[i];
            }
            return null;
        }

        // 바늘에서 distance(m) 보다 먼 찌멈춤 중 가장 가까운 것 (없으면 null). excluded 는 보지 않음
        RigAttachment FindStopper(float distance, RigLineMark excluded = null)
        {
            RigAttachment nearest = null;
            for (int i = 0; i < stoppers.Count; i++)
            {
                if (excluded != null && stoppers[i].mark == excluded)
                    continue;

                float current = GetCurrentDistance(stoppers[i]);
                if (current >= distance && (nearest == null || current < GetCurrentDistance(nearest)))
                    nearest = stoppers[i];
            }
            return nearest;
        }

        float GetWantedDistance(float distance)
        {
            if ((gatherLength > 0f) == false)
                return distance;
            float gathered = Mathf.Min(gatherLength, distance * gatherLength / Mathf.Max(gatherLength, GetFarthestSupportDistance()));
            return Mathf.Max(gathered, Mathf.Min(distance, MinGatherDistance));
        }

        // 가장 먼 고정 장비의 목표 거리 (m, 없으면 0). 미끄러지는 장비는 자리가 계속 바뀌므로 보지 않음
        float GetFarthestFixedDistance()
        {
            for (int i = 0; i < attachments.Count; i++)
            {
                if (attachments[i].IsSliding == false)
                    return attachments[i].distance;
            }
            return 0f;
        }

        // 모으는 비율의 기준: 고정 장비와 미끄러지는 장비가 앉는 아래 찌멈춤 가운데 가장 먼 것의 정한 거리 (m, 없으면 0)
        float GetFarthestSupportDistance()
        {
            float farthest = GetFarthestFixedDistance();
            for (int i = 0; i < attachments.Count; i++)
            {
                RigAttachment stopper = attachments[i].IsSliding ? FindLowStopper(attachments[i]) : null;
                if (stopper != null)
                    farthest = Mathf.Max(farthest, stopper.distance);
            }
            return farthest;
        }

        // 미끄러지는 장비의 아래 멈춤(RigNode.lowMark)인 찌멈춤 (없으면 null)
        RigAttachment FindLowStopper(RigAttachment attachment)
        {
            RigLineMark lowMark = attachment.node?.lowMark;
            for (int i = 0; i < stoppers.Count && lowMark != null; i++)
            {
                if (stoppers[i].mark == lowMark)
                    return stoppers[i];
            }
            return null;
        }

        // 찌멈춤을 모을 수 있는 가장 가까운 거리 (m): 그 아래 장비들이 모은 자리에 다 앉았을 때 위 끝 + 장비 하나 앉을 틈
        float GetGatherLimit(RigAttachment stopper)
        {
            float length = 0f;
            for (int i = attachments.Count - 1; i >= 0; i--)
            {
                RigAttachment attachment = attachments[i];
                if (attachment.IsSliding == false)
                {
                    if (attachment.distance >= stopper.distance)
                        break;
                    length = Mathf.Max(length, GetWantedDistance(attachment.distance)) + GetHoleLength(attachment);
                    continue;
                }

                RigAttachment lowStopper = FindLowStopper(attachment);
                if (lowStopper == stopper || GetCurrentDistance(attachment) > GetCurrentDistance(stopper) + StopperTolerance)
                    break;
                length += RigSpan.MinLength + GetHoleLength(attachment);
            }
            return length + RigSpan.MinLength;
        }

        // 위 · 아래 이웃 고정 장비의 목표 거리 사이로 자름 (사이 장비마다 줄 길이 하한만큼 떨어짐). 사이가 그보다 좁으면 가운데
        // 미끄러지는 이웃은 막지 않음: 사이에 들어갈 자리만 남기고, 고정 장비가 옮겨 갈 때 밀려남 (MakeRoom)
        float ClampDistance(int index, float distance)
        {
            int above = index - 1;
            while (above >= 0 && attachments[above].IsSliding)
                above--;
            int below = index + 1;
            while (below < attachments.Count && attachments[below].IsSliding)
                below++;

            float upper = (above >= 0 ? attachments[above].distance : MaxItemDistance) - RigSpan.MinLength * (index - above);
            float lower = (below < attachments.Count ? attachments[below].distance : 0f) + RigSpan.MinLength * (below - index);
            return upper >= lower ? Mathf.Clamp(distance, lower, upper) : (upper + lower) * 0.5f;
        }

        // 중력 반대 방향: 새로 매단 찌의 처음 축 (중력 힘 모듈이 없으면 위)
        Vector3 GetUpDirection()
        {
            var forces = simulation.Forces;
            for (int i = 0; i < forces.Count; i++)
            {
                if (forces[i] is GravityForce gravity && gravity.Gravity.sqrMagnitude > 1e-6f)
                    return -gravity.Gravity.normalized;
            }
            return Vector3.up;
        }
    }
}
