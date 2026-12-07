using System;
using NUnit.Framework;
using UnityEngine;

namespace ClimbGames.ProjectF.Tests
{
    // 화면 줄 체인(LineChain) 검증
    public class RigLineChainTests
    {
        private const float FrameTime = 1f / 60f;
        private const int PointCount = 32;
        private const float NylonDiameter = 0.00026f;   // 나일론 4kg 줄 굵기 (m)
        private const float NylonDensity = 1140f;       // kg/m³
        private const float BraidDensity = 900f;        // 물보다 가벼운 줄
        private const float FluoroDensity = 1780f;      // 물보다 무거운 줄

        private static readonly Vector3 Down = new Vector3(0f, -9.81f, 0f);

        static LineChain CreateChain(float density)
        {
            var chain = new LineChain();
            chain.Configure(PointCount, NylonDiameter, density);
            return chain;
        }

        static LineChainInput CreateInput(Vector3 upper, Vector3 lower, float restLength)
        {
            return new LineChainInput
            {
                upper = upper,
                lower = lower,
                restLength = restLength,
                load = Down,
                gravity = Down,
            };
        }

        static void Run(LineChain chain, in LineChainInput input, float duration)
        {
            int frames = Mathf.RoundToInt(duration / FrameTime);
            for (int i = 0; i < frames; i++)
                chain.Step(input, FrameTime);
        }

        static void AssertFinite(LineChain chain)
        {
            for (int i = 0; i < chain.PointCount; i++)
                Assert.IsTrue(chain.Positions[i].IsFinite(), $"점 {i} 가 유한하지 않음: {chain.Positions[i]}");
            Assert.IsTrue(float.IsFinite(chain.Length), "화면 줄 길이");
        }

        static float LowestHeight(LineChain chain)
        {
            float lowest = float.PositiveInfinity;
            for (int i = 0; i < chain.PointCount; i++)
                lowest = Mathf.Min(lowest, chain.Positions[i].y);
            return lowest;
        }

        // 같은 높이의 두 끝(거리 distance) 사이에 길이 length 인 줄이 늘어졌을 때 현수선의 처진 깊이
        // length = 2a·sinh(distance / 2a) 인 a 를 이분법으로 찾고, 깊이 = a·(cosh(distance / 2a) − 1)
        static double CatenarySag(double distance, double length)
        {
            double low = 1e-3, high = 1e6;
            for (int i = 0; i < 200; i++)
            {
                double middle = Math.Sqrt(low * high);
                if (2.0 * middle * Math.Sinh(distance / (2.0 * middle)) > length)
                    low = middle;
                else
                    high = middle;
            }
            return low * (Math.Cosh(distance / (2.0 * low)) - 1.0);
        }

        // 1. 두 고정점 사이에 늘어진 체인이 멈추면 현수선 모양: 처진 깊이와 전체 길이
        [Test]
        public void SlackChain_SettlesToCatenary([Values(0.1f, 0.5f)] float slack)
        {
            const float distance = 2f;
            float length = distance * (1f + slack);
            LineChain chain = CreateChain(NylonDensity);
            LineChainInput input = CreateInput(Vector3.zero, Vector3.right * distance, length);

            Run(chain, input, 30f);

            AssertFinite(chain);
            Assert.AreEqual(0f, chain.Blend, "곡선 비율 (체인만)");
            double expected = CatenarySag(distance, length);
            Assert.AreEqual(expected, -LowestHeight(chain), expected * 0.05, "처진 깊이 (m)");
            Assert.AreEqual(length, chain.Length, length * 0.01f, "화면 줄 길이 (m)");

            // 멈춘 뒤에는 떨리지 않음: 한 프레임에 움직이는 거리
            var last = new Vector3[chain.PointCount];
            float worst = 0f;
            for (int frame = 0; frame < 60; frame++)
            {
                Array.Copy(chain.Positions, last, last.Length);
                chain.Step(input, FrameTime);
                for (int i = 0; i < chain.PointCount; i++)
                    worst = Mathf.Max(worst, Vector3.Distance(chain.Positions[i], last[i]));
            }
            Assert.Less(worst, 0.0001f, "멈춘 뒤 한 프레임에 점이 움직인 거리 최대 (m)");
        }

        // 1-2. 수직으로 늘어진 줄(위쪽 끝 바로 아래에 아래쪽 끝, 남는 줄이 아래로 접힘)도 멈추고 길이가 맞음
        [Test]
        public void VerticalSlack_SettlesWithoutJitter([Values(0f, 0.02f, 0.3f)] float sideOffset)
        {
            const float length = 2.4f;
            LineChain chain = CreateChain(NylonDensity);
            LineChainInput input = CreateInput(new Vector3(0f, 2.18f, 0f), new Vector3(sideOffset, 0f, 0f), length);

            Run(chain, input, 30f);

            AssertFinite(chain);
            // 접힌 곳의 꼭짓점이 점 사이에 오면 그 간격 하나는 꺾이지 못해 짧게 나옴: 길이는 간격 하나까지 모자랄 수 있음
            float spacing = length / (chain.PointCount - 1);
            Assert.LessOrEqual(chain.Length, length * 1.01f, "화면 줄 길이 (m)");
            Assert.GreaterOrEqual(chain.Length, length - spacing - length * 0.01f, "화면 줄 길이 (m)");

            var last = new Vector3[chain.PointCount];
            float worst = 0f;
            for (int frame = 0; frame < 120; frame++)
            {
                Array.Copy(chain.Positions, last, last.Length);
                chain.Step(input, FrameTime);
                for (int i = 0; i < chain.PointCount; i++)
                    worst = Mathf.Max(worst, Vector3.Distance(chain.Positions[i], last[i]));
            }
            Assert.Less(worst, 0.0001f, "멈춘 뒤 한 프레임에 점이 움직인 거리 최대 (m)");
        }

        // 2. 양 끝은 늘 입력 위치
        [Test]
        public void Ends_AlwaysMatchInput()
        {
            LineChain chain = CreateChain(NylonDensity);
            for (int i = 0; i < 300; i++)
            {
                float time = i * FrameTime;
                Vector3 upper = new Vector3(Mathf.Sin(time * 3f) * 0.5f, 2f + Mathf.Cos(time * 5f) * 0.3f, 0f);
                Vector3 lower = new Vector3(1.5f + Mathf.Sin(time * 2f), Mathf.Sin(time * 7f) * 0.2f, Mathf.Cos(time) * 0.4f);
                chain.Step(CreateInput(upper, lower, 2.5f), FrameTime);

                Assert.AreEqual(upper, chain.Positions[0], $"위쪽 끝 {i}");
                Assert.AreEqual(lower, chain.Positions[chain.PointCount - 1], $"아래쪽 끝 {i}");
            }
            AssertFinite(chain);
        }

        // 3. 팽팽한 줄(거리 ≥ 줄 길이)은 직선
        [Test]
        public void TautSpan_IsStraight([Values(1f, 1.001f, 1.05f)] float tautness)
        {
            const float length = 2f;
            Vector3 upper = new Vector3(0f, 1f, 0f);
            Vector3 lower = upper + new Vector3(1f, -0.5f, 0.3f).normalized * (length * tautness);
            LineChain chain = CreateChain(NylonDensity);
            LineChainInput input = CreateInput(upper, lower, length);

            Run(chain, input, 2f);

            AssertFinite(chain);
            Assert.AreEqual(1f, chain.Blend, "곡선 비율 (곡선만)");
            for (int i = 0; i < chain.PointCount; i++)
            {
                Vector3 point = chain.Positions[i];
                Vector3 onLine = upper + Vector3.Project(point - upper, lower - upper);
                Assert.Less(Vector3.Distance(point, onLine), 0.0001f, $"점 {i} 가 직선에서 벗어난 거리 (m)");
            }
        }

        // 4. 늘어진 줄을 천천히 당겨 팽팽하게: 체인에서 곡선으로 넘어가는 동안 점이 튀지 않음
        //    (처진 깊이가 √ε 에 비례해 팽팽해질수록 빨리 줄어들므로, 팽팽함 0.999 까지 봄)
        [Test]
        public void SlowlyTightened_PointsDoNotJump()
        {
            const float length = 2f;
            const int frames = 600;
            LineChain chain = CreateChain(NylonDensity);
            Run(chain, CreateInput(Vector3.zero, Vector3.right * (length * 0.9f), length), 30f);

            var last = new Vector3[chain.PointCount];
            Array.Copy(chain.Positions, last, last.Length);
            float endStep = length * (0.999f - 0.9f) / frames;
            float worst = 0f;
            float worstTautness = 0f;
            for (int frame = 1; frame <= frames; frame++)
            {
                float tautness = Mathf.Lerp(0.9f, 0.999f, (float)frame / frames);
                chain.Step(CreateInput(Vector3.zero, Vector3.right * (length * tautness), length), FrameTime);

                for (int i = 0; i < chain.PointCount; i++)
                {
                    float moved = Vector3.Distance(chain.Positions[i], last[i]);
                    if (moved > worst)
                    {
                        worst = moved;
                        worstTautness = tautness;
                    }
                    last[i] = chain.Positions[i];
                }
            }

            AssertFinite(chain);
            Assert.AreEqual(1f, chain.Blend, "끝에서는 곡선만");
            Assert.Less(worst, endStep * 20f, $"한 프레임에 점이 움직인 거리 최대 (m), 끝 이동 {endStep * 1000f:F2}mm, 팽팽함 {worstTautness:F4} 에서");
        }

        // 5. 수면: 물보다 가벼운 줄은 수면에 머물고, 무거운 줄은 가라앉음
        [Test]
        public void Water_LightLineFloats_HeavyLineSinks()
        {
            const float distance = 2f;
            const float length = 3f;
            foreach (float density in new[] { BraidDensity, FluoroDensity })
            {
                LineChain chain = CreateChain(density);

                // 수면 위에서 멈춘 뒤 양 끝을 수면 가까이로 내림
                LineChainInput input = CreateInput(new Vector3(0f, 1.5f, 0f), new Vector3(distance, 1.5f, 0f), length);
                input.hasWater = true;
                Run(chain, input, 10f);
                for (int frame = 1; frame <= 180; frame++)
                {
                    float height = Mathf.Lerp(1.5f, 0.2f, frame / 180f);
                    input.upper.y = height;
                    input.lower.y = height;
                    chain.Step(input, FrameTime);
                }
                Run(chain, input, 60f);

                AssertFinite(chain);
                float lowest = LowestHeight(chain);
                if (density < RigFluid.WaterDensity)
                    Assert.GreaterOrEqual(lowest, -0.02f, "가벼운 줄의 가장 낮은 점 (m, 수면 0)");
                else
                    Assert.Less(lowest, -0.5f, "무거운 줄의 가장 낮은 점 (m, 수면 0)");
            }
        }

        // 6. 지면 아래로 내려가지 않음
        [Test]
        public void Ground_PointsStayAbove()
        {
            LineChain chain = CreateChain(NylonDensity);
            LineChainInput input = CreateInput(new Vector3(0f, 1f, 0f), new Vector3(2f, 1f, 0f), 6f);
            input.hasGround = true;
            input.upperGround = 0f;
            input.lowerGround = 0.2f;

            for (int frame = 0; frame < 1200; frame++)
            {
                chain.Step(input, FrameTime);
                for (int i = 1; i < chain.PointCount - 1; i++)
                {
                    float ground = Mathf.Lerp(input.upperGround, input.lowerGround, (float)i / (chain.PointCount - 1));
                    Assert.GreaterOrEqual(chain.Positions[i].y, ground - 0.0001f, $"프레임 {frame} 점 {i}");
                }
            }
            AssertFinite(chain);
            Assert.Less(LowestHeight(chain), 0.25f, "줄이 지면까지 내려옴 (m)");
        }

        // 7. 순간 이동, 유한하지 않은 입력, 줄 길이 0, 두 끝이 같은 자리: 값이 유한하고 그 뒤 정상 모양
        [Test]
        public void BadInput_StaysFiniteAndRecovers()
        {
            const float length = 2.5f;
            LineChain chain = CreateChain(NylonDensity);
            LineChainInput input = CreateInput(Vector3.zero, Vector3.right * 2f, length);
            Run(chain, input, 5f);

            // 끝을 5m 순간 이동
            input.lower = new Vector3(2f, 5f, 0f);
            input.upper = new Vector3(0f, 5f, 0f);
            chain.Step(input, FrameTime);
            AssertFinite(chain);
            Assert.AreEqual(length, chain.Length, length * 0.05f, "순간 이동 직후 화면 줄 길이 (m)");

            // 유한하지 않은 입력
            LineChainInput bad = input;
            bad.lower = new Vector3(float.NaN, 0f, 0f);
            chain.Step(bad, FrameTime);
            AssertFinite(chain);
            bad = input;
            bad.restLength = float.PositiveInfinity;
            chain.Step(bad, FrameTime);
            AssertFinite(chain);
            chain.Step(input, float.NaN);
            AssertFinite(chain);

            // 줄 길이 0
            bad = input;
            bad.restLength = 0f;
            chain.Step(bad, FrameTime);
            AssertFinite(chain);

            // 두 끝이 같은 자리
            bad = input;
            bad.lower = bad.upper;
            Run(chain, bad, 3f);
            AssertFinite(chain);
            Assert.LessOrEqual(chain.Length, length * 1.01f, "두 끝이 같은 자리일 때 화면 줄 길이 (m)");

            // 다시 정상 입력
            Run(chain, input, 30f);
            AssertFinite(chain);
            Assert.AreEqual(length, chain.Length, length * 0.01f, "되돌아온 뒤 화면 줄 길이 (m)");
            double expected = CatenarySag(2.0, length);
            Assert.AreEqual(expected, 5.0 - LowestHeight(chain), expected * 0.05, "되돌아온 뒤 처진 깊이 (m)");
        }
    }
}
