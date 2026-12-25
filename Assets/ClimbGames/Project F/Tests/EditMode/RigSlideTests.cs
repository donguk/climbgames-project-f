using NUnit.Framework;
using UnityEngine;

namespace ClimbGames.ProjectF.Tests
{
    // 미끄러지는 노드 (RigSlider)와 찌멈춤 (RigLineMark), 유동 채비 (RigTackle)
    // 곧은 줄의 무마찰 미끄러짐 · 캡스턴 마찰 한도 · 찌멈춤에서 멈춤 · 전유동 · 줄 길이 보존 · 복제
    public class RigSlideTests
    {
        private const float StepTime = 0.02f;           // FixedUpdate 50Hz
        private const float SlideSpeed = 2f;            // 고정 장비가 줄을 따라 미끄러지는 속도 (m/s)
        private const float LineStiffness = 157f;       // 나일론 4kg 줄 (N)
        private const float LineDamping = 1f;           // 줄 길이 방향 감쇠 (N·s)
        private const float Friction = 0.2f;            // 나일론 ↔ 플라스틱 마찰 계수

        private static readonly Vector3 Gravity = new Vector3(0f, -9.81f, 0f);
        private static readonly Vector3 Grip = new Vector3(0f, 1.2f, 0f);
        private static readonly Vector3 Axis = new Vector3(0f, 0.5f, 0.8f).normalized;
        // Rod_Model_Sample 의 마디 위치 (그립에서의 거리 m, 마지막은 팁)
        private static readonly float[] Offsets = { 0.165f, 0.430f, 0.664f, 0.869f, 1.050f, 1.209f, 1.349f, 1.472f, 1.581f, 1.676f, 1.760f };

        // 코어 ----------------------------------------------------------------

        static RigSimulation CreateSimulation()
        {
            var simulation = new RigSimulation();
            simulation.AddForce(new GravityForce(Gravity));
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
            for (int i = 0; i < simulation.Bodies.Count; i++)
                Assert.IsTrue(simulation.Bodies[i].Position.IsFinite(), $"{simulation.Bodies[i].Name} 위치가 유한하지 않음");
            Assert.AreEqual(0, simulation.InvalidCount, "유한하지 않은 위치를 되돌린 횟수");
        }

        // 1. 곧은 줄에 매단 유동 노드는 마찰이 없어 제 무게로 아래 이웃 위까지 내려감 (줄 길이 합은 그대로)
        [Test]
        public void StraightLine_SlidesDownToLowerNeighbor()
        {
            RigSimulation simulation = CreateSimulation();
            RigNode top = simulation.AddNode("top", 0.01f, Vector3.zero, true);
            RigNode slider = simulation.AddNode("slider", 0.005f, new Vector3(0f, -1f, 0f));
            RigNode bottom = simulation.AddNode("bottom", 0.01f, new Vector3(0f, -2f, 0f));
            simulation.AddSpan(top, slider, 1f, LineStiffness, LineDamping);
            RigSpan lower = simulation.AddSpan(slider, bottom, 1f, LineStiffness, LineDamping);
            slider.SetSliding(true, Friction);

            Run(simulation, 4f);

            AssertFinite(simulation);
            Assert.AreEqual(RigSpan.MinLength, lower.RestLength, 0.001f, "아래 구간이 하한까지");
            Assert.AreEqual(2f, simulation.TotalLength, 1e-4f, "줄 길이 합");
            Assert.AreEqual(bottom.Position.y + RigSpan.MinLength, slider.Position.y, 0.01f, "아래 이웃 바로 위");
        }

        // 2. 캡스턴 마찰: 고정 고리에 되접혀 걸린 줄 (꺾인 각 π). 무게 비가 e^{μπ} (μ 0.2 에서 1.87) 안이면 버티고, 넘으면 무거운 쪽으로 미끄러짐
        [TestCase(0.012f, false)]
        [TestCase(0.025f, true)]
        public void Capstan_HoldsWithinLimit(float heavyMass, bool shouldSlide)
        {
            const float lightMass = 0.01f;
            RigSimulation simulation = CreateSimulation();
            // 정지 늘어남만큼 늘려 놓고 시작 (처음 떨림으로 한도를 넘지 않게)
            float lightLength = 1f + lightMass * 9.81f / LineStiffness;
            float heavyLength = 1f + heavyMass * 9.81f / LineStiffness;
            RigNode light = simulation.AddNode("light", lightMass, new Vector3(-0.01f, -lightLength, 0f));
            RigNode ring = simulation.AddNode("ring", 0.001f, Vector3.zero, true);
            RigNode heavy = simulation.AddNode("heavy", heavyMass, new Vector3(0.01f, -heavyLength, 0f));
            RigSpan lightSpan = simulation.AddSpan(light, ring, 1f, LineStiffness, LineDamping);
            simulation.AddSpan(ring, heavy, 1f, LineStiffness, LineDamping);
            ring.SetSliding(true, Friction);

            // 미끄러지면 1.4초쯤 고리에 닿고 부딪힌 뒤 튐이 가라앉을 때까지
            Run(simulation, 3f);

            AssertFinite(simulation);
            if (shouldSlide)
                Assert.AreEqual(RigSpan.MinLength, lightSpan.RestLength, 0.001f, "가벼운 쪽 줄이 고리까지 끌려 올라감");
            else
                Assert.AreEqual(1f, lightSpan.RestLength, 0.001f, "버팀");
            Assert.AreEqual(2f, simulation.TotalLength, 1e-4f, "줄 길이 합");
        }

        // 3. 줄 표시: 유동 노드는 위 표시를 넘어 바늘에서 멀어지지 못함 (표시 거리 = 노드 아래 줄 길이에서 멈춤)
        [Test]
        public void Mark_StopsSlidingAway()
        {
            RigSimulation simulation = CreateSimulation();
            // 고리(고정) — 무거운 추가 아래로 줄을 끌어내림. 고리 위쪽 줄은 가벼운 추
            RigNode light = simulation.AddNode("light", 0.005f, new Vector3(-0.01f, -1f, 0f));
            RigNode ring = simulation.AddNode("ring", 0.001f, Vector3.zero, true);
            RigNode heavy = simulation.AddNode("heavy", 0.02f, new Vector3(0.01f, -0.5f, 0f));
            simulation.AddSpan(light, ring, 1f, LineStiffness, LineDamping);
            RigSpan lower = simulation.AddSpan(ring, heavy, 0.5f, LineStiffness, LineDamping);
            ring.SetSliding(true, Friction);
            RigLineMark mark = simulation.AddMark(0.8f);

            Run(simulation, 2f);

            AssertFinite(simulation);
            Assert.AreEqual(0.8f, lower.RestLength, 0.002f, "표시에서 멈춤");
            Assert.AreEqual(1.5f, simulation.TotalLength, 1e-4f, "줄 길이 합");

            // 표시를 옮기면 다시 미끄러짐
            mark.SetDistance(1.2f);
            Run(simulation, 2f);
            Assert.AreEqual(1.2f, lower.RestLength, 0.002f, "옮긴 표시에서 멈춤");
        }

        // 노드 아래 표시: 넘어서 바늘 쪽으로 내려가지 못함. 표시가 없으면 아래 노드까지. 복제본도 같음
        [TestCase(0f)]
        [TestCase(0.5f)]
        [TestCase(1.2f)]
        public void LowMark_StopsSlidingDown(float distance)
        {
            RigSimulation simulation = CreateSimulation();
            RigNode top = simulation.AddNode("top", 0.01f, Vector3.zero, true);
            RigNode slider = simulation.AddNode("slider", 0.005f, new Vector3(0f, -0.5f, 0f));
            RigNode bottom = simulation.AddNode("bottom", 0.02f, new Vector3(0f, -2f, 0f));
            simulation.AddSpan(top, slider, 0.5f, LineStiffness, LineDamping);
            RigSpan lower = simulation.AddSpan(slider, bottom, 1.5f, LineStiffness, LineDamping);
            slider.SetSliding(true, Friction);
            RigLineMark mark = distance > 0f ? simulation.AddMark(distance) : null;

            Run(simulation, 0.2f);
            RigSimulation clone = simulation.Clone();
            Run(simulation, 2f);
            Run(clone, 2f);
            AssertFinite(simulation);
            float wanted = Mathf.Max(distance, RigSpan.MinLength);
            Assert.AreEqual(wanted, lower.RestLength, 0.002f, "아래 표시에서 멈춤");
            Assert.AreEqual(2f, simulation.TotalLength, 1e-4f, "줄 길이 합");
            Assert.AreEqual(lower.RestLength, clone.Spans[1].RestLength, "복제본");
            if (mark == null)
                return;

            // 표시를 노드보다 로드 쪽으로 옮기면 노드가 밀려 올라가고, 없애면 아래 노드까지 내려감
            mark.SetDistance(distance + 0.2f);
            Run(simulation, 1f);
            Assert.AreEqual(distance + 0.2f, lower.RestLength, 0.002f, "옮긴 표시까지 올라감");
            Assert.IsTrue(simulation.RemoveMark(mark));
            Run(simulation, 2f);
            Assert.AreEqual(RigSpan.MinLength, lower.RestLength, 0.002f, "표시가 없으면 아래 노드까지");
            AssertFinite(simulation);
        }

        // 4. 줄 점이 있어도 미끄러짐: 옆 조각 끝 점을 합치며 줄이 노드를 지나감
        [Test]
        public void LinePoints_MergeWhileSliding()
        {
            RigSimulation simulation = CreateSimulation();
            simulation.LinePoints.Enabled = true;
            RigNode top = simulation.AddNode("top", 0.01f, Vector3.zero, true);
            RigNode slider = simulation.AddNode("slider", 0.005f, new Vector3(0f, -1f, 0f));
            RigNode bottom = simulation.AddNode("bottom", 0.01f, new Vector3(0f, -3f, 0f));
            simulation.AddSpan(top, slider, 1f, LineStiffness, LineDamping);
            RigSpan lower = simulation.AddSpan(slider, bottom, 2f, LineStiffness, LineDamping);
            for (int i = 0; i < simulation.Spans.Count; i++)
                simulation.Spans[i].SetLineBody(0.00028f, 1140f);
            slider.SetSliding(true, Friction);

            Run(simulation, 0.1f);
            Assert.IsTrue(lower.HasPoints, "아래 구간에 줄 점");

            Run(simulation, 5f);

            AssertFinite(simulation);
            Assert.AreEqual(RigSpan.MinLength, lower.RestLength, 0.002f, "아래 이웃 위까지");
            Assert.AreEqual(3f, simulation.TotalLength, 1e-3f, "줄 길이 합");
        }

        // 5. 복제본은 미끄러짐 상태 · 표시까지 같게 움직임
        [Test]
        public void Clone_SlidesTheSame()
        {
            RigSimulation simulation = CreateSimulation();
            RigNode light = simulation.AddNode("light", 0.005f, new Vector3(-0.01f, -1f, 0f));
            RigNode ring = simulation.AddNode("ring", 0.001f, Vector3.zero, true);
            RigNode heavy = simulation.AddNode("heavy", 0.02f, new Vector3(0.01f, -0.5f, 0f));
            simulation.AddSpan(light, ring, 1f, LineStiffness, LineDamping);
            simulation.AddSpan(ring, heavy, 0.5f, LineStiffness, LineDamping);
            ring.SetSliding(true, Friction);
            simulation.AddMark(0.8f);

            Run(simulation, 0.3f);
            RigSimulation clone = simulation.Clone();
            Assert.IsTrue(clone.Nodes[1].IsSliding, "미끄러짐 복사");
            Assert.AreEqual(1, clone.Marks.Count, "표시 복사");

            Run(simulation, 1f);
            Run(clone, 1f);
            for (int i = 0; i < simulation.Nodes.Count; i++)
                Assert.AreEqual(simulation.Nodes[i].Position, clone.Nodes[i].Position, $"{simulation.Nodes[i].Name} 위치");
            Assert.AreEqual(simulation.Spans[1].RestLength, clone.Spans[1].RestLength, "줄 길이");
        }

        // 12. 붙어 있는 두 노드도 팽팽한 줄에서 함께 바로 내려감 (둘 사이 짧은 줄이 서로를 붙잡아 기어가지 않음)
        // 떨어져 있으면 위 노드가 먼저 내려와 붙은 뒤(약 0.5초) 함께 내려감
        [TestCase(0.02f, 1f)]
        [TestCase(0.08f, 1.5f)]
        public void TwoSliders_SlideDownTautLineTogether(float gap, float duration)
        {
            RigSimulation simulation = CreateSimulation();
            Vector3 down = new Vector3(0f, -0.5f, -0.866f).normalized;
            const float Length = 4.55f;
            const float Stretch = 1.0085f;      // 약 1.3 N
            RigNode top = simulation.AddNode("top", 0.01f, Vector3.zero, true);
            RigNode upper = simulation.AddNode("upper", 0.008f, down * ((Length - 0.12f - gap) * Stretch));
            RigNode lower = simulation.AddNode("lower", 0.005f, down * ((Length - 0.12f) * Stretch));
            RigNode bottom = simulation.AddNode("bottom", 0.01f, down * (Length * Stretch), true);
            simulation.AddSpan(top, upper, Length - 0.12f - gap, LineStiffness, LineDamping);
            RigSpan between = simulation.AddSpan(upper, lower, gap, LineStiffness, LineDamping);
            RigSpan below = simulation.AddSpan(lower, bottom, 0.12f, LineStiffness, LineDamping);
            upper.SetSliding(true, Friction);
            lower.SetSliding(true, Friction);

            Run(simulation, duration);

            AssertFinite(simulation);
            Assert.AreEqual(RigSpan.MinLength, below.RestLength, 0.001f, "아래 노드가 고정 노드 위까지");
            Assert.AreEqual(RigSpan.MinLength, between.RestLength, 0.001f, "위 노드가 아래 노드 위까지");
            Assert.AreEqual(Length, simulation.TotalLength, 1e-4f, "줄 길이 합");
        }

        // 13. 구멍찌는 몸통을 지나는 줄에 맞춰 섬: 거꾸로 매달려 있어도 팽팽한 줄이 위 줄 방향으로 세움. 찌고무로 단 찌는 무게로 늘어짐
        [TestCase(true)]
        [TestCase(false)]
        public void TautLine_AlignsSlidingFloat(bool isSliding)
        {
            RigSimulation simulation = CreateSimulation();
            simulation.AddForce(new HingedBodyForce(Gravity));
            Vector3 up = new Vector3(0f, 0.5f, 0.866f).normalized;
            const float Stretch = 1.0085f;      // 약 1.3 N
            RigNode top = simulation.AddNode("top", 0.01f, up * (2f * Stretch), true);
            RigNode node = simulation.AddNode("hole", 0.0005f, Vector3.zero);
            RigNode bottom = simulation.AddNode("bottom", 0.01f, up * (-RigSpan.MinLength * Stretch), true);
            simulation.AddSpan(top, node, 2f, LineStiffness, LineDamping);
            simulation.AddSpan(node, bottom, RigSpan.MinLength, LineStiffness, LineDamping);
            node.SetSliding(isSliding, Friction);
            var data = CreateFloat();
            data.SetModelShape(0.04f, 0f, 0.04f, 0.03f, 0.012f);        // 찌 프리팹의 알찌 (길이 40, 지름 30, 무게중심 12mm)
            var body = new RigHingedBody("float", data.Mass, data.CenterOfMass, data.Shape, data.Material, isSliding ? 0f : 0.0002f, 0.001f, isSliding);
            Assert.IsTrue(simulation.AttachHingedBody(node, body));
            simulation.Step(StepTime);
            body.SetDirection(new Vector3(0f, -1f, 0.04f));     // 줄이 몸통을 지난 뒤 뒤집음 (지나기 시작할 때는 줄 방향으로 돌려 놓으므로)

            Run(simulation, 3f);

            AssertFinite(simulation);
            float angle = Vector3.Angle(body.Direction, up);
            if (isSliding)
                Assert.Less(angle, 5f, "위 줄 방향으로 섬");
            else
                Assert.Greater(angle, 90f, "무게로 늘어짐");
            Assert.Less(body.AngularVelocity.magnitude, 0.05f, "멈춤");
        }

        // 손으로 잡은 줄: 팁(고정) - 구멍찌(알찌) - 수중찌 - 도래 - 손(고정). 줄 점을 켜 두 유동 장비 사이에도 점이 생김
        static RigSimulation CreateHeldLine(float tension, float gap, out RigSpan between, out RigHingedBody body, bool isLinePassing = true)
        {
            const float Length = 4.65f;
            const float SwivelGap = 0.02f;
            const float HandGap = 0.2f;
            RigSimulation simulation = CreateSimulation();
            simulation.AddForce(new LineLoadForce(Gravity));
            simulation.AddForce(new HingedBodyForce(Gravity));
            simulation.LinePoints.Enabled = true;

            Vector3 down = new Vector3(0.036f, -0.528f, -0.849f).normalized;
            float stretch = 1f + tension / LineStiffness;
            float upper = Length - HandGap - SwivelGap - gap;
            RigNode tip = simulation.AddNode("tip", 0.003f, Vector3.zero, true);
            RigNode hole = simulation.AddNode("hole", 0.00001f, down * (upper * stretch));
            RigNode sinker = simulation.AddNode("underwater", 0.00505f, down * ((upper + gap) * stretch));
            RigNode swivel = simulation.AddNode("swivel", 0.0004f, down * ((upper + gap + SwivelGap) * stretch));
            RigNode hand = simulation.AddNode("hand", 0.01f, down * (Length * stretch), true);
            simulation.AddSpan(tip, hole, upper, LineStiffness, LineDamping);
            between = simulation.AddSpan(hole, sinker, gap, LineStiffness, LineDamping);
            simulation.AddSpan(sinker, swivel, SwivelGap, LineStiffness, LineDamping);
            simulation.AddSpan(swivel, hand, HandGap, LineStiffness, LineDamping);
            for (int i = 0; i < simulation.Spans.Count; i++)
                simulation.Spans[i].SetLineBody(0.00026f, 1140f);
            hole.SetSliding(true, Friction);
            sinker.SetSliding(true, Friction);

            var data = CreateFloat();
            data.SetModelShape(0.04f, 0f, 0.04f, 0.03f, 0.012f);
            body = new RigHingedBody("float", data.Mass, data.CenterOfMass, data.Shape, data.Material, 0f, 0.001f, isLinePassing);
            Assert.IsTrue(simulation.AttachHingedBody(hole, body));
            body.SetDirection(-down);
            return simulation;
        }

        // 줄이 몸통을 지나는 찌: 위 줄은 위 구멍에, 아래 줄은 아래 구멍에 닿고 몸통 안 줄은 위 구간에서 빠짐
        [TestCase(0.6f)]
        [TestCase(10f)]
        public void LinePassing_UpperLineEndsAtUpperHole(float tension)
        {
            RigSimulation simulation = CreateHeldLine(tension, 0.45f, out _, out RigHingedBody body);
            float length = simulation.TotalLength;
            RigSimulation clone = null;
            for (int i = 0; i < 100; i++)
            {
                simulation.Step(StepTime);
                clone?.Step(StepTime);
                Assert.Less(Vector3.Distance(simulation.Spans[0].LowerPosition, body.Head), 0.001f, "위 줄 끝 = 위 구멍");
                Assert.Less(Vector3.Distance(body.Node.Position, body.Tail), 0.001f, "아래 줄 시작 = 아래 구멍");
                if (i == 20)
                    clone = simulation.Clone();     // 미끄러지는 중에 복제
            }

            AssertFinite(simulation);
            Assert.AreEqual(body.Shape.Length, body.Node.HoleLength, 1e-4f, "몸통 안 줄 길이");
            Assert.AreEqual(length, simulation.TotalLength, 1e-4f, "줄 길이 합");
            Assert.Less(Vector3.Distance(body.Head, clone.HingedBodies[0].Head), 1e-5f, "복제본도 같게 움직임");

            // 찌를 떼면 몸통 안 줄이 위 구간으로 돌아감
            float upper = simulation.Spans[0].RestLength;
            Assert.IsTrue(simulation.DetachHingedBody(body));
            Assert.AreEqual(0f, simulation.Nodes[1].HoleLength, "떼자마자 돌려줌");
            simulation.Step(StepTime);
            AssertFinite(simulation);
            Assert.Greater(simulation.Spans[0].RestLength, upper + body.Shape.Length * 0.5f, "위 구간으로 돌아감");
            Assert.AreEqual(length, simulation.TotalLength, 1e-4f, "뗀 뒤 줄 길이 합");
        }

        // 노드째 빼도 몸통 안 줄이 남음
        [Test]
        public void LinePassing_RemoveNode_KeepsLineLength()
        {
            RigSimulation simulation = CreateHeldLine(1.3f, 0.45f, out _, out RigHingedBody body);
            float length = simulation.TotalLength;
            Run(simulation, 0.2f);
            Assert.Greater(body.Node.HoleLength, 0.03f);
            Assert.IsTrue(simulation.RemoveNode(body.Node));
            Assert.AreEqual(length, simulation.TotalLength, 1e-4f, "줄 길이 합");
            Run(simulation, 0.2f);
            AssertFinite(simulation);
        }

        // 찌홀더에 거꾸로 늘어진 찌를 몸통 통과로 바꿔도 줄이 갑자기 늘어나 튀지 않음 (줄 방향으로 돌려 놓고 시작)
        [Test]
        public void LinePassing_TurnedOnWhileHanging_DoesNotJerk()
        {
            RigSimulation simulation = CreateHeldLine(1.3f, 0.45f, out _, out RigHingedBody body, false);
            Run(simulation, 3f);
            Assert.Less(Vector3.Angle(body.Direction, Vector3.down), 30f, "거꾸로 늘어짐");
            float length = simulation.TotalLength;
            float steady = simulation.Spans[0].Tension;

            var data = CreateFloat();
            data.SetModelShape(0.04f, 0f, 0.04f, 0.03f, 0.012f);
            body.Configure(data.Mass, data.CenterOfMass, data.Shape, data.Material, 0f, 0.001f, true);
            float speed = 0f;
            float tension = 0f;
            for (int i = 0; i < 50; i++)
            {
                simulation.Step(StepTime);
                speed = Mathf.Max(speed, body.Velocity.magnitude);
                tension = Mathf.Max(tension, simulation.Spans[0].TensionPeak);
            }

            AssertFinite(simulation);
            Assert.AreEqual(0, simulation.InvalidCount);
            Assert.AreEqual(length, simulation.TotalLength, 1e-4f, "줄 길이 합");
            Assert.Less(speed, 1f, "찌 속력 (m/s)");
            Assert.Less(tension, steady * 1.5f + 0.5f, "장력 (N)");
        }

        // 위 고정 장비가 찌 길이보다 가까워 위 구간에 줄이 모자라도 튀거나 장력이 남지 않음 (모자란 줄은 아래에서 조금씩 올라옴)
        [Test]
        public void LinePassing_UpperItemTooClose_StaysCalm()
        {
            RigSimulation simulation = CreateSimulation();
            simulation.AddForce(new HingedBodyForce(Gravity));
            RigNode top = simulation.AddNode("top", 0.01f, Vector3.zero, true);
            RigNode upper = simulation.AddNode("swivel", 0.0004f, new Vector3(0f, -1f, 0f));
            RigNode hole = simulation.AddNode("hole", 0.00001f, new Vector3(0f, -1.03f, 0f));
            RigNode end = simulation.AddNode("end", 0.005f, new Vector3(0f, -2.03f, 0f));
            simulation.AddSpan(top, upper, 1f, LineStiffness, LineDamping);
            simulation.AddSpan(upper, hole, 0.03f, LineStiffness, LineDamping);
            simulation.AddSpan(hole, end, 1f, LineStiffness, LineDamping);
            hole.SetSliding(true, Friction);
            var data = CreateFloat();
            data.SetModelShape(0.04f, 0f, 0.04f, 0.03f, 0.012f);
            var body = new RigHingedBody("float", data.Mass, data.CenterOfMass, data.Shape, data.Material, 0f, 0.001f, true);
            Assert.IsTrue(simulation.AttachHingedBody(hole, body));

            Run(simulation, 2f);

            AssertFinite(simulation);
            Assert.AreEqual(0, simulation.InvalidCount);
            Assert.AreEqual(2.03f, simulation.TotalLength, 1e-4f, "줄 길이 합");
            Assert.Greater(hole.HoleLength, 0.01f, "몸통 안 줄 (다 차지 않음)");
            Assert.Less(body.Velocity.magnitude, 0.05f, "멈춤");
            Assert.Less(simulation.Spans[1].Tension, 0.3f, "장력 = 매달린 무게쯤 (N)");
        }

        // 구멍찌보다 위에 있는 미끄러지는 장비도 표시 자리에서 멈춤 (바늘까지 줄 길이에 찌 몸통 안 줄까지 셈)
        [Test]
        public void LinePassingBelow_SliderStopsAtMark()
        {
            const float MarkDistance = 1.3f;
            RigSimulation simulation = CreateSimulation();
            simulation.AddForce(new HingedBodyForce(Gravity));
            RigNode light = simulation.AddNode("light", 0.005f, new Vector3(-0.01f, -1f, 0f));
            RigNode ring = simulation.AddNode("ring", 0.001f, Vector3.zero, true);
            RigNode hole = simulation.AddNode("hole", 0.00001f, new Vector3(0.01f, -0.5f, 0f));
            RigNode heavy = simulation.AddNode("heavy", 0.03f, new Vector3(0.01f, -1f, 0f));
            simulation.AddSpan(light, ring, 1f, LineStiffness, LineDamping);
            simulation.AddSpan(ring, hole, 0.5f, LineStiffness, LineDamping);
            simulation.AddSpan(hole, heavy, 0.5f, LineStiffness, LineDamping);
            ring.SetSliding(true, Friction);
            hole.SetSliding(true, Friction);
            var data = CreateFloat();
            data.SetModelShape(0.04f, 0f, 0.04f, 0.03f, 0.012f);
            Assert.IsTrue(simulation.AttachHingedBody(hole, new RigHingedBody("float", data.Mass, data.CenterOfMass, data.Shape, data.Material, 0f, 0.001f, true)));
            simulation.AddMark(MarkDistance);

            Run(simulation, 6f);

            AssertFinite(simulation);
            Assert.AreEqual(data.Shape.Length, hole.HoleLength, 1e-4f, "몸통 안 줄");
            Assert.AreEqual(MarkDistance, RigTackle.GetLengthBelow(simulation, ring), 0.005f, "표시 자리에서 멈춤");
        }

        // 고정된 고리(위치 고정 연결구)에서도 위 줄이 찌 머리를 당겨 줄 방향으로 세움
        [Test]
        public void LinePassing_KinematicConnector_AlignsBody()
        {
            RigSimulation simulation = CreateHeldLine(5f, 0.45f, out _, out RigHingedBody body);
            Run(simulation, 0.1f);
            Vector3 up = (simulation.Nodes[0].Position - body.Node.Position).normalized;
            body.Node.SetKinematic(true);
            body.SetDirection((up + Vector3.right * 0.5f));
            Run(simulation, 2f);
            AssertFinite(simulation);
            Assert.AreEqual(0, simulation.InvalidCount);
            Assert.Less(Vector3.Angle(body.Direction, up), 5f);
        }

        // 막대찌 반유동 (찌홀더 + 고리 막대찌): 홀더만 줄을 타고, 줄은 찌를 줄 방향으로 돌리지 않음
        [Test]
        public void SlidingRing_SlidesWithoutTurningFloat()
        {
            RigSimulation simulation = CreateHeldLine(5f, 0.45f, out RigSpan between, out RigHingedBody body, false);
            Vector3 up = (simulation.Nodes[0].Position - body.Node.Position).normalized;
            Run(simulation, 4f);

            AssertFinite(simulation);
            Assert.IsFalse(body.IsLinePassing);
            Assert.AreEqual(0f, body.Node.HoleLength, "몸통 안 줄 없음");
            Assert.AreEqual(RigSpan.MinLength, between.RestLength, 0.001f, "고리가 수중찌 위까지 미끄러짐");
            Assert.Less(Vector3.Distance(simulation.Spans[0].LowerPosition, body.Tail), 0.001f, "위 줄도 고리(꼬리)에 닿음");
            Assert.Less(Vector3.Angle(body.Direction, Vector3.down), 5f, "공중에서 무게로 늘어짐");
            Assert.Greater(Vector3.Angle(body.Direction, up), 45f, "줄에 맞추지 않음");
        }

        // 연결구 데이터: 미끄러짐과 줄이 지나는 곳은 따로. 고정 연결구는 몸통 통과로 두어도 꼬리 한 점
        [Test]
        public void ConnectorData_LinePath()
        {
            var ring = new ConnectorData();
            ring.WithSliding(Friction);
            Assert.IsFalse(ring.IsLinePassing, "찌홀더");
            Assert.IsTrue(new ConnectorData().WithLinePassing(Friction).IsLinePassing, "구멍");
            Assert.IsFalse(new ConnectorData { linePath = ConnectorLinePath.ThroughBody }.IsLinePassing, "고정 연결구");
            Assert.AreEqual(ConnectorLinePath.ThroughBody, ((ConnectorData)CreateHole().Clone()).linePath, "복사");
        }

        // 14. 떨어진 두 유동 노드 사이에 줄 점이 있어도 위 노드가 아래 노드 위까지 내려감 (줄 점이 떨면 노드를 붙잡아 중간에 걸림)
        [TestCase(0.6f)]
        [TestCase(1.3f)]
        public void PointsBetweenSliders_DoNotHoldFloat(float tension)
        {
            RigSimulation simulation = CreateHeldLine(tension, 0.45f, out RigSpan between, out _);
            float length = simulation.TotalLength;
            Run(simulation, StepTime);
            Assert.IsTrue(between.HasPoints, "두 노드 사이 줄 점");

            // 줄 점이 두 노드를 잇는 직선에서 벗어난 거리 (떨림)
            float offset = 0f;
            int steps = Mathf.RoundToInt(2.5f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                Vector3 origin = between.Upper.Position;
                Vector3 direction = (between.Lower.Position - origin).normalized;
                for (int k = 0; k < between.Points.Count; k++)
                    offset = Mathf.Max(offset, Vector3.Cross(between.Points[k].Position - origin, direction).magnitude);
            }

            AssertFinite(simulation);
            Assert.AreEqual(RigSpan.MinLength, between.RestLength, 0.001f, "찌가 수중찌 위까지");
            Assert.Less(offset, 0.001f, "줄 점 옆 떨림");
            Assert.AreEqual(length, simulation.TotalLength, 1e-4f, "줄 길이 합");
        }

        // 15. 아주 팽팽한 줄에서도 구멍찌가 돌지 않음 (빠른 노드 감쇠가 줄에 수직인 방향에 걸림)
        [TestCase(26f)]
        [TestCase(40f)]
        public void VeryTautLine_SlidingFloatDoesNotSpin(float tension)
        {
            RigSimulation simulation = CreateHeldLine(tension, 0.12f, out _, out RigHingedBody body);
            Run(simulation, 1f);

            float speed = 0f;
            for (int i = 0; i < 100; i++)
            {
                simulation.Step(StepTime);
                speed = Mathf.Max(speed, body.AngularVelocity.magnitude);
            }

            AssertFinite(simulation);
            Assert.Less(speed, 0.5f, "찌 각속도 (rad/s)");
        }

        // 줄 점이 있는 30° 줄에서 8g 노드가 1.5초 동안 줄을 따라 내려간 거리
        static float MeasureSlide(float tension)
        {
            const float Upper = 2f;
            const float Lower = 10f;
            RigSimulation simulation = CreateSimulation();
            simulation.LinePoints.Enabled = true;
            Vector3 down = new Vector3(0f, -0.5f, -0.866f).normalized;
            float stretch = 1f + tension / LineStiffness;
            RigNode top = simulation.AddNode("top", 0.01f, Vector3.zero, true);
            RigNode node = simulation.AddNode("node", 0.008f, down * (Upper * stretch));
            RigNode bottom = simulation.AddNode("bottom", 0.01f, down * ((Upper + Lower) * stretch), true);
            simulation.AddSpan(top, node, Upper, LineStiffness, LineDamping).SetLineBody(0.00026f, 1140f);
            simulation.AddSpan(node, bottom, Lower, LineStiffness, LineDamping).SetLineBody(0.00026f, 1140f);
            node.SetSliding(true, Friction);

            Run(simulation, 1.5f);
            AssertFinite(simulation);
            return Vector3.Dot(node.Position, down) - Upper * stretch;
        }

        // 내려가는 속도는 장력과 상관없음: 줄 감쇠가 미끄러짐을 늘어남으로 보면 장력에 비례하는 가짜 저항이 생겨 20N 에서 거의 멈춤
        [TestCase(5f)]
        [TestCase(20f)]
        public void TautLine_SlidesAsFastAsLooseLine(float tension)
        {
            float loose = MeasureSlide(1.3f);
            float taut = MeasureSlide(tension);
            Assert.Greater(loose, 0.3f, "1.3N 에서 내려간 거리");
            Assert.AreEqual(loose, taut, loose * 0.2f, "팽팽해도 비슷한 거리");
        }

        // 찌가 내려올 때 수중찌는 도래 위에서 기다림 (줄을 타고 마중 올라가지 않음)
        [TestCase(0.12f)]
        [TestCase(0.45f)]
        public void UnderwaterFloat_WaitsForFloat(float gap)
        {
            RigSimulation simulation = CreateHeldLine(1.3f, gap, out RigSpan between, out _);
            RigNode sinker = between.Lower;
            float start = sinker.Position.y;
            float rise = 0f;
            int steps = Mathf.RoundToInt(3f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                rise = Mathf.Max(rise, sinker.Position.y - start);
            }

            AssertFinite(simulation);
            Assert.Less(rise, 0.01f, "수중찌가 올라온 높이");
            Assert.AreEqual(RigSpan.MinLength, between.RestLength, 0.001f, "찌가 수중찌 위까지");
        }

        // 수중찌가 수면 바로 아래 있어도 떠 있는 찌는 까딱이다 멈춤 (RigSlider 가 서브스텝마다 두 번만 맞추면 계속 까딱임)
        [Test]
        public void FloatAboveUnderwaterFloat_SettlesOnWater()
        {
            RigSimulation simulation = CreateHeldLine(1.3f, 0.2f, out RigSpan between, out _);
            simulation.AddForce(new BuoyancyForce(Gravity));
            simulation.AddForce(new BodyDragForce());
            between.Lower.SetShape(RigShape.Sphere(0.00505f, 2460f));
            var environment = new FlatEnvironment();
            environment.SetWater(between.Lower.Position.y + 0.055f);
            simulation.Environment = environment;
            Run(simulation, 8f);

            float lowest = float.MaxValue;
            float highest = float.MinValue;
            for (int i = 0; i < 100; i++)
            {
                simulation.Step(StepTime);
                lowest = Mathf.Min(lowest, between.Upper.Position.y);
                highest = Mathf.Max(highest, between.Upper.Position.y);
            }

            AssertFinite(simulation);
            Assert.Greater(between.RestLength, 0.03f, "찌가 수중찌에서 떨어져 물에 떠 있음");
            Assert.Less(highest - lowest, 0.003f, "까딱이는 폭");
        }

        // 채비 ----------------------------------------------------------------

        static RodSettings CreateRod()
        {
            RodProfile profile = new RodData().CreateProfile(Offsets);
            Assert.IsNotNull(profile, "휨 표");
            return profile.CreateSettings(3.2f, 0.12f, 3f);
        }

        static ConnectorData CreateHole()
        {
            var data = new ConnectorData("구멍", 0.01f, 2f, 1200f);
            data.WithLinePassing(Friction);
            return data;
        }

        // 막대찌 (길이 238mm). 굽힘 강성 0: 고리 · 구멍으로 걸려 줄 방향으로 되돌리는 스프링이 없음
        static BobberData CreateFloat(float bendDamping = 1f) => new BobberData { bendStiffness = 0f, bendDamping = bendDamping };
        // 고리 막대찌: 게임의 찌 모델 크기 (꼬리 = 고리 가운데)
        static BobberData CreateRingFloat()
        {
            BobberData data = CreateFloat(0.2f);
            data.SetModelShape(0.16f, 0.037f, 0.052f, 0.027f, 0.05f);
            return data;
        }
        static RigItemData CreateUnderwaterFloat() => new RigItemData(RigItemKind.UnderwaterFloat, "수중찌", 4f, 10f, 4000f).WithSliding(Friction);
        static RigItemData CreateStopper() => new RigItemData(RigItemKind.Stopper, "찌멈춤", 0.02f, 3.5f, 1200f);
        static RigItemData CreateSwivel() => new RigItemData(RigItemKind.Swivel, "소형 도래", 0.3f, 3f, 8500f);
        static RigItemData CreateHook() => new RigItemData(RigItemKind.Hook, "바늘", 0.05f, 5f, 7850f);

        // 유동 채비: (찌멈춤) + 구멍 연결구 · 찌 + 수중찌 + 도래 + 바늘
        static RigTackle CreateSlidingRig(float stopperDistance, ConnectorData connector = null, BobberData bobber = null, float bobberDistance = 1.2f)
        {
            var tackle = new RigTackle();
            tackle.SetRod(CreateRod());
            tackle.SetLine(new LineData { name = "나일론 4kg", material = FishingLineMaterial.Mono, breakKg = 4f, stretchPercent = 25f, diameterMm = 0.28f });
            tackle.SetReel(new ReelData());

            if (stopperDistance > 0f)
                Assert.IsNotNull(tackle.Attach(CreateStopper(), stopperDistance), "찌멈춤");
            RigAttachment hole = tackle.Attach(connector ?? CreateHole(), bobberDistance);
            Assert.IsNotNull(hole, "구멍 연결구");
            Assert.IsNotNull(tackle.AttachBobber(bobber ?? CreateFloat(), hole), "찌");
            Assert.IsNotNull(tackle.Attach(CreateUnderwaterFloat(), 1f), "수중찌");
            Assert.IsNotNull(tackle.Attach(CreateSwivel(), 0.5f), "도래");
            Assert.IsNotNull(tackle.Attach(CreateHook(), 0f), "바늘");
            return tackle;
        }

        static void Build(RigTackle tackle, float lineLength, float groundHeight = float.NaN, float waterHeight = 0f)
        {
            var environment = new FlatEnvironment();
            environment.SetWater(waterHeight);
            if (float.IsFinite(groundHeight))
                environment.SetGround(groundHeight);
            Vector3 anchor = Grip + Axis * Offsets[Offsets.Length - 1];
            Assert.IsTrue(tackle.Build(environment, Gravity, Grip, Axis, anchor, lineLength), "시뮬레이션 만들기");
        }

        // 바늘에서 찌 위 구멍까지 줄 길이 (m): 몸통 안 줄까지
        static float GetHoleDistance(RigTackle tackle, RigAttachment bobber)
        {
            return tackle.GetCurrentDistance(bobber) + bobber.Node.HoleLength;
        }

        static void RunTackle(RigTackle tackle, float duration)
        {
            int steps = Mathf.RoundToInt(duration / StepTime);
            for (int i = 0; i < steps; i++)
            {
                tackle.Slide(SlideSpeed * StepTime, false);
                tackle.Simulation.Step(StepTime);
            }
        }

        // 6. 반유동: 찌는 물에 서고, 수중찌가 가라앉으며 줄을 찌 구멍으로 끌어내려 찌멈춤이 찌에 닿으면 멈춤 (수심 = 찌멈춤 거리)
        [Test]
        public void HalfSliding_StopsAtStopper()
        {
            RigTackle tackle = CreateSlidingRig(1.6f);
            Build(tackle, 5f);
            float total = tackle.Simulation.TotalLength;

            RunTackle(tackle, 15f);

            RigSimulation simulation = tackle.Simulation;
            AssertFinite(simulation);
            RigAttachment bobber = tackle.Find(RigItemKind.Bobber);
            RigAttachment underwater = tackle.Find(RigItemKind.UnderwaterFloat);
            RigAttachment swivel = tackle.Find(RigItemKind.Swivel);
            Assert.IsTrue(bobber.HingedBody.IsInWater, "찌가 물에 뜸");
            Assert.Less(Vector3.Angle(bobber.HingedBody.Direction, Vector3.up), 5f, "물에 뜬 찌는 위로 섬 (줄이 느슨하면 줄에 맞추지 않음)");
            Assert.AreEqual(1.6f, GetHoleDistance(tackle, bobber), 0.005f, "위 구멍이 찌멈춤 거리에서 멈춤");
            Assert.AreEqual(0.5f + RigSpan.MinLength, tackle.GetCurrentDistance(underwater), 0.005f, "수중찌는 도래 위");
            Assert.AreEqual(0.5f, tackle.GetCurrentDistance(swivel), 0.001f, "도래는 제자리");
            Assert.Less(tackle.Hook.Node.Position.y, -1.4f, "바늘이 수심만큼 내려감");
            Assert.AreEqual(total, simulation.TotalLength, 1e-3f, "줄 길이 합 (릴 잠금)");
            Assert.AreEqual(tackle.GetCurrentDistance(bobber), bobber.Distance, 1e-4f, "미끄러지는 장비의 거리는 지금 자리");
        }

        // 매달린 채비 (오버헤드 대기): 줄 길이를 건드리지 않으면 로드를 흔든 뒤에도 찌가 제 무게로 내려와 GetSeatedLength 자세로 멈춤
        // 0: 줄이 몸통을 지나는 찌, 1: 찌홀더 + 고리 막대찌, 2: 고정찌
        [TestCase(0)]
        [TestCase(1)]
        [TestCase(2)]
        public void HangingRig_SettlesToSeatedLength(int kind)
        {
            ConnectorData connector = kind == 0 ? CreateHole() : new ConnectorData("찌홀더", 0.5f, 6f, 1500f, 27f);
            if (kind == 1)
                connector.WithSliding(Friction);
            RigTackle tackle = CreateSlidingRig(1.6f, connector, kind == 0 ? null : CreateRingFloat());
            Build(tackle, 2f);
            RigSimulation simulation = tackle.Simulation;
            RigAttachment bobber = tackle.Find(RigItemKind.Bobber);
            RunTackle(tackle, 5f);

            float expected = kind == 2 ? 1.2f : 0.5f + RigSpan.MinLength * 2f + bobber.Node.HoleLength;
            Assert.AreEqual(expected, tackle.GetSeatedLength(), 0.001f, "앉았을 때 길이");
            Assert.AreEqual(expected, GetHoleDistance(tackle, bobber), 0.005f, "흔들기 전");

            float total = simulation.TotalLength;
            Vector3 toAnchor = Axis * Offsets[Offsets.Length - 1];
            for (int i = 0; i < 150; i++)
            {
                Quaternion swing = Quaternion.AngleAxis(Mathf.Sin(i * StepTime * 2f * Mathf.PI) * 20f, Vector3.right);
                simulation.Rod.SetPose(Grip, swing * Axis, Grip + swing * toAnchor);
                RunTackle(tackle, StepTime);
            }
            simulation.Rod.SetPose(Grip, Axis, Grip + toAnchor);
            RunTackle(tackle, 15f);

            AssertFinite(simulation);
            Assert.AreEqual(total, simulation.TotalLength, 1e-3f, "줄 길이 합");
            Assert.AreEqual(expected, GetHoleDistance(tackle, bobber), 0.005f, "흔든 뒤");
        }

        // 고리 막대찌 반유동: 찌홀더가 줄을 타고 찌멈춤에서 멈춤. 홀더는 수면 아래, 찌 고리에서 스냅 길이만큼 더 아래에 있음
        [Test]
        public void HalfSliding_StickFloat_StopsAtStopper()
        {
            var holder = new ConnectorData("찌홀더", 0.5f, 6f, 1500f, 27f);
            holder.WithSliding(Friction);
            RigTackle tackle = CreateSlidingRig(1.6f, holder, CreateRingFloat());
            Build(tackle, 5f);
            float total = tackle.Simulation.TotalLength;

            RunTackle(tackle, 15f);

            RigSimulation simulation = tackle.Simulation;
            AssertFinite(simulation);
            RigAttachment bobber = tackle.Find(RigItemKind.Bobber);
            Assert.AreEqual(0, simulation.InvalidCount);
            Assert.AreEqual(0f, bobber.Node.HoleLength, "줄이 몸통을 지나지 않음");
            Assert.AreEqual(1.6f, tackle.GetCurrentDistance(bobber), 0.005f, "홀더가 찌멈춤 거리에서 멈춤");
            Assert.IsTrue(bobber.HingedBody.IsInWater, "찌가 물에 뜸");
            Assert.Less(Vector3.Angle(bobber.HingedBody.Direction, Vector3.up), 5f, "물 위에 섬");
            Assert.AreEqual(-0.095f, bobber.Node.Position.y, 0.015f, "홀더는 물속: 다리와 스냅 27 + 막대 37 + 몸통의 잠긴 부분(절반 남짓)");
            Assert.AreEqual(total, simulation.TotalLength, 1e-3f, "줄 길이 합 (릴 잠금)");
        }

        // 7. 전유동: 찌멈춤이 없으면 바닥까지 가라앉음
        [Test]
        public void KnotBelowFloat_HoldsFloatAndSurvivesRebuild()
        {
            // 찌(1.2m)와 수중찌(1m) 사이 매듭: 찌는 매듭에, 수중찌는 도래에 앉음
            RigTackle tackle = CreateSlidingRig(1.1f);
            RigAttachment knot = tackle.Find(RigItemKind.Stopper);
            RigAttachment bobber = tackle.Find(RigItemKind.Bobber);
            RigAttachment underwater = tackle.Find(RigItemKind.UnderwaterFloat);
            for (int build = 0; build < 3; build++)
            {
                Build(tackle, 1.6f);
                for (int i = 0; i < 180; i++)
                    tackle.Simulation.Step(StepTime);
                AssertFinite(tackle.Simulation);
                Assert.AreEqual(1.1f, tackle.GetCurrentDistance(bobber.Parent), 0.005f, $"{build}: 매듭 위에서 멈춤");
                Assert.AreEqual(0.5f + RigSpan.MinLength, tackle.GetCurrentDistance(underwater), 0.005f, $"{build}: 도래 위에서 멈춤");
                Assert.AreEqual(1.1f + bobber.Parent.Node.HoleLength, tackle.GetSeatedLength(), 0.005f, $"{build}: 앉은 길이");
                Assert.IsNull(tackle.FindStopperAbove(bobber.Parent), "아래 매듭은 위 멈춤이 아님");
                Assert.AreEqual(knot, tackle.FindStopperAbove(underwater), "수중찌에는 위 멈춤");
                tackle.SyncSliding();
            }
        }

        // 찌가 앉은 아래 매듭은 대기에서 도래와 같은 비율로 모이고, 모으기를 풀거나 다시 만들면 정한 거리로 돌아옴
        [Test]
        public void Gather_MovesKnotBelowFloat([Values(1f, 1.5f)] float length)
        {
            RigTackle tackle = CreateSlidingRig(2.5f, null, null, 2.8f);
            RigAttachment knot = tackle.Find(RigItemKind.Stopper);
            RigAttachment bobber = tackle.Find(RigItemKind.Bobber).Parent;
            RigAttachment underwater = tackle.Find(RigItemKind.UnderwaterFloat);
            RigAttachment swivel = tackle.Find(RigItemKind.Swivel);
            Build(tackle, 3.2f, float.NaN, -10f);      // 공중에 매달림: 수면이 0 이면 1m 로 모을 때 찌가 물에 떠 매듭까지 내려오지 않음
            RunTackle(tackle, 1f);
            for (int round = 0; round < 2; round++)
            {
                tackle.SetGather(length);
                RunTackle(tackle, 3f);
                AssertFinite(tackle.Simulation);
                Assert.AreEqual(length, tackle.GetCurrentDistance(knot), 0.001f, "모은 매듭");
                Assert.AreEqual(2.5f, knot.Distance, 1e-5f, "정한 거리는 그대로");
                Assert.AreEqual(0.5f * length / 2.5f, tackle.GetCurrentDistance(swivel), 0.001f, "모은 도래");
                Assert.AreEqual(length, tackle.GetCurrentDistance(bobber), 0.005f, "찌는 매듭 위");
                Assert.Less(tackle.GetCurrentDistance(underwater), tackle.GetCurrentDistance(knot), "수중찌는 매듭 아래");

                if (round == 0)
                    Build(tackle, 3.2f, float.NaN, -10f);
                else
                    tackle.SetGather(0f);
                RunTackle(tackle, 3f);
                AssertFinite(tackle.Simulation);
                Assert.AreEqual(2.5f, tackle.GetCurrentDistance(knot), 0.001f, "되돌린 매듭");
                Assert.AreEqual(2.5f, tackle.GetCurrentDistance(bobber), 0.005f, "되돌린 찌");
                Assert.AreEqual(0.5f, tackle.GetCurrentDistance(swivel), 0.001f, "되돌린 도래");
                Assert.IsNull(tackle.FindStopperAbove(bobber), "아래 매듭은 위 멈춤이 아님");
            }
        }

        [Test]
        public void Gather_KeepsKnotAboveFloat()
        {
            RigTackle tackle = CreateSlidingRig(4f);
            Build(tackle, 1.6f);
            tackle.SetGather(1f);
            RunTackle(tackle, 2f);
            AssertFinite(tackle.Simulation);
            Assert.AreEqual(4f, tackle.GetCurrentDistance(tackle.Find(RigItemKind.Stopper)), 1e-5f, "수심 매듭은 그대로");
            Assert.AreEqual(0.5f, tackle.GetCurrentDistance(tackle.Find(RigItemKind.Swivel)), 0.001f, "비율에 넣지 않음");
        }

        [Test]
        public void Gather_KeepsOrderOfTwoKnots()
        {
            RigTackle tackle = CreateSlidingRig(2.5f, null, null, 2.8f);
            RigAttachment low = tackle.Attach(CreateStopper(), 2f);
            RigAttachment bobber = tackle.Find(RigItemKind.Bobber).Parent;
            Build(tackle, 3.2f);
            RunTackle(tackle, 1f);
            for (int i = 0; i < 2; i++)
            {
                tackle.SetGather(i == 0 ? 1.5f : 0f);
                RunTackle(tackle, 3f);
                float ratio = i == 0 ? 0.6f : 1f;
                AssertFinite(tackle.Simulation);
                Assert.AreEqual(2f * ratio, tackle.GetCurrentDistance(low), 0.001f, "아래쪽 매듭");
                Assert.AreEqual(2.5f * ratio, tackle.GetCurrentDistance(bobber), 0.005f, "찌는 위쪽 매듭에");
                Assert.IsNull(tackle.FindStopperAbove(bobber), "위 멈춤 없음");
            }
        }

        // 모으는 중에 수심(위 매듭)을 얕게 해도 아래 매듭의 정한 거리보다 얕아지지 않음 (모은 자리로 보면 순서가 뒤집힘)
        [Test]
        public void Gather_UpperKnotStaysAboveLowKnot()
        {
            RigTackle tackle = CreateSlidingRig(3f, null, null, 2.6f);
            RigAttachment upper = tackle.Find(RigItemKind.Stopper);
            RigAttachment low = tackle.Attach(CreateStopper(), 2f);
            RigAttachment bobber = tackle.Find(RigItemKind.Bobber).Parent;
            Build(tackle, 3.2f, float.NaN, -10f);
            RunTackle(tackle, 1f);
            tackle.SetGather(1f);
            RunTackle(tackle, 3f);
            Assert.AreEqual(1f, tackle.GetCurrentDistance(low), 0.001f, "모은 아래 매듭");

            Assert.IsTrue(tackle.SetDistance(upper, 1.5f));
            Assert.AreEqual(2f + bobber.Node.HoleLength, upper.Distance, 0.03f, "아래 매듭 + 찌 길이에서 멈춤");
            RunTackle(tackle, 2f);
            Assert.Greater(tackle.GetCurrentDistance(upper), tackle.GetCurrentDistance(bobber), "찌 위");
            Assert.AreEqual(1f, tackle.GetCurrentDistance(bobber), 0.005f, "찌는 아래 매듭에");
            tackle.SetGather(0f);
            RunTackle(tackle, 3f);
            AssertFinite(tackle.Simulation);
            Assert.AreEqual(2f, tackle.GetCurrentDistance(bobber), 0.005f, "되돌린 찌");
            Assert.AreEqual(upper, tackle.FindStopperAbove(bobber), "위 멈춤");
        }

        // 도래 아래 매듭도 도래와 함께 모임: 그대로 두면 도래가 지나쳐 가 찌의 멈춤이 됨
        [Test]
        public void Gather_KnotBelowSwivelStaysBelow()
        {
            var tackle = new RigTackle();
            tackle.SetRod(CreateRod());
            tackle.SetLine(new LineData { name = "나일론 4kg", material = FishingLineMaterial.Mono, breakKg = 4f, stretchPercent = 25f, diameterMm = 0.28f });
            tackle.SetReel(new ReelData());
            RigAttachment knot = tackle.Attach(CreateStopper(), 1.5f);
            RigAttachment hole = tackle.Attach(CreateHole(), 2.6f);
            Assert.IsNotNull(tackle.AttachBobber(CreateFloat(), hole), "찌");
            RigAttachment swivel = tackle.Attach(CreateSwivel(), 2f);
            Assert.IsNotNull(tackle.Attach(CreateHook(), 0f), "바늘");
            Build(tackle, 3.2f, float.NaN, -10f);
            foreach (float length in new[] { 1f, 1.5f, 0f })
            {
                tackle.SetGather(length);
                for (int i = 0; i < 150; i++)
                {
                    RunTackle(tackle, StepTime);
                    Assert.Less(tackle.GetCurrentDistance(knot), tackle.GetCurrentDistance(swivel), "매듭은 늘 도래 아래");
                }
                float ratio = length > 0f ? length / 2f : 1f;
                AssertFinite(tackle.Simulation);
                Assert.AreEqual(1.5f * ratio, tackle.GetCurrentDistance(knot), 0.001f, "매듭");
                Assert.AreEqual(2f * ratio, tackle.GetCurrentDistance(swivel), 0.001f, "도래");
                Assert.IsNull(tackle.FindStopperAbove(hole), "찌의 멈춤이 아님");
            }
        }

        // 던질 준비: 모은 매듭과 거기 앉은 찌가 복제본 · 실제 채비에서 똑같이 정한 거리로
        [Test]
        public void Spread_RestoresKnotAndFloat()
        {
            RigTackle tackle = CreateSlidingRig(2.5f, null, null, 2.8f);
            RigAttachment bobber = tackle.Find(RigItemKind.Bobber).Parent;
            Build(tackle, 3.2f);
            RunTackle(tackle, 1f);
            tackle.SetGather(1.5f);
            RunTackle(tackle, 3f);

            RigSimulation simulation = tackle.Simulation;
            RigSimulation clone = simulation.Clone();
            tackle.SpreadAttachments(clone);
            Assert.AreEqual(1.5f, simulation.Marks[0].Distance, 0.001f, "복제본만 바뀜");
            tackle.SpreadAttachments(simulation);
            tackle.SetGather(0f);
            Assert.AreEqual(simulation.TotalLength, clone.TotalLength, 1e-5f, "전체 줄 길이");
            Assert.AreEqual(2.5f, simulation.Marks[0].Distance, 1e-5f, "매듭");
            Assert.AreEqual(2.5f, clone.Marks[0].Distance, 1e-5f, "복제본 매듭");
            Assert.AreEqual(2.5f, tackle.GetCurrentDistance(bobber), 0.005f, "찌");
            Assert.AreEqual(tackle.GetCurrentDistance(bobber), RigTackle.GetLengthBelow(clone, clone.Nodes[1]), 1e-5f, "복제본 찌");
            RunTackle(tackle, 2f);
            AssertFinite(simulation);
            Assert.AreEqual(2.5f, tackle.GetCurrentDistance(bobber), 0.005f, "그대로 매듭 위");
        }

        [Test]
        public void FullSliding_SinksToBottom()
        {
            RigTackle tackle = CreateSlidingRig(0f);
            Build(tackle, 5f, -1.2f);

            RunTackle(tackle, 15f);

            AssertFinite(tackle.Simulation);
            RigAttachment bobber = tackle.Find(RigItemKind.Bobber);
            Assert.IsTrue(bobber.HingedBody.IsInWater, "찌가 물에 뜸");
            Assert.IsTrue(tackle.Hook.Node.IsOnGround || tackle.Find(RigItemKind.Swivel).Node.IsOnGround, "바닥에 닿음");
            Assert.Greater(tackle.GetCurrentDistance(bobber), 1.1f, "찌가 바닥 깊이보다 위로");
        }

        // 8. 미끄러지는 장비는 목표 거리가 없음: SetDistance 는 거부, 찌멈춤은 표시를 옮김. 도래를 올리면 그 위 수중찌를 밀어 올림
        [Test]
        public void SlidingItems_DistanceRules()
        {
            RigTackle tackle = CreateSlidingRig(1.6f);
            Build(tackle, 5f);
            RunTackle(tackle, 5f);

            RigAttachment bobber = tackle.Find(RigItemKind.Bobber);
            RigAttachment underwater = tackle.Find(RigItemKind.UnderwaterFloat);
            RigAttachment stopper = tackle.Find(RigItemKind.Stopper);
            Assert.IsFalse(tackle.SetDistance(bobber, 1f), "유동찌 거리는 물리가 정함");
            Assert.IsFalse(tackle.SetDistance(underwater, 1f), "수중찌 거리는 물리가 정함");
            Assert.AreSame(stopper, tackle.FindStopperAbove(bobber), "찌 위 찌멈춤");

            Assert.IsTrue(tackle.SetDistance(stopper, 1.3f), "찌멈춤 옮김");
            Assert.AreEqual(1.3f, stopper.Mark.Distance, 1e-6f, "표시 자리");

            Assert.IsTrue(tackle.SetDistance(tackle.Find(RigItemKind.Swivel), 0.8f), "도래 옮김");
            RunTackle(tackle, 5f);
            AssertFinite(tackle.Simulation);
            Assert.AreEqual(0.8f, tackle.GetCurrentDistance(tackle.Find(RigItemKind.Swivel)), 0.001f, "도래가 올라감");
            Assert.GreaterOrEqual(tackle.GetCurrentDistance(underwater), 0.8f + RigSpan.MinLength - 0.001f, "수중찌가 밀려 올라감");

            Assert.IsTrue(tackle.Detach(stopper), "찌멈춤 뗌");
            Assert.AreEqual(0, tackle.Simulation.Marks.Count, "표시 없음");
            Assert.IsNull(tackle.Find(RigItemKind.Stopper));
        }

        // 9. 물에 뜬 찌에 걸린 찌멈춤을 얕게 옮기면 찌를 줄을 따라 함께 밂 (무시되어 전유동이 되지 않음). 도래 위에 앉을 자리 아래로는 못 감
        [Test]
        public void Stopper_MovedShallower_PushesSlidingItems()
        {
            RigTackle tackle = CreateSlidingRig(1.6f);
            Build(tackle, 5f);
            RunTackle(tackle, 15f);

            RigSimulation simulation = tackle.Simulation;
            RigAttachment bobber = tackle.Find(RigItemKind.Bobber);
            RigAttachment underwater = tackle.Find(RigItemKind.UnderwaterFloat);
            RigAttachment stopper = tackle.Find(RigItemKind.Stopper);
            float total = simulation.TotalLength;
            float hookHeight = tackle.Hook.Node.Position.y;

            Assert.IsTrue(tackle.SetDistance(stopper, 1f), "찌멈춤을 얕게");
            Assert.AreSame(stopper, tackle.FindStopperAbove(bobber), "옮긴 직후에도 찌의 위 멈춤");

            RigSimulation clone = simulation.Clone();
            RunTackle(tackle, 5f);
            Run(clone, 5f);

            AssertFinite(simulation);
            Assert.AreEqual(1f, GetHoleDistance(tackle, bobber), 0.005f, "찌가 찌멈춤까지 밀림");
            Assert.AreSame(stopper, tackle.FindStopperAbove(bobber), "밀린 뒤 찌의 위 멈춤");
            Assert.IsTrue(bobber.HingedBody.IsInWater, "찌가 물에 뜸");
            Assert.AreEqual(0.5f + RigSpan.MinLength, tackle.GetCurrentDistance(underwater), 0.005f, "수중찌는 도래 위");
            Assert.AreEqual(hookHeight + 0.6f, tackle.Hook.Node.Position.y, 0.05f, "바늘이 옮긴 만큼 들림");
            Assert.AreEqual(total, simulation.TotalLength, 1e-3f, "줄 길이 합");
            int node = simulation.Nodes.Count - 1;
            while (simulation.Nodes[node] != bobber.Node)
                node--;
            Assert.AreEqual(tackle.GetCurrentDistance(bobber), RigTackle.GetLengthBelow(clone, clone.Nodes[node]), 0.005f, "복제본도 같게 밀림");

            // 도래(0.5m) 위에 수중찌 · 찌가 앉을 자리까지만
            float seat = 0.5f + RigSpan.MinLength * 2f;
            float lowest = seat + bobber.Node.HoleLength;     // 찌멈춤은 위 구멍에서 걸림
            Assert.IsTrue(tackle.SetDistance(stopper, 0.3f), "더 얕게");
            Assert.AreEqual(lowest, stopper.Mark.Distance, 0.002f, "도래 위 자리에서 자름");
            RunTackle(tackle, 5f);
            AssertFinite(simulation);
            Assert.AreEqual(seat, tackle.GetCurrentDistance(bobber), 0.005f, "찌는 수중찌 위");
            Assert.AreEqual(0.5f + RigSpan.MinLength, tackle.GetCurrentDistance(underwater), 0.005f, "수중찌는 도래 위 그대로");

            // 다시 깊게: 수중찌가 줄을 끌어내려 찌멈춤까지
            Assert.IsTrue(tackle.SetDistance(stopper, 1.3f), "깊게");
            RunTackle(tackle, 10f);
            AssertFinite(simulation);
            Assert.AreEqual(1.3f, GetHoleDistance(tackle, bobber), 0.005f, "새 수심에서 멈춤");
        }

        // 10. 찌멈춤이 찌를 밀던 중이나 물리가 없는 동안 얕게 옮긴 뒤 채비를 다시 만들어도 찌멈춤에 걸려 있음 (찌가 표시보다 위에 놓이지 않음)
        [TestCase(false)]
        [TestCase(true)]
        public void Stopper_MovedShallower_SurvivesRebuild(bool whileCleared)
        {
            RigTackle tackle = CreateSlidingRig(1.6f);
            Build(tackle, 5f);
            RunTackle(tackle, 15f);
            RigAttachment bobber = tackle.Find(RigItemKind.Bobber);
            RigAttachment stopper = tackle.Find(RigItemKind.Stopper);

            if (whileCleared)
                tackle.ClearSimulation();
            Assert.IsTrue(tackle.SetDistance(stopper, 0.8f));
            if (whileCleared == false)
                RunTackle(tackle, 0.1f);
            Build(tackle, 5f);

            Assert.LessOrEqual(tackle.GetCurrentDistance(bobber), 0.8f + 1e-3f, "찌는 찌멈춤 아래에 놓임");
            Assert.AreSame(stopper, tackle.FindStopperAbove(bobber), "다시 만든 뒤 찌의 위 멈춤");
            RunTackle(tackle, 10f);
            AssertFinite(tackle.Simulation);
            Assert.AreEqual(0.8f, GetHoleDistance(tackle, bobber), 0.005f, "새 수심에서 멈춤");
        }

        // 11. 도래가 찌멈춤에 막혀 목표까지 못 올라간 동안 찌멈춤을 얕게 옮겨도 더 깊어지지 않음
        [Test]
        public void Stopper_MovedShallower_NeverGoesDeeper()
        {
            RigTackle tackle = CreateSlidingRig(1f);
            Build(tackle, 5f);
            RunTackle(tackle, 10f);
            RigAttachment stopper = tackle.Find(RigItemKind.Stopper);

            Assert.IsTrue(tackle.SetDistance(tackle.Find(RigItemKind.Swivel), 1.5f), "도래 목표를 찌멈춤 위로");
            Assert.IsTrue(tackle.SetDistance(stopper, 0.9f));
            Assert.LessOrEqual(stopper.Mark.Distance, 1f, "더 깊어지지 않음");
        }
        // 전유동을 던져 가라앉는 중의 채비: 위 줄에 여유가 거의 없어 물속 줄이 찌를 로드 쪽으로 끌어야 내려감
        static RigTackle CreateSinkingRig(out RigNode underwater)
        {
            RigTackle tackle = CreateSlidingRig(0f);
            var environment = new FlatEnvironment();
            environment.SetWater(0f);
            environment.SetGround(-2f);
            Vector3 axis = new Vector3(0f, 0.5f, 0.866f).normalized;
            var grip = new Vector3(0f, 2.6f, 2.86f);
            Assert.IsTrue(tackle.Build(environment, Gravity, grip, axis, grip + axis * Offsets[Offsets.Length - 1], 2.5f), "시뮬레이션 만들기");
            RigSimulation simulation = tackle.Simulation;
            simulation.LinePoints.Enabled = true;
            RunTackle(tackle, 7f);

            tackle.SpreadAttachments(simulation);
            CastPlanner.Prepare(simulation, 0.002f);
            Vector3 hook = simulation.EndNode.Position;
            Assert.IsTrue(CastPlanner.TryPlan(simulation.Clone(), new Vector3(hook.x, 0f, hook.z + 6f), 40f, out CastPlan plan), "던지기 계획");
            simulation.Reel.SetMaxLength(plan.lineLength * 1.2f);
            CastPlanner.Launch(simulation, plan.velocity);
            tackle.CastGuide.Activate(new Vector3(hook.x, 0f, hook.z + 6f), plan.flightTime);
            RunTackle(tackle, 3f);
            simulation.Reel.Mode = ReelMode.Drag;
            simulation.Reel.SetMaxLength(float.PositiveInfinity);
            simulation.Reel.SetDrag(12f);
            RunTackle(tackle, 1.5f);
            underwater = tackle.Find(RigItemKind.UnderwaterFloat).Node;
            return tackle;
        }

        // 2초 동안 수중찌가 가라앉은 속도 (m/s)
        static float MeasureSink(RigSimulation simulation, int nodeIndex)
        {
            Run(simulation, 0.5f);
            RigNode node = simulation.Nodes[nodeIndex];
            float start = node.Position.y;
            Run(simulation, 2f);
            AssertFinite(simulation);
            return (start - node.Position.y) / 2f;
        }

        // 전유동이 가라앉는 속도는 계산 간격을 1/4 로 줄여도 비슷함 (줄 풀이 반복이 모자라면 줄이 떨어 절반쯤으로 느려짐)
        [Test]
        public void FullSliding_SinkSpeedMatchesFineSteps()
        {
            RigTackle tackle = CreateSinkingRig(out RigNode underwater);
            RigSimulation simulation = tackle.Simulation;
            int index = -1;
            for (int i = 0; i < simulation.Nodes.Count; i++)
            {
                if (simulation.Nodes[i] == underwater)
                    index = i;
            }
            RigSimulation fine = simulation.Clone();
            fine.SubStepCount = simulation.SubStepCount * 4;

            float fineSpeed = MeasureSink(fine, index);
            float speed = MeasureSink(simulation, index);

            Assert.Greater(fineSpeed, 0.1f, "잘게 나눈 계산에서 가라앉는 속도 (m/s)");
            Assert.AreEqual(fineSpeed, speed, fineSpeed * 0.25f, "가라앉는 속도 (m/s)");
        }

    }
}
