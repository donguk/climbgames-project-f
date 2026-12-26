using NUnit.Framework;
using UnityEngine;

namespace ClimbGames.ProjectF.Tests
{
    // 장비 데이터(RigGearData)의 물리 값과, 장비를 하나씩 달고 떼는 RigTackle 검증 (GameObject 없이)
    public class RigTackleTests
    {
        private const float StepTime = 0.02f;           // FixedUpdate 50Hz
        private const float SlideSpeed = 2f;            // 장비가 줄을 따라 미끄러지는 속도 (m/s)
        private const float LineLength = 3.9f;          // 팁에서 줄 끝까지 줄 길이 (m)

        private static readonly Vector3 Gravity = new Vector3(0f, -9.81f, 0f);
        private static readonly Vector3 Grip = new Vector3(0f, 1.2f, 0f);
        private static readonly Vector3 Axis = new Vector3(0f, 0.5f, 0.8f).normalized;

        // Rod_Model_Sample 의 마디 위치 (그립에서의 거리 m, 마지막은 팁)
        private static readonly float[] Offsets = { 0.165f, 0.430f, 0.664f, 0.869f, 1.050f, 1.209f, 1.349f, 1.472f, 1.581f, 1.676f, 1.760f };

        // 채비 데이터 ---------------------------------------------------------

        static LineData CreateLine()
        {
            return new LineData { name = "나일론 4kg", material = FishingLineMaterial.Mono, breakKg = 4f, stretchPercent = 25f, diameterMm = 0.28f };
        }

        static LineData CreateLeader()
        {
            return new LineData { name = "플로로 2kg", material = FishingLineMaterial.Fluoro, breakKg = 2f, stretchPercent = 20f, diameterMm = 0.2f };
        }

        static RigItemData CreateSinker() => new RigItemData(RigItemKind.Sinker, "납 봉돌 2g", 2f, 0f, 11340f);
        static RigItemData CreateSwivel() => new RigItemData(RigItemKind.Swivel, "소형 도래", 0.3f, 3f, 8500f);
        static RigItemData CreateHook() => new RigItemData(RigItemKind.Hook, "바늘", 0.05f, 5f, 7850f);

        static RodSettings CreateRod()
        {
            RodProfile profile = new RodData().CreateProfile(Offsets);
            Assert.IsNotNull(profile, "휨 표");
            return profile.CreateSettings(3.2f, 0.12f, 3f);
        }

        // 로드와 줄만 단 맨줄
        static RigTackle CreateBare()
        {
            var tackle = new RigTackle();
            tackle.SetRod(CreateRod());
            tackle.SetLine(CreateLine());
            tackle.SetReel(new ReelData());
            return tackle;
        }

        // 도래 + 목줄 채비 장비를 닮
        static void AttachLeaderRig(RigTackle tackle)
        {
            Assert.IsNotNull(tackle.Attach(new BobberData(), 1.5f), "찌");
            Assert.IsNotNull(tackle.Attach(CreateSinker(), 0.6f), "봉돌");
            Assert.IsNotNull(tackle.Attach(CreateSwivel(), 0.5f), "도래");
            Assert.IsNotNull(tackle.Attach(CreateHook(), 0f), "바늘");
            tackle.SetLeader(CreateLeader());
        }

        static void Build(RigTackle tackle, float lineLength = LineLength)
        {
            var environment = new FlatEnvironment();
            environment.SetWater(0f);
            Vector3 anchor = Grip + Axis * Offsets[Offsets.Length - 1];
            Assert.IsTrue(tackle.Build(environment, Gravity, Grip, Axis, anchor, lineLength), "시뮬레이션 만들기");
        }

        static void Run(RigTackle tackle, float duration)
        {
            int steps = Mathf.RoundToInt(duration / StepTime);
            for (int i = 0; i < steps; i++)
            {
                tackle.Slide(SlideSpeed * StepTime, false);
                tackle.Simulation.Step(StepTime);
            }
        }

        static void AssertFinite(RigSimulation simulation)
        {
            for (int i = 0; i < simulation.Nodes.Count; i++)
                Assert.IsTrue(simulation.Nodes[i].Position.IsFinite(), $"{simulation.Nodes[i].Name} 위치가 유한하지 않음");
            Assert.AreEqual(0, simulation.InvalidCount, "유한하지 않은 위치를 되돌린 횟수");
        }

        static void AssertValue(float expected, float actual, string label)
        {
            Assert.AreEqual(expected, actual, Mathf.Abs(expected) * 1e-5f, label);
        }

        // 데이터 → 물리 값 (옮기기 전 FishingGear 가 내던 값) ------------------

        [Test]
        public void LineData_MatchesOldGearValues()
        {
            LineData line = CreateLine();
            AssertValue(39.2400017f, line.BreakForce, "원줄 강도");
            AssertValue(156.960007f, line.Stiffness, "원줄 강성");
            AssertValue(0.000280000007f, line.Diameter, "원줄 굵기");
            AssertValue(1140f, line.MaterialDensity, "원줄 밀도");

            LineData leader = CreateLeader();
            AssertValue(19.6200008f, leader.BreakForce, "목줄 강도");
            AssertValue(98.1000061f, leader.Stiffness, "목줄 강성");
            AssertValue(0.000200000009f, leader.Diameter, "목줄 굵기");
            AssertValue(1780f, leader.MaterialDensity, "목줄 밀도");

            var reel = new ReelData();
            AssertValue(1.20000005f, reel.GetDefaultDragKg(line), "기본 드랙");
            AssertValue(5f, reel.GetDefaultDragKg(null), "줄이 없을 때 기본 드랙");

            var rod = new RodData();
            AssertValue(49.0500031f, rod.PowerForce, "로드 파워");
            AssertValue(0.196200013f, rod.LightForce, "로드 적정 채비");
        }

        [Test]
        public void ItemData_MatchesOldGearValues()
        {
            void check(RigItemData data, float mass, float diameter, float volume)
            {
                AssertValue(mass, data.Mass, data.name + " 질량");
                AssertValue(diameter, data.Shape.Diameter, data.name + " 지름");
                AssertValue(volume, data.Shape.Volume, data.name + " 부피");
                AssertValue(0.5f, data.Material.GroundFriction, data.name + " 마찰");
            }

            check(CreateSinker(), 0.00200000009f, 0.00695781223f, 1.76366854E-07f);
            check(CreateSwivel(), 0.000300000014f, 0.00300000003f, 3.52941179E-08f);
            check(CreateHook(), 5.00000024E-05f, 0.00500000035f, 6.36942721E-09f);
            check(new BobberMountData(), 0.000100000005f, 0.00200000009f, 8.33333402E-08f);
            check(new BobberMountData("스냅 도래", 0.15f, 3f, 7850f), 0.000150000007f, 0.00300000003f, 1.91082812E-08f);

            Assert.AreEqual(0f, new BobberMountData().LinkLength, "기본은 찌를 바로 묾");

            var bobber = new BobberData();
            AssertValue(0.000200000009f, bobber.BendStiffness, "굽힘 강성");
            AssertValue(0.00100000005f, bobber.BendDamping, "굽힘 감쇠");
            AssertValue(0.00800000038f, bobber.Mass, "찌 질량");
            AssertValue(0.145000011f, bobber.CenterOfMass, "찌 무게중심");
            AssertValue(0.238000005f, bobber.Shape.Length, "찌 길이");
            AssertValue(0.0380000025f, bobber.Shape.Diameter, "찌 지름");
            AssertValue(2.00000013E-05f, bobber.Shape.Volume, "찌 부피");
            AssertValue(0.116000004f, bobber.Shape.BodyStart, "찌 몸통 시작");
            AssertValue(0.0590000041f, bobber.Shape.BodyLength, "찌 몸통 길이");
        }

        [Test]
        public void GearData_BadValuesStayFinite()
        {
            foreach (float value in new[] { float.NaN, float.PositiveInfinity, float.NegativeInfinity, -1f, 0f, 1e30f })
            {
                var line = new LineData { breakKg = value, stretchPercent = value, diameterMm = value, breakTime = value };
                Assert.IsTrue(MathUtility.IsPositive(line.Stiffness) && MathUtility.IsPositive(line.Diameter) && MathUtility.IsPositive(line.BreakTime), $"줄 {value}");

                var item = new RigItemData(RigItemKind.Sinker, "", value, value, value);
                Assert.IsTrue(MathUtility.IsPositive(item.Mass) && MathUtility.IsPositive(item.Shape.Volume) && MathUtility.IsPositive(item.Shape.Diameter), $"장비 {value}");

                var bobber = new BobberData { massG = value, buoyancyG = value, lengthMm = value, bodyStartMm = value, heightMm = value, diameterMm = value, centerOfMassMm = value, surfaceDamping = value, bendStiffness = value, bendDamping = value };
                RigShape shape = bobber.Shape;
                Assert.IsTrue(MathUtility.IsPositive(bobber.Mass) && MathUtility.IsPositive(shape.Volume) && bobber.CenterOfMass <= shape.Length, $"찌 {value}");
                Assert.IsTrue(shape.BodyStart >= 0f && shape.BodyStart + shape.BodyLength <= shape.Length + 1e-6f, $"찌 몸통 {value}");
            }
        }

        // 달고 떼기 -----------------------------------------------------------

        [Test]
        public void BareLine_HangsStill()
        {
            RigTackle tackle = CreateBare();
            Build(tackle);
            Run(tackle, 15f);
            AssertFinite(tackle.Simulation);

            // 2 초 동안의 떨림: 앞뒤 스텝 위치의 가운데에서 벗어난 거리
            RigNode end = tackle.EndNode;
            Vector3 older = end.Position;
            tackle.Simulation.Step(StepTime);
            Vector3 last = end.Position;
            float peak = 0f;
            for (int i = 0; i < 100; i++)
            {
                tackle.Simulation.Step(StepTime);
                peak = Mathf.Max(peak, (last - (older + end.Position) * 0.5f).magnitude);
                older = last;
                last = end.Position;
            }
            Debug.Log($"[RigTackle] 맨줄 끝 떨림 최대 {peak * 1000f:F5} mm, 속력 {end.Velocity.magnitude:F5} m/s");
            Assert.Less(peak, 0.0001f, "맨줄 끝 떨림 (m)");
            AssertFinite(tackle.Simulation);
        }

        [Test]
        public void AttachOneByOne_MatchesBuiltAtOnce()
        {
            RigTackle atOnce = CreateBare();
            AttachLeaderRig(atOnce);
            Build(atOnce);

            RigTackle oneByOne = CreateBare();
            Build(oneByOne);
            Run(oneByOne, 1f);
            oneByOne.Attach(CreateHook(), 0f);
            Run(oneByOne, 1f);
            oneByOne.Attach(CreateSinker(), 0.6f);
            Run(oneByOne, 1f);
            oneByOne.Attach(new BobberData(), 1.5f);
            Run(oneByOne, 1f);
            oneByOne.Attach(CreateSwivel(), 0.5f);
            oneByOne.SetLeader(CreateLeader());

            Run(atOnce, 40f);
            Run(oneByOne, 40f);
            AssertFinite(atOnce.Simulation);
            AssertFinite(oneByOne.Simulation);
            AssertSameState(atOnce.Simulation, oneByOne.Simulation);
        }

        // 같은 노드 · 구간 구성이고, 가라앉은 뒤 높이와 장력이 같음
        static void AssertSameState(RigSimulation expected, RigSimulation actual)
        {
            Assert.AreEqual(expected.Nodes.Count, actual.Nodes.Count, "노드 수");
            for (int i = 0; i < expected.Nodes.Count; i++)
            {
                RigNode a = expected.Nodes[i];
                RigNode b = actual.Nodes[i];
                Debug.Log($"[RigTackle] {a.Name}: 높이 {a.Position.y:F4} / {b.Position.y:F4}");
                Assert.AreEqual(a.Name, b.Name, "노드 순서");
                Assert.AreEqual(a.Mass, b.Mass, a.Mass * 1e-5f, a.Name + " 질량");
                Assert.AreEqual(a.Position.y, b.Position.y, 0.01f, a.Name + " 높이");
            }
            for (int i = 0; i < expected.Spans.Count; i++)
            {
                RigSpan a = expected.Spans[i];
                RigSpan b = actual.Spans[i];
                Debug.Log($"[RigTackle] 구간 {i}: 줄 {a.RestLength:F4} / {b.RestLength:F4}, 장력 {a.Tension:F5} / {b.Tension:F5}");
                Assert.AreEqual(a.RestLength, b.RestLength, 0.001f, $"구간 {i} 줄 길이");
                Assert.AreEqual(a.Stiffness, b.Stiffness, 0.001f, $"구간 {i} 강성");
                Assert.AreEqual(a.LineDiameter, b.LineDiameter, 1e-7f, $"구간 {i} 굵기");
                Assert.AreEqual(a.Tension, b.Tension, 0.001f, $"구간 {i} 장력");
            }
        }

        [Test]
        public void AttachDetachRepeatedly_KeepsLineLengthAndStaysFinite()
        {
            RigTackle tackle = CreateBare();
            Build(tackle);
            float length = tackle.Simulation.TotalLength;
            float tensionPeak = 0f;

            for (int round = 0; round < 15; round++)
            {
                RigAttachment hook = tackle.Attach(CreateHook(), 0f);
                Run(tackle, 0.1f);
                RigAttachment sinker = tackle.Attach(CreateSinker(), 0.3f + round * 0.05f);
                Run(tackle, 0.1f);
                RigAttachment second = tackle.Attach(CreateSinker(), 0.3f + round * 0.05f);
                RigAttachment bobber = tackle.Attach(new BobberData(), 1.5f);
                Assert.IsTrue(hook != null && sinker != null && second != null && bobber != null, $"{round} 번째 달기");
                for (int i = 0; i < 25; i++)
                {
                    Run(tackle, StepTime);
                    for (int k = 0; k < tackle.Simulation.Spans.Count; k++)
                        tensionPeak = Mathf.Max(tensionPeak, tackle.Simulation.Spans[k].TensionPeak);
                }

                Assert.IsTrue(tackle.Detach(sinker));
                Run(tackle, 0.1f);
                Assert.IsTrue(tackle.Detach(bobber));
                Assert.AreEqual(0, tackle.Simulation.HingedBodies.Count, "찌를 떼면 몸체도 없어짐");
                Assert.IsTrue(tackle.Detach(hook));
                Run(tackle, 0.1f);
                Assert.IsTrue(tackle.Detach(second));
                Run(tackle, 0.1f);

                Assert.AreEqual(2, tackle.Simulation.Nodes.Count, "맨줄 노드 수");
                Assert.AreEqual(length, tackle.Simulation.TotalLength, 0.001f, $"{round} 번째 줄 길이 합");
                AssertFinite(tackle.Simulation);
            }
            Debug.Log($"[RigTackle] 장력 최대 {tensionPeak:F3} N");
            Assert.Less(tensionPeak, 10f, "달고 떼는 동안의 장력 최대 (N)");
        }

        [Test]
        public void Leader_UsedOnlyBelowLowestSwivel()
        {
            RigTackle tackle = CreateBare();
            Build(tackle);
            AttachLeaderRig(tackle);
            Run(tackle, 1f);

            float main = CreateLine().Stiffness;
            float leader = CreateLeader().Stiffness;
            void check(params float[] expected)
            {
                var spans = tackle.Simulation.Spans;
                Assert.AreEqual(expected.Length, spans.Count, "구간 수");
                for (int i = 0; i < spans.Count; i++)
                    Assert.AreEqual(expected[i], spans[i].Stiffness, 0.001f, $"구간 {i} 강성");
                var segments = tackle.Simulation.Segments;
                int leaderSegments = 0;
                for (int i = 0; i < segments.Count; i++)
                    leaderSegments += Mathf.Abs(segments[i].Stiffness - leader) < 0.001f ? 1 : 0;
                Assert.AreEqual(System.Array.IndexOf(expected, leader) >= 0, leaderSegments > 0, "목줄 조각이 있는지");
            }

            check(main, main, main, leader);

            RigAttachment swivel = tackle.Find(RigItemKind.Swivel);
            Assert.IsTrue(tackle.Detach(swivel));
            check(main, main, main);

            tackle.Attach(CreateSwivel(), 0.5f);
            check(main, main, main, leader);
            tackle.SetLeader(null);
            check(main, main, main, main);
        }

        [Test]
        public void Bobber_AttachesNodeAndBodyTogether()
        {
            RigTackle tackle = CreateBare();
            Build(tackle);
            tackle.Attach(CreateHook(), 0f);
            var data = new BobberData();
            Assert.IsNull(tackle.Attach(data.mount, 1.5f), "줄에 다는 부분만은 달 수 없음");
            Assert.IsNull(tackle.Attach(new BobberData { mount = null }, 1.5f), "줄에 다는 부분이 없는 찌");
            Assert.AreEqual(2, tackle.Simulation.Nodes.Count);

            RigAttachment bobber = tackle.Attach(data, 1.5f);
            Assert.IsNotNull(bobber);
            Assert.AreEqual(3, tackle.Simulation.Nodes.Count);
            Assert.AreSame(bobber.HingedBody, tackle.Simulation.GetHingedBody(bobber.Node));
            Assert.AreEqual(data.mount.Mass, bobber.Node.Mass, 1e-9f, "노드는 줄에 다는 부분의 질량");
            data.mount.linkLengthMm = 50f;
            Assert.AreEqual(0f, bobber.LinkLength, "값을 복사해서 가짐");
            Run(tackle, 1f);

            Assert.IsTrue(tackle.Detach(bobber));
            Assert.IsNull(bobber.HingedBody);
            Assert.AreEqual(2, tackle.Simulation.Nodes.Count);
            Assert.AreEqual(0, tackle.Simulation.HingedBodies.Count);
            Assert.IsFalse(tackle.Detach(bobber), "이미 뗀 장비");
            Run(tackle, 1f);
            AssertFinite(tackle.Simulation);
        }

        [Test]
        public void Frame_RemoveKeepsPartsAndRebuilds()
        {
            RigTackle tackle = CreateBare();
            AttachLeaderRig(tackle);
            Build(tackle);
            Run(tackle, 1f);

            tackle.RemoveRod();
            Assert.IsNull(tackle.Simulation, "로드를 떼면 물리가 사라짐");
            Assert.AreEqual(3, tackle.Attachments.Count, "장비는 남음");
            Assert.IsNull(tackle.Hook.Node);

            // 물리가 없는 동안 떼고 달기
            Assert.IsTrue(tackle.Detach(tackle.Find(RigItemKind.Sinker)));
            Assert.IsNotNull(tackle.Attach(CreateSinker(), 0.8f));
            tackle.SetRod(CreateRod());
            Build(tackle);
            Run(tackle, 1f);
            Assert.AreEqual(5, tackle.Simulation.Nodes.Count);
            Assert.AreEqual(0.8f, tackle.GetCurrentDistance(tackle.Find(RigItemKind.Sinker)), 0.001f);
            AssertFinite(tackle.Simulation);

            tackle.RemoveLine();
            Assert.IsNull(tackle.Simulation, "줄을 떼면 물리가 사라짐");
            Assert.IsFalse(tackle.Build(null, Gravity, Grip, Axis, Grip + Axis, 2f), "줄 없이는 만들 수 없음");
        }

        [Test]
        public void Reel_RemovedLocksLine()
        {
            RigTackle tackle = CreateBare();
            tackle.Attach(CreateHook(), 0f);
            Build(tackle);
            ReelModel reel = tackle.Simulation.Reel;
            reel.Mode = ReelMode.Drag;
            reel.SetDrag(0.0001f);
            reel.SetRetrieveSpeed(1f);

            tackle.RemoveReel();
            float length = tackle.Simulation.TotalLength;
            Run(tackle, 1f);
            Assert.AreEqual(length, tackle.Simulation.TotalLength, 1e-4f, "릴이 없으면 줄 길이가 그대로");
        }

        [Test]
        public void Distance_StaysBetweenNeighbors()
        {
            RigTackle tackle = CreateBare();
            AttachLeaderRig(tackle);
            Build(tackle);

            RigAttachment bobber = tackle.Find(RigItemKind.Bobber);
            RigAttachment sinker = tackle.Find(RigItemKind.Sinker);
            Assert.IsTrue(tackle.SetDistance(bobber, 0.1f), "찌");
            Assert.AreEqual(0.6f + RigSpan.MinLength, bobber.Distance, 1e-5f, "봉돌을 넘지 않음");
            Assert.IsTrue(tackle.SetDistance(sinker, 5f));
            Assert.Less(sinker.Distance, bobber.Distance);
            Assert.IsFalse(tackle.SetDistance(tackle.Hook, 1f), "바늘은 옮길 수 없음");
            Assert.IsFalse(tackle.SetDistance(sinker, float.NaN));

            tackle.SetDistance(bobber, 1.2f);
            Run(tackle, 2f);
            Assert.AreEqual(1.2f, tackle.GetCurrentDistance(bobber), 0.001f, "목표 자리까지 미끄러짐");
        }

        // 모으기: 채비가 모으는 길이보다 길 때만, 가장 먼 고정 장비가 그 길이에 오도록 같은 비율로 줄임
        [Test]
        public void Gather_ShrinksOnlyLongRig([Values(0.5f, 1f, 1.5f, 4f)] float farthest)
        {
            RigTackle tackle = CreateBare();
            tackle.Attach(CreateHook(), 0f);
            RigAttachment bobber = tackle.Attach(new BobberData(), farthest);
            RigAttachment sinker = tackle.Attach(CreateSinker(), 0.3f);
            RigAttachment stopper = tackle.Attach(new RigItemData { kind = RigItemKind.Stopper }, 8f);
            Assert.IsNotNull(stopper);

            tackle.SetGather(1f);
            float ratio = 1f / System.Math.Max(1f, farthest);
            Assert.AreEqual(farthest * ratio, tackle.GetWantedDistance(bobber), 1e-5f);
            Assert.AreEqual(0.3f * ratio, tackle.GetWantedDistance(sinker), 1e-5f);
            tackle.SetGather(0f);
            Assert.AreEqual(farthest, tackle.GetWantedDistance(bobber), 1e-6f);
            Assert.AreEqual(0.3f, tackle.GetWantedDistance(sinker), 1e-6f);
        }

        // 긴 채비를 모아도 바늘 바로 위 줄은 손을 넣을 만큼 남음 (오버헤드 대기에서 피칭으로 바꿀 수 있게)
        [Test]
        public void Gather_LeavesRoomForHand([Values(0.05f, 0.1f)] float lowest, [Values(2f, 4f)] float farthest)
        {
            RigTackle tackle = CreateBare();
            Build(tackle, farthest + 0.25f);
            tackle.Attach(CreateHook(), 0f);
            tackle.Attach(new RigItemData(RigItemKind.Sinker, "가벼운 봉돌", 0.1f, 2f, 1200f), farthest);
            tackle.Attach(CreateSinker(), lowest + 0.02f);
            RigAttachment swivel = tackle.Attach(CreateSwivel(), lowest);
            tackle.SetGather(1.5f);
            for (int i = 0; i < 180; i++)
            {
                tackle.Slide(SlideSpeed * StepTime, false);
                tackle.Simulation.Step(StepTime);
            }

            Assert.AreEqual(0.05f, tackle.GetCurrentDistance(swivel), 0.026f);
            Assert.GreaterOrEqual(tackle.GetCurrentDistance(swivel), 0.0499f);
            RigSimulation simulation = tackle.Simulation;
            RigSpan last = simulation.Spans[simulation.Spans.Count - 1];
            Assert.IsNotNull(simulation.InsertNode(last, "Hand", 0.001f, last.RestLength - 0.05f, true), "손 노드");
            AssertFinite(simulation);
        }

        [Test]
        public void Hand_NewItemsGoAboveHand()
        {
            RigTackle tackle = CreateBare();
            Build(tackle, 1.65f);
            tackle.Attach(CreateHook(), 0f);
            Run(tackle, 1f);

            // 바늘에서 5cm 자리를 손이 잡고, 장비는 1m 안으로 모음 (피칭 대기)
            RigSimulation simulation = tackle.Simulation;
            RigSpan last = simulation.Spans[simulation.Spans.Count - 1];
            RigNode hand = simulation.InsertNode(last, "Hand", 0.001f, last.RestLength - 0.05f, true);
            tackle.SetGather(1f);
            float length = simulation.TotalLength;

            RigAttachment bobber = tackle.Attach(new BobberData(), 1.5f);
            RigAttachment sinker = tackle.Attach(CreateSinker(), 0.3f);
            RigAttachment low = tackle.Attach(CreateSwivel(), 0.05f);

            for (int i = 0; i < 100; i++)
            {
                tackle.Slide(SlideSpeed * StepTime, true);
                simulation.Step(StepTime);
            }

            int handIndex = IndexOf(simulation, hand);
            Assert.AreEqual(simulation.Nodes.Count - 2, handIndex, "손 아래는 바늘뿐");
            Assert.AreEqual(1, IndexOf(simulation, bobber.Node));
            Assert.AreEqual(2, IndexOf(simulation, sinker.Node));
            Assert.AreEqual(3, IndexOf(simulation, low.Node));
            Assert.AreEqual(1f, tackle.GetCurrentDistance(bobber), 0.001f, "모은 자리");
            Assert.AreEqual(0.2f, tackle.GetCurrentDistance(sinker), 0.001f, "모은 자리");
            Assert.AreEqual(length, simulation.TotalLength, 0.001f, "줄 길이 합");
            AssertFinite(simulation);

            Assert.IsTrue(tackle.Detach(sinker));
            Assert.IsTrue(tackle.Detach(bobber));
            Run(tackle, 1f);
            Assert.AreEqual(length, simulation.TotalLength, 0.001f, "뗀 뒤 줄 길이 합");
            AssertFinite(simulation);
        }

        static int IndexOf(RigSimulation simulation, RigNode node)
        {
            for (int i = 0; i < simulation.Nodes.Count; i++)
            {
                if (simulation.Nodes[i] == node)
                    return i;
            }
            return -1;
        }

        [Test]
        public void Load_SurvivesHookChange()
        {
            RigTackle tackle = CreateBare();
            Build(tackle);
            RigShape fishShape = RigShape.Point(0.1f, 0.001f, 0.1f);
            Assert.IsFalse(tackle.SetLoad(1f, fishShape, default), "바늘이 없으면 물고기를 걸 수 없음");

            RigItemData data = CreateHook();
            RigAttachment hook = tackle.Attach(data, 0f);
            Assert.IsTrue(tackle.SetLoad(1f, fishShape, default));
            Assert.AreEqual(1.00005f, tackle.EndNode.Mass, 1e-5f);

            data.massG = 10f;
            Assert.AreEqual(1.00005f, tackle.EndNode.Mass, 1e-5f, "데이터는 복사본이라 SetData 전에는 그대로");
            Assert.IsTrue(tackle.SetData(hook, data));
            Assert.AreEqual(1.01f, tackle.EndNode.Mass, 1e-5f, "바늘 + 물고기");
            Assert.AreEqual(0.1f, tackle.EndNode.Shape.Diameter, 1e-6f, "모양은 물고기 것");
            Assert.IsFalse(tackle.Detach(hook), "물고기가 걸린 바늘은 뗄 수 없음");

            tackle.ClearLoad();
            Assert.AreEqual(0.01f, tackle.EndNode.Mass, 1e-6f, "새 바늘 값");
            Assert.AreEqual(0.005f, tackle.EndNode.Shape.Diameter, 1e-6f);

            Assert.IsTrue(tackle.Detach(hook));
            Assert.AreEqual(RigTackle.BareEndMass, tackle.EndNode.Mass, 1e-8f, "맨줄 끝");
        }

        // 고무 막대찌 (게임의 값: 찌고무 가운데에서 10mm 위가 꼬리): 꼬리 튜브의 굽힘 강성이 비스듬한 줄 쪽으로 당겨도 물 위에 섬
        [Test]
        public void RubberFloat_StandsOnWater()
        {
            RigTackle tackle = CreateBare();
            var data = new BobberData { bendStiffness = 0.5f, bendDamping = 0.5f, mount = new BobberMountData("찌고무", 0.2f, 4f, 1200f, 10f) };
            data.SetModelShape(0.283f, 0.075f, 0.095f, 0.02f, 0.108f);
            RigAttachment bobber = tackle.Attach(data, 1.5f);
            tackle.Attach(CreateSinker(), 0.3f);
            tackle.Attach(CreateHook(), 0f);
            Build(tackle, 5f);
            Run(tackle, 15f);

            float tilt = Vector3.Angle(bobber.HingedBody.Direction, Vector3.up);
            Debug.Log($"[RigTackle] 고무 막대찌 기울기 {tilt:F2}°, 꼬리 {bobber.Node.Position.y:F3} m");
            Assert.AreEqual(0, tackle.Simulation.InvalidCount);
            Assert.IsTrue(bobber.HingedBody.IsInWater, "물에 뜸");
            Assert.Less(tilt, 6f, "물 위에 섬");
            Assert.AreEqual(-0.12f, bobber.Node.Position.y, 0.015f, "꼬리는 몸통 아래 막대 + 잠긴 몸통만큼 물속");
        }

        [Test]
        public void SetData_ChangesPhysicsInPlace()
        {
            RigTackle tackle = CreateBare();
            AttachLeaderRig(tackle);
            Build(tackle);
            Run(tackle, 10f);

            RigAttachment bobber = tackle.Find(RigItemKind.Bobber);
            RigHingedBody body = bobber.HingedBody;
            Vector3 tail = body.Tail;
            Vector3 axis = body.Direction;
            BobberData createBobber(float linkMm)
            {
                return new BobberData { massG = 12f, centerOfMassMm = 100f, lengthMm = 300f, bendStiffness = 5f, mount = new BobberMountData { linkLengthMm = linkMm } };
            }
            Assert.IsTrue(tackle.SetData(bobber, createBobber(0f)));
            Assert.AreSame(body, bobber.HingedBody);
            Assert.Less(Vector3.Distance(tail, body.Tail), 1e-5f, "꼬리 자리는 그대로");
            Assert.Less(Vector3.Distance(axis, body.Direction), 1e-6f, "축은 그대로");
            Assert.AreEqual(0.012f, body.Mass, 1e-6f);

            Assert.AreEqual(0.005f, body.BendStiffness, 1e-6f, "굽힘 강성은 찌 값");

            // 찌홀더로 바꾸면 스냅 길이만큼 막대가 아래로 이어짐: 몸통 · 무게중심이 줄에서 그만큼 멀어짐. 굽힘 값은 그대로
            Assert.IsTrue(tackle.SetData(bobber, createBobber(20f)));
            Assert.AreSame(body, bobber.HingedBody);
            Assert.AreEqual(0.32f, body.Shape.Length, 1e-5f, "길이");
            Assert.AreEqual(0.136f, body.Shape.BodyStart, 1e-5f, "몸통 시작");
            Assert.AreEqual(0.059f, body.Shape.BodyLength, 1e-5f, "몸통 길이는 그대로");
            Assert.AreEqual(0.12f, body.CenterOfMass, 1e-5f, "무게중심");
            Assert.AreEqual(0.005f, body.BendStiffness, 1e-6f, "굽힘 강성은 고리까지 거리와 상관없음");
            Assert.IsTrue(tackle.SetData(bobber, createBobber(0f)));
            Assert.AreEqual(0.3f, body.Shape.Length, 1e-5f, "찌고무로 되돌리면 찌 길이");
            Assert.IsFalse(tackle.SetData(bobber, new BobberMountData()), "종류가 다른 데이터");

            // 봉돌을 무겁게: 봉돌 위 구간 장력이 그만큼 늘어남
            RigAttachment sinker = tackle.Find(RigItemKind.Sinker);
            float before = tackle.Simulation.Spans[1].Tension;
            RigItemData heavy = CreateSinker();
            heavy.massG = 4f;
            Assert.IsTrue(tackle.SetData(sinker, heavy));
            Run(tackle, 20f);
            float added = tackle.Simulation.Spans[1].Tension - before;
            float weight = 0.002f * 9.81f * (1f - 1000f / 11340f);      // 2g 만큼의 물속 무게 (N)
            Debug.Log($"[RigTackle] 늘어난 장력 {added:F4} N, 물속 무게 {weight:F4} N");
            Assert.AreEqual(weight, added, weight * 0.1f);
            AssertFinite(tackle.Simulation);
        }

        [Test]
        public void SetRodAndLine_ChangeRunningSimulation()
        {
            RigTackle tackle = CreateBare();
            AttachLeaderRig(tackle);
            Build(tackle);
            Run(tackle, 1f);

            float stiffness = tackle.Simulation.Rod.InitialStiffness;
            tackle.SetRod(new RodData { powerKg = 10f, lureG = 60f }.CreateProfile(Offsets).CreateSettings(3.2f, 0.12f, 3f));
            Assert.Greater(tackle.Simulation.Rod.InitialStiffness, stiffness * 1.5f, "더 뻣뻣한 로드");

            tackle.SetRod(default);
            Assert.IsTrue(tackle.IsTipFixed && tackle.Tip.IsKinematic, "로드 값이 맞지 않으면 팁을 고정");
            tackle.SetRod(CreateRod());
            Assert.IsFalse(tackle.IsTipFixed || tackle.Tip.IsKinematic);

            LineData line = CreateLine();
            line.breakKg = 8f;
            tackle.SetLine(line);
            Assert.AreEqual(line.Stiffness, tackle.Simulation.Spans[0].Stiffness, 0.001f);
            Run(tackle, 2f);
            AssertFinite(tackle.Simulation);
        }

        [Test]
        public void SpreadAttachments_WorksWithAndWithoutItems()
        {
            RigTackle tackle = CreateBare();
            Build(tackle);
            float length = tackle.Simulation.TotalLength;
            tackle.SpreadAttachments(tackle.Simulation);
            Assert.AreEqual(length, tackle.Simulation.TotalLength, 1e-5f, "맨줄은 그대로");

            AttachLeaderRig(tackle);
            for (int i = 1; i < tackle.Simulation.Spans.Count; i++)
                tackle.Simulation.Spans[i].SetRestLength(0.05f);
            RigSimulation clone = tackle.Simulation.Clone();
            tackle.SpreadAttachments(clone);
            Assert.AreEqual(0.9f, clone.Spans[1].RestLength, 0.001f);
            Assert.AreEqual(0.1f, clone.Spans[2].RestLength, 0.001f);
            Assert.AreEqual(0.5f, clone.Spans[3].RestLength, 0.001f);
            Assert.AreEqual(0.05f, tackle.Simulation.Spans[1].RestLength, 0.001f, "원본은 그대로");
        }
    }
}
