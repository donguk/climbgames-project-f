using System;
using NUnit.Framework;
using UnityEngine;

namespace ClimbGames.ProjectF.Tests
{
    // 매달린 몸체 (RigHangingBody, HangingBodyForce): 연결구 노드에 꼬리가 경첩으로 붙은 찌
    // 진자 주기 · 굽힘 강성 정지 각 · 물 위 정지 깊이 · 줄에 전하는 힘을 계산값과 비교
    public class RigHangingBodyTests
    {
        private const float Gravity = 9.81f;
        private const float StepTime = 0.02f;           // FixedUpdate 50Hz
        private const float LineStiffness = 157f;       // 나일론 4kg 줄 (N)
        private const float LineDiameter = 0.00028f;    // 나일론 줄 굵기 (m)
        private const float LineDensity = 1140f;        // 나일론 밀도 (kg/m³)
        private const float LeadDensity = 11340f;       // 납 밀도 (kg/m³)

        // 찌: 8g, 부력 12g (다 잠기면 20g 의 물), 길이 3cm, 지름 2cm, 무게중심 꼬리에서 6mm
        private const float FloatMass = 0.008f;
        private const float FloatVolume = 0.00002f;
        private const float FloatLength = 0.03f;
        private const float FloatDiameter = 0.02f;
        private const float FloatCenter = 0.006f;
        private const float BendStiffness = 0.0002f;    // 0.2 N·mm/rad
        private const float ConnectorMass = 0.0001f;    // 연결구 0.1g

        private static readonly Vector3 Down = Vector3.down * Gravity;

        static RigSimulation CreateSimulation(IFishingEnvironment environment = null, bool linePoints = false)
        {
            var simulation = new RigSimulation { Environment = environment };
            simulation.AddForce(new GravityForce(Down));
            simulation.AddForce(new BuoyancyForce(Down));
            simulation.AddForce(new BodyDragForce());
            simulation.AddForce(new LineLoadForce(Down));
            simulation.AddForce(new HangingBodyForce(Down));
            simulation.LinePoints.Enabled = linePoints;
            return simulation;
        }

        static RigHangingBody CreateFloat(float diameter = FloatDiameter, float bendStiffness = BendStiffness)
        {
            return new RigHangingBody("float", FloatMass, FloatVolume, FloatLength, diameter, FloatCenter, bendStiffness);
        }

        static RigNode AddConnector(RigSimulation simulation, Vector3 position, RigHangingBody body, bool isKinematic = false)
        {
            RigNode node = simulation.AddNode("connector", ConnectorMass, position, isKinematic);
            node.SetBody(new RigBody(0.002f, 0f, 0.002f));
            node.SetHanging(body);
            return node;
        }

        static void Run(RigSimulation simulation, float duration)
        {
            int steps = Mathf.RoundToInt(duration / StepTime);
            for (int i = 0; i < steps; i++)
                simulation.Step(StepTime);
        }

        static double Inertia => FloatMass * ((double)FloatCenter * FloatCenter + (double)FloatLength * FloatLength / 12.0);

        static void AssertFinite(RigSimulation simulation)
        {
            Assert.AreEqual(0, simulation.InvalidCount, "되돌림 횟수");
            for (int i = 0; i < simulation.Bodies.Count; i++)
            {
                RigNode node = simulation.Bodies[i];
                Assert.IsTrue(node.Position.IsFinite(), $"{node.Name} 위치가 유한하지 않음: {node.Position}");
                Assert.IsTrue(node.Velocity.IsFinite(), $"{node.Name} 속도가 유한하지 않음: {node.Velocity}");
                if (node.Hanging != null)
                {
                    Assert.IsTrue(node.Hanging.Direction.IsFinite(), "매달린 몸체 축이 유한하지 않음");
                    Assert.AreEqual(1f, node.Hanging.Direction.magnitude, 1e-4f, "매달린 몸체 축 길이");
                }
            }
        }

        // 1. 진자 주기: 연결구 고정, 굽힘 강성 · 저항 없음, 아래로 10° 에서 놓음 → 2π√(I / (m·g·r)) 와 2% 안
        [Test]
        public void Pendulum_PeriodMatchesPhysicalPendulum()
        {
            var simulation = CreateSimulation();
            RigHangingBody body = CreateFloat(0f, 0f);
            AddConnector(simulation, Vector3.zero, body, true);
            float start = 10f * Mathf.Deg2Rad;
            body.SetDirection(new Vector3(Mathf.Sin(start), -Mathf.Cos(start), 0f));

            // x 성분이 + 에서 − 로 바뀌는 시각 (스텝 사이는 직선 보간)
            float previous = body.Direction.x;
            float first = -1f;
            float last = -1f;
            int crossings = 0;
            float maxAngle = 0f;
            int steps = Mathf.RoundToInt(4f / StepTime);
            for (int i = 1; i <= steps; i++)
            {
                simulation.Step(StepTime);
                float now = body.Direction.x;
                maxAngle = Mathf.Max(maxAngle, Vector3.Angle(body.Direction, Vector3.down));
                if (previous > 0f && now <= 0f)
                {
                    float time = (i - 1 + previous / (previous - now)) * StepTime;
                    if (first < 0f)
                        first = time;
                    last = time;
                    crossings++;
                }
                previous = now;
            }

            AssertFinite(simulation);
            Assert.Greater(crossings, 5, "흔들린 횟수");
            float period = (last - first) / (crossings - 1);
            float expected = 2f * Mathf.PI * Mathf.Sqrt((float)(Inertia / (FloatMass * Gravity * FloatCenter)));
            Assert.AreEqual(expected, period, expected * 0.02f, "진자 주기 (초)");
            Assert.Less(maxAngle, 10.5f, "진폭이 커지지 않음 (도)");
        }

        // 2. 굽힘 강성 정지 각: 팽팽한 줄이 수평일 때 k·θ = m·g·r·cosθ 인 각도 둘레에서 흔들림 (평균이 2% 안)
        [Test]
        public void Bend_HoldsAtStaticAngle()
        {
            var simulation = CreateSimulation();
            RigNode upper = simulation.AddNode("upper", 0.01f, new Vector3(-0.5f, 0f, 0f), true);
            RigHangingBody body = CreateFloat(0f);
            RigNode connector = AddConnector(simulation, Vector3.zero, body, true);
            RigNode lower = simulation.AddNode("lower", 0.01f, new Vector3(0.5f, 0f, 0f), true);
            // 굽힘 강성의 줄 방향은 장력으로 가중하므로 양쪽 줄을 팽팽하게 (같은 장력)
            simulation.AddSpan(upper, connector, 0.499f, LineStiffness, 1f);
            simulation.AddSpan(connector, lower, 0.499f, LineStiffness, 1f);

            // 정지 각: k·θ − m·g·r·cosθ = 0 (이분법)
            double torque = FloatMass * Gravity * FloatCenter;
            double low = 0.0;
            double high = Math.PI * 0.5;
            for (int i = 0; i < 60; i++)
            {
                double middle = (low + high) * 0.5;
                if (BendStiffness * middle - torque * Math.Cos(middle) > 0.0)
                    high = middle;
                else
                    low = middle;
            }
            float expected = (float)low;

            // 위 이웃(−x) 쪽으로 누운 축이 정지 각보다 0.05 rad 더 처진 데서 놓음
            // 줄 장력(굽힘 방향의 가중치)은 한 스텝 뒤에 잡히므로 한 스텝 돌린 뒤 놓음
            simulation.Step(StepTime);
            float start = expected + 0.05f;
            body.SetDirection(new Vector3(-Mathf.Cos(start), -Mathf.Sin(start), 0f));
            body.SetAngularVelocity(Vector3.zero);

            float sum = 0f;
            float far = 0f;
            int steps = Mathf.RoundToInt(2f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                Vector3 axis = body.Direction;
                float angle = Mathf.Atan2(-axis.y, -axis.x);
                sum += angle;
                far = Mathf.Max(far, Mathf.Abs(angle - expected));
            }

            AssertFinite(simulation);
            Assert.AreEqual(expected, sum / steps, expected * 0.02f, "처진 각 평균 (rad)");
            Assert.Less(far, 0.06f, "정지 각에서 벗어난 최대 (rad)");
        }

        // 3. 물 위 정지: 연결구 아래 0.3m 에 봉돌 → 찌 잠긴 비율이 무게 · 부력 균형과 2% 안, 찌가 서고, 연결구는 수면 아래
        [Test]
        public void Floating_HoldsSinkerAtBalancedDepth()
        {
            const float sinkerMass = 0.002f;
            var water = new FlatEnvironment();
            water.SetWater(0f);
            var simulation = CreateSimulation(water);
            RigHangingBody body = CreateFloat();
            RigNode connector = AddConnector(simulation, new Vector3(0f, -0.01f, 0f), body);
            RigNode sinker = simulation.AddNode("sinker", sinkerMass, new Vector3(0f, -0.31f, 0f));
            RigBody sinkerBody = RigBody.Sphere(sinkerMass, LeadDensity);
            sinker.SetBody(sinkerBody);
            simulation.AddSpan(connector, sinker, 0.3f, LineStiffness, 1f);
            body.SetDirection(Vector3.up);

            Run(simulation, 19f);

            float sum = 0f;
            float fastest = 0f;
            float lowest = 1f;
            int steps = Mathf.RoundToInt(1f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                sum += body.Submersion;
                fastest = Mathf.Max(fastest, connector.Velocity.magnitude);
                lowest = Mathf.Min(lowest, Vector3.Dot(body.Direction, Vector3.up));
            }

            AssertFinite(simulation);
            float expected = ((FloatMass + ConnectorMass + sinkerMass) / RigFluid.WaterDensity - sinkerBody.Volume) / FloatVolume;
            Assert.AreEqual(expected, sum / steps, expected * 0.02f, "찌가 잠긴 비율 (마지막 1초 평균)");
            Assert.Greater(lowest, 0.99f, "찌 축 · 위 방향 (서 있음)");
            Assert.Less(connector.Position.y, 0f, "연결구는 수면 아래");
            Assert.Less(fastest, 0.01f, "마지막 1초의 연결구 속력 최대 (m/s)");
        }

        // 4. 힘 전달: 공중에 매달려 멈춘 찌 → 팁 ~ 연결구 구간 장력 = (연결구 + 찌) 무게, 1% 안
        [Test]
        public void Hanging_TransmitsWeightToLine()
        {
            var simulation = CreateSimulation();
            RigNode tip = simulation.AddNode("tip", 0.01f, Vector3.zero, true);
            RigHangingBody body = CreateFloat(0f, 0f);
            RigNode connector = AddConnector(simulation, Vector3.down * 0.5f, body);
            RigSpan span = simulation.AddSpan(tip, connector, 0.5f, LineStiffness, 1f);
            body.SetDirection(Vector3.down);

            Run(simulation, 2f);
            float sum = 0f;
            int steps = Mathf.RoundToInt(1f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                sum += span.Tension;
            }

            AssertFinite(simulation);
            float expected = (ConnectorMass + FloatMass) * Gravity;
            Assert.AreEqual(expected, sum / steps, expected * 0.01f, "줄 장력 (N)");
        }

        // 5. 복제는 매달린 몸체 상태까지 같게 이어 가고, 순간 이동 · 던지기는 각속도를 없앰
        [Test]
        public void Clone_AndReset_KeepHangingState()
        {
            var simulation = CreateSimulation();
            RigNode tip = simulation.AddNode("tip", 0.01f, Vector3.zero, true);
            RigHangingBody body = CreateFloat();
            RigNode connector = AddConnector(simulation, new Vector3(0.3f, -0.4f, 0f), body);
            simulation.AddSpan(tip, connector, 0.5f, LineStiffness, 1f);
            body.SetDirection(new Vector3(1f, 1f, 0f));
            Run(simulation, 0.5f);

            RigSimulation clone = simulation.Clone();
            RigHangingBody cloned = clone.Nodes[1].Hanging;
            Assert.IsNotNull(cloned, "복제본에 매달린 몸체가 있음");
            Assert.AreNotSame(body, cloned, "복제본은 따로 가진 몸체");
            Run(simulation, 0.5f);
            Run(clone, 0.5f);
            Assert.AreEqual(0f, Vector3.Distance(body.Direction, cloned.Direction), 1e-6f, "축 방향");
            Assert.AreEqual(0f, Vector3.Distance(connector.Position, clone.Nodes[1].Position), 1e-6f, "연결구 위치");

            Assert.Greater(body.AngularVelocity.magnitude, 0f, "흔들리는 중");
            simulation.Teleport(connector, new Vector3(0f, -0.5f, 0f));
            Assert.AreEqual(Vector3.zero, body.AngularVelocity, "순간 이동 뒤 각속도");

            Run(clone, 0.1f);
            CastPlanner.Launch(clone, new Vector3(5f, 5f, 0f));
            Assert.AreEqual(Vector3.zero, cloned.AngularVelocity, "던진 뒤 각속도");
        }

        // 6. 팁을 세게 흔들어도(0.3m, 1.5Hz, 줄 점 켬) 되돌림 없이 값이 유한하고 축 길이가 1
        [Test]
        public void HardSwing_StaysStable()
        {
            var simulation = CreateSimulation(null, true);
            RigNode tip = simulation.AddNode("tip", 0.01f, Vector3.zero, true);
            RigHangingBody body = CreateFloat();
            RigNode connector = AddConnector(simulation, Vector3.down * 1.2f, body);
            RigNode sinker = simulation.AddNode("sinker", 0.002f, Vector3.down * 1.5f);
            sinker.SetBody(RigBody.Sphere(0.002f, LeadDensity));
            simulation.AddSpan(tip, connector, 1.2f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            simulation.AddSpan(connector, sinker, 0.3f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);

            int steps = Mathf.RoundToInt(6f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                float time = (i + 1) * StepTime;
                simulation.SetKinematicTarget(tip, new Vector3(0.3f * Mathf.Sin(2f * Mathf.PI * 1.5f * time), 0f, 0f));
                simulation.Step(StepTime);
                Assert.IsTrue(body.Direction.IsFinite() && body.AngularVelocity.IsFinite(), $"{time:F2}초에 축 · 각속도가 유한하지 않음");
            }

            AssertFinite(simulation);
            Assert.IsTrue(simulation.Spans[0].HasPoints, "줄 점이 들어가 있어야 함");
        }

        // 7. 빠른 회전: 공중에 매달린 찌를 세게 돌려 놓아도 발산하지 않고 줄어듦
        //    (경첩 힘을 돌리기 전 축으로 넘기면 원심력이 다음 서브스텝 가속도 토크로 돌아와 150 rad/s 부터 발산했음)
        [Test]
        public void SpinKick_DoesNotDiverge([Values(150f, 600f, 3000f)] float spin)
        {
            var simulation = CreateSimulation(null, true);
            RigNode tip = simulation.AddNode("tip", 0.01f, Vector3.zero, true);
            RigHangingBody body = CreateFloat();
            RigNode connector = AddConnector(simulation, Vector3.down * 1.0f, body);
            body.SetDirection(Vector3.right);
            RigNode sinker = simulation.AddNode("sinker", 0.002f, Vector3.down * 1.6f);
            sinker.SetBody(RigBody.Sphere(0.002f, LeadDensity));
            simulation.AddSpan(tip, connector, 1.0f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            simulation.AddSpan(connector, sinker, 0.6f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            simulation.Step(StepTime);

            body.SetAngularVelocity(new Vector3(0f, 0f, spin));
            Run(simulation, 5f);

            AssertFinite(simulation);
            Assert.Less((connector.Position - Vector3.down).magnitude, 0.5f, "연결구가 제자리 근처에 있어야 함");
            Assert.Less(body.AngularVelocity.magnitude, 50f, "5초 뒤 각속도가 줄어 있어야 함");
        }

        // 8. 굽힘 감쇠(−c·ω): 연결구 고정, 굽힘 강성 · 저항 없음, 10° 에서 놓음
        //    → 로그 감소율로 구한 감쇠비가 c / (2√(m·g·r·I)) 와 5% 안
        [Test]
        public void BendDamping_MatchesDampingRatio()
        {
            const double ratio = 0.1;
            float damping = (float)(2.0 * ratio * Math.Sqrt(FloatMass * Gravity * FloatCenter * Inertia));
            var simulation = CreateSimulation();
            RigNode tip = simulation.AddNode("tip", 0.01f, Vector3.up, true);
            var body = new RigHangingBody("float", FloatMass, FloatVolume, FloatLength, 0f, FloatCenter, 0f, 0f, damping);
            RigNode connector = AddConnector(simulation, Vector3.zero, body, true);
            simulation.AddSpan(tip, connector, 1f, LineStiffness, 1f);
            float start = 10f * Mathf.Deg2Rad;
            body.SetDirection(new Vector3(Mathf.Sin(start), -Mathf.Cos(start), 0f));

            // + 쪽으로 흔들릴 때마다 x 의 최댓값 (진폭)
            var peaks = new System.Collections.Generic.List<float>();
            float peak = 0f;
            float previous = body.Direction.x;
            int steps = Mathf.RoundToInt(3f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                float now = body.Direction.x;
                if (now > 0f)
                    peak = Mathf.Max(peak, now);
                if (previous > 0f && now <= 0f)
                {
                    peaks.Add(peak);
                    peak = 0f;
                }
                previous = now;
            }

            AssertFinite(simulation);
            Assert.GreaterOrEqual(peaks.Count, 5, "흔들린 횟수");
            int cycles = peaks.Count - 1;
            double decrement = Math.Log(peaks[0] / peaks[cycles]) / cycles;
            double measured = decrement / Math.Sqrt(4.0 * Math.PI * Math.PI + decrement * decrement);
            Assert.AreEqual(ratio, measured, ratio * 0.05, "감쇠비");
        }

        // 9. 몸통 구간 부력: 모델 크기의 찌(길이 238mm, 몸통 116 ~ 175mm, 무게중심 145mm) + 0.3m 아래 봉돌
        //    → 찌가 서고, 잠긴 비율이 무게 · 부력 균형과 2% 안, 수면이 몸통에서 그 비율 자리 (2mm 안)
        [Test]
        public void Floating_BodySection_SetsWaterline()
        {
            const float sinkerMass = 0.002f;
            const float length = 0.238f;
            const float bodyStart = 0.116f;
            const float bodyLength = 0.059f;
            var water = new FlatEnvironment();
            water.SetWater(0f);
            var simulation = CreateSimulation(water);
            var body = new RigHangingBody("float", FloatMass, FloatVolume, length, 0.038f, 0.145f, BendStiffness, 0f, 0.001f, bodyStart, bodyLength);
            RigNode connector = AddConnector(simulation, new Vector3(0f, -0.14f, 0f), body);
            RigNode sinker = simulation.AddNode("sinker", sinkerMass, new Vector3(0f, -0.44f, 0f));
            RigBody sinkerBody = RigBody.Sphere(sinkerMass, LeadDensity);
            sinker.SetBody(sinkerBody);
            simulation.AddSpan(connector, sinker, 0.3f, LineStiffness, 1f);
            body.SetDirection(Vector3.up);

            Run(simulation, 19f);

            float submersion = 0f;
            float height = 0f;
            float lowest = 1f;
            int steps = Mathf.RoundToInt(1f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                submersion += body.Submersion;
                height += connector.Position.y;
                lowest = Mathf.Min(lowest, Vector3.Dot(body.Direction, Vector3.up));
            }
            submersion /= steps;
            height /= steps;

            AssertFinite(simulation);
            float expected = ((FloatMass + ConnectorMass + sinkerMass) / RigFluid.WaterDensity - sinkerBody.Volume) / FloatVolume;
            Assert.AreEqual(expected, submersion, expected * 0.02f, "찌가 잠긴 비율 (마지막 1초 평균)");
            Assert.Greater(lowest, 0.98f, "찌 축 · 위 방향 (서 있음)");
            Assert.AreEqual(0f, height + bodyStart + expected * bodyLength, 0.002f, "수면 높이 − 몸통에서 잠긴 비율 자리 (m)");
        }

        // 10. 굽힘 감쇠는 에너지를 넣지 않음: 중력 없이 멈춘 찌, 연결구 아래 줄이 빠르게 돌며 흔들려도 찌는 돌지 않음
        //     (줄 방향 기준 감쇠는 반작용 없이 줄의 흔들림을 찌에 넣어, world 씬에서 찌가 멈추지 않고 돌았음)
        [Test]
        public void BendDamping_DoesNotPumpFromLineMotion()
        {
            var simulation = new RigSimulation();
            simulation.AddForce(new HangingBodyForce(Vector3.zero));
            RigNode tip = simulation.AddNode("tip", 0.01f, Vector3.up * 0.3f, true);
            var body = new RigHangingBody("float", FloatMass, FloatVolume, 0.238f, 0f, 0.145f, 0f, 0f, 0.001f, 0.116f, 0.059f);
            RigNode connector = AddConnector(simulation, Vector3.zero, body, true);
            body.SetDirection(Vector3.right);
            RigNode lower = simulation.AddNode("lower", 0.001f, Vector3.down * 0.3f, true);
            simulation.AddSpan(tip, connector, 0.3f, LineStiffness, 1f);
            simulation.AddSpan(connector, lower, 0.3f, LineStiffness, 1f);

            float fastest = 0f;
            int steps = Mathf.RoundToInt(5f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                // 아래 노드가 연결구 둘레를 돌며(10 rad/s) 흔들림 (줄 방향이 빠르게 바뀜)
                float time = (i + 1) * StepTime;
                float angle = 10f * time;
                float wobble = 0.6f * Mathf.Sin(37f * time);
                Vector3 target = new Vector3(Mathf.Sin(wobble) * Mathf.Cos(angle), -Mathf.Cos(wobble), Mathf.Sin(wobble) * Mathf.Sin(angle)) * 0.3f;
                simulation.SetKinematicTarget(lower, target);
                simulation.Step(StepTime);
                fastest = Mathf.Max(fastest, body.AngularVelocity.magnitude);
            }

            AssertFinite(simulation);
            Assert.Less(fastest, 1e-3f, "찌 각속도 최대 (rad/s)");
        }

        // 11. 큰 굽힘 감쇠도 발산하지 않음: 가벼운 연결구(0.1g)를 옆으로 밀어 돌림 (스펙 상한 1 N·m·s 까지)
        //     감쇠 반작용이 연결구 힘으로 한 서브스텝 늦게 돌아와, 상한(c·dt/I ≤ 0.25)이 없으면 0.07 N·m·s 부터 발산했음
        [Test]
        public void LargeBendDamping_DoesNotDiverge([Values(0.001f, 0.1f, 1f)] float damping)
        {
            var simulation = new RigSimulation();
            simulation.AddForce(new GravityForce(Down));
            simulation.AddForce(new HangingBodyForce(Down));
            RigNode tip = simulation.AddNode("tip", 0.01f, Vector3.zero, true);
            var body = new RigHangingBody("float", FloatMass, FloatVolume, 0.238f, 0f, 0.145f, 0.0002f, 0f, damping, 0.116f, 0.059f);
            RigNode connector = AddConnector(simulation, Vector3.down * 0.25f, body, false);
            body.SetDirection(new Vector3(1f, 0.3f, 0f));
            RigNode lower = simulation.AddNode("lower", 0.002f, Vector3.down * 0.85f);
            simulation.AddSpan(tip, connector, 0.25f, LineStiffness, 1f);
            simulation.AddSpan(connector, lower, 0.6f, LineStiffness, 1f);
            simulation.Teleport(connector, connector.Position, new Vector3(0f, 0f, 1.5f));

            float fastest = 0f;
            int steps = Mathf.RoundToInt(10f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                if (i >= steps / 2)
                    fastest = Mathf.Max(fastest, connector.Velocity.magnitude);
            }

            AssertFinite(simulation);
            Assert.Less(fastest, 1f, "5 ~ 10초 연결구 속도 최대 (m/s)");
        }

        // 12. 늘어진 줄은 찌를 기울이지 않음: 수면에 뜬 찌, 위 줄은 늘어져 옆으로 누움(장력 거의 0), 아래 줄은 봉돌로 팽팽
        //     (굽힘 강성의 줄 방향을 장력과 상관없이 이웃 점으로 정하면 늘어진 위 줄 쪽으로 9° 기울었음)
        [Test]
        public void SlackUpperLine_DoesNotTiltFloat()
        {
            const float sinkerMass = 0.002f;
            var water = new FlatEnvironment();
            water.SetWater(0f);
            var simulation = CreateSimulation(water, true);
            RigNode tip = simulation.AddNode("tip", 0.01f, new Vector3(-3f, 0.5f, 0f), true);
            var body = new RigHangingBody("float", FloatMass, FloatVolume, 0.238f, 0.038f, 0.145f, BendStiffness, 0f, 0.001f, 0.116f, 0.059f);
            RigNode connector = AddConnector(simulation, new Vector3(0f, -0.14f, 0f), body);
            RigNode sinker = simulation.AddNode("sinker", sinkerMass, new Vector3(0f, -0.44f, 0f));
            sinker.SetBody(RigBody.Sphere(sinkerMass, LeadDensity));
            simulation.AddSpan(tip, connector, 3.5f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            simulation.AddSpan(connector, sinker, 0.3f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            body.SetDirection(Vector3.up);

            Run(simulation, 20f);

            AssertFinite(simulation);
            Assert.Less(simulation.Spans[0].Tension, 0.002f, "위 줄 장력 (N, 늘어짐)");
            Assert.Less(Vector3.Angle(body.Direction, Vector3.up), 2f, "찌 기울기 (°)");
        }
    }
}
