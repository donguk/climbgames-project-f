using System.Collections.Generic;
using NUnit.Framework;
using UnityEngine;

namespace ClimbGames.ProjectF.Tests
{
    // 채비 물리 코어(RigSimulation) 검증: 계산으로 답이 정해지는 상황과 비교
    public class RigSimulationTests
    {
        private const float Gravity = 9.81f;
        private const float StepTime = 0.02f;           // FixedUpdate 50Hz
        private const float LineStiffness = 157f;       // 나일론 4kg 줄 (N)

        // 유한하지 않은 힘을 넣는 힘 모듈 (NaN 방어 확인용)
        private class InvalidForce : IRigForce
        {
            public void Apply(RigSimulation simulation, float deltaTime)
            {
                var nodes = simulation.Nodes;
                for (int i = 0; i < nodes.Count; i++)
                    nodes[i].AddForce(new Vector3(float.NaN, float.PositiveInfinity, 0f));
            }

            public IRigForce Clone()
            {
                return new InvalidForce();
            }
        }

        static RigSimulation CreateSimulation()
        {
            var simulation = new RigSimulation();
            simulation.AddForce(new GravityForce(Vector3.down * Gravity));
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
            Assert.AreEqual(0, simulation.InvalidCount, "유한하지 않은 위치를 되돌린 횟수");
        }

        // 1. 매단 추의 정지 장력 = 무게
        [Test]
        public void HangingMass_TensionEqualsWeight()
        {
            const float mass = 0.1f;
            var simulation = CreateSimulation();
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            RigNode weight = simulation.AddNode("weight", mass, Vector3.down, false);
            RigSpan span = simulation.AddSpan(tip, weight, 1f, LineStiffness, 8f);

            Run(simulation, 5f);

            AssertFinite(simulation);
            float expected = mass * Gravity;
            Assert.AreEqual(expected, span.Tension, expected * 0.01f, "장력 평균 (N)");
            Assert.AreEqual(expected, span.TensionPeak, expected * 0.01f, "장력 최대 (N)");
            Assert.Less(weight.Velocity.magnitude, 1e-3f, "정지 속도 (m/s)");
        }

        // 2. 정지 늘어남 = 무게 × 길이 / 줄 강성
        [Test]
        public void HangingMass_StretchMatchesStiffness()
        {
            const float mass = 0.5f;
            const float length = 2f;
            var simulation = CreateSimulation();
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            RigNode weight = simulation.AddNode("weight", mass, Vector3.down * length, false);
            RigSpan span = simulation.AddSpan(tip, weight, length, LineStiffness, 20f);

            Run(simulation, 8f);

            AssertFinite(simulation);
            float expected = mass * Gravity * length / LineStiffness;
            Assert.AreEqual(expected, span.Distance - length, expected * 0.02f, "늘어남 (m)");
        }

        // 3. 진자 주기 (작은 각) = 2π√(L/g)
        [Test]
        public void Pendulum_PeriodMatchesFormula()
        {
            const float length = 1f;
            const float angle = 5f * Mathf.Deg2Rad;
            var simulation = CreateSimulation();
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            Vector3 start = new Vector3(Mathf.Sin(angle), -Mathf.Cos(angle), 0f) * length;
            RigNode weight = simulation.AddNode("weight", 0.01f, start, false);
            simulation.AddSpan(tip, weight, length, LineStiffness);

            // x 가 0 을 지나는 시각을 모음 (반 주기마다 한 번)
            var crossings = new List<float>();
            float previousX = weight.Position.x;
            int steps = Mathf.RoundToInt(12f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                float x = weight.Position.x;
                if ((previousX > 0f && x <= 0f) || (previousX < 0f && x >= 0f))
                {
                    float ratio = previousX / (previousX - x);
                    crossings.Add(simulation.Time - StepTime + StepTime * ratio);
                }
                previousX = x;
            }

            AssertFinite(simulation);
            Assert.GreaterOrEqual(crossings.Count, 6, "0 을 지난 횟수");
            float period = 2f * (crossings[crossings.Count - 1] - crossings[0]) / (crossings.Count - 1);
            float expected = 2f * Mathf.PI * Mathf.Sqrt(length / Gravity);
            Assert.AreEqual(expected, period, expected * 0.02f, "주기 (초)");
        }

        // 4. 진자 에너지가 늘지 않음 (10초)
        [Test]
        public void Pendulum_EnergyDoesNotGrow()
        {
            const float length = 1f;
            const float mass = 0.01f;
            const float angle = 30f * Mathf.Deg2Rad;
            var simulation = CreateSimulation();
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            Vector3 start = new Vector3(Mathf.Sin(angle), -Mathf.Cos(angle), 0f) * length;
            RigNode weight = simulation.AddNode("weight", mass, start, false);
            RigSpan span = simulation.AddSpan(tip, weight, length, LineStiffness);

            float GetEnergy()
            {
                float stretch = Mathf.Max(0f, span.Distance - length);
                return 0.5f * mass * weight.Velocity.sqrMagnitude
                    + mass * Gravity * (weight.Position.y + length)
                    + 0.5f * LineStiffness / length * stretch * stretch;
            }

            float initial = GetEnergy();
            float highest = initial;
            int steps = Mathf.RoundToInt(10f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                highest = Mathf.Max(highest, GetEnergy());
            }

            AssertFinite(simulation);
            Assert.LessOrEqual(highest, initial * 1.01f, $"에너지 최대 (J), 처음 {initial}");
            Assert.Greater(GetEnergy(), initial * 0.5f, "10초 뒤 에너지 (J): 진자가 멈추지 않아야 함");
        }

        // 5. 1g 와 1kg 를 한 줄에: 발산 없이 장력이 무게와 맞음
        [Test]
        public void LightAndHeavyMass_TensionsMatchWeights()
        {
            const float light = 0.001f;
            const float heavy = 1f;
            var simulation = CreateSimulation();
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            RigNode lightNode = simulation.AddNode("light", light, Vector3.down, false);
            RigNode heavyNode = simulation.AddNode("heavy", heavy, Vector3.down * 2f, false);
            RigSpan upper = simulation.AddSpan(tip, lightNode, 1f, LineStiffness, 30f);
            RigSpan lower = simulation.AddSpan(lightNode, heavyNode, 1f, LineStiffness, 30f);

            Run(simulation, 8f);

            AssertFinite(simulation);
            float upperExpected = (light + heavy) * Gravity;
            float lowerExpected = heavy * Gravity;
            Assert.AreEqual(upperExpected, upper.Tension, upperExpected * 0.02f, "위 구간 장력 (N)");
            Assert.AreEqual(lowerExpected, lower.Tension, lowerExpected * 0.02f, "아래 구간 장력 (N)");
            Assert.Less(lightNode.Velocity.magnitude, 1e-3f, "가벼운 노드 정지 속도 (m/s)");
            Assert.Less(heavyNode.Velocity.magnitude, 1e-3f, "무거운 노드 정지 속도 (m/s)");
        }

        // 6. 약 40N 장력의 0.2m 구간 사이 1g 노드: 옆 떨림이 커지지 않음
        [Test]
        public void LightNodeBetweenTautShortSpans_DoesNotGrow()
        {
            const float stiffness = 1570f;      // 합사처럼 뻣뻣한 줄
            var simulation = CreateSimulation();
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            RigNode lightNode = simulation.AddNode("light", 0.001f, Vector3.down * 0.2f, false);
            RigNode heavyNode = simulation.AddNode("heavy", 4f, Vector3.down * 0.4f, false);
            RigSpan upper = simulation.AddSpan(tip, lightNode, 0.2f, stiffness, 100f);
            simulation.AddSpan(lightNode, heavyNode, 0.2f, stiffness, 100f);

            // 가라앉힌 뒤 건드리지 않은 상태의 떨림
            Run(simulation, 4f);
            AssertFinite(simulation);
            Assert.AreEqual(4.001f * Gravity, upper.Tension, 4.001f * Gravity * 0.02f, "위 구간 장력 (N)");

            float restJitter = 0f;
            Vector3 restPosition = lightNode.Position;
            for (int i = 0; i < 100; i++)
            {
                simulation.Step(StepTime);
                restJitter = Mathf.Max(restJitter, Vector3.Distance(lightNode.Position, restPosition));
            }
            Assert.Less(restJitter, 1e-4f, "건드리지 않은 가벼운 노드의 떨림 (m)");

            // 가벼운 노드를 옆으로 5mm 옮기고 10초: 처음 1초와 마지막 1초의 옆 흔들림 비교
            simulation.Teleport(lightNode, lightNode.Position + Vector3.right * 0.005f);
            float first = 0f;
            float last = 0f;
            int steps = Mathf.RoundToInt(10f / StepTime);
            int window = Mathf.RoundToInt(1f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                float side = Mathf.Abs(lightNode.Position.x - heavyNode.Position.x * 0.5f);
                if (i < window)
                    first = Mathf.Max(first, side);
                if (i >= steps - window)
                    last = Mathf.Max(last, side);
            }

            AssertFinite(simulation);
            Assert.LessOrEqual(first, 0.0051f, "옮긴 직후 1초의 옆 흔들림 최대 (m): 옮긴 거리보다 커지면 안 됨");
            Assert.LessOrEqual(last, first, $"마지막 1초의 옆 흔들림 최대 (m), 처음 1초 {first}");
            // 스텝 끝 위치만 보면 서브스텝마다 좌우로 뒤집히는 떨림(스텝당 서브스텝이 짝수라 같은 쪽에서만 보임)을 놓치므로 속도와 위치도 확인
            Assert.Less(lightNode.Velocity.magnitude, 0.01f, "10초 뒤 가벼운 노드 속도 (m/s): 서브스텝마다 뒤집히는 떨림이 남으면 안 됨");
            Assert.Less(Mathf.Abs(lightNode.Position.x - heavyNode.Position.x * 0.5f), 1e-4f, "10초 뒤 가벼운 노드가 줄 직선에서 벗어난 거리 (m)");
        }

        // 7. 늘어진 줄에 달린 노드는 자유 낙하
        [Test]
        public void SlackLine_FreeFall()
        {
            const float duration = 0.5f;
            var simulation = CreateSimulation();
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            RigNode weight = simulation.AddNode("weight", 0.01f, Vector3.down, false);
            RigSpan span = simulation.AddSpan(tip, weight, 10f, LineStiffness);

            Run(simulation, duration);

            AssertFinite(simulation);
            float expected = 0.5f * Gravity * duration * duration;
            Assert.AreEqual(expected, -1f - weight.Position.y, expected * 0.01f, "떨어진 거리 (m)");
            Assert.AreEqual(0f, span.TensionPeak, 1e-6f, "늘어진 구간 장력 (N)");
        }

        // 8. Teleport 는 옮긴 거리를 속도로 바꾸지 않음
        [Test]
        public void Teleport_KeepsGivenVelocity()
        {
            var simulation = new RigSimulation();   // 중력 없음
            RigNode node = simulation.AddNode("node", 0.01f, Vector3.zero, false);

            Assert.IsTrue(simulation.Teleport(node, new Vector3(5f, 3f, -2f)));
            simulation.Step(StepTime);
            Assert.AreEqual(0f, Vector3.Distance(node.Position, new Vector3(5f, 3f, -2f)), 1e-6f, "속도 0 으로 옮긴 뒤 위치");
            Assert.AreEqual(0f, node.Velocity.magnitude, 1e-6f, "속도 0 으로 옮긴 뒤 속도");

            Vector3 velocity = new Vector3(1f, 0f, 2f);
            Assert.IsTrue(simulation.Teleport(node, Vector3.zero, velocity));
            simulation.Step(StepTime);
            Assert.AreEqual(0f, Vector3.Distance(node.Velocity, velocity), 1e-5f, "지정한 속도");
            Assert.AreEqual(0f, Vector3.Distance(node.Position, velocity * StepTime), 1e-5f, "지정한 속도로 움직인 위치");
        }

        // 9. Clone 은 같은 입력에 같은 결과를 내고 원본과 서로 영향이 없음
        [Test]
        public void Clone_IsDeterministicAndIndependent()
        {
            var simulation = CreateSimulation();
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            RigNode bobber = simulation.AddNode("bobber", 0.001f, new Vector3(0.5f, -0.5f, 0f), false);
            RigNode sinker = simulation.AddNode("sinker", 0.01f, new Vector3(1f, -0.6f, 0.2f), false);
            simulation.AddSpan(tip, bobber, 0.8f, LineStiffness, 1f);
            simulation.AddSpan(bobber, sinker, 0.6f, LineStiffness, 1f);
            Run(simulation, 0.5f);

            RigSimulation clone = simulation.Clone();
            Vector3 before = sinker.Position;

            // 복제본만 돌려도 원본은 그대로
            Run(clone, 1f);
            Assert.AreEqual(before, sinker.Position, "복제본을 돌린 뒤 원본 위치");
            Assert.AreNotEqual(before, clone.Nodes[2].Position, "복제본은 움직였어야 함");

            // 원본을 같은 만큼 돌리면 복제본과 같은 결과
            Run(simulation, 1f);
            for (int i = 0; i < simulation.Nodes.Count; i++)
            {
                Assert.AreEqual(simulation.Nodes[i].Position, clone.Nodes[i].Position, $"노드 {i} 위치");
                Assert.AreEqual(simulation.Nodes[i].Velocity, clone.Nodes[i].Velocity, $"노드 {i} 속도");
            }
            for (int i = 0; i < simulation.Spans.Count; i++)
                Assert.AreEqual(simulation.Spans[i].Tension, clone.Spans[i].Tension, $"구간 {i} 장력");
            Assert.AreEqual(simulation.Time, clone.Time, "시간");
        }

        // 10. 노드 넣기·빼기: 전체 줄 길이가 유지되고, 정지 상태에서 넣어도 움직이지 않음
        [Test]
        public void InsertAndRemoveNode_KeepsLengthAndRest()
        {
            var simulation = CreateSimulation();
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            RigNode weight = simulation.AddNode("weight", 0.05f, Vector3.down * 2f, false);
            RigSpan span = simulation.AddSpan(tip, weight, 2f, LineStiffness, 10f);
            Run(simulation, 5f);

            float length = simulation.TotalLength;
            Vector3 rest = weight.Position;

            RigNode hand = simulation.InsertNode(span, "hand", 0.0001f, 0.7f, false);
            Assert.IsNotNull(hand, "넣은 노드");
            Assert.AreEqual(3, simulation.Nodes.Count, "노드 수");
            Assert.AreEqual(2, simulation.Spans.Count, "구간 수");
            Assert.AreEqual(length, simulation.TotalLength, 1e-5f, "넣은 뒤 전체 줄 길이 (m)");
            Assert.AreEqual(0.7f, simulation.Spans[0].RestLength, 1e-5f, "위쪽 구간 길이 (m)");

            float moved = 0f;
            for (int i = 0; i < 50; i++)
            {
                simulation.Step(StepTime);
                moved = Mathf.Max(moved, Vector3.Distance(weight.Position, rest));
            }
            AssertFinite(simulation);
            Assert.Less(moved, 1e-4f, "노드를 넣은 뒤 추가 움직인 거리 (m)");

            Assert.IsTrue(simulation.RemoveNode(hand), "노드 빼기");
            Assert.AreEqual(2, simulation.Nodes.Count, "뺀 뒤 노드 수");
            Assert.AreEqual(1, simulation.Spans.Count, "뺀 뒤 구간 수");
            Assert.AreEqual(length, simulation.TotalLength, 1e-5f, "뺀 뒤 전체 줄 길이 (m)");
            Assert.AreSame(weight, simulation.Spans[0].Lower, "합친 구간의 아래 노드");

            moved = 0f;
            for (int i = 0; i < 50; i++)
            {
                simulation.Step(StepTime);
                moved = Mathf.Max(moved, Vector3.Distance(weight.Position, rest));
            }
            AssertFinite(simulation);
            Assert.Less(moved, 1e-4f, "노드를 뺀 뒤 추가 움직인 거리 (m)");
        }

        // 11. 고정 노드를 움직이면 팽팽한 줄 끝 노드가 따라옴
        [Test]
        public void MovingKinematicNode_PullsNodeAlong()
        {
            const float length = 1f;
            var simulation = CreateSimulation();
            RigNode tip = simulation.AddNode("tip", 1f, Vector3.zero, true);
            RigNode weight = simulation.AddNode("weight", 0.05f, Vector3.down * length, false);
            RigSpan span = simulation.AddSpan(tip, weight, length, LineStiffness, 5f);
            Run(simulation, 2f);

            // 팁을 옆으로 1m/s 로 2초 이동
            float longest = 0f;
            int steps = Mathf.RoundToInt(2f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.SetKinematicTarget(tip, tip.Position + Vector3.right * StepTime);
                simulation.Step(StepTime);
                longest = Mathf.Max(longest, span.Distance);
            }

            AssertFinite(simulation);
            Assert.AreEqual(2f, tip.Position.x, 1e-3f, "팁 위치 (m)");
            Assert.AreEqual(1f, tip.Velocity.x, 1e-3f, "팁 속도 (m/s)");
            Assert.LessOrEqual(longest, length * 1.02f, "두 노드 거리 최대 (m)");
            Assert.Greater(weight.Position.x, tip.Position.x - length, "추가 팁을 따라온 위치 (m)");
        }

        // 12. 유한하지 않은 입력에도 예외 없이 유한한 결과
        [Test]
        public void InvalidInput_StaysFinite()
        {
            var simulation = CreateSimulation();
            simulation.AddForce(new InvalidForce());
            simulation.AddForce(null);
            RigNode tip = simulation.AddNode("tip", float.NaN, new Vector3(float.NaN, 0f, 0f), true);
            RigNode weight = simulation.AddNode("weight", float.NegativeInfinity, Vector3.down, false);
            RigSpan span = simulation.AddSpan(tip, weight, float.NaN, float.NaN, float.NaN);

            Assert.IsNotNull(span, "구간");
            Assert.IsNull(simulation.AddSpan(tip, tip, 1f, LineStiffness), "같은 노드끼리는 잇지 않음");
            Assert.IsNull(simulation.AddSpan(tip, null, 1f, LineStiffness), "없는 노드와는 잇지 않음");
            Assert.IsFalse(simulation.Teleport(weight, new Vector3(0f, float.NaN, 0f)), "NaN 위치로 옮기기");
            Assert.IsFalse(simulation.SetKinematicTarget(tip, new Vector3(float.PositiveInfinity, 0f, 0f)), "무한대 목표 위치");
            Assert.IsFalse(simulation.SetKinematicTarget(weight, Vector3.zero), "고정 노드가 아닌 노드의 목표 위치");

            Assert.DoesNotThrow(() =>
            {
                simulation.Step(float.NaN);
                simulation.Step(-1f);
                simulation.Step(0f);
                simulation.Step(float.PositiveInfinity);
                simulation.SubStepCount = 100000;
                simulation.IterationCount = -5;
                for (int i = 0; i < 100; i++)
                    simulation.Step(StepTime);
                simulation.Step(10f);
            });

            Assert.AreEqual(RigSimulation.MaxSubStepCount, simulation.SubStepCount, "서브스텝 수 상한");
            Assert.AreEqual(RigSimulation.MinIterationCount, simulation.IterationCount, "반복 횟수 하한");
            Assert.Greater(weight.Mass, 0f, "질량");
            Assert.GreaterOrEqual(span.RestLength, RigSpan.MinLength, "줄 길이");
            AssertFinite(simulation);
            Assert.AreEqual(0f, simulation.Time - (100 * StepTime + RigSimulation.MaxDeltaTime), 1e-3f, "유효한 스텝만 시간에 더해짐");
        }

        // 13. 원점에서 먼 곳에서도 정지 장력 = 무게 (float 좌표 정밀도 확인)
        [Test]
        public void HangingMass_FarFromOrigin_TensionEqualsWeight()
        {
            const float mass = 0.1f;
            Vector3 origin = new Vector3(300f, 40f, -200f);
            var simulation = CreateSimulation();
            RigNode tip = simulation.AddNode("tip", 1f, origin, true);
            RigNode weight = simulation.AddNode("weight", mass, origin + Vector3.down, false);
            RigSpan span = simulation.AddSpan(tip, weight, 1f, LineStiffness, 8f);

            Run(simulation, 5f);

            AssertFinite(simulation);
            float expected = mass * Gravity;
            Assert.AreEqual(expected, span.Tension, expected * 0.01f, "장력 평균 (N)");
            float stretch = mass * Gravity / LineStiffness;
            Assert.AreEqual(stretch, span.Distance - 1f, stretch * 0.05f, "늘어남 (m)");
        }
    }
}
