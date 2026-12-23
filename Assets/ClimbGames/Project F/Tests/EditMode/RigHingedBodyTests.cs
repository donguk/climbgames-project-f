using System;
using NUnit.Framework;
using UnityEngine;

namespace ClimbGames.ProjectF.Tests
{
    // 경첩 몸체 (RigHingedBody, HingedBodyForce, RigHingedSolver): 연결구 노드에 꼬리가 경첩으로 붙은 찌
    // 진자 주기 · 굽힘 강성 정지 각 · 물 위 정지 깊이 · 줄에 전하는 힘을 계산값과 비교
    public class RigHingedBodyTests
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
        private const float HeadFriction = 0.5f;        // 머리 지면 마찰 (장비 데이터와 같은 값)

        private static readonly Vector3 Down = Vector3.down * Gravity;

        static RigSimulation CreateSimulation(IFishingEnvironment environment = null, bool linePoints = false)
        {
            var simulation = new RigSimulation { Environment = environment };
            simulation.AddForce(new GravityForce(Down));
            simulation.AddForce(new BuoyancyForce(Down));
            simulation.AddForce(new BodyDragForce());
            simulation.AddForce(new LineLoadForce(Down));
            simulation.AddForce(new HingedBodyForce(Down));
            simulation.LinePoints.Enabled = linePoints;
            return simulation;
        }

        static RigHingedBody CreateFloat(float diameter = FloatDiameter, float bendStiffness = BendStiffness)
        {
            return new RigHingedBody("float", FloatMass, FloatCenter, RigShape.Stick(FloatLength, diameter, FloatVolume, 0f, 0f), new RigMaterial(HeadFriction, 0f), bendStiffness, 0f);
        }

        static RigNode AddConnector(RigSimulation simulation, Vector3 position, RigHingedBody body, bool isKinematic = false)
        {
            RigNode node = simulation.AddNode("connector", ConnectorMass, position, isKinematic);
            node.SetShape(RigShape.Point(0.002f, 0f, 0.002f));
            simulation.AttachHingedBody(node, body);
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
                RigHingedBody hinged = simulation.GetHingedBody(node);
                if (hinged != null)
                {
                    Assert.IsTrue(hinged.Direction.IsFinite(), "경첩 몸체 축이 유한하지 않음");
                    Assert.AreEqual(1f, hinged.Direction.magnitude, 1e-4f, "경첩 몸체 축 길이");
                }
            }
        }

        // 1. 진자 주기: 연결구 고정, 굽힘 강성 · 저항 없음, 아래로 10° 에서 놓음 → 2π√(I / (m·g·r)) 와 2% 안
        [Test]
        public void Pendulum_PeriodMatchesPhysicalPendulum()
        {
            var simulation = CreateSimulation();
            RigHingedBody body = CreateFloat(0f, 0f);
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

        // 2. 굽힘 강성 정지 각: 팽팽한 줄이 수평일 때 k·sinθ = m·g·r·cosθ 인 각도 둘레에서 흔들림 (평균이 2% 안)
        [Test]
        public void Bend_HoldsAtStaticAngle()
        {
            var simulation = CreateSimulation();
            RigNode upper = simulation.AddNode("upper", 0.01f, new Vector3(-0.5f, 0f, 0f), true);
            RigHingedBody body = CreateFloat(0f);
            RigNode connector = AddConnector(simulation, Vector3.zero, body, true);
            RigNode lower = simulation.AddNode("lower", 0.01f, new Vector3(0.5f, 0f, 0f), true);
            // 굽힘 강성의 줄 방향은 장력으로 가중하므로 양쪽 줄을 팽팽하게 (같은 장력)
            simulation.AddSpan(upper, connector, 0.499f, LineStiffness, 1f);
            simulation.AddSpan(connector, lower, 0.499f, LineStiffness, 1f);

            // 정지 각: k·sinθ = m·g·r·cosθ
            float expected = Mathf.Atan(FloatMass * Gravity * FloatCenter / BendStiffness);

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
            RigHingedBody body = CreateFloat();
            RigNode connector = AddConnector(simulation, new Vector3(0f, -0.01f, 0f), body);
            RigNode sinker = simulation.AddNode("sinker", sinkerMass, new Vector3(0f, -0.31f, 0f));
            RigShape sinkerBody = RigShape.Sphere(sinkerMass, LeadDensity);
            sinker.SetShape(sinkerBody);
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
            RigHingedBody body = CreateFloat(0f, 0f);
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

        // 5. 복제는 경첩 몸체 상태까지 같게 이어 가고, 순간 이동 · 던지기는 각속도를 없앰
        [Test]
        public void Clone_AndReset_KeepHingedState()
        {
            var simulation = CreateSimulation();
            RigNode tip = simulation.AddNode("tip", 0.01f, Vector3.zero, true);
            RigHingedBody body = CreateFloat();
            RigNode connector = AddConnector(simulation, new Vector3(0.3f, -0.4f, 0f), body);
            simulation.AddSpan(tip, connector, 0.5f, LineStiffness, 1f);
            body.SetDirection(new Vector3(1f, 1f, 0f));
            Run(simulation, 0.5f);

            RigSimulation clone = simulation.Clone();
            RigHingedBody cloned = clone.GetHingedBody(clone.Nodes[1]);
            Assert.IsNotNull(cloned, "복제본에 경첩 몸체가 있음");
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

        // 6. 팁을 세게 흔들어도(0.3m, 1.5Hz, 줄 점 켬) 되돌림 없이 값이 유한하고 축 길이가 1, 꼬리가 연결구에서 0.1mm 안
        [Test]
        public void HardSwing_StaysStable()
        {
            float maxJointError = 0f;
            var simulation = CreateSimulation(null, true);
            RigNode tip = simulation.AddNode("tip", 0.01f, Vector3.zero, true);
            RigHingedBody body = CreateFloat();
            RigNode connector = AddConnector(simulation, Vector3.down * 1.2f, body);
            RigNode sinker = simulation.AddNode("sinker", 0.002f, Vector3.down * 1.5f);
            sinker.SetShape(RigShape.Sphere(0.002f, LeadDensity));
            simulation.AddSpan(tip, connector, 1.2f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            simulation.AddSpan(connector, sinker, 0.3f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);

            int steps = Mathf.RoundToInt(6f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                float time = (i + 1) * StepTime;
                simulation.SetKinematicTarget(tip, new Vector3(0.3f * Mathf.Sin(2f * Mathf.PI * 1.5f * time), 0f, 0f));
                simulation.Step(StepTime);
                Assert.IsTrue(body.Direction.IsFinite() && body.AngularVelocity.IsFinite(), $"{time:F2}초에 축 · 각속도가 유한하지 않음");
                maxJointError = Mathf.Max(maxJointError, Vector3.Distance(body.Tail, connector.Position));
            }

            AssertFinite(simulation);
            Assert.IsTrue(simulation.Spans[0].HasPoints, "줄 점이 들어가 있어야 함");
            Assert.Less(maxJointError, 0.0001f, "꼬리 ↔ 연결구 이음 오차 (m, 스텝 끝)");
        }

        // 7. 빠른 회전: 공중에 매달린 찌를 세게 돌려 놓아도 발산하지 않고 줄어듦
        //    (경첩 힘을 돌리기 전 축으로 넘기면 원심력이 다음 서브스텝 가속도 토크로 돌아와 150 rad/s 부터 발산했음)
        [Test]
        public void SpinKick_DoesNotDiverge([Values(150f, 600f, 3000f)] float spin)
        {
            var simulation = CreateSimulation(null, true);
            RigNode tip = simulation.AddNode("tip", 0.01f, Vector3.zero, true);
            RigHingedBody body = CreateFloat();
            RigNode connector = AddConnector(simulation, Vector3.down * 1.0f, body);
            body.SetDirection(Vector3.right);
            RigNode sinker = simulation.AddNode("sinker", 0.002f, Vector3.down * 1.6f);
            sinker.SetShape(RigShape.Sphere(0.002f, LeadDensity));
            simulation.AddSpan(tip, connector, 1.0f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            simulation.AddSpan(connector, sinker, 0.6f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            simulation.Step(StepTime);

            body.SetAngularVelocity(new Vector3(0f, 0f, spin));
            Run(simulation, 5f);

            AssertFinite(simulation);
            Assert.Less(body.AngularVelocity.magnitude, 50f, "5초 뒤 각속도가 줄어 있어야 함");

            // 흔들림이 잦아들었는지는 30 ~ 35초의 최대로 봄: 3000 rad/s 는 채비가 2m 쯤 튄 뒤 크게 흔들려,
            // 5초 순간의 자리는 회전을 0.02% 만 바꿔도 0.01 ~ 1m 로 달라짐
            Run(simulation, 25f);
            float farthest = 0f;
            int steps = Mathf.RoundToInt(5f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                farthest = Mathf.Max(farthest, (connector.Position - Vector3.down).magnitude);
            }

            AssertFinite(simulation);
            Assert.Less(farthest, 0.5f, "연결구가 제자리 근처에서 흔들림 (m, 30 ~ 35초 최대)");
        }

        // 8. 굽힘 감쇠(−c·ω): 연결구 고정, 굽힘 강성 · 저항 없음, 10° 에서 놓음
        //    → 로그 감소율로 구한 감쇠비에서 감쇠 없이 잰 값을 뺀 것이 c / (2√(m·g·r·I)) 와 5% 안
        //    감쇠 없이 잰 값은 XPBD 이음 투영의 수치 감쇠 (서브스텝 크기에 비례, 이 진자 23 rad/s · 2.5ms 에서 약 0.027)
        [Test]
        public void BendDamping_MatchesDampingRatio()
        {
            const double ratio = 0.1;
            float damping = (float)(2.0 * ratio * Math.Sqrt(FloatMass * Gravity * FloatCenter * Inertia));
            double numerical = MeasureDampingRatio(0f);
            double measured = MeasureDampingRatio(damping);
            Assert.Less(numerical, 0.04, "수치 감쇠비 (감쇠 없음)");
            Assert.AreEqual(ratio, measured - numerical, ratio * 0.05, "굽힘 감쇠가 더한 감쇠비");
        }

        // 연결구 고정 진자의 감쇠비 (+ 쪽 진폭의 로그 감소율, 3초)
        static double MeasureDampingRatio(float damping)
        {
            var simulation = CreateSimulation();
            RigNode tip = simulation.AddNode("tip", 0.01f, Vector3.up, true);
            var body = new RigHingedBody("float", FloatMass, FloatCenter, RigShape.Stick(FloatLength, 0f, FloatVolume, 0f, 0f), new RigMaterial(HeadFriction, 0f), 0f, damping);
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
            return decrement / Math.Sqrt(4.0 * Math.PI * Math.PI + decrement * decrement);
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
            var body = new RigHingedBody("float", FloatMass, 0.145f, RigShape.Stick(length, 0.038f, FloatVolume, bodyStart, bodyLength), new RigMaterial(HeadFriction, 0f), BendStiffness, 0.001f);
            RigNode connector = AddConnector(simulation, new Vector3(0f, -0.14f, 0f), body);
            RigNode sinker = simulation.AddNode("sinker", sinkerMass, new Vector3(0f, -0.44f, 0f));
            RigShape sinkerBody = RigShape.Sphere(sinkerMass, LeadDensity);
            sinker.SetShape(sinkerBody);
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
            simulation.AddForce(new HingedBodyForce(Vector3.zero));
            RigNode tip = simulation.AddNode("tip", 0.01f, Vector3.up * 0.3f, true);
            var body = new RigHingedBody("float", FloatMass, 0.145f, RigShape.Stick(0.238f, 0f, FloatVolume, 0.116f, 0.059f), new RigMaterial(HeadFriction, 0f), 0f, 0.001f);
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
            simulation.AddForce(new HingedBodyForce(Down));
            RigNode tip = simulation.AddNode("tip", 0.01f, Vector3.zero, true);
            var body = new RigHingedBody("float", FloatMass, 0.145f, RigShape.Stick(0.238f, 0f, FloatVolume, 0.116f, 0.059f), new RigMaterial(HeadFriction, 0f), 0.0002f, damping);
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
            var body = new RigHingedBody("float", FloatMass, 0.145f, RigShape.Stick(0.238f, 0.038f, FloatVolume, 0.116f, 0.059f), new RigMaterial(HeadFriction, 0f), BendStiffness, 0.001f);
            RigNode connector = AddConnector(simulation, new Vector3(0f, -0.14f, 0f), body);
            RigNode sinker = simulation.AddNode("sinker", sinkerMass, new Vector3(0f, -0.44f, 0f));
            sinker.SetShape(RigShape.Sphere(sinkerMass, LeadDensity));
            simulation.AddSpan(tip, connector, 3.5f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            simulation.AddSpan(connector, sinker, 0.3f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            body.SetDirection(Vector3.up);

            Run(simulation, 20f);

            AssertFinite(simulation);
            Assert.Less(simulation.Spans[0].Tension, 0.002f, "위 줄 장력 (N, 늘어짐)");
            Assert.Less(Vector3.Angle(body.Direction, Vector3.up), 2f, "찌 기울기 (°)");
        }

        // 13. 머리가 땅에 닿으면 땅이 받침: 고정 팁 아래 0.2m 줄에 연결구, 찌(23.8cm)를 45° 로 놓으면 머리를 땅에 대고 기울어 멈춤
        //     연결구 둘레 토크: 땅 반력 N·L·sinφ = 무게 W·r·sinφ − 굽힘 강성 k·sin(축과 줄 사이 각) (φ: 축이 아래에서 기운 각)
        //     줄은 나머지(연결구 + 찌 무게 − N)를 듦. 전에는 땅이 받치지 않아 줄이 찌 무게를 다 들었고,
        //     받치기만 하고 머리 마찰이 없으면 연결구가 진자처럼 흔들려(굽힘 강성이 키움) 머리가 땅에서 떨어졌음
        [Test]
        public void HeadOnGround_GroundCarriesPartOfWeight()
        {
            const float length = 0.238f;
            const float center = 0.145f;
            const float diameter = 0.038f;
            var ground = new FlatEnvironment();
            ground.SetGround(0f);
            var simulation = CreateSimulation(ground);
            RigNode tip = simulation.AddNode("tip", 0.01f, new Vector3(0f, 0.4f, 0f), true);
            var body = new RigHingedBody("float", FloatMass, center, RigShape.Stick(length, diameter, FloatVolume, 0.116f, 0.059f), new RigMaterial(HeadFriction, 0f), BendStiffness, 0.001f);
            RigNode connector = AddConnector(simulation, new Vector3(0f, 0.2f, 0f), body);
            simulation.AddSpan(tip, connector, 0.2f, LineStiffness, 1f);
            body.SetDirection(new Vector3(1f, -1f, 0f));

            Run(simulation, 10f);

            AssertFinite(simulation);
            Vector3 axis = body.Direction;
            float tilt = Vector3.Angle(axis, Vector3.down) * Mathf.Deg2Rad;
            float bend = Vector3.Angle(axis, tip.Position - connector.Position) * Mathf.Deg2Rad;
            float weight = Gravity * FloatMass;
            float expectedSupport = (weight * center * Mathf.Sin(tilt) - BendStiffness * Mathf.Sin(bend)) / (length * Mathf.Sin(tilt));
            float head = connector.Position.y + length * axis.y;
            Assert.Less(connector.Velocity.magnitude, 0.01f, "연결구 속력 (m/s, 멈춤)");
            Assert.Greater(Vector3.Angle(axis, Vector3.down), 20f, "찌 기울기 (°, 머리를 땅에 댐)");
            Assert.AreEqual(diameter * 0.5f, head, 0.002f, "머리 높이 (m, 반지름)");
            Assert.AreEqual(expectedSupport, body.GroundSupport, expectedSupport * 0.05f, "땅이 머리를 받치는 힘 (N)");

            // 머리가 핀으로 잡히면 정지 마찰이 옆 힘을 받아 줄이 조금 기운 채 멈출 수 있음 (멈춘 자리는 닿은 과정에 따라 다름)
            // 땅이 머리에 준 힘 = 받침 N·위 + 축 방향 핀 힘 p·(−축). 연결구 + 찌가 멈춰 있으므로 T·u + N·위 − p·축 = 전체 무게·위
            //   가로: T·u_x = p·a_x, 세로: T·(u_y − u_x·a_y / a_x) = 전체 무게 − N
            Vector3 line = (tip.Position - connector.Position).normalized;
            float total = Gravity * (ConnectorMass + FloatMass);
            float expectedTension = (total - body.GroundSupport) / (line.y - line.x * axis.y / axis.x);
            float tension = simulation.Spans[0].Tension;
            Assert.AreEqual(expectedTension, tension, expectedTension * 0.05f, "줄 장력 (N, 받침 · 줄 기울기로 구한 값)");
            Assert.LessOrEqual(Mathf.Abs(tension * line.x), 0.5f * (total - tension * line.y) + 1e-5f, "땅이 머리에 준 가로 힘 (N, 마찰 원뿔 안)");
            Assert.Less(tension, total * 0.6f, "줄 장력 (N, 찌 무게를 다 들지 않음)");
        }

        // 경사 지면(법선이 z 축 둘레로 slope 기울어짐, +x 가 오르막) 위 고정 팁 아래 0.2m 줄에 연결구, 찌(23.8cm)를 side 쪽(+1 오르막, −1 내리막)으로 45° 로 놓음
        static RigSimulation CreateSlopeRig(float slope, float side, out RigNode tip, out RigNode connector, out RigHingedBody body)
        {
            var ground = new FlatEnvironment();
            ground.SetGround(Vector3.zero, Quaternion.Euler(0f, 0f, slope) * Vector3.up);
            var simulation = CreateSimulation(ground);
            tip = simulation.AddNode("tip", 0.01f, new Vector3(0f, 0.4f, 0f), true);
            body = new RigHingedBody("float", FloatMass, 0.145f, RigShape.Stick(0.238f, 0.038f, FloatVolume, 0.116f, 0.059f), new RigMaterial(HeadFriction, 0f), BendStiffness, 0.001f);
            connector = AddConnector(simulation, new Vector3(0f, 0.2f, 0f), body);
            simulation.AddSpan(tip, connector, 0.2f, LineStiffness, 1f);
            body.SetDirection(new Vector3(side, -1f, 0f));
            return simulation;
        }

        // 14. 경사에서 머리를 땅에 대도 땅이 찌를 옆으로 밀지 않음 (마찰 원뿔 안, μ 0.5 → 약 27° 아래)
        //     땅이 주는 힘을 법선 방향으로만 주면 N·sinθ 만큼 내리막으로 밀어, 정지 마찰이 없는 머리가 연결구를 밀어내 줄이 기울었음
        //     (15° · 머리 내리막에서 8°, 25° · 머리 오르막에서 33°), 15° 이상 · 머리 오르막은 찌가 받침대처럼 떠받쳐 떨렸음
        //     머리 정지 마찰(고정점)이 있어 줄이 기운 채 내려앉으면 그 자리에 머묾 (옆 당김 < μN). 그래서 줄이 곧게 서는지가 아니라,
        //     내려앉은 뒤 줄 기울기가 커지지 않고(밀지 않음) 옆 당김이 마찰 한도 안인지를 봄
        [Test]
        public void HeadOnSlope_DoesNotPushConnector([Values(10f, 25f)] float slope, [Values(1f, -1f)] float side)
        {
            var simulation = CreateSlopeRig(slope, side, out RigNode tip, out RigNode connector, out RigHingedBody body);

            Run(simulation, 5f);
            float settledTilt = Vector3.Angle(connector.Position - tip.Position, Vector3.down);
            Run(simulation, 25f);

            AssertFinite(simulation);
            Vector3 line = tip.Position - connector.Position;
            float sidePull = simulation.Spans[0].Tension * new Vector2(line.x, line.z).magnitude / line.magnitude;
            Assert.Greater(body.GroundSupport, 0f, "땅이 머리를 받치는 힘 (N)");
            Assert.Less(connector.Velocity.magnitude, 0.01f, "연결구 속력 (m/s, 멈춤)");
            Assert.LessOrEqual(Vector3.Angle(-line, Vector3.down), settledTilt + 0.1f, "5초 뒤보다 줄 기울기가 커지지 않음 (°)");
            Assert.Less(sidePull, 0.5f * body.GroundSupport, "줄이 옆으로 당기는 힘 < μN (N)");
        }

        // 15. 마찰 원뿔 밖의 가파른 경사(35°)에서도 떨지 않고 멈춤
        //     버티는 힘(정지 마찰)을 움직임과 상관없이 걸면 머리가 오르막으로 미끄러질 때 밀어 에너지를 넣어,
        //     25° 이상 · 머리 내리막에서 연결구가 최대 1 m/s 로 흔들렸음
        [Test]
        public void HeadOnSteepSlope_Settles([Values(1f, -1f)] float side)
        {
            var simulation = CreateSlopeRig(35f, side, out RigNode tip, out RigNode connector, out RigHingedBody body);

            Run(simulation, 20f);
            float maxSpeed = 0f;
            int steps = Mathf.RoundToInt(10f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                maxSpeed = Mathf.Max(maxSpeed, connector.Velocity.magnitude);
            }

            AssertFinite(simulation);
            Assert.Less(maxSpeed, 0.01f, "20 ~ 30초 연결구 최대 속력 (m/s)");
            Assert.Less(body.AngularVelocity.magnitude, 0.01f, "찌 각속도 (rad/s)");
        }

        // 16. 땅에 누운 찌를 줄로 끌면 머리가 뒤로 처져 꼬리부터 끌려옴: 머리가 끄는 방향에서 startAngle 만큼 앞서게 눕히고 팁을 0.5 m/s 로 6초 끎
        //     머리 마찰이 연결구 저항으로만 걸리던 때는 찌를 돌리는 토크가 없어 머리가 앞선 채 모양 그대로 끌려왔음 (20° → 21°, 60° → 61°)
        [Test]
        public void DraggedOnGround_TailLeads([Values(20f, 60f)] float startAngle)
        {
            var ground = new FlatEnvironment();
            ground.SetGround(0f);
            var simulation = CreateSimulation(ground);
            Vector3 tipPosition = new Vector3(-1f, 0.3f, 0f);
            RigNode tip = simulation.AddNode("tip", 0.01f, tipPosition, true);
            var body = new RigHingedBody("float", FloatMass, 0.145f, RigShape.Stick(0.238f, 0.038f, FloatVolume, 0.116f, 0.059f), new RigMaterial(HeadFriction, 0f), BendStiffness, 0.001f);
            RigNode connector = AddConnector(simulation, new Vector3(0f, 0.01f, 0f), body);
            simulation.AddSpan(tip, connector, 1.1f, LineStiffness, 1f);
            float angle = startAngle * Mathf.Deg2Rad;
            body.SetDirection(new Vector3(-Mathf.Cos(angle), 0f, Mathf.Sin(angle)));
            Run(simulation, 2f);

            int steps = Mathf.RoundToInt(6f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                tipPosition += Vector3.left * (0.5f * StepTime);
                simulation.SetKinematicTarget(tip, tipPosition);
                simulation.Step(StepTime);
            }

            AssertFinite(simulation);
            Vector3 axis = body.Direction;
            Vector3 flat = new Vector3(axis.x, 0f, axis.z);
            Assert.Less(connector.Position.x, -2f, "연결구가 끌려옴 (m)");
            Assert.Greater(Vector3.Angle(flat, Vector3.left), 150f, "축과 끄는 방향 사이 각 (°, 180 = 꼬리가 앞섬)");
        }

        // 평지, 연결구(땅 위 0.15m)를 팁에서 1.2m 줄로 매달되 줄이 lineTilt 만큼 기울게(옆으로 당김) 하고, 찌 머리를 땅에 댐
        static RigSimulation CreateSidePullRig(float lineTilt, out RigNode connector, out RigHingedBody body)
        {
            var ground = new FlatEnvironment();
            ground.SetGround(0f);
            var simulation = CreateSimulation(ground);
            Vector3 connectorPosition = new Vector3(0f, 0.15f, 0f);
            float angle = lineTilt * Mathf.Deg2Rad;
            RigNode tip = simulation.AddNode("tip", 0.01f, connectorPosition + new Vector3(-Mathf.Sin(angle), Mathf.Cos(angle), 0f) * 1.2f, true);
            body = new RigHingedBody("float", FloatMass, 0.145f, RigShape.Stick(0.238f, 0.038f, FloatVolume, 0.116f, 0.059f), new RigMaterial(HeadFriction, 0f), BendStiffness, 0.001f);
            connector = AddConnector(simulation, connectorPosition, body);
            simulation.AddSpan(tip, connector, 1.2f, LineStiffness, 1f);
            body.SetDirection(new Vector3(1f, -0.6f, 0f));
            return simulation;
        }

        // 17. 줄이 옆으로 당겨도 마찰 한도 안이면 머리가 완전히 섬 (줄 20° → 옆 힘 0.0125 N < μN 0.0226 N)
        //     미끄럼 마찰만 있던 때는 멈추면 힘이 0 이라, 로드를 내려 줄이 기울면 찌가 저절로 계속 기어갔음 (2 cm/s)
        [Test]
        public void SidePullBelowFriction_Holds()
        {
            var simulation = CreateSidePullRig(20f, out RigNode connector, out RigHingedBody body);
            Run(simulation, 10f);
            Vector3 start = connector.Position;
            float maxSpeed = 0f;
            int steps = Mathf.RoundToInt(10f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                maxSpeed = Mathf.Max(maxSpeed, connector.Velocity.magnitude);
            }

            AssertFinite(simulation);
            Assert.Greater(body.GroundSupport, 0f, "땅이 머리를 받치는 힘 (N)");
            Assert.Less(Vector3.Distance(start, connector.Position), 0.001f, "10 ~ 20초 연결구 이동 (m)");
            Assert.Less(maxSpeed, 1e-4f, "10 ~ 20초 연결구 최대 속력 (m/s)");
        }

        // 18. 옆 힘이 마찰 한도를 넘으면 미끄러짐 (줄 45°)
        [Test]
        public void SidePullAboveFriction_Slides()
        {
            var simulation = CreateSidePullRig(45f, out RigNode connector, out RigHingedBody body);
            Vector3 start = connector.Position;
            Run(simulation, 10f);

            AssertFinite(simulation);
            Assert.Less(connector.Position.x - start.x, -0.01f, "연결구가 팁 쪽(−x)으로 미끄러짐 (m)");
        }

        // 연결구를 일정한 방향으로 미는 힘: 크기 = ratio × μN (μ 0.5, N = 지난 서브스텝 받침)
        class ConnectorPush : IRigForce
        {
            public RigNode node;
            public RigHingedBody body;
            public Vector3 direction;
            public float ratio;

            public void Apply(RigSimulation simulation, float deltaTime) => node.AddForce(direction * (ratio * 0.5f * body.GroundSupport));
            public IRigForce Clone() => new ConnectorPush { direction = direction, ratio = ratio };
        }

        // 평지, 팁 아래 1.2m 줄에 연결구(땅 위 0.15m), 찌 머리를 azimuth 쪽으로 땅에 댐. 5초 놓아 둔 뒤 연결구를 −x 로 ratio × μN 만큼 밂
        // 돌려줌: 밀기 시작한 뒤 2초 동안 머리가 움직인 거리 (m)
        static float PushHead(float azimuth, float ratio)
        {
            var ground = new FlatEnvironment();
            ground.SetGround(0f);
            var simulation = CreateSimulation(ground);
            RigNode tip = simulation.AddNode("tip", 0.01f, new Vector3(0f, 1.35f, 0f), true);
            var body = new RigHingedBody("float", FloatMass, 0.145f, RigShape.Stick(0.238f, 0.038f, FloatVolume, 0.116f, 0.059f), new RigMaterial(HeadFriction, 0f), BendStiffness, 0.001f);
            RigNode connector = AddConnector(simulation, new Vector3(0f, 0.15f, 0f), body);
            simulation.AddSpan(tip, connector, 1.2f, LineStiffness, 1f);
            var push = new ConnectorPush { node = connector, body = body, direction = Vector3.left };
            simulation.AddForce(push);
            float angle = azimuth * Mathf.Deg2Rad;
            body.SetDirection(new Vector3(Mathf.Cos(angle), -0.6f, Mathf.Sin(angle)));
            Run(simulation, 5f);

            Assert.Greater(body.GroundSupport, 0f, "땅이 머리를 받치는 힘 (N)");
            push.ratio = ratio;
            Vector3 start = connector.Position + body.Direction * body.Shape.Length;
            Run(simulation, 2f);
            AssertFinite(simulation);
            return Vector3.Distance(start, connector.Position + body.Direction * body.Shape.Length);
        }

        // 19. 연결구를 마찰 한도보다 작은 힘으로 밀면 머리가 섬
        //     머리 쪽(180°)으로 밀면 찌가 눌려 받침이 커지므로 0.9 × μN 에서도 섬
        //     머리 반대쪽(0°)으로 당기면 찌 축을 따라 머리를 들어 누르는 힘이 줄어, 한도가 μN / (1 + μ·cot(기울기)) ≈ 0.75 × μN (기울기 57°)
        //     그래서 0.7 × μN 으로 봄 (측정: 0.7 섬, 0.8 미끄러짐)
        //     고정점 몫을 빼지 않은 머리 속도로 받침을 구하고 마찰 몫을 크기로 나눌 때는, 한도 경계에서 서지도 미끄러지지도 않고 기어갔음
        //     (world 씬에서 로드를 5cm 내리면 머리가 1.7 mm/s 로 27초에 323mm)
        [Test]
        public void PushBelowFriction_HeadHolds([Values(0f, 180f)] float azimuth)
        {
            float ratio = azimuth == 0f ? 0.7f : 0.9f;
            Assert.Less(PushHead(azimuth, ratio), 0.001f, "밀기 시작 후 2초 머리 이동 (m)");
        }

        // 20. 마찰 한도를 크게 넘는 힘(2 × μN)이면 머리가 미끄러짐
        [Test]
        public void PushAboveFriction_HeadSlides([Values(0f, 180f)] float azimuth)
        {
            Assert.Greater(PushHead(azimuth, 2f), 0.05f, "밀기 시작 후 2초 머리 이동 (m)");
        }

        // 21. 머리를 땅에 댄 찌에서 팁을 1cm 내려도 머리가 그 자리에 섬 (평지, 연결구 바로 위 1.2m 고정 팁)
        //     머리가 마찰로 붙어 있으면 찌는 머리를 중심으로 넘어지고 연결구가 옆으로 감 (내려간 양 × cot(기울기))
        //     땅 보정이 연결구를 축으로 찌를 돌려 머리를 올리던 때는 머리가 기운 방향으로 밀려났음 (5° 41mm, 10° 33mm, 20° 18mm, 45° 4mm)
        [Test]
        public void UprightHead_RodLowered_Holds([Values(5f, 10f, 20f, 45f)] float tilt)
        {
            var ground = new FlatEnvironment();
            ground.SetGround(0f);
            var simulation = CreateSimulation(ground);
            var body = new RigHingedBody("float", FloatMass, 0.145f, RigShape.Stick(0.238f, 0.038f, FloatVolume, 0.116f, 0.059f), new RigMaterial(HeadFriction, 0f), BendStiffness, 0.001f);
            float angle = tilt * Mathf.Deg2Rad;
            // 머리가 땅을 1mm 누르는 높이에 둠 (줄이 팽팽해 찌를 들어 머리가 뜨지 않게)
            Vector3 connectorPosition = new Vector3(0f, 0.019f + 0.238f * Mathf.Cos(angle) - 0.001f, 0f);
            Vector3 tipPosition = connectorPosition + Vector3.up * 1.2f;
            RigNode tip = simulation.AddNode("tip", 0.01f, tipPosition, true);
            RigNode connector = AddConnector(simulation, connectorPosition, body);
            simulation.AddSpan(tip, connector, 1.2f, LineStiffness, 1f);
            body.SetDirection(new Vector3(Mathf.Sin(angle), -Mathf.Cos(angle), 0f));
            Run(simulation, 3f);

            Assert.Greater(body.GroundSupport, 0f, "땅이 머리를 받치는 힘 (N)");
            float startTilt = Vector3.Angle(body.Direction, Vector3.down);
            Vector3 startHead = connector.Position + body.Direction * body.Shape.Length;
            int steps = Mathf.RoundToInt(3f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                float ratio = Mathf.Clamp01(i * StepTime / 0.5f);
                simulation.SetKinematicTarget(tip, tipPosition + Vector3.down * (0.01f * ratio));
                simulation.Step(StepTime);
            }

            AssertFinite(simulation);
            Vector3 slide = connector.Position + body.Direction * body.Shape.Length - startHead;
            slide.y = 0f;
            Assert.Less(slide.magnitude, 0.001f, "머리 미끄럼 (m)");
            Assert.Greater(Vector3.Angle(body.Direction, Vector3.down), startTilt, "찌가 더 누움 (°)");
        }

        // 계단 지면: x < edge 는 높이 0, 그 밖은 height (법선은 위)
        class StepGround : IFishingEnvironment
        {
            private readonly float edge;
            private readonly float height;

            public StepGround(float edge, float height)
            {
                this.edge = edge;
                this.height = height;
            }

            public EnvironmentSample Sample(Vector3 position)
            {
                return new EnvironmentSample
                {
                    HasGround = true,
                    GroundHeight = position.x < edge ? 0f : height,
                    GroundNormal = Vector3.up,
                };
            }
        }

        // 22. 머리 땅은 머리 자리에서 조회함: 연결구 아래는 낮은 땅(0), 머리 쪽은 턱(15cm) 위
        //     연결구 아래 평면만 보던 때는 머리가 턱 안으로 들어갔음
        [Test]
        public void HeadOverLedge_RestsOnLedge()
        {
            const float length = 0.238f;
            const float diameter = 0.038f;
            const float ledge = 0.15f;
            var simulation = CreateSimulation(new StepGround(0.1f, ledge));
            var body = new RigHingedBody("float", FloatMass, 0.145f, RigShape.Stick(length, diameter, FloatVolume, 0.116f, 0.059f), new RigMaterial(HeadFriction, 0f), BendStiffness, 0.001f);
            AddConnector(simulation, new Vector3(0f, 0.3f, 0f), body, true);
            body.SetDirection(new Vector3(1f, -1f, 0f));

            Run(simulation, 3f);

            AssertFinite(simulation);
            Assert.IsTrue(body.IsHeadOnGround, "머리가 턱에 닿음");
            Assert.Greater(body.Head.x, 0.1f, "머리가 턱 위 (m)");
            Assert.AreEqual(ledge + diameter * 0.5f, body.Head.y, 0.002f, "머리 높이 (m, 턱 + 반지름)");
        }

        // 로드에 묶인 팁 아래로 기본 찌 채비를 늘어뜨린 대기 자세 (줄 점 켬): 연결구(0.25m 아래, 찌) · 봉돌 2g · 바늘 0.05g
        // tipHeight 지면(높이 0)에서 팁까지 (m), 채비 길이는 1.75m
        static RigSimulation CreateIdleRig(float tipHeight, float bendStiffness, float bendDamping)
        {
            const float sinkerMass = 0.002f;
            const float hookMass = 0.00005f;
            var ground = new FlatEnvironment();
            ground.SetGround(0f);
            var simulation = CreateSimulation(ground, true);
            Vector3 anchor = new Vector3(0f, tipHeight, 0f);
            Vector3 axis = new Vector3(0f, 0.2f, 1f).normalized;
            RigNode tip = simulation.AddNode("tip", 0.01f, anchor);
            RodModel rod = simulation.AttachRod(tip);
            Assert.IsTrue(rod.Configure(new RodSettings { referenceForce = 49.05f, referenceDeflection = 1.056f, maxDeflection = 1.296f, frequency = 3.2f, dampingRatio = 0.12f, airDrag = 3f }), "로드 값");
            rod.Teleport(anchor - axis * 1.76f, axis, anchor);

            var body = new RigHingedBody("float", FloatMass, 0.145f, RigShape.Stick(0.238f, 0.038f, FloatVolume, 0.116f, 0.059f), new RigMaterial(HeadFriction, 0f), bendStiffness, bendDamping);
            RigNode connector = AddConnector(simulation, anchor + Vector3.down * 0.25f, body);
            RigNode sinker = simulation.AddNode("sinker", sinkerMass, anchor + Vector3.down * 1.45f);
            sinker.SetShape(RigShape.Sphere(sinkerMass, LeadDensity));
            sinker.SetMaterial(new RigMaterial(0.5f));
            RigNode hook = simulation.AddNode("hook", hookMass, anchor + Vector3.down * 1.75f);
            hook.SetShape(RigShape.Point(0.005f, hookMass / 7850f, 0.005f));
            hook.SetMaterial(new RigMaterial(0.5f));
            simulation.AddSpan(tip, connector, 0.25f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            simulation.AddSpan(connector, sinker, 1.2f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            simulation.AddSpan(sinker, hook, 0.3f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            body.SetDirection(Vector3.up);
            return simulation;
        }

        // 23. 대기 자세에서 줄이 떨지 않음: 스텝마다 움직임이 바뀌는 양(위치의 2차 차이)이 작음 (매달림, 봉돌이 땅에 닿음 / 찌고무, 스냅)
        //     줄을 연결구 무게(0.1g)만 보고 풀고 찌(8g)를 뒤에 맞추던 때는 줄 점이 초당 0.2 ~ 0.6m 로 떨었음
        //     느린 흔들림(0.45Hz · 20mm)의 2차 차이는 약 0.06mm
        [Test]
        public void IdleRig_LineDoesNotJitter([Values(3f, 1.4f)] float tipHeight, [Values(true, false)] bool isRubber)
        {
            var simulation = CreateIdleRig(tipHeight, isRubber ? BendStiffness : 0f, isRubber ? 0.001f : 0.0002f);
            Run(simulation, 10f);

            var bodies = simulation.Bodies;
            int count = bodies.Count;
            var last = new Vector3[count];
            var before = new Vector3[count];
            float sum = 0f;
            int samples = 0;
            int steps = Mathf.RoundToInt(5f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                Assert.AreEqual(count, bodies.Count, "줄 점 수가 바뀌지 않음");
                for (int k = 0; k < count; k++)
                {
                    Vector3 position = bodies[k].Position;
                    if (i >= 2)
                    {
                        sum += (position - last[k] * 2f + before[k]).magnitude;
                        samples++;
                    }
                    before[k] = last[k];
                    last[k] = position;
                }
            }

            AssertFinite(simulation);
            Assert.Greater(count, simulation.Nodes.Count, "줄 점이 있음");
            Assert.Less(sum / samples, 0.0003f, "스텝마다 움직임이 바뀐 양 평균 (m)");
        }

        // 24. 봉돌이 땅에 닿은 대기 자세는 멈춤: 30초 뒤 노드 · 줄 점이 5초 동안 1mm 안
        //     굽힘 강성 토크가 강성 × 각도일 때는 거꾸로 매달린 찌가 에너지를 받아 연결구가 1Hz · 14mm 로 계속 흔들렸음
        [Test]
        public void IdleRig_SinkerOnGround_Settles()
        {
            var simulation = CreateIdleRig(1.4f, BendStiffness, 0.001f);
            Run(simulation, 30f);

            var bodies = simulation.Bodies;
            var start = new Vector3[bodies.Count];
            for (int i = 0; i < start.Length; i++)
                start[i] = bodies[i].Position;

            float farthest = 0f;
            int steps = Mathf.RoundToInt(5f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                for (int k = 0; k < start.Length; k++)
                    farthest = Mathf.Max(farthest, Vector3.Distance(bodies[k].Position, start[k]));
            }

            AssertFinite(simulation);
            Assert.IsTrue(simulation.Nodes[2].IsOnGround, "봉돌이 땅에 닿음");
            Assert.Less(farthest, 0.001f, "5초 동안 움직인 최대 거리 (m)");
        }
        // 알찌 (찌 프리팹 모델): 길이 40, 지름 30, 무게중심 12mm. 줄이 몸통을 지나 굽힘 강성은 없음
        static RigHingedBody CreateEggFloat(float bendDamping, bool isLinePassing = false)
        {
            return new RigHingedBody("egg", FloatMass, 0.012f, RigShape.Stick(0.04f, 0.03f, FloatVolume, 0f, 0.04f), new RigMaterial(HeadFriction, 0f), 0f, bendDamping, isLinePassing);
        }

        // 물에 뜬 알찌는 줄이 당기지 않으면 기울여 놓아도 다시 섬 (둥근 몸통이 기울면 부력 중심이 잠긴 쪽으로 옮겨 감. 축 위에만 두면 67° 로 누웠음)
        [Test]
        public void EggFloat_TiltedOnWater_StandsUp([Values(5f, 30f, -30f, 80f)] float tilt)
        {
            var water = new FlatEnvironment();
            water.SetWater(0f);
            RigSimulation simulation = CreateSimulation(water);
            RigHingedBody body = CreateEggFloat(0.001f);
            AddConnector(simulation, new Vector3(0f, -0.01f, 0f), body);
            body.SetDirection(Quaternion.AngleAxis(tilt, Vector3.right) * Vector3.up);

            Run(simulation, 20f);

            AssertFinite(simulation);
            Assert.Less(Vector3.Angle(body.Direction, Vector3.up), 1f, "찌 축 · 위 방향 (°)");
            float expected = (FloatMass + ConnectorMass) / RigFluid.WaterDensity / FloatVolume;
            Assert.AreEqual(expected, body.Submersion, expected * 0.02f, "찌가 잠긴 비율");
        }

        // duration 초 동안 가장 크게 기운 각도 (°)
        static float GetWidestTilt(RigSimulation simulation, RigHingedBody body, float duration)
        {
            float widest = 0f;
            int steps = Mathf.RoundToInt(duration / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                widest = Mathf.Max(widest, Vector3.Angle(body.Direction, Vector3.up));
            }
            return widest;
        }

        // 감쇠가 없어도 물 위에서 까딱이는 폭이 커지지 않음 (잠긴 비율 · 부력 중심이 한 모양에서 나와 에너지를 넣지 않음)
        [Test]
        public void EggFloat_RockingOnWater_DoesNotGrow([Values(10f, 40f)] float tilt)
        {
            var water = new FlatEnvironment();
            water.SetWater(0f);
            RigSimulation simulation = CreateSimulation(water);
            RigHingedBody body = CreateEggFloat(0f);
            AddConnector(simulation, new Vector3(0f, -0.017f, 0f), body);
            body.SetDirection(Quaternion.AngleAxis(tilt, Vector3.right) * Vector3.up);

            float first = GetWidestTilt(simulation, body, 10f);
            Run(simulation, 10f);
            float last = GetWidestTilt(simulation, body, 10f);

            AssertFinite(simulation);
            Assert.Less(first, tilt + 5f, "처음 10초 동안 가장 크게 기운 각도 (°)");
            Assert.Less(last, first, "20 ~ 30초에 가장 크게 기운 각도 (°)");
        }

        // 노드마다 일정한 힘 (추 대신 줄을 정한 장력으로 당김)
        class ConstantPull : IRigForce
        {
            public RigNode upper;
            public RigNode lower;
            public Vector3 upperForce;
            public Vector3 lowerForce;

            public void Apply(RigSimulation simulation, float deltaTime)
            {
                upper.AddForce(upperForce);
                lower.AddForce(lowerForce);
            }
            public IRigForce Clone() => new ConstantPull { upperForce = upperForce, lowerForce = lowerForce };
        }

        // 전유동에서 수중찌가 바닥에 닿은 자세: 위 줄이 머리를 로드 쪽으로, 아래 줄이 꼬리를 바닥 쪽으로 약 0.5g 의 힘으로 당김
        // 기울기는 타원체를 잘라 구한 토크 균형 값과 같음 (실제 알찌도 이만큼 기움)
        // 굽힘 감쇠는 멈추는 데 걸리는 시간만 바꾸고 멈춘 각도는 바꾸지 않음
        [Test]
        public void EggFloat_PulledByBothLines_TiltsAsRealShape([Values(0.0001f, 0.001f, 0.003f)] float bendDamping)
        {
            const float pullerMass = 0.001f;
            Vector3 toUpper = new Vector3(0f, 0.2f, -0.98f).normalized;
            Vector3 toLower = new Vector3(0f, -0.7f, 0.714f).normalized;
            const float upperTension = 0.0055f;
            float lowerTension = upperTension * toUpper.z / -toLower.z;     // 옆으로 밀려나지 않게 가로 힘을 맞춤
            var water = new FlatEnvironment();
            water.SetWater(0f);
            var simulation = new RigSimulation { Environment = water };
            simulation.AddForce(new GravityForce(Down));
            simulation.AddForce(new HingedBodyForce(Down));
            RigNode upper = simulation.AddNode("upper", pullerMass, new Vector3(0f, -0.017f, 0f) + toUpper);
            RigHingedBody body = CreateEggFloat(bendDamping, true);
            RigNode hole = simulation.AddNode("hole", ConnectorMass, new Vector3(0f, -0.017f, 0f));
            RigNode lower = simulation.AddNode("lower", pullerMass, new Vector3(0f, -0.017f, 0f) + toLower);
            simulation.AttachHingedBody(hole, body);
            simulation.AddSpan(upper, hole, 1f, LineStiffness, 1f);
            simulation.AddSpan(hole, lower, 1f, LineStiffness, 1f);
            hole.SetSliding(true, 1f);
            simulation.AddForce(new ConstantPull
            {
                upper = upper, lower = lower,
                upperForce = toUpper * upperTension - Down * pullerMass,
                lowerForce = toLower * lowerTension - Down * pullerMass
            });
            body.SetDirection(Vector3.up);

            Run(simulation, 40f);
            float sum = 0f;
            for (int i = 0; i < 250; i++)
            {
                simulation.Step(StepTime);
                sum += Vector3.Angle(body.Direction, Vector3.up);
            }

            AssertFinite(simulation);
            Assert.Less(body.Direction.z, 0f, "로드 쪽으로 기움");
            Assert.AreEqual(24.5f, sum / 250f, 1f, "기울기 (°, 5초 평균)");
        }

    }
}
