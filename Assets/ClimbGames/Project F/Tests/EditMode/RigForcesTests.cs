using System;
using NUnit.Framework;
using UnityEngine;

namespace ClimbGames.ProjectF.Tests
{
    // 채비 물리의 힘과 환경(저항·부력·줄 하중·지면 접촉) 검증: 계산으로 답이 정해지는 상황과 비교
    // 저항 계수 식 자체가 현실과 맞는지는 확인하지 않음 (같은 식으로 구한 답과 비교해 적분이 맞는지만 봄)
    public class RigForcesTests
    {
        private const float Gravity = 9.81f;
        private const float StepTime = 0.02f;           // FixedUpdate 50Hz
        private const float LineStiffness = 157f;       // 나일론 4kg 줄 (N)
        private const float LineDiameter = 0.00028f;    // 나일론 줄 굵기 (m)
        private const float LineDensity = 1140f;        // 나일론 밀도 (kg/m³)
        private const float LeadDensity = 11340f;       // 납 밀도 (kg/m³)
        private const float SteelDensity = 7850f;       // 강철 밀도 (kg/m³)

        private static readonly Vector3 Down = Vector3.down * Gravity;

        // 줄 1m 의 질량 (kg/m)
        static double LinearDensity => LineDensity * Math.PI * 0.25 * LineDiameter * LineDiameter;

        static RigSimulation CreateSimulation(IFishingEnvironment environment)
        {
            var simulation = new RigSimulation { Environment = environment };
            simulation.AddForce(new GravityForce(Down));
            simulation.AddForce(new BuoyancyForce(Down));
            simulation.AddForce(new BodyDragForce());
            simulation.AddForce(new LineLoadForce(Down));
            return simulation;
        }

        static FlatEnvironment CreateWater(float height = 0f)
        {
            var environment = new FlatEnvironment();
            environment.SetWater(height);
            return environment;
        }

        static RigShape CreateBobberBody()
        {
            // 지름 1cm, 부피 4cm³(다 잠기면 4g 을 띄움), 높이 4cm
            return RigShape.Point(0.01f, 0.000004f, 0.04f);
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
            Assert.AreEqual(0, simulation.InvalidCount, "유한하지 않은 위치를 되돌린 횟수");
        }

        // 저항 계수(속력) × 속력 = force 가 되는 속력 (이분법)
        static double SolveTerminalSpeed(double force, Func<double, double> getDrag)
        {
            double low = 0.0;
            double high = 1000.0;
            for (int i = 0; i < 100; i++)
            {
                double middle = (low + high) * 0.5;
                if (getDrag(middle) * middle < force)
                    low = middle;
                else
                    high = middle;
            }
            return (low + high) * 0.5;
        }

        // 늘어나지 않는 줄(길이 length, 1m 당 무게 weight)을 같은 높이의 두 점(거리 distance)에 걸었을 때 양 끝을 수평으로 당기는 힘
        // 현수선: length / distance = sinh(x) / x, 당김 = weight × distance / (2x)
        static double SolveCatenaryPull(double weight, double length, double distance)
        {
            double target = length / distance;
            double low = 1e-9;
            double high = 50.0;
            for (int i = 0; i < 200; i++)
            {
                double middle = (low + high) * 0.5;
                if (Math.Sinh(middle) / middle < target)
                    low = middle;
                else
                    high = middle;
            }
            return weight * distance / (low + high);
        }

        // 1. 공중에서 떨어지는 납 봉돌의 종단 속도
        [Test]
        public void LeadSinker_TerminalSpeedInAir()
        {
            const float mass = 0.0005f;
            RigShape body = RigShape.Sphere(mass, LeadDensity);
            var simulation = CreateSimulation(new FlatEnvironment());
            RigNode sinker = simulation.AddNode("sinker", mass, Vector3.zero);
            sinker.SetShape(body);

            Run(simulation, 30f);

            AssertFinite(simulation);
            double expected = SolveTerminalSpeed(mass * Gravity,
                speed => RigFluid.GetSphereDrag(RigFluid.AirDensity, RigFluid.AirViscosity, body.Diameter, speed));
            Assert.AreEqual(expected, -sinker.Velocity.y, expected * 0.02, "종단 속도 (m/s)");
            Assert.AreEqual(0f, sinker.Submersion, "물이 없으면 잠긴 비율 0");
        }

        // 2. 물속에서 가라앉는 봉돌의 종단 속도 (부력 포함)
        [Test]
        public void LeadSinker_TerminalSpeedInWater()
        {
            const float mass = 0.0005f;
            RigShape body = RigShape.Sphere(mass, LeadDensity);
            var simulation = CreateSimulation(CreateWater());
            RigNode sinker = simulation.AddNode("sinker", mass, Vector3.down);
            sinker.SetShape(body);

            Run(simulation, 5f);

            AssertFinite(simulation);
            double force = (mass - RigFluid.WaterDensity * body.Volume) * Gravity;
            double expected = SolveTerminalSpeed(force,
                speed => RigFluid.GetSphereDrag(RigFluid.WaterDensity, RigFluid.WaterViscosity, body.Diameter, speed));
            Assert.AreEqual(expected, -sinker.Velocity.y, expected * 0.02, "종단 속도 (m/s)");
            Assert.AreEqual(1f, sinker.Submersion, "잠긴 비율");
            Assert.IsTrue(sinker.IsInWater, "물속");
        }

        // 3. 찌 + 봉돌이 수면에서 멈추는 깊이: 무게 = 부력
        [Test]
        public void BobberWithSinker_FloatsAtBalancedDepth()
        {
            const float bobberMass = 0.001f;
            const float sinkerMass = 0.002f;
            RigShape bobberBody = CreateBobberBody();
            RigShape sinkerBody = RigShape.Sphere(sinkerMass, LeadDensity);

            var simulation = CreateSimulation(CreateWater());
            RigNode bobber = simulation.AddNode("bobber", bobberMass, new Vector3(0f, -0.008f, 0f));
            RigNode sinker = simulation.AddNode("sinker", sinkerMass, new Vector3(0f, -0.308f, 0f));
            bobber.SetShape(bobberBody);
            sinker.SetShape(sinkerBody);
            simulation.AddSpan(bobber, sinker, 0.3f, LineStiffness, 1f);

            Run(simulation, 19f);

            float sum = 0f;
            float fastest = 0f;
            int steps = Mathf.RoundToInt(1f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                sum += bobber.Submersion;
                fastest = Mathf.Max(fastest, bobber.Velocity.magnitude);
            }

            AssertFinite(simulation);
            float expected = ((bobberMass + sinkerMass) / RigFluid.WaterDensity - sinkerBody.Volume) / bobberBody.Volume;
            Assert.AreEqual(expected, sum / steps, expected * 0.02f, "찌가 잠긴 비율 (마지막 1초 평균)");
            Assert.Less(fastest, 0.01f, "마지막 1초의 찌 속력 최대 (m/s)");
        }

        // 4. 물속 0.06g 바늘이 5m/s 로 출발: 속도가 뒤집히지 않고 줄어듦
        [Test]
        public void LightHookInWater_SpeedDecreasesWithoutReversal()
        {
            const float mass = 0.00006f;
            var simulation = new RigSimulation { Environment = CreateWater() };
            simulation.AddForce(new BodyDragForce());
            RigNode hook = simulation.AddNode("hook", mass, Vector3.down * 5f);
            hook.SetShape(RigShape.Sphere(mass, SteelDensity));
            simulation.Teleport(hook, hook.Position, Vector3.right * 5f);

            float previous = 5f;
            int steps = Mathf.RoundToInt(2f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                Vector3 velocity = hook.Velocity;
                Assert.Greater(velocity.x, 0f, $"스텝 {i}: 속도 방향이 뒤집힘");
                Assert.Less(velocity.x, previous, $"스텝 {i}: 속력이 줄지 않음");
                Assert.AreEqual(0f, Mathf.Abs(velocity.y) + Mathf.Abs(velocity.z), 1e-6f, $"스텝 {i}: 옆으로 샘");
                previous = velocity.x;
            }

            AssertFinite(simulation);
            Assert.Less(previous, 0.5f, "2초 뒤 속력 (m/s)");
        }

        // 4-2. 물속에서 늘어진 줄로 이어진 가벼운 두 노드가 옆으로 5m/s: 줄 저항이 커도 운동량이 뒤집히지 않고 두 끝이 서로 끌려가 엇갈리지 않음
        // (노드 하나의 속도는 줄이 뒤로 당겨 잠깐 뒤집힐 수 있으므로 전체 운동량으로 봄)
        [Test]
        public void SlackLineInWater_SideMotionStopsWithoutCrossing()
        {
            const float startSpeed = 5f;
            var simulation = new RigSimulation { Environment = CreateWater() };
            simulation.AddForce(new BodyDragForce());
            simulation.AddForce(new LineLoadForce(Vector3.zero));
            RigNode heavy = simulation.AddNode("heavy", 0.001f, new Vector3(0f, -5f, 0f));
            RigNode light = simulation.AddNode("light", 0.00006f, new Vector3(0f, -5f, 2f));
            RigSpan span = simulation.AddSpan(heavy, light, 3f, LineStiffness, 1f);
            span.SetLineBody(LineDiameter, LineDensity);
            simulation.Teleport(heavy, heavy.Position, Vector3.right * startSpeed);
            simulation.Teleport(light, light.Position, Vector3.right * startSpeed);

            // 서브스텝 하나씩 돌려 서브스텝마다 확인
            float subStepTime = StepTime / simulation.SubStepCount;
            int subSteps = Mathf.RoundToInt(2f / subStepTime);
            simulation.SubStepCount = 1;

            double previous = double.MaxValue;
            float fastestAlongLine = 0f;
            float closest = float.MaxValue;
            for (int i = 0; i < subSteps; i++)
            {
                simulation.Step(subStepTime);
                double momentum = (double)heavy.TotalMass * heavy.Velocity.x + (double)light.TotalMass * light.Velocity.x;
                Assert.LessOrEqual(momentum, previous + 1e-9, $"서브스텝 {i}: 진행 방향 운동량이 늘어남");
                Assert.GreaterOrEqual(momentum, -1e-7, $"서브스텝 {i}: 진행 방향 운동량이 뒤집힘");
                previous = momentum;
                fastestAlongLine = Mathf.Max(fastestAlongLine, Mathf.Abs(heavy.Velocity.z), Mathf.Abs(light.Velocity.z));
                closest = Mathf.Min(closest, light.Position.z - heavy.Position.z);
            }

            AssertFinite(simulation);
            Assert.AreEqual(1f, span.WetRatio, "젖은 비율");
            Assert.Greater(closest, 0f, "두 끝의 가장 가까운 거리 (m): 엇갈리면 음수");
            Assert.Less(fastestAlongLine, startSpeed, "줄 방향 속력 최대 (m/s): 처음 속력을 넘으면 안 됨");
            Assert.Less(heavy.Velocity.magnitude, 0.1f, "2초 뒤 무거운 노드 속력 (m/s)");
            Assert.Less(light.Velocity.magnitude, 0.1f, "2초 뒤 가벼운 노드 속력 (m/s)");
        }

        // 4-3. 늘어진 줄의 저항: 물속 늘어진 줄의 두 끝이 멀어지면 처진 줄이 물을 밀며 펴지므로 상대 속도가 줄어듦
        [Test]
        public void SlackLine_SeparatingEndsAreResisted()
        {
            const float mass = 0.01f;
            const float length = 3f;
            const float distance = 2f;
            const float rate = 1f;      // 두 끝이 멀어지는 속도 (m/s)
            const float subStepTime = 0.0025f;

            RigSimulation Create(bool inWater, out RigNode a, out RigNode b)
            {
                var simulation = new RigSimulation { Environment = inWater ? CreateWater() : new FlatEnvironment() };
                simulation.AddForce(new LineLoadForce(Vector3.zero));
                simulation.SubStepCount = 1;
                a = simulation.AddNode("a", mass, new Vector3(0f, -5f, 0f));
                b = simulation.AddNode("b", mass, new Vector3(distance, -5f, 0f));
                simulation.AddSpan(a, b, length, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
                simulation.Teleport(a, a.Position, Vector3.left * rate * 0.5f);
                simulation.Teleport(b, b.Position, Vector3.right * rate * 0.5f);
                return simulation;
            }

            // 첫 서브스텝의 감속을 식과 비교: 처진 깊이가 바뀌는 속도 = 거리 / (2√(길이² − 거리²)) × 멀어지는 속도, 줄의 옆 방향 평균 속력은 그 ⅔
            RigSimulation water = Create(true, out RigNode a, out RigNode b);
            water.Step(subStepTime);
            double side = distance / (2.0 * Math.Sqrt(length * length - distance * distance)) * rate * (2.0 / 3.0);
            double force = RigFluid.GetLineNormalDrag(RigFluid.WaterDensity, RigFluid.WaterViscosity, LineDiameter, side) * length * side * side / rate;
            double expected = force * subStepTime * 2.0 / (mass + LinearDensity * length * 0.5);
            double waterLoss = rate - (b.Velocity.x - a.Velocity.x);
            Assert.AreEqual(expected, waterLoss, expected * 0.05, "물속 첫 서브스텝에 줄어든 상대 속도 (m/s)");

            RigSimulation air = Create(false, out RigNode airA, out RigNode airB);
            air.Step(subStepTime);
            double airLoss = rate - (airB.Velocity.x - airA.Velocity.x);
            Assert.Greater(airLoss, 0.0, "공중에서 줄어든 상대 속도 (m/s)");
            Assert.Greater(waterLoss, airLoss * 10.0, $"물속 감속은 공중보다 훨씬 큼 (공중 {airLoss})");

            // 2초 동안: 상대 속도가 뒤집히지 않고 줄어들며, 줄이 다 펴지기 전에 멈춤
            double previous = b.Velocity.x - a.Velocity.x;
            for (int i = 0; i < 800; i++)
            {
                water.Step(subStepTime);
                double current = b.Velocity.x - a.Velocity.x;
                Assert.GreaterOrEqual(current, -1e-9, $"서브스텝 {i}: 상대 속도가 뒤집힘");
                Assert.LessOrEqual(current, previous + 1e-12, $"서브스텝 {i}: 상대 속도가 늘어남");
                previous = current;
            }

            AssertFinite(water);
            Assert.Less(b.Position.x - a.Position.x, length, "2초 뒤 두 끝의 거리 (m): 줄 길이보다 짧아야 함");
            Assert.Less(previous, rate * 0.2, "2초 뒤 상대 속도 (m/s)");
        }

        // 4-4. 저항이 사라지면 늘어진 줄의 당김도 바로 돌아옴: 옆으로 끌던 물속 줄을 멈추면 한 스텝 안에 무게·부력만의 당김으로
        [Test]
        public void SlackLine_PullDropsWhenDragStops()
        {
            RigSimulation Create(out RigNode a, out RigNode b, out RigSpan span)
            {
                var simulation = CreateSimulation(CreateWater());
                a = simulation.AddNode("a", 1f, new Vector3(0f, -2f, 0f), true);
                b = simulation.AddNode("b", 1f, new Vector3(8f, -2f, 0f), true);
                span = simulation.AddSpan(a, b, 10f, LineStiffness, 1f);
                span.SetLineBody(LineDiameter, LineDensity);
                return simulation;
            }

            RigSimulation still = Create(out _, out _, out RigSpan stillSpan);
            Run(still, 1f);
            float rest = stillSpan.SagTension;
            Assert.Greater(rest, 0f, "멈춰 있는 줄의 당김 (N)");

            // 두 끝을 옆으로 2m/s 로 1초 끎
            RigSimulation moving = Create(out RigNode a, out RigNode b, out RigSpan span);
            Vector3 move = Vector3.forward * 2f * StepTime;
            for (int i = 0; i < 50; i++)
            {
                moving.SetKinematicTarget(a, a.Position + move);
                moving.SetKinematicTarget(b, b.Position + move);
                moving.Step(StepTime);
            }
            Assert.Greater(span.SagTension, rest * 10f, $"끄는 동안의 당김 (N), 멈춰 있을 때 {rest}");

            // 멈춘 뒤 한 스텝
            moving.Step(StepTime);
            AssertFinite(moving);
            Assert.AreEqual(rest, span.SagTension, rest * 0.01f, "멈춘 뒤 한 스텝의 당김 (N)");
        }

        // 4-6. 늘어진 줄의 저항 상한: 거의 펴진 물속 줄(10m 에 10cm 늘어짐)을 2kg 이 줄 방향으로 당기면
        // 저항이 "줄 강성 × 남은 늘어진 비율"을 넘지 않아, 조금만 느려지고 줄이 팽팽해짐
        [TestCase(1f)]
        [TestCase(3f)]
        public void SlackLine_NearlyStraightDragIsLimited(float startSpeed)
        {
            const float mass = 2f;
            const float length = 10f;
            const float slack = 0.1f;

            var simulation = new RigSimulation { Environment = CreateWater() };
            simulation.AddForce(new LineLoadForce(Vector3.zero));
            RigNode tip = simulation.AddNode("tip", 1f, new Vector3(0f, -5f, 0f), true);
            RigNode fish = simulation.AddNode("fish", mass, new Vector3(length - slack, -5f, 0f));
            RigSpan span = simulation.AddSpan(tip, fish, length, LineStiffness, 1f);
            span.SetLineBody(LineDiameter, LineDensity);
            simulation.Teleport(fish, fish.Position, Vector3.right * startSpeed);

            float limit = LineStiffness * slack / length;
            float highest = 0f;
            float speed = startSpeed;
            float tautTime = -1f;
            int steps = Mathf.RoundToInt(0.5f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                if (fish.Position.x - tip.Position.x >= length)
                {
                    tautTime = (i + 1) * StepTime;
                    break;
                }

                highest = Mathf.Max(highest, span.SagTension);
                speed = fish.Velocity.x;
            }

            AssertFinite(simulation);
            Assert.LessOrEqual(highest, limit * 1.001f, "줄이 펴지기 전 당김 최대 (N)");
            Assert.Greater(tautTime, 0f, "0.5초 안에 줄이 팽팽해져야 함");

            // 상한이 한 일(줄 강성 × 늘어짐² / (2 × 줄 길이))만큼만 느려짐. 줄 표면 마찰 몫으로 1% 여유.
            double slowest = Math.Sqrt(startSpeed * startSpeed - LineStiffness * slack * slack / (length * mass));
            Assert.GreaterOrEqual(speed, slowest * 0.99, "팽팽해지기 직전 속력 (m/s)");
            Assert.LessOrEqual(speed, startSpeed, "속력이 늘면 안 됨 (m/s)");
        }

        // 4-5. 부력 안정: 높이 1mm 에 부력이 무게의 20배인 몸체를 서브스텝 1개(0.02초)로 돌려도 발산하지 않고 맞는 깊이에서 멈춤
        [Test]
        public void ThinBuoyantBody_StableWithCoarseStep()
        {
            const float mass = 0.001f;
            float volume = 20f * mass / RigFluid.WaterDensity;
            var simulation = CreateSimulation(CreateWater());
            simulation.SubStepCount = 1;
            RigNode body = simulation.AddNode("body", mass, new Vector3(0f, 0.005f, 0f));
            body.SetShape(RigShape.Point(0.01f, volume, 0.001f));

            Run(simulation, 9f);

            float sum = 0f;
            float fastest = 0f;
            int steps = Mathf.RoundToInt(1f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                sum += body.Submersion;
                fastest = Mathf.Max(fastest, body.Velocity.magnitude);
            }

            AssertFinite(simulation);
            const float expected = 1f / 20f;
            Assert.AreEqual(expected, sum / steps, expected * 0.02f, "잠긴 비율 (마지막 1초 평균)");
            Assert.Less(fastest, 0.01f, "마지막 1초의 속력 최대 (m/s)");
        }

        // 4-6. 수면 감쇠: 수면에 뜬 몸체를 1cm 들었다 놓으면, 수면 감쇠가 있는 쪽의 위아래 흔들림이 더 빨리 줄고 멈추는 깊이는 같음
        [Test]
        public void FloatingBody_SurfaceDampingReducesBobbing()
        {
            const float mass = 0.002f;
            const float volume = 0.000004f;     // 다 잠기면 4g 을 띄움 → 절반 잠겨 뜸
            const float height = 0.04f;
            // 부력 스프링 세기 = 물 밀도 × 부피 × g / 높이, 감쇠비 0.3 에 해당하는 계수
            double omega = Math.Sqrt(RigFluid.WaterDensity * volume * Gravity / height / mass);
            float damping = (float)(2.0 * 0.3 * omega * mass);

            float[] swing = new float[2];
            float[] depth = new float[2];
            for (int k = 0; k < 2; k++)
            {
                var simulation = CreateSimulation(CreateWater());
                RigNode body = simulation.AddNode("body", mass, new Vector3(0f, 0.01f, 0f));
                body.SetShape(RigShape.Point(0.01f, volume, height));
                body.SetMaterial(new RigMaterial(0f, k == 1 ? damping : 0f));

                Run(simulation, 0.3f);
                int steps = Mathf.RoundToInt(0.3f / StepTime);
                for (int i = 0; i < steps; i++)
                {
                    simulation.Step(StepTime);
                    swing[k] = Mathf.Max(swing[k], Mathf.Abs(body.Velocity.y));
                }

                Run(simulation, 10f);
                AssertFinite(simulation);
                depth[k] = body.Submersion;
            }

            Assert.Greater(swing[0], 0.001f, "감쇠가 없을 때 0.3 ~ 0.6초의 세로 속력 최대 (m/s): 흔들림이 남아 있어야 비교가 됨");
            Assert.Less(swing[1], swing[0] * 0.5f, "수면 감쇠가 있을 때 0.3 ~ 0.6초의 세로 속력 최대 (m/s)");
            Assert.AreEqual(0.5f, depth[0], 0.01f, "잠긴 비율 (감쇠 없음)");
            Assert.AreEqual(depth[0], depth[1], 0.005f, "잠긴 비율 (감쇠 있음)");
        }

        // 5. 일정한 바람 속에 매달린 가벼운 물체의 기울기: tanθ = 저항 / 무게
        [Test]
        public void HangingBodyInWind_TiltMatchesDrag()
        {
            const float mass = 0.001f;
            const float windSpeed = 5f;
            var body = RigShape.Point(0.02f, 0f, 0.02f);
            var environment = new FlatEnvironment { Wind = Vector3.right * windSpeed };
            var simulation = CreateSimulation(environment);
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            RigNode node = simulation.AddNode("body", mass, Vector3.down);
            node.SetShape(body);
            simulation.AddSpan(tip, node, 1f, LineStiffness, 1f);

            Run(simulation, 30f);

            AssertFinite(simulation);
            double drag = RigFluid.GetSphereDrag(RigFluid.AirDensity, RigFluid.AirViscosity, body.Diameter, windSpeed) * windSpeed;
            double expected = Math.Atan(drag / (mass * Gravity)) * Mathf.Rad2Deg;
            double actual = Math.Atan2(node.Position.x, -node.Position.y) * Mathf.Rad2Deg;
            Assert.AreEqual(expected, actual, expected * 0.03, "기울어진 각도 (도)");
            Assert.Less(node.Velocity.magnitude, 0.005f, "정지 속력 (m/s)");
        }

        // 6. 물살 속 찌 (팁에 묶임): 하류 쪽에 멈추고 구간 장력 = 물살 저항
        [Test]
        public void BobberInCurrent_TensionEqualsDrag()
        {
            const float currentSpeed = 0.5f;
            const float length = 2f;
            RigShape body = CreateBobberBody();
            FlatEnvironment environment = CreateWater();
            environment.Current = Vector3.right * currentSpeed;
            var simulation = CreateSimulation(environment);
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            RigNode bobber = simulation.AddNode("bobber", 0.001f, new Vector3(1f, 0.01f, 0f));
            bobber.SetShape(body);
            RigSpan span = simulation.AddSpan(tip, bobber, length, LineStiffness, 1f);

            Run(simulation, 30f);

            AssertFinite(simulation);
            Assert.AreEqual(length, bobber.Position.x, 0.01f, "찌 위치: 팁에서 하류로 줄 길이만큼 (m)");
            Assert.AreEqual(0f, bobber.Position.z, 0.001f, "찌가 옆으로 벗어난 거리 (m)");
            Assert.Less(bobber.Velocity.magnitude, 0.005f, "정지 속력 (m/s)");
            double expected = bobber.Submersion * currentSpeed
                * RigFluid.GetSphereDrag(RigFluid.WaterDensity, RigFluid.WaterViscosity, body.Diameter, currentSpeed);
            Assert.Greater(expected, 0.0, "물살 저항 (N)");
            Assert.AreEqual(expected, span.Tension, expected * 0.05, "구간 장력 (N)");
        }

        // 7. 지면에 떨어진 노드: 지면 아래로 내려가지 않고 멈춤
        [Test]
        public void FallingNode_StopsOnGround()
        {
            const float mass = 0.01f;
            RigShape body = RigShape.Sphere(mass, LeadDensity);
            var environment = new FlatEnvironment();
            environment.SetGround(0f);
            var simulation = CreateSimulation(environment);
            RigNode node = simulation.AddNode("sinker", mass, Vector3.up);
            node.SetShape(body);
            node.SetMaterial(new RigMaterial(0.5f));

            float lowest = float.MaxValue;
            int steps = Mathf.RoundToInt(3f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                lowest = Mathf.Min(lowest, node.Position.y - body.BottomOffset);
            }

            AssertFinite(simulation);
            Assert.Greater(lowest, -0.001f, "몸체 바닥이 지면 아래로 내려간 깊이 (m)");
            Assert.AreEqual(body.BottomOffset, node.Position.y, 1e-4f, "멈춘 높이 (m)");
            Assert.Less(node.Velocity.magnitude, 1e-3f, "정지 속력 (m/s)");
            Assert.IsTrue(node.IsOnGround, "지면에 닿아 있음");
        }

        // 8. 경사면의 노드: 마찰 계수가 경사(tanθ)보다 크면 멈추고, 작으면 미끄러짐
        [Test]
        public void NodeOnSlope_FrictionHoldsOrSlides()
        {
            const float mass = 0.01f;
            const float duration = 2f;
            float angle = 20f * Mathf.Deg2Rad;      // tan 20° = 0.364
            var normal = new Vector3(Mathf.Sin(angle), Mathf.Cos(angle), 0f);

            float GetMoved(float friction)
            {
                RigShape body = RigShape.Sphere(mass, LeadDensity);
                var environment = new FlatEnvironment();
                environment.SetGround(Vector3.zero, normal);
                var simulation = new RigSimulation { Environment = environment };
                simulation.AddForce(new GravityForce(Down));
                Vector3 start = normal * body.BottomOffset;
                RigNode node = simulation.AddNode("sinker", mass, start);
                node.SetShape(body);
                node.SetMaterial(new RigMaterial(friction));

                Run(simulation, duration);

                AssertFinite(simulation);
                Assert.IsTrue(node.IsOnGround, $"마찰 {friction}: 지면에 닿아 있음");
                float height = Vector3.Dot(node.Position, normal) - body.BottomOffset;
                Assert.AreEqual(0f, height, 1e-4f, $"마찰 {friction}: 지면에서 뜬 높이 (m)");
                return Vector3.Distance(node.Position, start);
            }

            Assert.Less(GetMoved(0.5f), 0.001f, "마찰 0.5: 움직인 거리 (m)");

            float expected = 0.5f * Gravity * (Mathf.Sin(angle) - 0.2f * Mathf.Cos(angle)) * duration * duration;
            Assert.AreEqual(expected, GetMoved(0.2f), expected * 0.05f, "마찰 0.2: 미끄러진 거리 (m)");
        }

        // 9. 줄 질량 분배: 노드 질량 = 몸체 + 양쪽 구간 줄 질량의 절반, 정지 장력이 그 무게와 맞음
        [Test]
        public void LineMass_SharedByNodes()
        {
            const float middleMass = 0.001f;
            const float lowerMass = 0.002f;
            const float length = 5f;
            var simulation = CreateSimulation(new FlatEnvironment());
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            RigNode middle = simulation.AddNode("middle", middleMass, Vector3.down * length);
            RigNode lower = simulation.AddNode("lower", lowerMass, Vector3.down * length * 2f);
            RigSpan upperSpan = simulation.AddSpan(tip, middle, length, LineStiffness, 5f);
            RigSpan lowerSpan = simulation.AddSpan(middle, lower, length, LineStiffness, 5f);
            upperSpan.SetLineBody(LineDiameter, LineDensity);
            lowerSpan.SetLineBody(LineDiameter, LineDensity);

            Run(simulation, 10f);

            AssertFinite(simulation);
            double lineMass = LinearDensity * length;
            Assert.AreEqual(lineMass, upperSpan.LineMass, lineMass * 1e-4, "구간 줄 질량 (kg)");
            double middleTotal = middleMass + lineMass;
            double lowerTotal = lowerMass + lineMass * 0.5;
            Assert.AreEqual(middleTotal, middle.TotalMass, middleTotal * 1e-4, "가운데 노드 질량 (kg)");
            Assert.AreEqual(lowerTotal, lower.TotalMass, lowerTotal * 1e-4, "아래 노드 질량 (kg)");

            double upperExpected = (middleTotal + lowerTotal) * Gravity;
            double lowerExpected = lowerTotal * Gravity;
            Assert.AreEqual(upperExpected, upperSpan.Tension, upperExpected * 0.01, "위 구간 장력 (N)");
            Assert.AreEqual(lowerExpected, lowerSpan.Tension, lowerExpected * 0.01, "아래 구간 장력 (N)");
        }

        // 10. 물속 구간이 옆으로 움직일 때의 저항이 길이 방향으로 움직일 때의 20배 이상
        [Test]
        public void LineInWater_SideDragMuchLargerThanAxial()
        {
            float GetSpeedLoss(Vector3 direction)
            {
                var simulation = new RigSimulation { Environment = CreateWater() };
                simulation.AddForce(new LineLoadForce(Vector3.zero));
                RigNode a = simulation.AddNode("a", 0.01f, new Vector3(0f, -5f, 0f));
                RigNode b = simulation.AddNode("b", 0.01f, new Vector3(1f, -5f, 0f));
                RigSpan span = simulation.AddSpan(a, b, 1f, LineStiffness, 1f);
                span.SetLineBody(LineDiameter, LineDensity);
                simulation.Teleport(a, a.Position, direction);
                simulation.Teleport(b, b.Position, direction);

                simulation.Step(StepTime);

                AssertFinite(simulation);
                Assert.AreEqual(1f, span.WetRatio, "젖은 비율");
                return 1f - Vector3.Dot((a.Velocity + b.Velocity) * 0.5f, direction);
            }

            float axial = GetSpeedLoss(Vector3.right);      // 구간 방향
            float side = GetSpeedLoss(Vector3.forward);     // 구간에 수직
            Assert.Greater(axial, 0f, "길이 방향으로 줄어든 속력 (m/s)");
            Assert.Greater(side, axial * 20f, $"옆 방향으로 줄어든 속력 (m/s), 길이 방향 {axial}");
        }

        // 11. 물에 잠긴 나일론 줄의 순 무게 = 마른 무게 × (1 − 물 밀도 / 줄 밀도) ≈ 12%
        [Test]
        public void NylonLineInWater_NetWeightRatio()
        {
            const float mass = 0.0001f;
            const float length = 5f;
            var simulation = CreateSimulation(CreateWater());
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.down, true);
            RigNode node = simulation.AddNode("node", mass, Vector3.down * (1f + length));
            RigSpan span = simulation.AddSpan(tip, node, length, LineStiffness, 1f);
            span.SetLineBody(LineDiameter, LineDensity);

            Run(simulation, 10f);

            AssertFinite(simulation);
            Assert.AreEqual(1f, span.WetRatio, "젖은 비율");
            // 아래 노드가 맡은 줄(절반)의 무게 중 장력으로 남은 비율
            double dryWeight = LinearDensity * length * 0.5 * Gravity;
            double ratio = (span.Tension - mass * Gravity) / dryWeight;
            double expected = 1.0 - RigFluid.WaterDensity / LineDensity;
            Assert.AreEqual(expected, ratio, expected * 0.02, "물속 줄 무게 / 마른 줄 무게");
        }

        // 12. 늘어진 줄의 당김 (양 끝 고정): 현수선 식과 맞고, 거리가 늘수록 커지며, 줄 길이 지점에서 끊기지 않음
        [Test]
        public void SlackLine_PullMatchesCatenary()
        {
            const float length = 10f;
            double weight = LinearDensity * Gravity;

            float GetTension(float distance)
            {
                var simulation = CreateSimulation(new FlatEnvironment());
                RigNode a = simulation.AddNode("a", 1f, Vector3.zero, true);
                RigNode b = simulation.AddNode("b", 1f, Vector3.right * distance, true);
                RigSpan span = simulation.AddSpan(a, b, length, LineStiffness, 1f);
                span.SetLineBody(LineDiameter, LineDensity);
                Run(simulation, 0.2f);
                AssertFinite(simulation);
                return span.Tension;
            }

            foreach (float distance in new[] { 5f, 8f, 9f, 9.5f, 9.9f, 9.99f })
            {
                double expected = SolveCatenaryPull(weight, length, distance);
                Assert.AreEqual(expected, GetTension(distance), expected * 0.05, $"거리 {distance}m 의 당김 (N)");
            }

            float previous = 0f;
            for (float distance = 1f; distance < 10.05f; distance += 0.01f)
            {
                float tension = GetTension(distance);
                Assert.Greater(tension, previous, $"거리 {distance}m: 당김이 줄어듦");
                previous = tension;
            }

            float before = GetTension(length - 0.00001f);
            float after = GetTension(length + 0.00001f);
            Assert.AreEqual(before, after, before * 0.1f, "줄 길이 지점 앞뒤의 당김 (N)");
        }

        // 가벼운 채비: 팁 – 5m – 찌(1g) – 0.5m – 봉돌(2g) – 0.3m – 바늘(0.06g), 바람과 물살, 물 바닥 3m
        static RigSimulation CreateLightRig()
        {
            FlatEnvironment environment = CreateWater();
            environment.SetGround(-3f);
            environment.Wind = new Vector3(3f, 0f, 1f);
            environment.Current = new Vector3(0.3f, 0f, 0f);

            var simulation = CreateSimulation(environment);
            RigNode tip = simulation.AddNode("tip", 1f, new Vector3(0f, 2f, 0f), true);
            RigNode bobber = simulation.AddNode("bobber", 0.001f, new Vector3(3f, 0f, 0f));
            RigNode sinker = simulation.AddNode("sinker", 0.002f, new Vector3(3f, -0.5f, 0f));
            RigNode hook = simulation.AddNode("hook", 0.00006f, new Vector3(3f, -0.8f, 0f));
            bobber.SetShape(CreateBobberBody());
            sinker.SetShape(RigShape.Sphere(0.002f, LeadDensity));
            sinker.SetMaterial(new RigMaterial(0.5f));
            hook.SetShape(RigShape.Sphere(0.00006f, SteelDensity));
            hook.SetMaterial(new RigMaterial(0.5f));

            simulation.AddSpan(tip, bobber, 5f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            simulation.AddSpan(bobber, sinker, 0.5f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            simulation.AddSpan(sinker, hook, 0.3f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            return simulation;
        }

        // 13. 가벼운 채비 30초: 발산하지 않고, 서브스텝 단위로 봐도 멈춰 있음
        [Test]
        public void LightRig_SettlesWithoutJitter()
        {
            RigSimulation simulation = CreateLightRig();

            Run(simulation, 29f);
            AssertFinite(simulation);

            // 마지막 1초는 서브스텝 하나씩 돌려 서브스텝마다 속도를 봄 (스텝 끝만 보면 서브스텝마다 뒤집히는 떨림을 놓침)
            float subStepTime = StepTime / simulation.SubStepCount;
            int subSteps = Mathf.RoundToInt(1f / subStepTime);
            simulation.SubStepCount = 1;

            var fastest = new float[simulation.Nodes.Count];
            for (int i = 0; i < subSteps; i++)
            {
                simulation.Step(subStepTime);
                for (int n = 0; n < simulation.Nodes.Count; n++)
                    fastest[n] = Mathf.Max(fastest[n], simulation.Nodes[n].Velocity.magnitude);
            }

            AssertFinite(simulation);
            for (int n = 1; n < simulation.Nodes.Count; n++)
                Assert.Less(fastest[n], 0.01f, $"{simulation.Nodes[n].Name}: 마지막 1초의 속력 최대 (m/s, 서브스텝 단위)");

            RigNode bobber = simulation.Nodes[1];
            Assert.Greater(bobber.Submersion, 0f, "찌가 물에 닿아 있음");
            Assert.Less(bobber.Submersion, 1f, "찌가 다 잠기지 않음");
            Assert.Greater(bobber.Position.x, 3f, "찌가 물살·바람 방향으로 밀림 (m)");
        }

        // 14. 환경·힘이 있는 상태의 Clone: 같은 입력에 같은 결과, 원본과 서로 영향 없음
        [Test]
        public void Clone_WithEnvironmentAndForces_IsDeterministic()
        {
            RigSimulation simulation = CreateLightRig();
            Run(simulation, 1f);

            RigSimulation clone = simulation.Clone();
            Assert.AreSame(simulation.Environment, clone.Environment, "환경은 함께 씀");
            Assert.AreEqual(simulation.Forces.Count, clone.Forces.Count, "힘 모듈 수");
            Vector3 before = simulation.Nodes[1].Position;

            Run(clone, 2f);
            Assert.AreEqual(before, simulation.Nodes[1].Position, "복제본을 돌린 뒤 원본 위치");
            Assert.AreNotEqual(before, clone.Nodes[1].Position, "복제본은 움직였어야 함");

            Run(simulation, 2f);
            for (int i = 0; i < simulation.Nodes.Count; i++)
            {
                Assert.AreEqual(simulation.Nodes[i].Position, clone.Nodes[i].Position, $"노드 {i} 위치");
                Assert.AreEqual(simulation.Nodes[i].Velocity, clone.Nodes[i].Velocity, $"노드 {i} 속도");
                Assert.AreEqual(simulation.Nodes[i].Submersion, clone.Nodes[i].Submersion, $"노드 {i} 잠긴 비율");
                Assert.AreEqual(simulation.Nodes[i].TotalMass, clone.Nodes[i].TotalMass, $"노드 {i} 질량");
            }
            for (int i = 0; i < simulation.Spans.Count; i++)
            {
                Assert.AreEqual(simulation.Spans[i].Tension, clone.Spans[i].Tension, $"구간 {i} 장력");
                Assert.AreEqual(simulation.Spans[i].WetRatio, clone.Spans[i].WetRatio, $"구간 {i} 젖은 비율");
            }
        }

        // 15. 노드 모양(RigShape.Point)은 축 위 몸통 구간으로 저장해도 세로 길이 · 중심 · 바닥 거리 · 잠김 높이를 그대로 돌려줌
        [Test]
        public void PointShape_KeepsHeightAndCenter()
        {
            float[] centers = { 0f, 0.015f, -0.01f, 0.004f };
            const float height = 0.03f;
            for (int i = 0; i < centers.Length; i++)
            {
                float center = centers[i];
                RigShape shape = RigShape.Point(0.02f, 0.00002f, height, center);
                Assert.AreEqual(height, shape.Height, 0f, $"세로 길이 (중심 {center})");
                Assert.AreEqual(center, shape.Center, 1e-7f, $"중심 (중심 {center})");
                Assert.AreEqual(Mathf.Max(0f, height * 0.5f - center), shape.BottomOffset, 1e-7f, $"바닥 거리 (중심 {center})");
                Assert.AreEqual(height, shape.SubmergeHeight, 0f, $"잠김 높이 (중심 {center})");
            }

            RigShape point = RigShape.Point(0f, 0f, 0f);
            Assert.AreEqual(RigShape.MinHeight, point.SubmergeHeight, 0f, "크기 없는 점의 잠김 높이는 하한");
            Assert.AreEqual(0f, point.BottomOffset, 0f, "크기 없는 점은 지면에서 띄우지 않음");
        }
    }
}
