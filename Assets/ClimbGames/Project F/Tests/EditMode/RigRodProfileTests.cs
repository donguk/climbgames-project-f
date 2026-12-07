using System;
using NUnit.Framework;
using UnityEngine;

namespace ClimbGames.ProjectF.Tests
{
    // 로드 휨 정역학(RodProfile)과, 그 표를 쓰는 로드(RodModel) 검증
    public class RigRodProfileTests
    {
        private const float Gravity = 9.81f;
        private const float StepTime = 0.02f;           // FixedUpdate 50Hz
        private const float LineStiffness = 157f;       // 나일론 4kg 줄 (N)
        private const float LightForce = 0.02f * Gravity;   // 적정 채비 20g
        private const float PowerForce = 5f * Gravity;      // 파워 5kg

        // Rod_Model_Sample 의 마디 위치 (그립에서의 거리 m, 마지막은 팁)
        private static readonly float[] Offsets = { 0.165f, 0.430f, 0.664f, 0.869f, 1.050f, 1.209f, 1.349f, 1.472f, 1.581f, 1.676f, 1.760f };

        private static float RodLength => Offsets[Offsets.Length - 1];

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

        // 두 기준점(20g 에 로드 길이의 3%, 5kg 에 60%)으로 만든 표
        static RodProfile CreateProfile()
        {
            RodProfile profile = RodProfile.Create(Offsets, LightForce, RodLength * 0.03f, PowerForce, RodLength * 0.6f);
            Assert.IsNotNull(profile, "휨 표");
            return profile;
        }

        static RodSettings CreateSettings(RodProfile profile)
        {
            return new RodSettings
            {
                referenceForce = profile.PowerForce,
                referenceDeflection = profile.PowerDeflection,
                maxDeflection = profile.MaxDeflection,
                frequency = 3.2f,
                dampingRatio = 0.12f,
                airDrag = 3f,
                forceByDeflection = profile.ForceByDeflection,
                reachByAngle = profile.ReachByAngle,
                reachAngleRange = profile.MaxAngle,
            };
        }

        // 그립이 원점이고 위로 뻗은 로드 (중력 없음, 팁 노드는 앵커에서 시작)
        static RigSimulation CreateRod(RodSettings settings, out RigNode tip, out RodModel rod)
        {
            var simulation = new RigSimulation();
            Vector3 anchor = Vector3.up * RodLength;
            tip = simulation.AddNode("tip", 0.01f, anchor);
            rod = simulation.AttachRod(tip);
            Assert.IsTrue(rod.Configure(settings), "로드 값");
            Assert.IsTrue(rod.Teleport(Vector3.zero, Vector3.up, anchor), "로드 자세");
            return simulation;
        }

        // 1. 아주 작은 힘: 처짐 = 힘 × Σ(팔 길이² / 마디 강성)
        [Test]
        public void SmallForce_DeflectionMatchesLinearFormula()
        {
            const float force = 0.001f;
            RodProfile profile = RodProfile.CreateFromStiffness(Offsets, 800f, 0.001f, PowerForce);
            Assert.IsNotNull(profile, "휨 표");

            double compliance = 0.0;
            for (int i = 0; i < profile.JointCount; i++)
            {
                double arm = RodLength - Offsets[i];
                compliance += arm * arm / profile.GetJointStiffness(i);
            }

            double expected = force * compliance;
            Assert.AreEqual(expected, profile.GetDeflection(force), expected * 0.01, "처짐 (m)");
            Assert.AreEqual(1.0 / compliance, profile.InitialStiffness, 1.0 / compliance * 0.01, "처음 강성 (N/m)");
            Assert.AreEqual(800f, profile.GetJointStiffness(0), 0.01f, "손잡이 쪽 마디 강성");
            Assert.AreEqual(0.8f, profile.GetJointStiffness(profile.JointCount - 1), 0.001f, "팁 쪽 마디 강성");
        }

        // 2. 두 기준점을 지나는 강성을 구함: 두 하중의 처짐이 목표와 같고, 강성 비가 한계 안
        [Test]
        public void TwoPoints_BothDeflectionsMatch()
        {
            RodProfile profile = CreateProfile();
            float lightTarget = RodLength * 0.03f;
            float powerTarget = RodLength * 0.6f;

            Assert.IsTrue(profile.IsSolved, "두 기준점이 풀림");
            Assert.AreEqual(lightTarget, profile.GetDeflection(LightForce), lightTarget * 0.02f, "적정 채비 무게의 처짐 (m)");
            Assert.AreEqual(powerTarget, profile.GetDeflection(PowerForce), powerTarget * 0.02f, "파워 하중의 처짐 (m)");
            Assert.Greater(profile.StiffnessRatio, (float)RodProfile.MinStiffnessRatio, "강성 비 하한");
            Assert.Less(profile.StiffnessRatio, (float)RodProfile.MaxStiffnessRatio, "강성 비 상한");
            Assert.AreEqual(lightTarget, profile.LightDeflection, lightTarget * 0.02f, "기록된 가벼운 점 처짐 (m)");
            Assert.AreEqual(powerTarget, profile.PowerDeflection, powerTarget * 0.02f, "기록된 파워 점 처짐 (m)");
        }

        // 3. 함께 맞출 수 없는 두 점 (5kg 에 34.6cm 만 휘는 로드가 20g 에 5cm 휨): 가벼운 점만 맞추고 강성 비는 한계값, 값은 유한
        [Test]
        public void TwoPoints_Unreachable_ClampsRatioAndReports()
        {
            float lightTarget = RodLength * 0.03f;
            RodProfile profile = RodProfile.Create(Offsets, LightForce, lightTarget, PowerForce, 0.346f);

            Assert.IsNotNull(profile, "휨 표");
            Assert.IsFalse(profile.IsSolved, "풀리지 않음");
            Assert.AreEqual((float)RodProfile.MinStiffnessRatio, profile.StiffnessRatio, 1e-9f, "강성 비 = 하한");
            Assert.AreEqual(lightTarget, profile.GetDeflection(LightForce), lightTarget * 0.02f, "적정 채비 무게의 처짐 (m)");
            Assert.Greater(profile.PowerDeflection, 0.346f, "파워 하중의 처짐은 목표보다 큼 (m)");
            for (int i = 0; i < RodProfile.TableSize; i++)
            {
                Assert.IsTrue(float.IsFinite(profile.ForceByDeflection[i]), $"힘 표 {i}");
                Assert.IsTrue(float.IsFinite(profile.ReachByAngle[i]), $"거리 표 {i}");
            }
        }

        // 4. 하중이 커지면 처짐·스프링 힘·휨 각이 늘기만 하고, 휜 팁은 곧은 로드 길이보다 그립에 가까움. 가벼우면 팁 쪽이, 무거우면 허리가 휨.
        [Test]
        public void Tables_AreMonotonic_AndBendMovesTowardButt()
        {
            RodProfile profile = CreateProfile();

            float previous = 0f;
            for (int k = 1; k <= 60; k++)
            {
                float deflection = profile.GetDeflection(PowerForce * 3f * k / 60f);
                Assert.Greater(deflection, previous, $"처짐이 늘지 않음: {k}");
                previous = deflection;
            }

            Assert.AreEqual(0f, profile.ForceByDeflection[0], "힘 표 첫 값");
            var angles = new float[profile.JointCount];
            float previousTotal = 0f;
            for (int i = 1; i < RodProfile.TableSize; i++)
            {
                Assert.GreaterOrEqual(profile.ForceByDeflection[i], profile.ForceByDeflection[i - 1], $"힘 표가 줄어듦: {i}");
                Assert.Less(profile.ReachByAngle[i], RodLength, $"휜 팁이 곧은 로드 길이보다 멂: {i}");

                profile.GetBendAngles(profile.MaxAngle * i / (RodProfile.TableSize - 1), angles);
                float total = 0f;
                for (int j = 0; j < angles.Length; j++)
                    total += angles[j];
                Assert.Greater(total, previousTotal, $"총 휨 각이 늘지 않음: {i}");
                previousTotal = total;
            }
            Assert.AreEqual(RodLength, profile.ReachByAngle[0], 1e-4f, "휘지 않았을 때 그립 ~ 팁 거리 (m)");
            Assert.LessOrEqual(previousTotal, 90.01f, "총 휨 각은 90° 를 넘지 않음 (팁이 힘 방향을 넘어 돌지 않음)");

            // 가장 많이 휘는 마디: 가벼운 하중에서는 팁 쪽, 무거운 하중에서는 그보다 손잡이 쪽
            profile.GetBendAngles(profile.MaxAngle * 0.02f, angles);
            int lightPeak = Array.IndexOf(angles, Mathf.Max(angles));
            profile.GetBendAngles(profile.MaxAngle, angles);
            int heavyPeak = Array.IndexOf(angles, Mathf.Max(angles));
            Assert.Less(heavyPeak, lightPeak, $"가장 많이 휘는 마디 (가벼움 {lightPeak}, 무거움 {heavyPeak})");
        }

        // 5. 맞지 않는 값은 null
        [Test]
        public void InvalidInput_ReturnsNull()
        {
            Assert.IsNull(RodProfile.Create(null, LightForce, 0.05f, PowerForce, 1f), "마디 없음");
            Assert.IsNull(RodProfile.Create(new[] { 0.5f }, LightForce, 0.05f, PowerForce, 1f), "마디 하나");
            Assert.IsNull(RodProfile.Create(new[] { 0.5f, 0.4f, 1f }, LightForce, 0.05f, PowerForce, 1f), "줄어드는 마디 위치");
            Assert.IsNull(RodProfile.Create(Offsets, float.NaN, 0.05f, PowerForce, 1f), "NaN 힘");
            Assert.IsNull(RodProfile.Create(Offsets, LightForce, 0f, PowerForce, 1f), "처짐 0");
            Assert.IsNull(RodProfile.Create(Offsets, PowerForce, 0.05f, LightForce, 1f), "가벼운 힘이 더 큼");
            Assert.IsNull(RodProfile.Create(Offsets, LightForce, 100f, PowerForce, 200f), "닿을 수 없는 처짐");
            Assert.IsNull(RodProfile.CreateFromStiffness(Offsets, 0f, 0.001f, PowerForce), "강성 0");
        }

        // 6. 표를 쓴 로드: 팁 질량이 처음 강성과 진동수로 정해지고 (약 10g), 로드에 수직으로 당기면 정역학 계산과 같은 처짐
        [Test]
        public void RodModel_WithTable_DeflectionMatchesStatics([Values(0.1f, 1f, 11.8f, 49.05f)] float pull)
        {
            RodProfile profile = CreateProfile();
            RodSettings settings = CreateSettings(profile);
            RigSimulation simulation = CreateRod(settings, out _, out RodModel rod);
            simulation.AddForce(new PullForce("tip", Vector3.right * pull));

            Assert.IsTrue(rod.UsesTable, "힘 표를 씀");
            double omega = 2.0 * Math.PI * settings.frequency;
            Assert.AreEqual(profile.InitialStiffness, rod.InitialStiffness, profile.InitialStiffness * 0.03f, "처음 강성 (N/m)");
            Assert.AreEqual(profile.InitialStiffness / (omega * omega), rod.TipMass, rod.TipMass * 0.03, "팁 질량 (kg)");
            Assert.Less(rod.TipMass, 0.02f, "팁 질량 (kg)");

            Run(simulation, 8f);

            AssertFinite(simulation);
            float expected = profile.GetDeflection(pull);
            Assert.AreEqual(expected, rod.Deflection, expected * 0.03f, "처짐 (m)");
        }

        // 7. 가벼운 팁(약 10g)과 드랙: 로드를 거쳐 드랙보다 센 힘으로 당겨도 스텝 평균 장력 = 드랙 값이고 발산하지 않음
        [Test]
        public void RodModel_WithTable_DragHoldsTension()
        {
            const float drag = 15f;
            RodProfile profile = CreateProfile();
            RigSimulation simulation = CreateRod(CreateSettings(profile), out RigNode tip, out RodModel rod);
            simulation.AddForce(new PullForce("load", Vector3.right * 30f));
            RigNode load = simulation.AddNode("load", 2f, tip.Position + Vector3.right * 10f);
            RigSpan span = simulation.AddSpan(tip, load, 10f, LineStiffness, 1f);
            ReelModel reel = simulation.AttachReel(span);
            reel.Mode = ReelMode.Drag;
            reel.SetDrag(drag);

            Run(simulation, 2f);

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
            float expected = profile.GetDeflection(drag);
            Assert.AreEqual(expected, rod.Deflection, expected * 0.1f, "로드 처짐 (m)");
        }

        // 8. 표를 쓴 로드를 복제해도 같은 결과
        [Test]
        public void RodModel_WithTable_CloneIsDeterministic()
        {
            RodProfile profile = CreateProfile();
            RigSimulation simulation = CreateRod(CreateSettings(profile), out RigNode tip, out _);
            simulation.AddForce(new PullForce("tip", Vector3.right * 5f));
            Run(simulation, 0.3f);

            RigSimulation clone = simulation.Clone();
            Run(simulation, 0.5f);
            Run(clone, 0.5f);

            Assert.AreEqual(tip.Position, clone.Nodes[0].Position, "복제본의 팁 위치");
            Assert.IsTrue(clone.Rod.UsesTable, "복제본도 힘 표를 씀");
        }
    }
}
