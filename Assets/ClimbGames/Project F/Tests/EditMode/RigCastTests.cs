using NUnit.Framework;
using UnityEngine;

namespace ClimbGames.ProjectF.Tests
{
    // 낚시 동작에 쓰는 코어 기능 검증: 캐스팅 계획(CastPlanner)과 비행 중 보정(CastGuideForce), 줄 길이 옮기기·늘어남 풀기, 접촉 사건(RigContactTracker)
    // 평평한 환경(수면 0)에서 봄. 로드는 없이 팁을 고정한 채비.
    public class RigCastTests
    {
        private const float Gravity = 9.81f;
        private const float StepTime = 0.02f;           // FixedUpdate 50Hz
        private const float LineStiffness = 157f;       // 나일론 4kg 줄 (N)
        private const float LineDiameter = 0.00028f;    // 나일론 줄 굵기 (m)
        private const float LineDensity = 1140f;        // 나일론 밀도 (kg/m³)
        private const float LeadDensity = 11340f;       // 납 밀도 (kg/m³)
        private const float SteelDensity = 7850f;       // 강철 밀도 (kg/m³)
        private const float SpoolFriction = 0.002f;     // 프리스풀 마찰 (N)
        private const float TipHeight = 2f;             // 팁 높이 (m)
        private const float TipLength = 0.25f;          // 팁 ~ 첫 장비 줄 길이 (m, 오버헤드 대기)

        private static readonly Vector3 Down = Vector3.down * Gravity;

        static RigSimulation CreateSimulation(IFishingEnvironment environment)
        {
            var simulation = new RigSimulation { Environment = environment };
            simulation.AddForce(new GravityForce(Down));
            simulation.AddForce(new BuoyancyForce(Down));
            simulation.AddForce(new BodyDragForce());
            simulation.AddForce(new LineLoadForce(Down));
            simulation.AddForce(new CastGuideForce(Down));
            return simulation;
        }

        static CastGuideForce GetGuide(RigSimulation simulation)
        {
            for (int i = 0; i < simulation.Forces.Count; i++)
            {
                if (simulation.Forces[i] is CastGuideForce guide)
                    return guide;
            }
            return null;
        }

        static FlatEnvironment CreateWater(float groundHeight = -3f)
        {
            var environment = new FlatEnvironment();
            environment.SetWater(0f);
            environment.SetGround(groundHeight);
            return environment;
        }

        // 찌 8g, 부력 12g, 지름 2cm, 높이 3cm (노드는 몸통 아래 끝)
        static RigShape CreateBobberBody()
        {
            return RigShape.Point(0.02f, 0.00002f, 0.03f, 0.015f);
        }

        static RigSpan AddLine(RigSimulation simulation, RigNode upper, RigNode lower, float length)
        {
            RigSpan span = simulation.AddSpan(upper, lower, length, LineStiffness, 1f);
            span.SetLineBody(LineDiameter, LineDensity);
            return span;
        }

        // 팁에 매달린 채비 (릴은 팁 쪽 구간, 잠금). 찌 채비: 팁 – 찌(8g) – 0.5m – 봉돌(2g) – 0.3m – 바늘. 봉돌 채비: 팁 – 봉돌(10g) – 0.3m – 바늘
        static RigSimulation CreateRig(bool hasBobber)
        {
            var simulation = CreateSimulation(CreateWater());
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.up * TipHeight, true);
            RigNode upper = tip;
            float depth = TipLength;

            if (hasBobber)
            {
                RigNode bobber = simulation.AddNode("bobber", 0.008f, Vector3.up * (TipHeight - depth));
                bobber.SetShape(CreateBobberBody());
                AddLine(simulation, upper, bobber, TipLength);
                upper = bobber;
                depth += 0.5f;
            }

            float sinkerMass = hasBobber ? 0.002f : 0.01f;
            RigNode sinker = simulation.AddNode("sinker", sinkerMass, Vector3.up * (TipHeight - depth));
            sinker.SetShape(RigShape.Sphere(sinkerMass, LeadDensity));
            sinker.SetMaterial(new RigMaterial(0.5f));
            AddLine(simulation, upper, sinker, hasBobber ? 0.5f : TipLength);

            RigNode hook = simulation.AddNode("hook", 0.00005f, Vector3.up * (TipHeight - depth - 0.3f));
            hook.SetShape(RigShape.Sphere(0.00005f, SteelDensity));
            hook.SetMaterial(new RigMaterial(0.5f));
            AddLine(simulation, sinker, hook, 0.3f);

            ReelModel reel = simulation.AttachReel(simulation.Spans[0]);
            reel.Mode = ReelMode.Locked;
            return simulation;
        }

        static void Run(RigSimulation simulation, float duration)
        {
            int steps = Mathf.RoundToInt(duration / StepTime);
            for (int i = 0; i < steps; i++)
                simulation.Step(StepTime);
        }

        static void AssertFinite(RigSimulation simulation)
        {
            for (int i = 0; i < simulation.Nodes.Count; i++)
            {
                RigNode node = simulation.Nodes[i];
                Assert.IsTrue(node.Position.IsFinite(), $"{node.Name} 위치가 유한하지 않음: {node.Position}");
                Assert.IsTrue(node.Velocity.IsFinite(), $"{node.Name} 속도가 유한하지 않음: {node.Velocity}");
            }
        }

        // 던져지는 노드의 질량 중심 (던지는 거리를 재는 기준)
        static Vector3 GetOrigin(RigSimulation simulation)
        {
            Vector3 sum = Vector3.zero;
            float mass = 0f;
            for (int i = 0; i < simulation.Nodes.Count; i++)
            {
                RigNode node = simulation.Nodes[i];
                if (node.IsKinematic)
                    continue;

                sum += node.Position * node.Mass;
                mass += node.Mass;
            }
            return sum / mass;
        }

        // 1. 공식 속도로 던지고 비행 중 보정을 켜면 목표 거리의 10% 안에 착수하고, 줄 길이가 상한을, 보정이 가속도 상한을 넘지 않음
        [Test]
        public void Cast_LandsNearTarget([Values(true, false)] bool hasBobber, [Values(0, 1, 2, 3)] int index, [Values(false, true)] bool hasLinePoints)
        {
            float[] distances = { 5f, 10f, 20f, 3f };
            float[] angles = { 40f, 40f, 40f, 20f };
            RigSimulation simulation = CreateRig(hasBobber);
            Settle(simulation, hasLinePoints);
            AssertLandsNearTarget(simulation, distances[index], angles[index], 0f);
        }

        // 놓은 뒤 팁을 앞으로 2m 휘둘러도 목표에 떨어짐 (던지기 애니메이션이 로드를 마저 휘두름)
        [Test]
        public void Cast_TipKeepsMoving_LandsNearTarget([Values(true, false)] bool hasBobber)
        {
            RigSimulation simulation = CreateRig(hasBobber);
            Settle(simulation, true);
            AssertLandsNearTarget(simulation, 10f, 40f, 2f);
        }

        // 피칭 자세처럼 뒤로 누운 채비를 놓아도 목표에 떨어짐 (먼저 닿는 봉돌 쪽을 맞춤: 질량 중심을 맞추면 빗나감)
        [Test]
        public void Cast_TiltedRig_LandsNearTarget()
        {
            RigSimulation simulation = CreateRig(true);
            Settle(simulation, true);
            Vector3 top = simulation.Nodes[0].Position;
            Vector3 direction = new Vector3(-0.8f, -0.6f, 0f);
            for (int i = 1; i < simulation.Nodes.Count; i++)
                simulation.Teleport(simulation.Nodes[i], top + direction * (top.y - simulation.Nodes[i].Position.y), Vector3.zero);
            AssertLandsNearTarget(simulation, 3f, 20f, 0f, 0.05f);
        }

        // 옆바람이 불어도 목표에 떨어짐
        [Test]
        public void Cast_SideWind_LandsNearTarget([Values(true, false)] bool hasBobber)
        {
            RigSimulation simulation = CreateRig(hasBobber);
            ((FlatEnvironment)simulation.Environment).Wind = new Vector3(0f, 0f, 5f);
            Settle(simulation, true);
            AssertLandsNearTarget(simulation, 10f, 40f, 0f);
        }

        // 보정을 끄면 줄을 끌고 가느라 짧게 떨어짐 (보정이 하는 일)
        [Test]
        public void Cast_WithoutGuide_LandsShort()
        {
            RigSimulation simulation = CreateRig(true);
            simulation.LinePoints.Enabled = true;
            Run(simulation, 3f);
            CastPlanner.Prepare(simulation, SpoolFriction);
            Vector3 origin = GetOrigin(simulation);
            Assert.IsTrue(CastPlanner.TryPlan(simulation, new Vector3(origin.x + 20f, 0f, origin.z), 40f, out CastPlan plan), "계획");
            CastPlanner.Launch(simulation, plan.velocity);
            Assert.IsTrue(RunUntilContact(simulation, 5f, out Vector3 landing), "착수");
            Assert.Less((landing - origin).Flatten().magnitude, 18f, "착수 거리 (m)");
        }

        // 보정은 꺼져 있거나 시간이 다 되면 힘이 없고, 나쁜 값으로는 켜지지 않으며, 복제본이 똑같이 남
        [Test]
        public void Guide_StopsAndClones()
        {
            RigSimulation simulation = CreateRig(true);
            CastGuideForce guide = GetGuide(simulation);
            Assert.IsFalse(guide.Activate(new Vector3(float.NaN, 0f, 0f), 1f), "NaN 목표");
            Assert.IsFalse(guide.Activate(Vector3.right, 0f), "비행 시간 0");
            Assert.IsFalse(guide.Activate(Vector3.right, float.NaN), "비행 시간 NaN");
            Assert.IsFalse(guide.IsActive);

            CastPlanner.Prepare(simulation, SpoolFriction);
            Assert.IsTrue(guide.Activate(new Vector3(8f, 0f, 0f), 1f));
            CastPlanner.Launch(simulation, new Vector3(5f, 4f, 0f));
            Run(simulation, 0.2f);
            Assert.Greater(guide.Acceleration.magnitude, 0f, "보정 가속도");

            RigSimulation clone = simulation.Clone();
            Assert.AreNotSame(guide, GetGuide(clone), "복제본은 따로 가진 모듈");
            Run(simulation, 0.3f);
            Run(clone, 0.3f);
            Assert.AreEqual(0f, Vector3.Distance(simulation.EndNode.Position, clone.EndNode.Position), 1e-5f, "바늘 위치");

            GetGuide(clone).Deactivate();
            Assert.IsTrue(guide.IsActive, "복제본을 꺼도 원본은 그대로");
            Run(simulation, 0.6f);
            Assert.IsFalse(guide.IsActive, "시간이 다 되면 꺼짐");
            Assert.AreEqual(Vector3.zero, guide.Acceleration, "꺼진 뒤 가속도");
            Assert.LessOrEqual(guide.PeakAcceleration, CastGuideForce.MaxAcceleration * 1.0001f, "가속도 상한 (m/s²)");
        }

        static void Settle(RigSimulation simulation, bool hasLinePoints)
        {
            simulation.LinePoints.Enabled = hasLinePoints;
            Run(simulation, 3f);
        }

        static bool RunUntilContact(RigSimulation simulation, float duration, out Vector3 landing)
        {
            var tracker = new RigContactTracker();
            tracker.Arm(simulation);
            landing = Vector3.zero;
            int steps = Mathf.RoundToInt(duration / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                tracker.Update(simulation);
                for (int k = 0; k < tracker.Contacts.Count; k++)
                {
                    if (tracker.Contacts[k].Kind == RigContactKind.LeftWater)
                        continue;
                    landing = tracker.Contacts[k].Position;
                    return true;
                }
            }
            return false;
        }

        // tipTravel: 놓은 뒤 0.3초 동안 팁이 앞으로 가는 거리 (m)
        static void AssertLandsNearTarget(RigSimulation simulation, float distance, float angle, float tipTravel, float tolerance = 0.1f)
        {
            CastPlanner.Prepare(simulation, SpoolFriction);
            Vector3 origin = GetOrigin(simulation);
            Vector3 target = new Vector3(origin.x + distance, 0f, origin.z);

            bool isPlanned = CastPlanner.TryPlan(simulation, target, angle, out CastPlan plan);

            Assert.IsTrue(isPlanned, "계획 성공");
            Assert.Less(plan.velocity.magnitude, CastPlanner.MaxSpeed + 0.01f, "출발 속력 (m/s)");

            float maxLength = plan.lineLength * 1.2f;
            simulation.Reel.SetMaxLength(maxLength);
            CastPlanner.Launch(simulation, plan.velocity);
            CastGuideForce guide = GetGuide(simulation);
            Assert.IsTrue(guide.Activate(target, plan.flightTime), "보정 켜기");
            RigNode tip = simulation.Nodes[0];
            Vector3 tipStart = tip.Position;

            var tracker = new RigContactTracker();
            tracker.Arm(simulation);

            bool hasLanded = false;
            Vector3 landing = Vector3.zero;
            float longest = 0f;
            int steps = Mathf.RoundToInt((plan.flightTime + 2f) / StepTime);
            for (int i = 0; i < steps; i++)
            {
                if (tipTravel > 0f)
                    simulation.SetKinematicTarget(tip, tipStart + Vector3.right * (tipTravel * Mathf.Min(1f, (i + 1) * StepTime / 0.3f)));
                simulation.Step(StepTime);
                tracker.Update(simulation);
                longest = Mathf.Max(longest, simulation.TotalLength);

                for (int k = 0; k < tracker.Contacts.Count && hasLanded == false; k++)
                {
                    if (tracker.Contacts[k].Kind == RigContactKind.LeftWater)
                        continue;

                    hasLanded = true;
                    landing = tracker.Contacts[k].Position;
                    guide.Deactivate();
                }
            }

            AssertFinite(simulation);
            Assert.IsTrue(hasLanded, "착수");
            Assert.AreEqual(0f, (landing - target).Flatten().magnitude, distance * tolerance, "착수 지점 ~ 목표 (m)");
            Assert.LessOrEqual(guide.PeakAcceleration, CastGuideForce.MaxAcceleration * 1.0001f, "보정 가속도 상한 (m/s²)");
            Assert.AreEqual(0, simulation.InvalidCount, "되돌림");
            Assert.LessOrEqual(longest, maxLength + 0.001f, "풀린 줄 길이 (m)");
        }

        // 2. 던질 수 없는 입력은 실패를 돌려주고 시뮬레이션을 바꾸지 않음
        [Test]
        public void Cast_InvalidInput_FailsWithoutChange()
        {
            RigSimulation simulation = CreateRig(true);
            Run(simulation, 3f);

            var positions = new Vector3[simulation.Nodes.Count];
            var velocities = new Vector3[simulation.Nodes.Count];
            var lengths = new float[simulation.Spans.Count];
            for (int i = 0; i < positions.Length; i++)
            {
                positions[i] = simulation.Nodes[i].Position;
                velocities[i] = simulation.Nodes[i].Velocity;
            }
            for (int i = 0; i < lengths.Length; i++)
                lengths[i] = simulation.Spans[i].RestLength;
            float time = simulation.Time;

            Vector3 origin = GetOrigin(simulation);

            // 40° 로는 닿을 수 없는 높이
            Assert.IsFalse(CastPlanner.TryPlan(simulation, new Vector3(1f, 50f, 0f), 40f, out CastPlan plan), "닿을 수 없는 높이");
            Assert.IsFalse(plan.isValid);
            // 속력 상한으로도 닿지 않는 거리
            Assert.IsFalse(CastPlanner.TryPlan(simulation, new Vector3(2000f, 0f, 0f), 40f, out plan), "닿을 수 없는 거리");
            Assert.IsFalse(plan.isValid);
            // 유한하지 않은 입력
            Assert.IsFalse(CastPlanner.TryPlan(simulation, new Vector3(float.NaN, 0f, 0f), 40f, out plan), "NaN 목표");
            Assert.IsFalse(CastPlanner.TryPlan(simulation, new Vector3(float.PositiveInfinity, 0f, 0f), 40f, out plan), "무한대 목표");
            Assert.IsFalse(CastPlanner.TryPlan(simulation, new Vector3(10f, 0f, 0f), float.NaN, out plan), "NaN 각도");
            // 거리 0 (바로 아래)
            Assert.IsFalse(CastPlanner.TryPlan(simulation, new Vector3(origin.x, 0f, origin.z), 40f, out plan), "거리 0");
            Assert.IsFalse(CastPlanner.TryPlan(null, new Vector3(10f, 0f, 0f), 40f, out plan), "시뮬레이션 없음");

            for (int i = 0; i < positions.Length; i++)
            {
                Assert.AreEqual(positions[i], simulation.Nodes[i].Position, $"노드 {i} 위치");
                Assert.AreEqual(velocities[i], simulation.Nodes[i].Velocity, $"노드 {i} 속도");
            }
            for (int i = 0; i < lengths.Length; i++)
                Assert.AreEqual(lengths[i], simulation.Spans[i].RestLength, $"구간 {i} 줄 길이");
            Assert.AreEqual(time, simulation.Time, "시간");
            Assert.AreEqual(ReelMode.Locked, simulation.Reel.Mode, "릴 모드");
        }

        // 3. 줄 길이 옮기기: 합과 노드 위치는 그대로, 최소 길이에서 멈춤
        [Test]
        public void ShiftLength_KeepsTotalAndStopsAtMinimum()
        {
            RigSimulation simulation = CreateRig(true);
            RigNode bobber = simulation.Nodes[1];
            RigNode hook = simulation.Nodes[3];
            float total = simulation.TotalLength;
            Vector3 position = bobber.Position;

            Assert.AreEqual(0.1f, simulation.ShiftLength(bobber, 0.1f), 1e-6f, "옮긴 양 (m)");
            Assert.AreEqual(TipLength + 0.1f, simulation.Spans[0].RestLength, 1e-6f, "위 구간 (m)");
            Assert.AreEqual(0.4f, simulation.Spans[1].RestLength, 1e-6f, "아래 구간 (m)");
            Assert.AreEqual(total, simulation.TotalLength, 1e-6f, "줄 길이 합 (m)");
            Assert.AreEqual(position, bobber.Position, "노드 위치");

            // 아래 구간이 최소 길이에 닿으면 멈춤
            float moved = simulation.ShiftLength(bobber, 5f);
            Assert.AreEqual(0.4f - RigSpan.MinLength, moved, 1e-6f, "최소 길이까지 옮긴 양 (m)");
            Assert.AreEqual(RigSpan.MinLength, simulation.Spans[1].RestLength, 1e-6f, "아래 구간 최소 길이 (m)");
            Assert.AreEqual(total, simulation.TotalLength, 1e-5f, "줄 길이 합 (m)");

            // 반대쪽도 같음
            moved = simulation.ShiftLength(bobber, -5f);
            Assert.AreEqual(RigSpan.MinLength, simulation.Spans[0].RestLength, 1e-6f, "위 구간 최소 길이 (m)");
            Assert.AreEqual(total, simulation.TotalLength, 1e-5f, "줄 길이 합 (m)");
            Assert.Less(moved, 0f, "반대로 옮긴 양 (m)");

            // 끝 노드(구간이 한쪽뿐), 유한하지 않은 양, 없는 노드는 옮기지 않음
            Assert.AreEqual(0f, simulation.ShiftLength(hook, 0.1f), "끝 노드");
            Assert.AreEqual(0f, simulation.ShiftLength(bobber, float.NaN), "NaN");
            Assert.AreEqual(0f, simulation.ShiftLength(null, 0.1f), "null");
            Assert.AreEqual(total, simulation.TotalLength, 1e-5f, "줄 길이 합 (m)");

            Run(simulation, 1f);
            AssertFinite(simulation);
        }

        // 노드를 줄을 따라 옮기기(SlideNode): 줄 길이 합 그대로, 노드가 줄 위에서 옮긴 만큼 이동, 속도 그대로,
        // 팽팽한 줄에서 2 m/s 로 옮기는 동안 양쪽 구간이 느슨해지지 않음
        [Test]
        public void SlideNode_MovesNodeAlongLineWithoutSlack()
        {
            // 고정한 두 끝(팁, 손) 사이 1m 에 조금 당겨 놓은 줄, 가운데에 찌 12g. 중력 없음.
            var simulation = new RigSimulation();
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            RigNode bobber = simulation.AddNode("bobber", 0.012f, new Vector3(0.6f, 0f, 0f));
            RigNode hand = simulation.AddNode("hand", 1f, new Vector3(1f, 0f, 0f), true);
            RigSpan above = simulation.AddSpan(tip, bobber, 0.597f, LineStiffness, 1f);
            RigSpan below = simulation.AddSpan(bobber, hand, 0.398f, LineStiffness, 1f);
            Run(simulation, 1f);
            float total = simulation.TotalLength;

            // 한 번: 바늘 쪽으로 0.1m
            Vector3 velocity = new Vector3(0f, 0.05f, 0f);
            simulation.SetVelocity(bobber, velocity);
            Vector3 position = bobber.Position;
            float strain = Vector3.Distance(bobber.Position, hand.Position) / below.RestLength;
            Assert.AreEqual(0.1f, simulation.SlideNode(bobber, 0.1f), 1e-6f, "옮긴 양 (m)");
            Assert.AreEqual(total, simulation.TotalLength, 1e-6f, "줄 길이 합 (m)");
            Assert.AreEqual(0.1f * strain, bobber.Position.x - position.x, 1e-4f, "노드가 줄을 따라 옮겨진 거리 (m)");
            Assert.AreEqual(0f, bobber.Position.y - position.y, 1e-5f, "줄 밖으로 벗어나지 않음");
            Assert.AreEqual(velocity.y, bobber.Velocity.y, 1e-5f, "속도 그대로");
            Assert.AreEqual(0f, bobber.Velocity.x, 1e-5f, "옮긴 거리가 속도로 바뀌지 않음");
            Assert.GreaterOrEqual(Vector3.Distance(tip.Position, bobber.Position) / above.RestLength, 0.999f, "위 구간이 느슨해지지 않음");
            Assert.GreaterOrEqual(Vector3.Distance(bobber.Position, hand.Position) / below.RestLength, 0.999f, "아래 구간이 느슨해지지 않음");

            // 2 m/s 로 팁 쪽 0.4m, 다시 바늘 쪽 0.4m: 옮기는 동안과 멈춘 뒤에도 느슨해지지 않음
            simulation.SetVelocity(bobber, Vector3.zero);
            Run(simulation, 1f);
            foreach (float direction in new[] { -1f, 1f })
            {
                float left = 0.4f;
                for (int i = 0; i < 40; i++)
                {
                    if (left > 1e-5f)
                        left -= Mathf.Abs(simulation.SlideNode(bobber, direction * Mathf.Min(2f * StepTime, left)));
                    simulation.Step(StepTime);

                    Assert.GreaterOrEqual(Vector3.Distance(tip.Position, bobber.Position) / above.RestLength, 0.995f, $"위 구간 팽팽함 (방향 {direction}, 스텝 {i})");
                    Assert.GreaterOrEqual(Vector3.Distance(bobber.Position, hand.Position) / below.RestLength, 0.995f, $"아래 구간 팽팽함 (방향 {direction}, 스텝 {i})");
                }
                Assert.AreEqual(0f, left, 1e-4f, "다 옮김");
                Assert.AreEqual(total, simulation.TotalLength, 1e-5f, "줄 길이 합 (m)");
            }
            AssertFinite(simulation);

            // 최소 길이에서 멈춤
            float moved = simulation.SlideNode(bobber, 5f);
            Assert.AreEqual(RigSpan.MinLength, below.RestLength, 1e-6f, "아래 구간 최소 길이 (m)");
            Assert.Greater(moved, 0f, "최소 길이까지 옮긴 양 (m)");
            Assert.LessOrEqual(bobber.Position.x, hand.Position.x, "노드가 아래 노드를 지나치지 않음");
            Assert.AreEqual(total, simulation.TotalLength, 1e-5f, "줄 길이 합 (m)");

            // 끝 노드, 유한하지 않은 양, 없는 노드는 옮기지 않음
            position = bobber.Position;
            Assert.AreEqual(0f, simulation.SlideNode(hand, 0.1f), "끝 노드");
            Assert.AreEqual(0f, simulation.SlideNode(bobber, float.NaN), "NaN");
            Assert.AreEqual(0f, simulation.SlideNode(bobber, 0f), "0");
            Assert.AreEqual(0f, simulation.SlideNode(null, 0.1f), "null");
            Assert.AreEqual(position, bobber.Position, "노드 위치");
            Run(simulation, 1f);
            AssertFinite(simulation);
        }

        // 4. 늘어남 풀기: 늘어난 구간의 장력이 없어지고 다음 스텝에 노드가 튀지 않음
        [Test]
        public void RelaxStretch_RemovesTensionWithoutKick()
        {
            // 2m 줄에 50g 을 2.2m 아래에 놓음: 풀지 않으면 15.7N 이 노드를 당김 (한 스텝에 6 m/s)
            var simulation = CreateSimulation(new FlatEnvironment());
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            RigNode weight = simulation.AddNode("weight", 0.05f, Vector3.down * 2.2f);
            RigSpan span = AddLine(simulation, tip, weight, 2f);

            float relaxed = simulation.RelaxStretch(tip);
            Assert.AreEqual(0.2f, relaxed, 1e-5f, "늘린 길이 (m)");
            Assert.AreEqual(2.2f, span.RestLength, 1e-5f, "줄 길이 (m)");
            Assert.AreEqual(0f, span.Stretch, 1e-5f, "늘어남 (m)");

            // 이미 푼 구간은 그대로
            Assert.AreEqual(0f, simulation.RelaxStretch(tip), 1e-5f, "두 번째 풀기 (m)");

            simulation.Step(StepTime);
            AssertFinite(simulation);
            Assert.Less(weight.Velocity.magnitude, Gravity * StepTime * 1.5f, "다음 스텝의 노드 속력 (m/s)");
            Assert.Less(span.Tension, 1f, "다음 스텝의 장력 (N)");

            // 범위: upper ~ lower 사이 구간만
            RigSimulation rig = CreateRig(true);
            RigNode bobber = rig.Nodes[1];
            RigNode sinker = rig.Nodes[2];
            rig.Teleport(sinker, sinker.Position + Vector3.down * 0.1f);
            rig.Teleport(rig.Nodes[3], rig.Nodes[3].Position + Vector3.down * 0.2f);
            Assert.AreEqual(0.1f, rig.RelaxStretch(bobber, sinker), 1e-5f, "찌 ~ 봉돌만 푼 길이 (m)");
            Assert.AreEqual(0.6f, rig.Spans[1].RestLength, 1e-5f, "찌 ~ 봉돌 줄 길이 (m)");
            Assert.AreEqual(0.3f, rig.Spans[2].RestLength, 1e-5f, "봉돌 ~ 바늘 줄 길이 (m)");
        }

        static void Count(RigContactTracker tracker, ref int entered, ref int grounded, ref int left)
        {
            for (int i = 0; i < tracker.Contacts.Count; i++)
            {
                switch (tracker.Contacts[i].Kind)
                {
                    case RigContactKind.EnteredWater: entered++; break;
                    case RigContactKind.Grounded: grounded++; break;
                    default: left++; break;
                }
            }
        }

        // 5. 물에 들어감·물에서 나옴: 한 번씩만 (수면에서 출렁여도 되풀이되지 않음)
        [Test]
        public void Contact_WaterEnterAndLeave_FireOnce()
        {
            var simulation = CreateSimulation(CreateWater());
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.up, true);
            RigNode bobber = simulation.AddNode("bobber", 0.008f, Vector3.up * 0.5f);
            bobber.SetShape(CreateBobberBody());
            AddLine(simulation, tip, bobber, 1.5f);

            var tracker = new RigContactTracker { LiftHeight = 0.25f };
            tracker.Sync(simulation);

            int entered = 0, grounded = 0, left = 0;
            for (int i = 0; i < 150; i++)
            {
                simulation.Step(StepTime);
                tracker.Update(simulation);
                Count(tracker, ref entered, ref grounded, ref left);
            }
            Assert.AreEqual(1, entered, "물에 들어감");
            Assert.AreEqual(0, left, "물에서 나옴 (떠 있는 동안)");
            Assert.AreEqual(0, grounded, "땅에 닿음");
            Assert.IsTrue(tracker.IsWet(bobber), "젖은 상태");

            // 팁을 1초 동안 1.5m 올려 찌를 수면 위 1m 로 들어 올림
            for (int i = 0; i < 150; i++)
            {
                float height = Mathf.Lerp(1f, 2.5f, (i + 1) / 50f);
                simulation.SetKinematicTarget(tip, Vector3.up * height);
                simulation.Step(StepTime);
                tracker.Update(simulation);
                Count(tracker, ref entered, ref grounded, ref left);
            }
            AssertFinite(simulation);
            Assert.AreEqual(1, entered, "물에 들어감 (들어 올린 뒤)");
            Assert.AreEqual(1, left, "물에서 나옴");
            Assert.IsFalse(tracker.IsWet(bobber), "젖은 상태 (들어 올린 뒤)");
        }

        // 6. 땅에 닿음: 한 번만. 처음부터 땅에 있던 노드는 Arm 뒤 공중에 뜬 다음에만 판정
        [Test]
        public void Contact_Ground_FiresOnceAfterAirborne()
        {
            var environment = new FlatEnvironment();
            environment.SetGround(0f);
            var simulation = CreateSimulation(environment);
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.up * 2f, true);
            RigNode sinker = simulation.AddNode("sinker", 0.01f, Vector3.up * 1f);
            sinker.SetShape(RigShape.Sphere(0.01f, LeadDensity));
            sinker.SetMaterial(new RigMaterial(0.5f));
            AddLine(simulation, tip, sinker, 5f);

            var tracker = new RigContactTracker();
            tracker.Sync(simulation);

            int entered = 0, grounded = 0, left = 0;
            for (int i = 0; i < 100; i++)
            {
                simulation.Step(StepTime);
                tracker.Update(simulation);
                Count(tracker, ref entered, ref grounded, ref left);
            }
            Assert.AreEqual(1, grounded, "땅에 닿음 (떨어뜨림)");
            Assert.AreEqual(0, entered, "물에 들어감");
            Assert.IsTrue(sinker.IsOnGround, "땅 위에 있음");

            // 땅에 놓인 채로 Arm: 뜨기 전에는 사건 없음
            tracker.Arm(simulation);
            grounded = 0;
            for (int i = 0; i < 50; i++)
            {
                simulation.Step(StepTime);
                tracker.Update(simulation);
                Count(tracker, ref entered, ref grounded, ref left);
            }
            Assert.AreEqual(0, grounded, "땅에 닿음 (Arm 뒤 놓여 있는 동안)");

            // 위로 던지면 떴다가 내려와 한 번
            simulation.SetVelocity(sinker, new Vector3(1f, 3f, 0f));
            for (int i = 0; i < 100; i++)
            {
                simulation.Step(StepTime);
                tracker.Update(simulation);
                Count(tracker, ref entered, ref grounded, ref left);
            }
            AssertFinite(simulation);
            Assert.AreEqual(1, grounded, "땅에 닿음 (던진 뒤)");
        }
    }
}
