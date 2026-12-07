using System;
using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ClimbGames.ProjectF.Tests
{
    // 릴(ReelModel)과 로드(RodModel) 검증: 계산으로 답이 정해지는 상황과 비교
    public class RigReelRodTests
    {
        private const float Gravity = 9.81f;
        private const float StepTime = 0.02f;           // FixedUpdate 50Hz
        private const float LineStiffness = 157f;       // 나일론 4kg 줄 (N)

        private static readonly Vector3 Down = new Vector3(0f, -Gravity, 0f);

        // 이름으로 찾은 노드를 일정한 힘으로 당기는 힘 모듈 (물고기·손 대신)
        private class PullForce : IRigForce
        {
            private readonly string nodeName;
            private readonly Vector3 force;

            public PullForce(string nodeName, Vector3 force)
            {
                this.nodeName = nodeName;
                this.force = force;
            }

            public void Apply(RigSimulation simulation, float deltaTime)
            {
                var nodes = simulation.Nodes;
                for (int i = 0; i < nodes.Count; i++)
                {
                    if (nodes[i].Name == nodeName)
                        nodes[i].AddForce(force);
                }
            }

            public IRigForce Clone()
            {
                return new PullForce(nodeName, force);
            }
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

        // 줄 length 가 tension 으로 당겨졌을 때의 두 노드 거리 (m)
        static float StretchedLength(float length, float tension)
        {
            return length * (1f + tension / LineStiffness);
        }

        // 중력 없이, 고정된 팁에서 x 방향으로 뻗은 줄 끝의 노드를 x 방향 힘으로 당기는 시뮬레이션
        // 노드는 startTension 으로 이미 늘어난 자리에서 시작 (시작할 때 출렁이지 않게)
        static RigSimulation CreatePull(float mass, float length, float pull, float startTension, out RigNode node, out RigSpan span, out ReelModel reel)
        {
            var simulation = new RigSimulation();
            simulation.AddForce(new PullForce("load", Vector3.right * pull));
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            node = simulation.AddNode("load", mass, new Vector3(StretchedLength(length, startTension), 0f, 0f));
            span = simulation.AddSpan(tip, node, length, LineStiffness, 1f);
            reel = simulation.AttachReel(span);
            return simulation;
        }

        // 2.1m 급 로드: 5kg 하중에서 0.3m 처짐
        static RodSettings CreateRodSettings()
        {
            return new RodSettings
            {
                referenceForce = 5f * Gravity,
                referenceDeflection = 0.3f,
                maxDeflection = 1.5f,
                frequency = 3.2f,
                dampingRatio = 0.12f,
                airDrag = 3f,
            };
        }

        // 휨 스프링 식으로 구한 처짐 (m): 힘 = F₀ · −ln(1 − 처짐 / 최대 처짐)
        static double SolveDeflection(RodSettings settings, double force)
        {
            double baseForce = settings.referenceForce / -Math.Log(1.0 - settings.referenceDeflection / settings.maxDeflection);
            return settings.maxDeflection * (1.0 - Math.Exp(-force / baseForce));
        }

        // 그립 grip 에서 axis 방향으로 length 만큼 뻗은 로드를 붙인 시뮬레이션 (팁 노드는 앵커에서 시작)
        static RigSimulation CreateRod(RodSettings settings, Vector3 grip, Vector3 axis, float length, Vector3 gravity, out RigNode tip, out RodModel rod)
        {
            var simulation = new RigSimulation();
            if (gravity != Vector3.zero)
                simulation.AddForce(new GravityForce(gravity));

            Vector3 anchor = grip + axis.normalized * length;
            tip = simulation.AddNode("tip", 0.01f, anchor);
            rod = simulation.AttachRod(tip);
            Assert.IsTrue(rod.Configure(settings), "로드 값");
            Assert.IsTrue(rod.Teleport(grip, axis, anchor), "로드 자세");
            return simulation;
        }

        // 1. 드랙보다 센 힘으로 당기면 장력이 드랙 값에서 멈추고 줄이 풀림: 노드는 (힘 − 드랙) / 질량 으로 가속
        [Test]
        public void Drag_StrongPull_TensionStaysAtDragAndLineReleases()
        {
            const float mass = 1f;
            const float length = 10f;
            const float pull = 20f;
            const float drag = 10f;
            const float duration = 1f;

            RigSimulation simulation = CreatePull(mass, length, pull, drag, out RigNode node, out RigSpan span, out ReelModel reel);
            reel.Mode = ReelMode.Drag;
            reel.SetDrag(drag);
            float start = node.Position.x;

            int steps = Mathf.RoundToInt(duration / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                Assert.AreEqual(drag, span.Tension, drag * 0.01f, $"스텝 {i}: 구간 장력 (N)");
                Assert.IsTrue(reel.IsSlipping, $"스텝 {i}: 줄이 풀리는 중");
            }

            AssertFinite(simulation);
            float expectedMove = 0.5f * (pull - drag) / mass * duration * duration;
            Assert.AreEqual(expectedMove, node.Position.x - start, expectedMove * 0.02f, "노드가 움직인 거리 (m)");

            // 풀린 뒤의 줄 길이: 드랙 장력으로 늘어난 줄이 두 노드 거리와 같음
            float expectedLength = node.Position.x / (1f + drag / LineStiffness);
            Assert.AreEqual(expectedLength, reel.LineLength, expectedLength * 0.002f, "줄 길이 (m)");
            Assert.AreEqual(reel.LineLength, simulation.TotalLength, 1e-6f, "릴의 줄 길이 = 구간 길이 합");
            Assert.AreEqual((pull - drag) / mass * duration / (1f + drag / LineStiffness), reel.ReleaseSpeed, 0.2f, "풀리는 속도 (m/s)");
        }

        // 2. 드랙보다 약한 힘: 줄 길이 그대로
        [Test]
        public void Drag_WeakPull_LineDoesNotRelease()
        {
            const float pull = 5f;
            RigSimulation simulation = CreatePull(1f, 10f, pull, pull, out _, out RigSpan span, out ReelModel reel);
            reel.Mode = ReelMode.Drag;
            reel.SetDrag(10f);

            Run(simulation, 2f);

            AssertFinite(simulation);
            Assert.AreEqual(10f, reel.LineLength, 0f, "줄 길이 (m)");
            Assert.IsFalse(reel.IsSlipping, "줄이 풀리지 않음");
            Assert.AreEqual(pull, span.Tension, pull * 0.01f, "구간 장력 (N)");
        }

        // 3. 잠금: 드랙 값보다 센 힘에도 줄 길이 그대로, 장력 = 당기는 힘
        [Test]
        public void Locked_StrongPull_LineDoesNotRelease()
        {
            const float pull = 20f;
            RigSimulation simulation = CreatePull(1f, 10f, pull, pull, out _, out RigSpan span, out ReelModel reel);
            reel.Mode = ReelMode.Locked;
            reel.SetDrag(10f);

            Run(simulation, 2f);

            AssertFinite(simulation);
            Assert.AreEqual(10f, reel.LineLength, 0f, "줄 길이 (m)");
            Assert.AreEqual(pull, span.Tension, pull * 0.01f, "구간 장력 (N)");
        }

        // 4. 감기: 줄 길이가 감기 속도 × 시간만큼 줄고, 길이 하한에서 멈춤
        [Test]
        public void Retrieve_ShortensLineAtRetrieveSpeed()
        {
            const float speed = 1f;
            var simulation = new RigSimulation();
            simulation.AddForce(new GravityForce(Down));
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            RigNode load = simulation.AddNode("load", 0.01f, new Vector3(0f, -5f, 0f));
            RigSpan span = simulation.AddSpan(tip, load, 5f, LineStiffness, 1f);
            ReelModel reel = simulation.AttachReel(span);
            reel.Mode = ReelMode.Drag;
            reel.SetDrag(10f);
            reel.SetRetrieveSpeed(speed);

            Run(simulation, 2f);
            Assert.AreEqual(5f - speed * 2f, reel.LineLength, speed * 2f * 0.01f, "2초 감은 뒤 줄 길이 (m)");
            Assert.AreEqual(speed * StepTime, reel.RetrievedLength, speed * StepTime * 0.01f, "한 스텝에 감은 길이 (m)");
            Assert.AreEqual(reel.LineLength, span.Distance, 0.01f, "추가 줄 끝에 매달려 따라옴 (m)");

            Run(simulation, 5f);
            AssertFinite(simulation);
            Assert.AreEqual(RigSpan.MinLength, reel.LineLength, 1e-6f, "길이 하한에서 멈춤 (m)");
            Assert.AreEqual(0f, reel.RetrievedLength, 0f, "하한에서는 더 감기지 않음 (m)");
        }

        // 5. 드랙보다 센 하중을 감으면 줄이 줄지 않음 (슬립), 장력 = 드랙 값
        [Test]
        public void Retrieve_AgainstStrongPull_Slips()
        {
            const float drag = 10f;
            RigSimulation simulation = CreatePull(1f, 10f, 20f, drag, out _, out RigSpan span, out ReelModel reel);
            reel.Mode = ReelMode.Drag;
            reel.SetDrag(drag);
            reel.SetRetrieveSpeed(1f);

            float previous = reel.LineLength;
            for (int i = 0; i < 50; i++)
            {
                simulation.Step(StepTime);
                Assert.GreaterOrEqual(reel.LineLength, previous, $"스텝 {i}: 줄 길이가 줄지 않음 (m)");
                Assert.AreEqual(drag, span.Tension, drag * 0.01f, $"스텝 {i}: 구간 장력 (N)");
                Assert.IsTrue(reel.IsSlipping, $"스텝 {i}: 슬립 중");
                previous = reel.LineLength;
            }

            AssertFinite(simulation);
        }

        // 6. 프리스풀: 추가 떨어지며 줄을 끌고 나감 (가속 = g − 마찰 / 질량). 길이 상한에 닿으면 더 풀리지 않음.
        [Test]
        public void FreeSpool_FallingWeightPullsLine_StopsAtMaxLength()
        {
            const float mass = 0.05f;
            const float friction = 0.1f;
            const float duration = 0.5f;
            const float maxLength = 3f;

            var simulation = new RigSimulation();
            simulation.AddForce(new GravityForce(Down));
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            RigNode load = simulation.AddNode("load", mass, new Vector3(0f, -1f, 0f));
            RigSpan span = simulation.AddSpan(tip, load, 1f, LineStiffness, 1f);
            ReelModel reel = simulation.AttachReel(span);
            reel.Mode = ReelMode.FreeSpool;
            reel.SetSpoolFriction(friction);
            reel.SetDrag(100f);     // 프리스풀에서는 쓰이지 않음
            reel.SetRetrieveSpeed(1f);  // 프리스풀에서는 감기지 않음

            Run(simulation, duration);
            float expected = 0.5f * (Gravity - friction / mass) * duration * duration;
            Assert.AreEqual(expected, -1f - load.Position.y, expected * 0.02f, "추가 떨어진 거리 (m)");
            Assert.AreEqual(friction, span.Tension, friction * 0.02f, "구간 장력 (N)");
            Assert.AreEqual(0f, reel.RetrievedLength, 0f, "프리스풀에서는 감기지 않음");

            reel.SetMaxLength(maxLength);
            Run(simulation, 3f);
            AssertFinite(simulation);
            Assert.AreEqual(maxLength, reel.LineLength, 1e-4f, "길이 상한에서 멈춤 (m)");
            Assert.IsFalse(reel.IsSlipping, "더 풀리지 않음");
            Assert.Less(span.Distance, StretchedLength(maxLength, mass * Gravity) + 0.3f, "추가 줄 끝에 매달려 있음 (m)");
        }

        // 7. 줄 가운데에 노드를 넣고 빼도 릴의 줄 길이 = 구간 길이 합이고, 드랙이 그대로 동작
        [Test]
        public void InsertAndRemoveNode_ReelKeepsLengthAndDrag()
        {
            const float drag = 10f;
            RigSimulation simulation = CreatePull(1f, 10f, 20f, drag, out _, out RigSpan span, out ReelModel reel);
            reel.Mode = ReelMode.Drag;
            reel.SetDrag(drag);

            RigNode middle = simulation.InsertNode(span, "middle", 0.001f, 3f);
            Assert.IsNotNull(middle, "노드 넣기");
            Assert.AreSame(simulation.Spans[0], reel.Span, "릴의 구간은 팁 쪽 구간");
            Assert.AreEqual(10f, reel.LineLength, 1e-5f, "넣은 뒤 줄 길이 (m)");

            Run(simulation, 0.5f);
            Assert.IsTrue(reel.IsSlipping, "넣은 뒤에도 줄이 풀림");
            Assert.AreEqual(drag, reel.Span.Tension, drag * 0.02f, "넣은 뒤 팁 쪽 구간 장력 (N)");
            Assert.AreEqual(7f, simulation.Spans[1].RestLength, 1e-5f, "아래 구간 길이는 그대로 (m)");
            Assert.AreEqual(simulation.TotalLength, reel.LineLength, 1e-6f, "릴의 줄 길이 = 구간 길이 합");

            float before = reel.LineLength;
            Assert.IsTrue(simulation.RemoveNode(middle), "노드 빼기");
            Assert.AreEqual(before, reel.LineLength, 1e-5f, "뺀 뒤 줄 길이 (m)");

            Run(simulation, 0.5f);
            AssertFinite(simulation);
            Assert.IsTrue(reel.IsSlipping, "뺀 뒤에도 줄이 풀림");
            Assert.AreEqual(drag, reel.Span.Tension, drag * 0.01f, "뺀 뒤 구간 장력 (N)");
        }

        // 8. 로드에 수직으로 기준 하중을 걸면 기준 처짐만큼 휨
        [Test]
        public void Rod_ReferenceForce_GivesReferenceDeflection()
        {
            RodSettings settings = CreateRodSettings();
            RigSimulation simulation = CreateRod(settings, Vector3.zero, Vector3.up, 2f, Vector3.zero, out _, out RodModel rod);
            simulation.AddForce(new PullForce("tip", Vector3.right * settings.referenceForce));

            Run(simulation, 5f);

            AssertFinite(simulation);
            Assert.AreEqual(settings.referenceDeflection, rod.Deflection, settings.referenceDeflection * 0.05f, "처짐 (m)");
            Assert.AreEqual(settings.referenceForce, rod.SpringForce, settings.referenceForce * 0.05f, "휨 스프링 힘 (N)");
        }

        // 9. 하중 없는 팁을 조금 옮겼다 놓으면 설정한 진동수로 떨고, 감쇠비대로 줄어듦
        [Test]
        public void Rod_FreeTip_OscillatesAtFrequencyAndDecays()
        {
            const float subStepTime = 0.0025f;
            RodSettings settings = CreateRodSettings();
            RigSimulation simulation = CreateRod(settings, Vector3.zero, Vector3.up, 2f, Vector3.zero, out RigNode tip, out RodModel rod);
            simulation.SubStepCount = 1;
            simulation.Teleport(tip, rod.Anchor + Vector3.right * 0.02f);

            // 서브스텝마다 옆 방향 위치를 기록해 꼭대기(양의 극대)를 찾음
            var peakTimes = new List<double>();
            var peakValues = new List<double>();
            double older = 0.02, previous = 0.02;
            for (int i = 1; i <= 800; i++)
            {
                simulation.Step(subStepTime);
                double current = tip.Position.x;
                if (i >= 2 && previous > older && previous >= current && previous > 0.0)
                {
                    peakTimes.Add((i - 1) * subStepTime);
                    peakValues.Add(previous);
                }
                older = previous;
                previous = current;
            }

            AssertFinite(simulation);
            Assert.GreaterOrEqual(peakTimes.Count, 3, "꼭대기 수");

            // 감쇠비 = 앵커 기준 감쇠비 + 공기 저항 / (2ω), 감쇠 진동수 = 진동수 × √(1 − 감쇠비²)
            double omega = 2.0 * Math.PI * settings.frequency;
            double ratio = settings.dampingRatio + settings.airDrag / (2.0 * omega);
            double expectedFrequency = settings.frequency * Math.Sqrt(1.0 - ratio * ratio);
            double frequency = (peakTimes.Count - 1) / (peakTimes[peakTimes.Count - 1] - peakTimes[0]);
            Assert.AreEqual(expectedFrequency, frequency, expectedFrequency * 0.03, "진동수 (Hz)");

            // 한 주기에 진폭이 줄어드는 비율의 로그 = 2π × 감쇠비 / √(1 − 감쇠비²)
            double expectedDecrement = 2.0 * Math.PI * ratio / Math.Sqrt(1.0 - ratio * ratio);
            double decrement = Math.Log(peakValues[0] / peakValues[1]);
            Assert.AreEqual(expectedDecrement, decrement, expectedDecrement * 0.2, "한 주기의 로그 감쇠");
            Assert.AreEqual(settings.frequency, rod.Frequency, settings.frequency * 0.001f, "팁 질량으로 구한 진동수 (Hz)");
        }

        // 10. 로드 길이 방향으로 당기면 거의 움직이지 않음 (로드는 늘어나지 않음)
        [Test]
        public void Rod_AxialForce_BarelyMovesTip()
        {
            RodSettings settings = CreateRodSettings();
            RigSimulation simulation = CreateRod(settings, Vector3.zero, Vector3.up, 2f, Vector3.zero, out _, out RodModel rod);
            simulation.AddForce(new PullForce("tip", Vector3.up * settings.referenceForce));

            Run(simulation, 3f);

            AssertFinite(simulation);
            Assert.Less(rod.Deflection, 0.01f, "팁 이동 (m)");
        }

        // 11. 수평 로드 팁에 줄로 추를 매닮: 장력 = 추 무게, 처짐은 스프링 식대로 (팁 자체 질량의 무게는 걸리지 않음)
        [Test]
        public void Rod_HangingWeight_TensionEqualsWeightAndDeflectionMatchesSpring()
        {
            const float mass = 0.5f;
            RodSettings settings = CreateRodSettings();
            RigSimulation simulation = CreateRod(settings, new Vector3(0f, 2f, 0f), Vector3.right, 2f, Down, out RigNode tip, out RodModel rod);
            RigNode load = simulation.AddNode("load", mass, tip.Position + Vector3.down);
            RigSpan span = simulation.AddSpan(tip, load, 1f, LineStiffness, 1f);

            Run(simulation, 10f);

            AssertFinite(simulation);
            float weight = mass * Gravity;
            Assert.AreEqual(weight, span.Tension, weight * 0.01f, "구간 장력 (N)");
            double expected = SolveDeflection(settings, weight);
            Assert.AreEqual(expected, rod.Deflection, expected * 0.03, "처짐 (m)");
            Assert.Less(load.Velocity.magnitude, 0.01f, "추 속력 (m/s)");
        }

        // 12. 휜 각도별 거리 표를 주면 팁이 그 거리에 놓임 (휠수록 그립에 가까워짐)
        [Test]
        public void Rod_ReachTable_TipFollowsTable()
        {
            const float length = 2f;
            const float range = 60f;
            RodSettings settings = CreateRodSettings();
            settings.reachByAngle = new float[16];
            for (int i = 0; i < settings.reachByAngle.Length; i++)
                settings.reachByAngle[i] = length * (1f - 0.2f * i / (settings.reachByAngle.Length - 1));
            settings.reachAngleRange = range;

            RigSimulation simulation = CreateRod(settings, Vector3.zero, Vector3.up, length, Vector3.zero, out RigNode tip, out _);
            simulation.AddForce(new PullForce("tip", Vector3.right * settings.referenceForce));

            Run(simulation, 5f);

            AssertFinite(simulation);
            float angle = Vector3.Angle(Vector3.up, tip.Position);
            float expected = length * (1f - 0.2f * angle / range);
            Assert.Greater(angle, 3f, "휜 각도 (deg)");
            Assert.AreEqual(expected, tip.Position.magnitude, 0.01f, "그립 ~ 팁 거리 (m)");
        }

        // 13. 가벼운 채비를 단 로드를 5m/s 로 휘두르다 멈춤: 발산하지 않고, 멈춘 뒤 떨림이 줄어 앵커로 돌아옴
        [Test]
        public void Rod_FastSweepThenStop_SettlesAtAnchor()
        {
            const float speed = 5f;
            RodSettings settings = CreateRodSettings();
            Vector3 grip = new Vector3(0f, 1.5f, 0f);
            RigSimulation simulation = CreateRod(settings, grip, Vector3.up, 2f, Down, out RigNode tip, out RodModel rod);
            RigNode load = simulation.AddNode("load", 0.01f, tip.Position + Vector3.down * 2f);
            simulation.AddSpan(tip, load, 2f, LineStiffness, 1f);

            float highest = 0f;
            for (int i = 0; i < 25; i++)
            {
                grip += Vector3.right * speed * StepTime;
                rod.SetPose(grip, Vector3.up, grip + Vector3.up * 2f);
                simulation.Step(StepTime);
                AssertFinite(simulation);
                highest = Mathf.Max(highest, rod.Deflection);
            }
            Assert.Less(highest, settings.maxDeflection, "휘두르는 동안 처짐 최대 (m)");

            // 멈춘 뒤 첫 1초와 마지막 1초의 처짐 최대
            float early = 0f, late = 0f;
            for (int i = 0; i < 250; i++)
            {
                simulation.Step(StepTime);
                AssertFinite(simulation);
                if (i < 50)
                    early = Mathf.Max(early, rod.Deflection);
                if (i >= 200)
                    late = Mathf.Max(late, rod.Deflection);
            }

            Assert.Less(late, early, "멈춘 뒤 떨림이 줄어듦 (m)");
            Assert.Less(late, 0.02f, "5초 뒤 처짐 (m)");
        }

        // 14. 로드를 거쳐 드랙보다 센 힘으로 당김: 스텝 평균 장력 = 드랙 값, 장력 최대가 드랙을 크게 넘지 않음
        [Test]
        public void RodAndDrag_StrongPull_TensionStaysAtDrag()
        {
            const float drag = 15f;
            RodSettings settings = CreateRodSettings();
            RigSimulation simulation = CreateRod(settings, Vector3.zero, Vector3.up, 2f, Vector3.zero, out RigNode tip, out RodModel rod);
            simulation.AddForce(new PullForce("load", Vector3.right * 30f));
            RigNode load = simulation.AddNode("load", 2f, tip.Position + Vector3.right * 10f);
            RigSpan span = simulation.AddSpan(tip, load, 10f, LineStiffness, 1f);
            ReelModel reel = simulation.AttachReel(span);
            reel.Mode = ReelMode.Drag;
            reel.SetDrag(drag);

            Run(simulation, 1f);

            double sum = 0.0;
            float peak = 0f;
            const int steps = 50;
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                sum += span.Tension;
                peak = Mathf.Max(peak, span.TensionPeak);
            }

            AssertFinite(simulation);
            Assert.AreEqual(drag, sum / steps, drag * 0.02, "스텝 평균 장력 (N)");
            Assert.LessOrEqual(peak, drag * 1.1f, "장력 최대 (N)");
            Assert.IsTrue(reel.IsSlipping, "줄이 풀리는 중");
            double expected = SolveDeflection(settings, drag);
            Assert.AreEqual(expected, rod.Deflection, expected * 0.1, "로드 처짐 (m)");
        }

        // 15. 아주 단단하고 가벼운 로드를 서브스텝 1개(0.02초)로 돌려도 발산하지 않고 정지 처짐이 맞음
        [Test]
        public void Rod_StiffWithCoarseStep_StaysStable()
        {
            const float pull = 49f;
            var settings = new RodSettings
            {
                referenceForce = 490f,
                referenceDeflection = 0.05f,
                maxDeflection = 1.5f,
                frequency = 8f,
                dampingRatio = 0.12f,
                airDrag = 3f,
                maxTipMass = 0.01f,
            };
            RigSimulation simulation = CreateRod(settings, Vector3.zero, Vector3.up, 2f, Vector3.zero, out _, out RodModel rod);
            simulation.SubStepCount = 1;
            simulation.AddForce(new PullForce("tip", Vector3.right * pull));

            float highest = 0f;
            for (int i = 0; i < 250; i++)
            {
                simulation.Step(StepTime);
                highest = Mathf.Max(highest, rod.Deflection);
            }

            AssertFinite(simulation);
            double expected = SolveDeflection(settings, pull);
            Assert.AreEqual(expected, rod.Deflection, expected * 0.02, "처짐 (m)");
            Assert.Less(highest, expected * 2.0, "처짐 최대 (m)");
            Assert.AreEqual(0.01f, rod.TipMass, 1e-6f, "팁 질량 상한 (kg)");
        }

        // 16. 릴·로드를 붙인 시뮬레이션을 복제: 같은 입력이면 결과가 같고, 복제본을 돌려도 원본이 바뀌지 않음
        [Test]
        public void Clone_WithReelAndRod_IsDeterministicAndIndependent()
        {
            RodSettings settings = CreateRodSettings();
            Vector3 grip = new Vector3(0f, 1.5f, 0f);
            RigSimulation simulation = CreateRod(settings, grip, Vector3.up, 2f, Down, out RigNode tip, out RodModel rod);
            simulation.AddForce(new PullForce("load", new Vector3(8f, 0f, 0f)));
            RigNode load = simulation.AddNode("load", 0.2f, tip.Position + Vector3.right * 5f);
            RigSpan span = simulation.AddSpan(tip, load, 5f, LineStiffness, 1f);
            ReelModel reel = simulation.AttachReel(span);
            reel.Mode = ReelMode.Drag;
            reel.SetDrag(3f);

            Run(simulation, 0.4f);

            RigSimulation clone = simulation.Clone();
            Assert.IsNotNull(clone.Reel, "복제본의 릴");
            Assert.IsNotNull(clone.Rod, "복제본의 로드");
            Assert.AreSame(clone.Spans[0], clone.Reel.Span, "복제본의 릴은 복제본의 구간을 맡음");
            Assert.AreSame(clone.Nodes[0], clone.Rod.Tip, "복제본의 로드는 복제본의 노드를 맡음");

            for (int i = 0; i < 50; i++)
            {
                grip += Vector3.right * 0.5f * StepTime;
                rod.SetPose(grip, Vector3.up, grip + Vector3.up * 2f);
                clone.Rod.SetPose(grip, Vector3.up, grip + Vector3.up * 2f);
                simulation.Step(StepTime);
                clone.Step(StepTime);
            }

            for (int i = 0; i < simulation.Nodes.Count; i++)
                Assert.AreEqual(simulation.Nodes[i].Position, clone.Nodes[i].Position, $"노드 {i} 위치");
            Assert.AreEqual(reel.LineLength, clone.Reel.LineLength, "줄 길이");
            Assert.AreEqual(rod.Deflection, clone.Rod.Deflection, "로드 처짐");
            Assert.Greater(reel.LineLength, 5f, "줄이 풀렸음 (m)");

            Vector3 position = load.Position;
            float length = reel.LineLength;
            for (int i = 0; i < 50; i++)
                clone.Step(StepTime);

            Assert.AreEqual(position, load.Position, "복제본을 돌려도 원본 위치는 그대로");
            Assert.AreEqual(length, reel.LineLength, "복제본을 돌려도 원본 줄 길이는 그대로");
            AssertFinite(clone);
        }

        // 처짐에서 읽은 휨 힘(GetSpringForce): 0 에서 0, 처짐이 늘면 늚, 그 힘을 실제로 걸면 그 처짐이 나옴
        [Test]
        public void Rod_SpringForce_MatchesDeflection()
        {
            RodSettings settings = CreateRodSettings();
            CreateRod(settings, Vector3.zero, Vector3.up, 2f, Vector3.zero, out _, out RodModel reader);

            Assert.AreEqual(0f, reader.GetSpringForce(0f), "처짐 0");
            Assert.AreEqual(0f, reader.GetSpringForce(-0.1f), "음수 처짐");
            Assert.AreEqual(0f, reader.GetSpringForce(float.NaN), "NaN");
            Assert.AreEqual(0f, reader.GetSpringForce(float.PositiveInfinity), "무한대");
            Assert.AreEqual(settings.referenceForce, reader.GetSpringForce(settings.referenceDeflection), settings.referenceForce * 0.001f, "기준 처짐의 힘 (N)");

            float last = 0f;
            for (int i = 1; i <= 20; i++)
            {
                float force = reader.GetSpringForce(settings.maxDeflection * 1.2f * i / 20f);
                Assert.Greater(force, last, $"처짐 {i} 의 힘이 늘어야 함");
                last = force;
            }

            foreach (float deflection in new[] { 0.05f, 0.12f, 0.3f, 0.6f })
            {
                float force = reader.GetSpringForce(deflection);
                RigSimulation simulation = CreateRod(settings, Vector3.zero, Vector3.up, 2f, Vector3.zero, out _, out RodModel rod);
                simulation.AddForce(new PullForce("tip", Vector3.right * force));
                Run(simulation, 5f);

                AssertFinite(simulation);
                Assert.AreEqual(deflection, rod.Deflection, deflection * 0.05f, $"힘 {force:F2} N 을 걸었을 때 처짐 (m)");
            }

            // 로드 값이 맞지 않으면 0
            var invalid = new RigSimulation();
            RodModel broken = invalid.AttachRod(invalid.AddNode("tip", 0.01f, Vector3.up));
            Assert.IsFalse(broken.Configure(new RodSettings()), "빈 로드 값");
            Assert.AreEqual(0f, broken.GetSpringForce(0.1f), "맞지 않는 로드");
        }

        // 한 점에서 당겨 목표 처짐이 되는 팁 자리와 줄 장력(TryGetPulledTip): 그 값으로 정한 길이의 줄로 실제로 당겨 보면 처짐과 장력이 맞음
        // 당기는 방향 3가지 (로드 축에 수직, 비스듬히, 축과 거의 나란히) × 거리 표 없음 / 있음
        [Test]
        public void Rod_PulledTip_MatchesSimulation()
        {
            const float length = 1.76f;
            const float range = 60f;
            Vector3 grip = new Vector3(0f, 1.3f, 0f);
            Vector3 axis = new Vector3(0f, 0.5f, 0.866f).normalized;
            Vector3 anchor = grip + axis * length;
            Vector3 across = Vector3.Cross(axis, Vector3.right).normalized;     // 로드 축에 수직 (아래쪽)

            var pullPoints = new[]
            {
                anchor + across * 1.5f,                     // 축에 수직
                anchor + across * 1f - axis * 1f,           // 비스듬히
                new Vector3(0.3f, 1f, 0.4f),                // 축과 거의 나란히 (그립 근처의 손)
            };

            foreach (bool usesReachTable in new[] { false, true })
            {
                RodSettings settings = CreateRodSettings();
                settings.referenceForce = 0.5f * Gravity;
                if (usesReachTable)
                {
                    settings.reachByAngle = new float[16];
                    for (int i = 0; i < settings.reachByAngle.Length; i++)
                        settings.reachByAngle[i] = length * (1f - 0.2f * i / (settings.reachByAngle.Length - 1));
                    settings.reachAngleRange = range;
                }

                foreach (Vector3 pullPoint in pullPoints)
                {
                    foreach (float deflection in new[] { 0.05f, 0.1f, 0.2f })
                    {
                        string label = $"표 {usesReachTable}, 당기는 점 {pullPoint}, 처짐 {deflection}";
                        RigSimulation simulation = CreateRod(settings, grip, axis, length, Vector3.zero, out RigNode tip, out RodModel rod);
                        Assert.IsTrue(rod.TryGetPulledTip(pullPoint, deflection, out Vector3 pulledTip, out float tension), $"계산 ({label})");
                        Assert.AreEqual(deflection, Vector3.Distance(pulledTip, anchor), 0.001f, $"계산한 팁 자리의 처짐 ({label})");
                        Assert.Greater(tension, 0f, $"계산한 장력 ({label})");

                        float lineLength = Vector3.Distance(pulledTip, pullPoint) / (1f + tension / LineStiffness);
                        RigNode hand = simulation.AddNode("hand", 1f, pullPoint, true);
                        RigSpan span = simulation.AddSpan(tip, hand, lineLength, LineStiffness, 1f);
                        Run(simulation, 5f);

                        AssertFinite(simulation);
                        Assert.AreEqual(deflection, rod.Deflection, deflection * 0.05f, $"처짐 (m) ({label})");
                        Assert.AreEqual(tension, span.Tension, tension * 0.1f, $"줄 장력 (N) ({label})");
                    }
                }
            }

            // 구할 수 없는 입력
            CreateRod(CreateRodSettings(), grip, axis, length, Vector3.zero, out _, out RodModel reader);
            Assert.IsTrue(reader.TryGetPulledTip(pullPoints[0], 0f, out Vector3 rest, out float restTension), "처짐 0");
            Assert.AreEqual(0f, Vector3.Distance(rest, anchor), 1e-5f, "처짐 0 의 팁 자리");
            Assert.AreEqual(0f, restTension, "처짐 0 의 장력");
            Assert.IsFalse(reader.TryGetPulledTip(grip + axis * 3f, 0.1f, out _, out _), "당기는 점이 로드 축 위");
            Assert.IsFalse(reader.TryGetPulledTip(anchor + across * 0.05f, 0.3f, out _, out _), "당기는 점보다 더 휘는 처짐");
            Assert.IsFalse(reader.TryGetPulledTip(new Vector3(float.NaN, 0f, 0f), 0.1f, out _, out _), "NaN 위치");
            Assert.IsFalse(reader.TryGetPulledTip(pullPoints[0], float.NaN, out _, out _), "NaN 처짐");

            var invalid = new RigSimulation();
            RodModel broken = invalid.AttachRod(invalid.AddNode("tip", 0.01f, Vector3.up));
            Assert.IsFalse(broken.TryGetPulledTip(pullPoints[0], 0.1f, out _, out _), "맞지 않는 로드");
        }
    }
}
