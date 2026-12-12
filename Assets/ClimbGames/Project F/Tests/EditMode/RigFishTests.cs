using NUnit.Framework;
using UnityEngine;

namespace ClimbGames.ProjectF.Tests
{
    // 줄 끝 노드에 붙은 물고기(FishThrustForce)와 입질 당김(EndPullForce) 검증
    // 값은 게임 기본값: 물고기 1kg (추진력 0.8배, 순항 1.5m/s), 나일론 4kg 줄, 드랙 = 줄 강도의 30%
    public class RigFishTests
    {
        private const float Gravity = 9.81f;
        private const float StepTime = 0.02f;           // FixedUpdate 50Hz
        private const float LineStiffness = 157f;       // 나일론 4kg 줄 (N)
        private const float LineDiameter = 0.00028f;    // 나일론 줄 굵기 (m)
        private const float LineDensity = 1140f;        // 나일론 밀도 (kg/m³)
        private const float BreakForce = 4f * Gravity;  // 줄 강도 (N)
        private const float DragForce = BreakForce * 0.3f;  // 드랙 기본값 (N)

        private const float FishMass = 1f;              // 몸무게 (kg)
        private const float AddedMassRatio = 0.2f;      // 함께 끌리는 물 (FishingPhysics.FishAddedMassRatio)
        private const float BaseThrust = 0.8f * FishMass * Gravity;     // 지속 최대 추진력 (N)
        private const float CruiseSpeed = 1.5f;         // 순항 속도 (m/s)
        private const float DragCoefficient = BaseThrust / (CruiseSpeed * CruiseSpeed);
        private const float ResponseTime = 0.3f;        // FishingPhysics.FishThrustResponse
        private const float BodyHeight = 0.16f;         // 몸 높이 (m)
        private const float SurfaceLimit = -0.08f;      // 입 높이 상한 (수면 0 에서 등 높이만큼 아래)
        private const float Floor = -5f;                // 바닥 (m)

        private static readonly Vector3 Down = Vector3.down * Gravity;
        private static readonly Vector3 Tip = new Vector3(0f, 1f, 0f);

        // 물고기 모양 (물과 같은 밀도, 노드가 몸 높이의 가운데) · 재질 (땅 마찰)
        static void SetFishBody(RigNode node, float mass, float groundFriction = 0.2f)
        {
            node.SetShape(RigShape.Point(0f, mass / 1000f, BodyHeight));
            node.SetMaterial(new RigMaterial(groundFriction));
        }

        // 수면 0 의 물에서, 고정된 팁(높이 1m)에 줄로 묶인 물고기 (줄은 팽팽한 길이)
        static RigSimulation CreateFish(Vector3 fishPosition, bool hasWater, out RigNode fish, out RigSpan span, out ReelModel reel, out FishThrustForce thrust)
        {
            var environment = new FlatEnvironment();
            if (hasWater)
                environment.SetWater(0f);

            var simulation = new RigSimulation { Environment = environment };
            simulation.AddForce(new GravityForce(Down));
            simulation.AddForce(new BuoyancyForce(Down));
            simulation.AddForce(new BodyDragForce());
            simulation.AddForce(new LineLoadForce(Down));
            thrust = new FishThrustForce();
            simulation.AddForce(thrust);

            float mass = FishMass * (1f + AddedMassRatio);
            RigNode tip = simulation.AddNode("tip", 1f, Tip, true);
            fish = simulation.AddNode("fish", mass, fishPosition);
            SetFishBody(fish, mass);
            span = simulation.AddSpan(tip, fish, Vector3.Distance(Tip, fishPosition), LineStiffness, 1f);
            span.SetLineBody(LineDiameter, LineDensity);
            reel = simulation.AttachReel(span);
            reel.Mode = ReelMode.Drag;
            reel.SetDrag(DragForce);
            return simulation;
        }

        static FishThrustInput CreateInput(Vector3 direction, float speedRatio, float thrustRatio, float tailBeatRatio)
        {
            return new FishThrustInput()
            {
                direction = direction,
                speed = speedRatio * CruiseSpeed,
                maxThrust = thrustRatio * BaseThrust,
                turnSpeed = 180f,
                dragCoefficient = DragCoefficient,
                responseTime = ResponseTime,
                tailBeatRatio = tailBeatRatio,
                tailBeatFrequency = 4f,
                surfaceLimit = SurfaceLimit,
                floor = Floor,
                bodyHeight = BodyHeight,
            };
        }

        static void AssertFinite(RigSimulation simulation)
        {
            for (int i = 0; i < simulation.Nodes.Count; i++)
            {
                RigNode node = simulation.Nodes[i];
                Assert.IsTrue(node.Position.IsFinite(), $"{node.Name} 위치가 유한하지 않음: {node.Position}");
                Assert.IsTrue(node.Velocity.IsFinite(), $"{node.Name} 속도가 유한하지 않음: {node.Velocity}");
            }
            Assert.AreEqual(0, simulation.InvalidCount, "유한하지 않은 위치를 되돌린 횟수");
        }

        // duration 동안 돌리고 구간 장력의 스텝 안 최대값(N) 중 가장 큰 값을 줌
        static float RunPeak(RigSimulation simulation, float duration)
        {
            float peak = 0f;
            int steps = Mathf.RoundToInt(duration / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                for (int s = 0; s < simulation.Spans.Count; s++)
                    peak = Mathf.Max(peak, simulation.Spans[s].TensionPeak);
            }
            return peak;
        }

        // 1. 추진력 상한이 드랙보다 크면 줄이 풀리고, 장력은 드랙 값 근처에서 멈춤
        [Test]
        public void Thrust_AboveDrag_LineReleases()
        {
            RigSimulation simulation = CreateFish(new Vector3(10f, -2f, 0f), true, out RigNode fish, out _, out ReelModel reel, out FishThrustForce thrust);
            thrust.Activate(Vector3.right);
            thrust.SetInput(CreateInput(Vector3.right, 1.6f, 2.5f, 0f));    // Run_Fast: 추진력 상한 19.6N > 드랙 11.8N
            float startLength = reel.LineLength;

            float peak = RunPeak(simulation, 5f);

            AssertFinite(simulation);
            Assert.Greater(reel.LineLength - startLength, 1f, "풀린 줄 길이 (m)");
            Assert.Greater(fish.Position.x, 11f, "물고기가 멀어짐 (m)");
            Assert.LessOrEqual(peak, DragForce * 1.1f, "장력 최대는 드랙 값 근처 (N)");
            Debug.Log($"[RigFish] 드랙보다 센 추진: 풀린 길이 {reel.LineLength - startLength:F2}m, 장력 최대 {peak:F2}N (드랙 {DragForce:F2}N)");
        }

        // 2. 추진력 상한이 드랙보다 작으면 줄이 풀리지 않고, 감으면 감는 속도로 끌려옴
        [Test]
        public void Thrust_BelowDrag_RetrieveBringsFishIn()
        {
            const float retrieveSpeed = 0.5f;
            const float duration = 4f;

            RigSimulation simulation = CreateFish(new Vector3(10f, -2f, 0f), true, out RigNode fish, out RigSpan span, out ReelModel reel, out FishThrustForce thrust);
            thrust.Activate(Vector3.right);
            thrust.SetInput(CreateInput(Vector3.right, 1f, 1f, 0f));        // Run: 추진력 상한 7.8N < 드랙 11.8N

            // 감지 않으면 줄 길이 그대로, 장력 = 추진력
            float startLength = reel.LineLength;
            RunPeak(simulation, 3f);
            Assert.AreEqual(startLength, reel.LineLength, 1e-4f, "붙잡고만 있으면 줄이 풀리지 않음 (m)");
            Assert.AreEqual(BaseThrust, span.Tension, BaseThrust * 0.1f, "붙잡힌 물고기의 줄 장력 = 추진력 (N)");

            reel.SetRetrieveSpeed(retrieveSpeed);
            float startX = fish.Position.x;
            float peak = RunPeak(simulation, duration);

            AssertFinite(simulation);
            float retrieved = startLength - reel.LineLength;
            Assert.AreEqual(retrieveSpeed * duration, retrieved, retrieveSpeed * duration * 0.1f, "감긴 줄 길이 (m)");
            Assert.Less(fish.Position.x, startX - retrieveSpeed * duration * 0.7f, "물고기가 끌려옴 (m)");
            Assert.Less(peak, DragForce, "장력 최대는 드랙 값 아래 (N)");
            Debug.Log($"[RigFish] 드랙보다 약한 추진: {duration}초에 {retrieved:F2}m 감김, 장력 최대 {peak:F2}N (추진력 {BaseThrust:F2}N, 드랙 {DragForce:F2}N)");
        }

        // 3. 패턴 클립 값으로 30초: 3초마다 방향을 120° 바꿈. 유한하지 않은 값 0, 장력 최대가 줄 강도의 2배 이하.
        [TestCase("Run", 1f, 1f, 0.15f, 0f)]
        [TestCase("Run_Fast", 1.6f, 2.5f, 0.195f, 0f)]
        [TestCase("Dive", 0.6f, 1.3f, 0.12f, 45f)]
        [TestCase("Rest", 0.2f, 0.15f, 0.075f, 0f)]
        public void Pattern_ThirtySeconds_StaysFiniteAndBelowLimit(string clip, float speedRatio, float thrustRatio, float tailBeatRatio, float pitchAngle)
        {
            const float duration = 30f;
            const float turnInterval = 3f;

            RigSimulation simulation = CreateFish(new Vector3(10f, -2f, 0f), true, out RigNode fish, out _, out ReelModel reel, out FishThrustForce thrust);
            thrust.Activate(Vector3.right, 0.37f);
            float startLength = reel.LineLength;

            float peak = 0f;
            float pitch = pitchAngle * Mathf.Deg2Rad;
            int turns = Mathf.RoundToInt(duration / turnInterval);
            for (int i = 0; i < turns; i++)
            {
                Vector3 heading = Quaternion.AngleAxis(120f * i, Vector3.up) * Vector3.right;
                thrust.SetInput(CreateInput(heading * Mathf.Cos(pitch) + Vector3.down * Mathf.Sin(pitch), speedRatio, thrustRatio, tailBeatRatio));
                peak = Mathf.Max(peak, RunPeak(simulation, turnInterval));
            }

            AssertFinite(simulation);
            Assert.GreaterOrEqual(fish.Position.y, Floor - BodyHeight, "바닥 아래로 스스로 내려가지 않음 (m)");
            Assert.LessOrEqual(fish.Position.y, 0f, "스스로 수면 위로 나오지 않음 (m)");
            Debug.Log($"[RigFish] 패턴 {clip} 30초: 장력 최대 {peak:F2}N (줄 강도 {BreakForce:F2}N, 드랙 {DragForce:F2}N), 풀린 길이 {reel.LineLength - startLength:F2}m, 끝 위치 {fish.Position}");
            Assert.LessOrEqual(peak, BreakForce * 2f, "장력 최대 (N)");
        }

        // 4. 퍼덕임: 땅 위, 릴 잠금, 팽팽한 줄에서 로드 반대쪽으로 튕김. 짧은 시간의 힘으로 준 것이 순간 속도로 넣은 것보다 장력이 크지 않음.
        [Test]
        public void Flop_TautLine_PeakNotAboveInstantVelocity()
        {
            Vector3 kick = new Vector3(3f, 1.2f, 0f);   // 속도 변화 (m/s)

            RigSimulation CreateStranded(out RigNode fish, out FishThrustForce thrust)
            {
                var environment = new FlatEnvironment();
                environment.SetGround(0f);
                var simulation = new RigSimulation { Environment = environment };
                simulation.AddForce(new GravityForce(Down));
                simulation.AddForce(new LineLoadForce(Down));
                thrust = new FishThrustForce();
                simulation.AddForce(thrust);

                Vector3 position = new Vector3(3f, BodyHeight * 0.5f, 0f);
                RigNode tip = simulation.AddNode("tip", 1f, Tip, true);
                fish = simulation.AddNode("fish", FishMass, position);
                SetFishBody(fish, FishMass, 0.6f);
                RigSpan span = simulation.AddSpan(tip, fish, Vector3.Distance(Tip, position), LineStiffness, 1f);
                span.SetLineBody(LineDiameter, LineDensity);
                simulation.AttachReel(span).Mode = ReelMode.Locked;
                thrust.Activate(Vector3.right);
                return simulation;
            }

            RigSimulation spread = CreateStranded(out RigNode spreadFish, out FishThrustForce spreadThrust);
            RunPeak(spread, 1f);
            spreadThrust.AddImpulse(kick * spreadFish.TotalMass);
            float spreadPeak = RunPeak(spread, 1f);

            RigSimulation instant = CreateStranded(out RigNode instantFish, out _);
            RunPeak(instant, 1f);
            instant.SetVelocity(instantFish, instantFish.Velocity + kick);
            float instantPeak = RunPeak(instant, 1f);

            AssertFinite(spread);
            AssertFinite(instant);
            Assert.IsFalse(spreadThrust.HasImpulse, "충격을 다 줌");
            Debug.Log($"[RigFish] 퍼덕임 장력 최대: 힘으로 {spreadPeak:F2}N, 순간 속도로 {instantPeak:F2}N (줄 강도 {BreakForce:F2}N)");
            Assert.LessOrEqual(spreadPeak, instantPeak * 1.05f, "힘으로 준 퍼덕임의 장력 최대 (N)");
            Assert.LessOrEqual(spreadPeak, BreakForce * 2f, "퍼덕임 장력 최대 (N)");
        }

        // 5. 충격 합: 힘으로 나눠 준 퍼덕임이 자유로운 노드에 주는 속도 변화 = 충격 / 질량
        [Test]
        public void Impulse_FreeNode_VelocityChangeMatches()
        {
            var simulation = new RigSimulation();
            var thrust = new FishThrustForce();
            simulation.AddForce(thrust);
            RigNode node = simulation.AddNode("fish", 2f, Vector3.zero);
            thrust.Activate(Vector3.right);

            Vector3 impulse = new Vector3(3f, 1f, -2f);
            thrust.AddImpulse(impulse);
            for (int i = 0; i < 10; i++)
                simulation.Step(StepTime);

            AssertFinite(simulation);
            Vector3 expected = impulse / 2f;
            Assert.AreEqual(0f, (node.Velocity - expected).magnitude, expected.magnitude * 0.01f, $"속도 변화 (m/s): {node.Velocity} / {expected}");
        }

        // 6. 물 밖(줄에 매달림)에서는 추진력이 0: 옆으로 밀어도 움직이지 않음
        [Test]
        public void Thrust_OutOfWater_IsZero()
        {
            RigSimulation simulation = CreateFish(Tip + Vector3.down * 2f, false, out RigNode fish, out RigSpan span, out _, out FishThrustForce thrust);
            thrust.Activate(Vector3.right);
            thrust.SetInput(CreateInput(Vector3.right, 1.6f, 2.5f, 0.2f));

            RunPeak(simulation, 3f);

            AssertFinite(simulation);
            Assert.AreEqual(0f, thrust.Thrust, 0f, "추진력 (N)");
            Assert.AreEqual(0f, fish.Position.x, 1e-3f, "옆으로 움직이지 않음 (m)");
            Assert.AreEqual(fish.TotalMass * Gravity, span.Tension, fish.TotalMass * Gravity * 0.05f, "줄 장력 = 몸무게 (N)");
        }

        // 7. 켜지 않았거나 끈 뒤에는 아무 힘도 주지 않음
        [Test]
        public void Thrust_Inactive_DoesNothing()
        {
            RigSimulation simulation = CreateFish(new Vector3(10f, -2f, 0f), true, out _, out _, out ReelModel reel, out FishThrustForce thrust);
            thrust.SetInput(CreateInput(Vector3.right, 1.6f, 2.5f, 0f));
            thrust.AddImpulse(Vector3.right * 5f);
            thrust.ClearImpulse();
            float startLength = reel.LineLength;

            float peak = RunPeak(simulation, 2f);
            Assert.AreEqual(0f, thrust.Thrust, 0f, "켜기 전 추진력 (N)");
            Assert.AreEqual(startLength, reel.LineLength, 0f, "줄 길이 (m)");
            Assert.Less(peak, 1f, "켜기 전 장력 최대 (N)");

            // 켜면 입력이 지워지므로 다시 넣음 (게임에서는 물고기가 스텝마다 넣음)
            thrust.Activate(Vector3.right);
            thrust.SetInput(CreateInput(Vector3.right, 1.6f, 2.5f, 0f));
            RunPeak(simulation, 1f);
            Assert.Greater(thrust.Thrust, 0f, "켠 뒤 추진력 (N)");

            thrust.Deactivate();
            simulation.Step(StepTime);
            Assert.AreEqual(0f, thrust.Thrust, 0f, "끈 뒤 추진력 (N)");
            AssertFinite(simulation);
        }

        // 8. 끝 노드의 질량·몸체를 물고기 것으로 바꿨다가 되돌리면 바늘 값으로 돌아옴 (매달린 장력 = 그 무게)
        [Test]
        public void EndNode_SwapMassAndBody_RestoresHook()
        {
            const float hookMass = 0.002f;
            RigShape hookBody = RigShape.Sphere(hookMass, 7850f);

            var simulation = new RigSimulation { Environment = new FlatEnvironment() };
            simulation.AddForce(new GravityForce(Down));
            var thrust = new FishThrustForce();
            simulation.AddForce(thrust);
            RigNode tip = simulation.AddNode("tip", 1f, Tip, true);
            RigNode hook = simulation.AddNode("hook", hookMass, Tip + Vector3.down);
            hook.SetShape(hookBody);
            hook.SetMaterial(new RigMaterial(0.2f));
            RigSpan span = simulation.AddSpan(tip, hook, 1f, LineStiffness, 1f);
            Assert.AreSame(hook, simulation.EndNode, "줄 끝 노드");

            // 출렁이지 않게 그 무게로 늘어난 자리에 놓고 잼
            hook.SetMass(FishMass);
            SetFishBody(hook, FishMass);
            thrust.Activate(Vector3.right);
            simulation.Teleport(hook, Tip + Vector3.down * (1f + FishMass * Gravity / LineStiffness));
            RunPeak(simulation, 3f);
            Assert.AreEqual(FishMass * Gravity, span.Tension, FishMass * Gravity * 0.05f, "물고기를 매단 장력 (N)");

            thrust.Deactivate();
            hook.SetMass(hookMass);
            hook.SetShape(hookBody);
            hook.SetMaterial(new RigMaterial(0.2f));
            simulation.Teleport(hook, Tip + Vector3.down * (1f + hookMass * Gravity / LineStiffness));
            RunPeak(simulation, 3f);

            AssertFinite(simulation);
            Assert.AreEqual(hookMass, hook.Mass, 0f, "바늘 질량 (kg)");
            Assert.AreEqual(hookBody.Volume, hook.Shape.Volume, 0f, "바늘 몸체 부피 (m³)");
            Assert.AreEqual(hookBody.Diameter, hook.Shape.Diameter, 0f, "바늘 몸체 지름 (m)");
            Assert.AreEqual(hookMass * Gravity, span.Tension, hookMass * Gravity * 0.1f, "바늘만 매단 장력 (N)");
        }

        // 8-1. 땅에 놓인 바늘이 물고기 몸체로 바뀌면(몸 높이의 절반만큼 지면 아래가 됨) 지면 위로 올라오기만 하고 튀어 오르지 않음
        [Test]
        public void EndNode_BodyGrowsOnGround_DoesNotPop()
        {
            var environment = new FlatEnvironment();
            environment.SetGround(0f);
            var simulation = new RigSimulation { Environment = environment };
            simulation.AddForce(new GravityForce(Down));
            RigNode tip = simulation.AddNode("tip", 1f, Tip, true);
            RigNode hook = simulation.AddNode("hook", 0.002f, new Vector3(2f, 0f, 0f));
            hook.SetShape(RigShape.Sphere(0.002f, 7850f));
            hook.SetMaterial(new RigMaterial(0.2f));
            simulation.AddSpan(tip, hook, 3f, LineStiffness, 1f);
            RunPeak(simulation, 1f);
            Assert.IsTrue(hook.IsOnGround, "바늘이 땅에 놓임");

            hook.SetMass(FishMass);
            SetFishBody(hook, FishMass);
            float maxSpeed = 0f;
            float maxHeight = 0f;
            for (int i = 0; i < 50; i++)
            {
                simulation.Step(StepTime);
                maxSpeed = Mathf.Max(maxSpeed, hook.Velocity.magnitude);
                maxHeight = Mathf.Max(maxHeight, hook.Position.y);
            }

            AssertFinite(simulation);
            Debug.Log($"[RigFish] 땅에서 몸체가 커짐: 최대 속도 {maxSpeed:F3}m/s, 최대 높이 {maxHeight:F3}m (몸 높이의 절반 {BodyHeight * 0.5f:F3}m)");
            Assert.AreEqual(BodyHeight * 0.5f, hook.Position.y, 1e-3f, "노드가 몸 높이의 절반만큼 지면 위 (m)");
            Assert.LessOrEqual(maxHeight, BodyHeight * 0.5f + 1e-3f, "지면 위로 튀어 오르지 않음 (m)");
            Assert.Less(maxSpeed, 0.5f, "올라오며 생긴 속도 (m/s)");
        }

        // 9. Clone: 복제본은 원본과 상태를 나누지 않고, 같은 입력이면 같은 결과
        [Test]
        public void Clone_IsIndependentAndDeterministic()
        {
            RigSimulation simulation = CreateFish(new Vector3(10f, -2f, 0f), true, out RigNode fish, out _, out _, out FishThrustForce thrust);
            thrust.Activate(Vector3.right, 0.25f);
            thrust.SetInput(CreateInput(new Vector3(0f, 0f, 1f), 1.6f, 2.5f, 0.2f));
            RunPeak(simulation, 1f);
            thrust.AddImpulse(new Vector3(0f, 0f, 2f));

            RigSimulation clone = simulation.Clone();
            FishThrustForce cloneThrust = null;
            for (int i = 0; i < clone.Forces.Count; i++)
            {
                if (clone.Forces[i] is FishThrustForce found)
                    cloneThrust = found;
            }
            Assert.IsNotNull(cloneThrust, "복제본의 추진 모듈");
            Assert.AreNotSame(thrust, cloneThrust, "추진 모듈을 나누지 않음");
            Assert.IsTrue(cloneThrust.IsActive && cloneThrust.HasImpulse, "켜짐·남은 충격도 복제");

            // 복제본만 돌려도 원본은 그대로
            Vector3 position = fish.Position;
            Vector3 facing = thrust.Facing;
            RunPeak(clone, 2f);
            Assert.AreEqual(position, fish.Position, "원본 위치");
            Assert.AreEqual(facing, thrust.Facing, "원본 추진 방향");
            Assert.IsTrue(thrust.HasImpulse, "원본의 남은 충격");

            // 원본을 같은 시간 돌리면 복제본과 같은 결과
            RunPeak(simulation, 2f);
            AssertFinite(simulation);
            AssertFinite(clone);
            Assert.AreEqual(0f, (clone.EndNode.Position - fish.Position).magnitude, 1e-4f, "같은 입력이면 같은 위치 (m)");
            Assert.AreEqual(0f, (cloneThrust.Facing - thrust.Facing).magnitude, 1e-5f, "같은 추진 방향");
        }

        // 10. 입질 당김: 줄 끝을 당기는 힘이 그대로 줄 장력이 되고, 지우면 없어짐
        [Test]
        public void EndPull_PullsEndNode()
        {
            const float pull = 0.05f * Gravity;     // 입질 당김 상한 0.05kg

            var simulation = new RigSimulation();
            var endPull = new EndPullForce();
            simulation.AddForce(endPull);
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            RigNode hook = simulation.AddNode("hook", 0.002f, Vector3.right);
            RigSpan span = simulation.AddSpan(tip, hook, 1f, LineStiffness, 1f);

            Assert.IsFalse(endPull.IsPulling, "처음에는 당기지 않음");
            endPull.Set(Vector3.right * 3f, pull);
            Assert.IsTrue(endPull.IsPulling, "당기는 중");
            float peak = RunPeak(simulation, 2f);
            Assert.AreEqual(pull, span.Tension, pull * 0.02f, "줄 장력 = 당기는 힘 (N)");
            Assert.LessOrEqual(peak, pull * 2.5f, "당기기 시작할 때 장력 최대 (N)");
            Debug.Log($"[RigFish] 입질 당김 {pull:F3}N (2g 바늘): 장력 최대 {peak:F3}N");

            EndPullForce clone = (EndPullForce)endPull.Clone();
            endPull.Clear();
            Assert.IsTrue(clone.IsPulling, "복제본은 원본과 값을 나누지 않음");
            RunPeak(simulation, 2f);
            AssertFinite(simulation);
            Assert.AreEqual(0f, span.Tension, 1e-3f, "지운 뒤 줄 장력 (N)");

            endPull.Set(Vector3.zero, pull);
            Assert.IsFalse(endPull.IsPulling, "방향이 없으면 당기지 않음");
            endPull.Set(Vector3.right, float.NaN);
            Assert.IsFalse(endPull.IsPulling, "값이 유한하지 않으면 당기지 않음");
        }
    }
}
