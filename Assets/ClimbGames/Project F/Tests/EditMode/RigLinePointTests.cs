using System;
using NUnit.Framework;
using UnityEngine;

namespace ClimbGames.ProjectF.Tests
{
    // 줄 점 (LinePointSettings): 구간에 질량 있는 줄 점을 고정 최소 간격으로 넣음 (장력이 올라도 빼지 않음)
    // 그리고 구간이 사슬일 때 쓰는 3중 대각 풀이가 밀집 풀이와 같은지
    public class RigLinePointTests
    {
        private const float Gravity = 9.81f;
        private const float StepTime = 0.02f;           // FixedUpdate 50Hz
        private const float LineStiffness = 157f;       // 나일론 4kg 줄 (N)
        private const float LineDiameter = 0.00028f;    // 나일론 줄 굵기 (m)
        private const float LineDensity = 1140f;        // 나일론 밀도 (kg/m³)

        static float LinearDensity => LineDensity * Mathf.PI * 0.25f * LineDiameter * LineDiameter;

        static RigSimulation CreateSimulation(bool linePoints)
        {
            var simulation = new RigSimulation();
            simulation.AddForce(new GravityForce(Vector3.down * Gravity));
            simulation.AddForce(new BuoyancyForce(Vector3.down * Gravity));
            simulation.AddForce(new BodyDragForce());
            simulation.AddForce(new LineLoadForce(Vector3.down * Gravity));
            simulation.LinePoints.Enabled = linePoints;
            return simulation;
        }

        // 팁(위치 고정)에 length 줄로 매단 mass 추
        static RigSpan CreateHanging(RigSimulation simulation, float mass, float length, out RigNode weight)
        {
            RigNode tip = simulation.AddNode("tip", 0.01f, Vector3.zero, true);
            weight = simulation.AddNode("weight", mass, Vector3.down * length, false);
            RigSpan span = simulation.AddSpan(tip, weight, length, LineStiffness, 1f);
            span.SetLineBody(LineDiameter, LineDensity);
            return span;
        }

        static void Run(RigSimulation simulation, float duration)
        {
            int steps = Mathf.RoundToInt(duration / StepTime);
            for (int i = 0; i < steps; i++)
                simulation.Step(StepTime);
        }

        // 줄 길이에 맞춘 목표 간격 (m): 간격 하한과, 점 수 상한으로 나눈 줄 길이 중 큰 쪽
        static float GetTargetSpacing(RigSimulation simulation, float length)
        {
            LinePointSettings settings = simulation.LinePoints;
            return Mathf.Max(settings.MinSpacing, length / (settings.MaxPointCount + 1f));
        }

        static void AssertFinite(RigSimulation simulation)
        {
            for (int i = 0; i < simulation.Bodies.Count; i++)
            {
                RigNode node = simulation.Bodies[i];
                Assert.IsTrue(node.Position.IsFinite(), $"{node.Name} 위치가 유한하지 않음: {node.Position}");
                Assert.IsTrue(node.Velocity.IsFinite(), $"{node.Name} 속도가 유한하지 않음: {node.Velocity}");
            }
            Assert.AreEqual(0, simulation.InvalidCount, "유한하지 않은 위치를 되돌린 횟수");
        }

        // 1. 가벼운 추를 매단 줄 (장력 약 0.02N): 목표 간격으로 점이 들어가고, 정지 장력은 추 무게 + 줄 무게
        [Test]
        public void HangingLine_InsertsPointsAndKeepsStaticTension()
        {
            const float mass = 0.002f;
            const float length = 1.2f;
            var simulation = CreateSimulation(true);
            RigSpan span = CreateHanging(simulation, mass, length, out RigNode weight);

            Run(simulation, 3f);

            AssertFinite(simulation);
            Assert.GreaterOrEqual(span.Points.Count, LinePointSettings.MinPointCount, "줄 점 수");
            Assert.AreEqual(simulation.Nodes.Count + span.Points.Count, simulation.Bodies.Count, "푸는 노드 = 장비 노드 + 줄 점");
            Assert.AreEqual(span.Points.Count + 1, simulation.Segments.Count, "푸는 구간 = 점 수 + 1");
            Assert.AreEqual(2, simulation.Nodes.Count, "바깥 노드 목록에는 줄 점이 없음");

            float spacing = GetTargetSpacing(simulation, length);
            Assert.AreEqual(Mathf.FloorToInt(length / spacing + 1e-4f) - 1, span.Points.Count, "점 수 = floor(줄 길이 / 목표 간격) − 1");
            for (int i = 0; i < simulation.Segments.Count; i++)
                Assert.GreaterOrEqual(simulation.Segments[i].RestLength, spacing - 1e-5f, $"조각 {i} 길이가 목표 간격 이상");

            Assert.AreEqual(length, span.RestLength, 1e-4f, "줄 길이 합");
            float expected = (mass + LinearDensity * length) * Gravity;
            Assert.AreEqual(expected, span.Tension, expected * 0.01f, "정지 장력 (N): 추 무게 + 줄 무게");
            Assert.Less(weight.Velocity.magnitude, 1e-3f, "정지 속도 (m/s)");
        }

        // 2. 무거운 추(1kg, 약 10N)를 달아도 점이 빠지지 않고, 평균 장력은 추 무게 + 줄 무게 (추가 늘어난 줄에 매달려 위아래로 흔들림)
        [Test]
        public void StrongPull_KeepsPoints()
        {
            const float length = 1.2f;
            const float mass = 1f;
            var simulation = CreateSimulation(true);
            RigSpan span = CreateHanging(simulation, 0.002f, length, out RigNode weight);
            Run(simulation, 1f);
            int count = span.Points.Count;
            Assume.That(count, Is.GreaterThanOrEqualTo(LinePointSettings.MinPointCount), "가벼운 추에서 점이 들어가 있어야 함");

            weight.SetMass(mass);
            Run(simulation, 2f);
            double sum = 0.0;
            int steps = Mathf.RoundToInt(2f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                simulation.Step(StepTime);
                sum += span.Tension;
                Assert.AreEqual(count, span.Points.Count, "줄 점 수 그대로");
            }

            AssertFinite(simulation);
            Assert.AreEqual(length, span.RestLength, 1e-4f, "줄 길이 합");
            float expected = (mass + LinearDensity * length) * Gravity;
            Assert.AreEqual(expected, (float)(sum / steps), expected * 0.02f, "평균 장력 (N): 추 무게 + 줄 무게");
        }

        // 3. 꺼져 있으면 점이 들어가지 않고, 켰다 끄면 다음 스텝에 모두 빠짐
        [Test]
        public void Disabled_NoPoints()
        {
            var simulation = CreateSimulation(false);
            RigSpan span = CreateHanging(simulation, 0.002f, 1.2f, out _);
            Run(simulation, 1f);
            Assert.IsFalse(span.HasPoints, "꺼져 있으면 점 없음");

            simulation.LinePoints.Enabled = true;
            Run(simulation, 0.5f);
            Assume.That(span.HasPoints, "켜면 점이 들어감");

            simulation.LinePoints.Enabled = false;
            simulation.Step(StepTime);
            Assert.IsFalse(span.HasPoints, "끄면 점이 빠짐");
            AssertFinite(simulation);
        }

        // 4. 늘어진 줄에서 팁을 흔들면 켰을 때만 파동이 반대쪽 끝에 힘으로 닿음
        // 공중에 두 끝(팁, 고정한 찌 자리)이 1m 떨어져 있고 줄 1.3m 가 처져 있음. 팁을 위아래로 흔들고 반대쪽 끝 조각의 장력 흔들림을 잼.
        [Test]
        public void SlackLineShake_ReachesFarEnd()
        {
            float off = MeasureFarEndVariation(false);
            float on = MeasureFarEndVariation(true);

            Assert.Greater(on, off * 2f, $"끝 장력의 흔들림 (N): 켬 {on:F5}, 끔 {off:F5}");
        }

        static float MeasureFarEndVariation(bool linePoints)
        {
            var simulation = CreateSimulation(linePoints);
            RigNode tip = simulation.AddNode("tip", 0.01f, Vector3.zero, true);
            RigNode end = simulation.AddNode("end", 0.01f, Vector3.right, true);
            RigSpan span = simulation.AddSpan(tip, end, 1.3f, LineStiffness, 1f);
            span.SetLineBody(LineDiameter, LineDensity);

            Run(simulation, 2f);    // 처진 모양으로 가라앉음

            double sum = 0.0;
            double square = 0.0;
            int count = 0;
            for (int i = 0; i < 100; i++)
            {
                float time = i * StepTime;
                simulation.SetKinematicTarget(tip, new Vector3(0f, 0.15f * Mathf.Sin(2f * Mathf.PI * 3f * time), 0f));
                simulation.Step(StepTime);

                var segments = simulation.Segments;
                double tension = segments[segments.Count - 1].Tension;
                sum += tension;
                square += tension * tension;
                count++;
            }

            AssertFinite(simulation);
            double mean = sum / count;
            return (float)Math.Sqrt(Math.Max(0.0, square / count - mean * mean));
        }

        // 5. 릴이 점들을 지나며 감으면 점이 합쳐지고, 줄 길이는 감은 만큼 줄어듦
        [Test]
        public void ReelWinding_MergesPoints()
        {
            const float length = 2f;
            var simulation = CreateSimulation(true);
            RigSpan span = CreateHanging(simulation, 0.002f, length, out _);
            ReelModel reel = simulation.AttachReel(span);
            reel.Mode = ReelMode.Locked;
            Run(simulation, 1f);
            int before = span.Points.Count;
            Assume.That(before, Is.GreaterThanOrEqualTo(LinePointSettings.MinPointCount), "감기 전 점");

            reel.SetRetrieveSpeed(0.5f);
            float retrieved = 0f;
            for (int i = 0; i < 100; i++)
            {
                simulation.Step(StepTime);
                retrieved += reel.RetrievedLength;
            }

            AssertFinite(simulation);
            Assert.AreEqual(1f, retrieved, 0.02f, "2초에 0.5 m/s 로 감은 길이 (m)");
            Assert.AreEqual(length - retrieved, span.RestLength, 1e-3f, "줄 길이 = 처음 − 감은 길이");
            Assert.Less(span.Points.Count, before, "점이 합쳐짐");
        }

        // 5-1. 팁을 세게 흔들어도(0.3m, 1.5Hz) 매달린 줄이 가짜로 늘어지지 않고, 최대 장력은 줄 한 구간과 같음
        // (조각이 7.5cm 이하면 반복 2번으로 다 풀리지 않아 줄이 늘어지고 장력이 튐: 0.012kg 에서 0.17N → 2.7N)
        [Test]
        public void HardSwing_NoFalseSlack([Values(0.012f, 0.1f)] float mass)
        {
            float off = MeasureSwing(false, mass, out int offSlack);
            float on = MeasureSwing(true, mass, out int onSlack);

            Assert.AreEqual(0, offSlack, "줄 한 구간이 늘어진 스텝 수");
            Assert.AreEqual(0, onSlack, "줄 점 구간이 늘어진 스텝 수");
            Assert.AreEqual(off, on, off * 0.1f, $"최대 장력 (N): 켬 {on:F3}, 끔 {off:F3}");
        }

        // 2.4m 줄에 mass 추를 매달고 팁을 옆으로 흔듦. 2 ~ 6초의 최대 장력과 펴지지 않은 스텝 수
        static float MeasureSwing(bool linePoints, float mass, out int slackSteps)
        {
            var simulation = CreateSimulation(linePoints);
            RigSpan span = CreateHanging(simulation, mass, 2.4f, out _);
            RigNode tip = simulation.Nodes[0];
            float peak = 0f;
            slackSteps = 0;
            int steps = Mathf.RoundToInt(6f / StepTime);
            for (int i = 0; i < steps; i++)
            {
                float time = (i + 1) * StepTime;
                simulation.SetKinematicTarget(tip, new Vector3(0.3f * Mathf.Sin(2f * Mathf.PI * 1.5f * time), 0f, 0f));
                simulation.Step(StepTime);
                if (time < 2f)
                    continue;
                peak = Mathf.Max(peak, span.Tension);
                for (int k = 0; k < simulation.Segments.Count; k++)
                {
                    if (simulation.Segments[k].IsTaut == false)
                    {
                        slackSteps++;
                        break;
                    }
                }
            }
            AssertFinite(simulation);
            if (linePoints)
                Assert.IsTrue(span.HasPoints, "줄 점이 들어가 있어야 함");
            return peak;
        }

        // 5-2. 줄을 20m 까지 풀었다 다시 감아도 점 수는 상한 안, 조각 길이는 고르고, 줄 길이 합이 맞음
        [Test]
        public void LongPayout_StaysEven()
        {
            const float start = 1f;
            const float far = 20f;
            var simulation = CreateSimulation(true);
            RigSpan span = CreateHanging(simulation, 0.012f, start, out _);
            ReelModel reel = simulation.AttachReel(span);
            reel.Mode = ReelMode.Locked;
            Run(simulation, 0.5f);

            // 풀기: 2 m/s
            float length = start;
            while (length < far)
            {
                length = Mathf.Min(far, length + 2f * StepTime);
                span.SetRestLength(length);
                simulation.Step(StepTime);
                Assert.LessOrEqual(span.Points.Count, simulation.LinePoints.MaxPointCount, "점 수 상한");
            }
            Run(simulation, 2f);
            AssertFinite(simulation);
            Assert.AreEqual(far, span.RestLength, 1e-3f, "푼 뒤 줄 길이 합");
            AssertEven(simulation, span, "푼 뒤");

            // 감기: 2 m/s 로 18m
            reel.SetRetrieveSpeed(2f);
            float retrieved = 0f;
            for (int i = 0; i < Mathf.RoundToInt(9f / StepTime); i++)
            {
                simulation.Step(StepTime);
                retrieved += reel.RetrievedLength;
            }
            reel.SetRetrieveSpeed(0f);
            Run(simulation, 2f);
            AssertFinite(simulation);
            Assert.AreEqual(far - retrieved, span.RestLength, 1e-3f, "감은 뒤 줄 길이 = 푼 길이 − 감은 길이");
            Assert.Greater(retrieved, 17f, "감은 길이 (m)");
            AssertEven(simulation, span, "감은 뒤");
        }

        // 점이 있고, 조각 길이가 목표 간격의 0.25 ~ 2 배 (팁 쪽 조각은 릴 합침 기준 0.5 배까지)
        static void AssertEven(RigSimulation simulation, RigSpan span, string label)
        {
            Assert.IsTrue(span.HasPoints, $"{label}: 줄 점이 있어야 함");
            float spacing = GetTargetSpacing(simulation, span.RestLength);
            var segments = simulation.Segments;
            for (int k = 0; k < segments.Count; k++)
            {
                float piece = segments[k].RestLength;
                Assert.LessOrEqual(piece, spacing * 2f + 1e-4f, $"{label}: 조각 {k} 길이 {piece:F3} m (목표 {spacing:F3})");
                Assert.GreaterOrEqual(piece, spacing * 0.25f, $"{label}: 조각 {k} 길이 {piece:F3} m (목표 {spacing:F3})");
            }
        }

        // 6. 줄 점이 있는 채비를 복제하면 원본과 같은 결과
        [Test]
        public void Clone_WithPoints_MatchesOriginal()
        {
            var simulation = CreateSimulation(true);
            CreateHanging(simulation, 0.002f, 1.2f, out RigNode weight);
            simulation.Step(StepTime);
            simulation.Teleport(weight, new Vector3(0.5f, -1f, 0f));   // 흔들리게
            Run(simulation, 1f);
            Assume.That(simulation.Spans[0].HasPoints, "점이 들어가 있어야 함");

            RigSimulation clone = simulation.Clone();
            Run(simulation, 1f);
            Run(clone, 1f);

            Assert.AreEqual(simulation.Bodies.Count, clone.Bodies.Count, "푸는 노드 수");
            for (int i = 0; i < simulation.Bodies.Count; i++)
                Assert.Less(Vector3.Distance(simulation.Bodies[i].Position, clone.Bodies[i].Position), 1e-6f, $"노드 {i} 위치");
            AssertFinite(clone);
        }

        // 8. 구조를 바꾸는 동작은 줄 점을 지우지 않음 (rig-physics 3.11). 순간 이동(Teleport)만 지움

        // 팁 → 찌(1.5m) → 봉돌(0.6m) 채비를 가라앉힘
        static RigSimulation CreateFloatRig(bool linePoints, out RigNode floatNode, out RigNode sinker)
        {
            var simulation = CreateSimulation(linePoints);
            RigNode tip = simulation.AddNode("tip", 0.01f, Vector3.zero, true);
            floatNode = simulation.AddNode("float", 0.004f, new Vector3(0.3f, -1.4f, 0f), false);
            sinker = simulation.AddNode("sinker", 0.012f, new Vector3(0.3f, -2f, 0f), false);
            simulation.AddSpan(tip, floatNode, 1.5f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            simulation.AddSpan(floatNode, sinker, 0.6f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
            Run(simulation, 2f);
            return simulation;
        }

        static float GetTotalLength(RigSimulation simulation)
        {
            float total = 0f;
            for (int i = 0; i < simulation.Spans.Count; i++)
                total += simulation.Spans[i].RestLength;
            return total;
        }

        static int GetPointTotal(RigSimulation simulation)
        {
            int total = 0;
            for (int i = 0; i < simulation.Spans.Count; i++)
                total += simulation.Spans[i].Points.Count;
            return total;
        }

        static Vector3[] GetBodyPositions(RigSimulation simulation)
        {
            var positions = new Vector3[simulation.Bodies.Count];
            for (int i = 0; i < positions.Length; i++)
                positions[i] = simulation.Bodies[i].Position;
            return positions;
        }

        static void AssertPiecesAboveMinimum(RigSimulation simulation, string label)
        {
            for (int k = 0; k < simulation.Segments.Count; k++)
                Assert.GreaterOrEqual(simulation.Segments[k].RestLength, RigSpan.MinLength - 1e-5f, $"{label}: 조각 {k} 길이");
        }

        // 8-1. 줄 점이 있는 구간에 손 노드를 넣으면: 몸체 위치 그대로, 점 수 합 그대로, 줄 길이 합 그대로
        [Test]
        public void HandInserted_SplitsPoints()
        {
            var simulation = CreateSimulation(true);
            RigSpan span = CreateHanging(simulation, 0.012f, 2f, out _);
            Run(simulation, 2f);
            Assume.That(span.Points.Count, Is.GreaterThanOrEqualTo(3), "넣기 전 점");

            Vector3[] before = GetBodyPositions(simulation);
            int points = GetPointTotal(simulation);
            float length = GetTotalLength(simulation);

            RigNode hand = simulation.InsertNode(span, "hand", 0.01f, 1.03f, true);

            Assert.IsNotNull(hand, "손 노드");
            Assert.AreEqual(2, simulation.Spans.Count, "구간 수");
            Assert.AreEqual(points, GetPointTotal(simulation), "점 수 합");
            Assert.IsTrue(simulation.Spans[0].HasPoints && simulation.Spans[1].HasPoints, "양쪽 구간 모두 점이 남음");
            Assert.AreEqual(length, GetTotalLength(simulation), 1e-4f, "줄 길이 합");
            Assert.AreEqual(1.03f, simulation.Spans[0].RestLength, 1e-4f, "위 구간 줄 길이");
            AssertPiecesAboveMinimum(simulation, "넣은 뒤");

            // 손 노드를 뺀 나머지 몸체는 제자리 (순서도 그대로)
            int j = 0;
            for (int i = 0; i < simulation.Bodies.Count; i++)
            {
                if (simulation.Bodies[i] == hand)
                    continue;
                Assert.Less(Vector3.Distance(before[j], simulation.Bodies[i].Position), 1e-6f, $"몸체 {i} 위치");
                j++;
            }
            Assert.AreEqual(before.Length, j, "손 노드 말고는 몸체가 그대로");

            Run(simulation, 1f);
            AssertFinite(simulation);
        }

        // 8-2. 줄 점이 있는 두 구간 사이 노드를 빼면: 그 자리에 줄 점이 생기고 몸체 위치 · 줄 길이 합이 그대로
        [Test]
        public void HandRemoved_KeepsShape()
        {
            var simulation = CreateSimulation(true);
            RigSpan span = CreateHanging(simulation, 0.012f, 2f, out _);
            Run(simulation, 1f);
            RigNode hand = simulation.InsertNode(span, "hand", 0.01f, 1f, true);
            simulation.SetKinematicTarget(hand, hand.Position + new Vector3(0.3f, 0.1f, 0f));
            Run(simulation, 1f);    // 손이 옮겨져 줄이 꺾임
            Assume.That(simulation.Spans[0].HasPoints && simulation.Spans[1].HasPoints, "양쪽 구간에 점");

            Vector3[] before = GetBodyPositions(simulation);
            Vector3 handPosition = hand.Position;
            int points = GetPointTotal(simulation);
            float length = GetTotalLength(simulation);

            Assert.IsTrue(simulation.RemoveNode(hand), "손 노드를 뺌");

            Assert.AreEqual(1, simulation.Spans.Count, "구간 수");
            Assert.AreEqual(points + 1, GetPointTotal(simulation), "손 자리에 줄 점 하나가 더해짐");
            Assert.AreEqual(length, GetTotalLength(simulation), 1e-4f, "줄 길이 합");
            Assert.AreEqual(before.Length, simulation.Bodies.Count, "몸체 수 (손 → 줄 점)");
            for (int i = 0; i < before.Length; i++)
                Assert.Less(Vector3.Distance(before[i], simulation.Bodies[i].Position), 1e-6f, $"몸체 {i} 위치");
            bool hasPointAtHand = false;
            for (int i = 0; i < simulation.Bodies.Count; i++)
                hasPointAtHand |= simulation.Bodies[i].IsLinePoint && Vector3.Distance(simulation.Bodies[i].Position, handPosition) < 1e-6f;
            Assert.IsTrue(hasPointAtHand, "손 자리에 줄 점");
            AssertPiecesAboveMinimum(simulation, "뺀 뒤");

            Run(simulation, 1f);
            AssertFinite(simulation);
        }

        // 8-3. 노드 옆 줄 길이를 여러 스텝 옮겨도 점이 남고, 조각은 하한 이상(노드가 점을 지나지 않음), 줄 길이 합 그대로
        [Test]
        public void ShiftLength_KeepsPoints()
        {
            var simulation = CreateFloatRig(true, out RigNode floatNode, out _);
            Assume.That(simulation.Spans[0].HasPoints && simulation.Spans[1].HasPoints, "양쪽 구간에 점");
            float length = GetTotalLength(simulation);

            // 찌를 봉돌 쪽으로 1m 옮기려 함 (찌 아래 0.6m 라 하한에서 멈춤), 다시 위로 1m
            for (int i = 0; i < 200; i++)
            {
                simulation.ShiftLength(floatNode, i < 100 ? 0.01f : -0.01f);
                simulation.Step(StepTime);
                Assert.AreEqual(length, GetTotalLength(simulation), 1e-3f, $"스텝 {i}: 줄 길이 합");
                AssertPiecesAboveMinimum(simulation, $"스텝 {i}");
                for (int s = 0; s < simulation.Spans.Count; s++)
                {
                    if (simulation.Spans[s].RestLength > 0.35f)
                        Assert.IsTrue(simulation.Spans[s].HasPoints, $"스텝 {i}: 구간 {s} ({simulation.Spans[s].RestLength:F2} m) 에 점이 남음");
                }
            }
            AssertFinite(simulation);
        }

        // 8-4. 팁 구간을 한 번에 크게 줄여도 점을 모두 지우지 않고 팁 쪽 점을 합침. 줄 길이가 맞음
        [Test]
        public void SetRestLength_ShrinkMergesInsteadOfClearing()
        {
            var simulation = CreateSimulation(true);
            RigSpan span = CreateHanging(simulation, 0.012f, 2f, out _);
            Run(simulation, 2f);
            int before = span.Points.Count;
            Assume.That(before, Is.GreaterThanOrEqualTo(5), "줄이기 전 점");

            span.SetRestLength(1.2f);

            Assert.IsTrue(span.HasPoints, "점이 남음");
            Assert.Less(span.Points.Count, before, "팁 쪽 점이 합쳐짐");
            Assert.AreEqual(1.2f, span.RestLength, 1e-4f, "줄 길이");
            simulation.Step(StepTime);  // 푸는 목록(Segments)은 스텝 시작에 다시 만듦
            Assert.IsTrue(span.HasPoints, "스텝 뒤 점");
            Assert.AreEqual(span.Points.Count + 1, simulation.Segments.Count, "조각 수 = 점 수 + 1");
            AssertPiecesAboveMinimum(simulation, "줄인 뒤");

            span.SetRestLength(1.5f);   // 늘리면 팁 쪽 조각만 늘어남
            Assert.AreEqual(1.5f, span.RestLength, 1e-4f, "늘린 줄 길이");

            Run(simulation, 1f);
            AssertFinite(simulation);
            Assert.IsTrue(span.HasPoints, "스텝 뒤에도 점");
        }

        // 8-5. 늘어난 줄을 풀면(RelaxStretch) 점은 그대로이고 다음 스텝 장력이 거의 0
        [Test]
        public void RelaxStretch_KeepsPointsAndRemovesTension()
        {
            var simulation = CreateSimulation(true);
            RigSpan span = CreateHanging(simulation, 0.012f, 2f, out RigNode weight);
            Run(simulation, 1f);
            weight.SetMass(1f);     // 약 10N 으로 줄이 늘어남
            Run(simulation, 2f);
            int points = span.Points.Count;
            Assume.That(points, Is.GreaterThanOrEqualTo(LinePointSettings.MinPointCount), "점");
            float stretched = span.Tension;
            Assume.That(stretched, Is.GreaterThan(5f), "늘어난 줄 장력 (N)");

            float added = simulation.RelaxStretch(simulation.Nodes[0]);
            Assert.Greater(added, 0f, "늘린 줄 길이 (m)");
            Assert.AreEqual(points, span.Points.Count, "점 수 그대로");

            simulation.Step(StepTime);
            Assert.AreEqual(points, span.Points.Count, "스텝 뒤 점 수 그대로");
            Assert.Less(span.Tension, stretched * 0.2f, $"다음 스텝 장력 (N): 풀기 전 {stretched:F2}");
            AssertFinite(simulation);
        }

        // 8-6. 피칭 → 오버헤드 전환 순서 (손 넣기 → 장비 미끄러짐 → 풀기 · 손 빼기 → 팁 구간 줄이기 → 줄 길이 옮기기)
        // 30cm 넘는 구간은 한 스텝도 점이 비지 않고, 장비 노드의 스텝당 최대 이동이 끈 상태와 비슷 (튐 없음)
        [Test]
        public void PitchToOverhead_NoClearing()
        {
            float off = RunPitchToOverhead(false, out _);
            float on = RunPitchToOverhead(true, out int emptySteps);

            Assert.AreEqual(0, emptySteps, "점이 빈 긴 구간이 있던 스텝 수");
            Assert.Less(on, off * 2f + 0.01f, $"장비 노드 스텝당 최대 이동 (m): 켬 {on:F4}, 끔 {off:F4}");
        }

        static float RunPitchToOverhead(bool linePoints, out int emptySteps)
        {
            var simulation = CreateFloatRig(linePoints, out RigNode floatNode, out RigNode sinker);
            RigNode tip = simulation.Nodes[0];
            float jump = 0f;
            int empty = 0;
            var previous = new Vector3[simulation.Nodes.Count + 1];

            void Step()
            {
                for (int i = 0; i < simulation.Nodes.Count; i++)
                    previous[i] = simulation.Nodes[i].Position;
                int count = simulation.Nodes.Count;
                simulation.Step(StepTime);
                if (count == simulation.Nodes.Count)
                {
                    for (int i = 0; i < count; i++)
                        jump = Mathf.Max(jump, Vector3.Distance(previous[i], simulation.Nodes[i].Position));
                }
                if (linePoints == false)
                    return;
                for (int s = 0; s < simulation.Spans.Count; s++)
                {
                    if (simulation.Spans[s].RestLength > 0.35f && simulation.Spans[s].HasPoints == false)
                    {
                        empty++;
                        break;
                    }
                }
            }

            // 피칭: 손이 찌 위 줄을 잡고 옆으로 끌어 옴, 봉돌이 손 쪽으로 미끄러짐
            RigNode hand = simulation.InsertNode(simulation.Spans[0], "hand", 0.01f, 1f, true);
            Assert.IsNotNull(hand, "손 노드");
            for (int i = 0; i < 25; i++)
            {
                simulation.SetKinematicTarget(hand, hand.Position + new Vector3(0.01f, 0.004f, 0f));
                simulation.SlideNode(floatNode, -0.008f);
                Step();
            }
            Run(simulation, 0.2f);

            // 오버헤드: 손을 놓음
            simulation.RelaxStretch(tip, hand);
            simulation.RemoveNode(hand);
            Step();

            // 팁 구간을 빨리 줄임 (스텝마다 3cm)
            for (int i = 0; i < 20; i++)
            {
                RigSpan tipSpan = simulation.Spans[0];
                tipSpan.SetRestLength(tipSpan.RestLength - 0.03f);
                Step();
            }

            // 장비가 원래 위치로 미끄러짐
            for (int i = 0; i < 25; i++)
            {
                simulation.ShiftLength(sinker, 0.008f);
                Step();
            }
            for (int i = 0; i < 50; i++)
                Step();

            AssertFinite(simulation);
            emptySteps = empty;
            return jump;
        }

        // 7. 사슬 구간의 3중 대각 풀이 = 밀집 풀이 (질량이 다른 노드 5개, 흔들리는 사슬)
        [Test]
        public void ChainSolver_MatchesDenseSolver()
        {
            RigSimulation chain = CreateChain();
            RigSimulation dense = chain.Clone();
            dense.UseChainSolver = false;

            Run(chain, 2f);
            Run(dense, 2f);

            AssertFinite(chain);
            AssertFinite(dense);
            for (int i = 0; i < chain.Nodes.Count; i++)
                Assert.Less(Vector3.Distance(chain.Nodes[i].Position, dense.Nodes[i].Position), 1e-6f, $"노드 {i} 위치");
            for (int i = 0; i < chain.Spans.Count; i++)
                Assert.AreEqual(dense.Spans[i].Tension, chain.Spans[i].Tension, 1e-5f, $"구간 {i} 장력");
        }

        static RigSimulation CreateChain()
        {
            float[] masses = { 0.012f, 0.002f, 0.0005f, 0.0001f };
            var simulation = CreateSimulation(false);
            RigNode upper = simulation.AddNode("tip", 0.01f, Vector3.zero, true);
            for (int i = 0; i < masses.Length; i++)
            {
                RigNode node = simulation.AddNode($"n{i}", masses[i], new Vector3(0.3f * (i + 1), -0.2f * (i + 1), 0f));
                simulation.AddSpan(upper, node, 0.35f, LineStiffness, 1f).SetLineBody(LineDiameter, LineDensity);
                upper = node;
            }
            return simulation;
        }
    }
}
