using NUnit.Framework;

namespace ClimbGames.ProjectF.Tests
{
    // 채비 설치 화면의 자리 계산 (TackleLayout): 고정된 줄 길이 · 순서 · 겹치지 않음 · 실제 거리로 되돌리기
    public class TackleLayoutTests
    {
        private const float MaxDistance = 4f;
        private const float LimitDistance = 10f;
        private static readonly float[] Distances = { 0f, 0.3f, 0.5f, 0.55f, 0.6f, 2f };
        private static readonly float[] Belows = { 0.015f, 0.004f, 0.006f, 0.01f, 0.02f, 0.002f };
        private static readonly float[] Aboves = { 0f, 0.004f, 0.006f, 0.01f, 0.02f, 0.002f };

        static TackleLayout Create()
        {
            return new TackleLayout(MaxDistance, LimitDistance);
        }

        static TackleLayout CreateFull()
        {
            TackleLayout layout = Create();
            for (int i = 0; i < Distances.Length; i++)
                layout.Add(Distances[i], Belows[i], Aboves[i], i == 1 || i == 5 ? 1 : 0);
            return layout;
        }

        // 바늘 · 도래 · (봉돌) · 찌
        static TackleLayout CreateRig(float swivel, float sinker, float bobber)
        {
            TackleLayout layout = Create();
            layout.Add(0f, 0.015f, 0f);
            layout.Add(swivel, 0.006f, 0.006f);
            if (sinker > 0f)
                layout.Add(sinker, 0.002f, 0.002f, 1);
            layout.Add(bobber, 0.004f, 0.004f);
            return layout;
        }

        [Test]
        public void ItemsKeepOrderWithoutOverlap()
        {
            TackleLayout layout = CreateFull();
            Assert.AreEqual(0f, layout.GetPosition(0));
            for (int i = 1; i < layout.Count; i++)
            {
                float gap = layout.GetPosition(i) - Belows[i] - (layout.GetPosition(i - 1) + Aboves[i - 1]);
                Assert.GreaterOrEqual(gap, TackleLayout.MinGap - 1e-5f);
            }
            Assert.Less(layout.GetPosition(layout.Count - 1), TackleLayout.Length);
        }

        // 자리는 실제 거리만으로: 바늘 0, 최대 설치 거리가 맨 위, 그 사이는 늘어나기만 함
        [Test]
        public void PositionFollowsDistanceUpToTop()
        {
            TackleLayout layout = Create();
            float previous = -1f;
            foreach (float distance in new[] { 0f, 0.05f, 0.5f, 1.5f, 3f, MaxDistance })
            {
                float position = layout.ToPosition(distance);
                Assert.Greater(position, previous);
                Assert.AreEqual(distance, layout.ToDistance(position), 1e-3f);
                previous = position;
            }
            Assert.AreEqual(TackleLayout.TopPosition, previous, 1e-6f);
            Assert.Less(TackleLayout.TopPosition, TackleLayout.Length);
        }

        // 자리는 거리에 비례: 1m 는 맨 위의 1/4, 2m 는 1/2
        [TestCase(0.1f)]
        [TestCase(1f)]
        [TestCase(2f)]
        [TestCase(3f)]
        public void PositionIsProportional(float distance)
        {
            Assert.AreEqual(TackleLayout.TopPosition * distance / MaxDistance, Create().ToPosition(distance), 1e-6f);
        }

        // 봉돌을 달거나 떼거나 찌와 도래 사이 어디로 옮겨도 다른 장비는 그대로 (맞닿을 만큼 가까우면 봉돌이 비켜남)
        [Test]
        public void SinkerNeverMovesOthers([Values(0.52f, 0.6f, 1f, 1.4f, 1.48f)] float distance)
        {
            TackleLayout bare = CreateRig(0.5f, 0f, 1.5f);
            TackleLayout layout = CreateRig(0.5f, distance, 1.5f);
            Assert.AreEqual(bare.GetPosition(1), layout.GetPosition(1), 1e-6f);
            Assert.AreEqual(bare.GetPosition(2), layout.GetPosition(3), 1e-6f);
            Assert.GreaterOrEqual(layout.GetPosition(2) - layout.GetPosition(1), 0.008f + TackleLayout.MinGap - 1e-5f);
            Assert.GreaterOrEqual(layout.GetPosition(3) - layout.GetPosition(2), 0.006f + TackleLayout.MinGap - 1e-5f);
        }

        // 찌를 맨 위까지 올리거나 떼도 도래 · 봉돌은 그대로
        [Test]
        public void MovingTopItemKeepsLowerItems([Values(1f, 2f, 3f, MaxDistance)] float distance)
        {
            TackleLayout start = CreateRig(0.5f, 0.8f, 1.5f);
            TackleLayout moved = CreateRig(0.5f, 0.8f, distance);
            Assert.AreEqual(start.GetPosition(1), moved.GetPosition(1), 1e-6f);
            Assert.AreEqual(start.GetPosition(2), moved.GetPosition(2), 1e-6f);
            Assert.AreEqual(moved.ToPosition(distance), moved.GetPosition(3), 1e-6f);
        }

        // 바늘 · 도래 1m · 찌 bobber · 매듭 stopper 에 나중에 놓은 장비를 distance 에 끼움. moved 는 끼운 장비 번호
        static TackleLayout CreatePlaced(float distance, float bobber, float stopper, out int moved)
        {
            TackleLayout layout = Create();
            float[] distances = { 0f, 1f, bobber, stopper };
            float[] halves = { 0.01f, 0.006f, 0.02f, 0.002f };
            moved = -1;
            for (int i = 0; i < distances.Length; i++)
            {
                if (moved < 0 && distance < distances[i])
                {
                    moved = layout.Count;
                    layout.Add(distance, 0.012f, 0.012f, 2);
                }
                layout.Add(distances[i], halves[i], halves[i], i == 3 ? 1 : 0);
            }
            if (moved < 0)
            {
                moved = layout.Count;
                layout.Add(distance, 0.012f, 0.012f, 2);
            }
            return layout;
        }

        // 나중에 놓은(끄는) 장비가 다가가거나 넘어가도, 사이에 틈이 있으면 다른 장비는 제자리
        [Test]
        public void MovingItemNeverMovesOthers()
        {
            TackleLayout bare = Create();
            bare.Add(0f, 0.01f, 0.01f);
            bare.Add(1f, 0.006f, 0.006f);
            bare.Add(2f, 0.02f, 0.02f);
            bare.Add(3f, 0.002f, 0.002f, 1);
            for (int step = 5; step <= 400; step++)
            {
                TackleLayout layout = CreatePlaced(step * 0.01f, 2f, 3f, out int moved);
                for (int i = 0; i < bare.Count; i++)
                    Assert.AreEqual(bare.GetPosition(i), layout.GetPosition(i < moved ? i : i + 1), 1e-6f, $"{step * 0.01f:F2}m, {i}");
                if (moved > 0)
                    Assert.Greater(layout.GetPosition(moved), layout.GetPosition(moved - 1));
                if (moved < layout.Count - 1)
                    Assert.Less(layout.GetPosition(moved), layout.GetPosition(moved + 1));
            }
        }

        // 틈이 없는 두 장비 사이에 끼면 위쪽이 비켜나고, 그 사이에서 거리를 바꿔도 더 움직이지 않음
        [Test]
        public void TightGapOpensOnce()
        {
            TackleLayout first = CreatePlaced(2.01f, 2f, 2.3f, out int moved);
            Assert.AreEqual(3, moved);
            Assert.AreEqual(first.ToPosition(2f), first.GetPosition(2), 1e-6f);
            Assert.Greater(first.GetPosition(4), first.ToPosition(2.3f) + 1e-3f);
            Assert.AreEqual(0.014f + TackleLayout.MinGap, first.GetPosition(4) - first.GetPosition(3), 1e-5f);
            for (float distance = 2.02f; distance < 2.29f; distance += 0.02f)
            {
                TackleLayout layout = CreatePlaced(distance, 2f, 2.3f, out _);
                for (int i = 0; i < layout.Count; i++)
                    Assert.AreEqual(first.GetPosition(i), layout.GetPosition(i), 1e-6f);
            }
        }

        // 봉돌은 찌고무에 닿기 전까지 제자리 (찌고무 가운데에서 아래로 0.15m 쯤)
        [Test]
        public void NearItemsStayInPlaceUntilTouching()
        {
            TackleLayout layout = Create();
            layout.Add(0f, 0.015f, 0f);
            layout.Add(1.03f, 0.002f, 0.002f, 1);
            layout.Add(1.27f, 0.01f, 0.01f);
            Assert.AreEqual(layout.ToPosition(1.03f), layout.GetPosition(1), 1e-6f);
            Assert.AreEqual(layout.ToPosition(1.27f), layout.GetPosition(2), 1e-6f);
        }

        // 알찌(길이 4cm)를 끌면 위아래 장비에 같은 거리에서 막히고, 4m 에 달아도 밀리지 않음
        [Test]
        public void EggFloatStopsEvenlyOnBothSides()
        {
            const float half = 0.02f;
            const float other = 0.002f;
            foreach (float side in new[] { -1f, 1f })
            {
                TackleLayout layout = Create();
                layout.Add(0f, 0.015f, 0f);
                float near = 2f + side * 0.02f;
                if (side > 0f)
                    layout.Add(2f, other, other);
                layout.Add(near, half, half, 1);
                if (side < 0f)
                    layout.Add(2f, other, other);
                int bobber = side > 0f ? 2 : 1;
                Assert.AreEqual(layout.ToPosition(2f) + side * (half + other + TackleLayout.MinGap), layout.GetPosition(bobber), 1e-6f);
                Assert.AreEqual(layout.ToPosition(2f), layout.GetPosition(3 - bobber), 1e-6f);
            }

            TackleLayout top = Create();
            top.Add(0f, 0.015f, 0f);
            top.Add(MaxDistance, half, half, 1);
            Assert.AreEqual(TackleLayout.TopPosition, top.GetPosition(1), 1e-6f);
        }

        // 줄지어 선 장비를 last 자리에서 이어 놓음. mover 가 옮기는 장비. 놓은 자리를 last 에 다시 넣음
        static TackleLayout Continue(float[] distances, float[] halves, float[] last, int mover)
        {
            TackleLayout layout = Create();
            for (int i = 0; i < distances.Length; i++)
                layout.Add(distances[i], halves[i], halves[i], i == mover ? 10 : i, last[i]);
            for (int i = 0; i < distances.Length; i++)
                last[i] = layout.GetPosition(i);
            return layout;
        }

        // 붙여 둔 장비는 이웃을 잡아도 그대로, 멀어지는 만큼만 제자리까지 따라가고, 이웃이 돌아와도 밀리지 않음 (isUp 이웃이 위쪽)
        [Test]
        public void AttachedItemFollowsWithoutJump([Values(true, false)] bool isUp, [Values(1, 2)] int attached)
        {
            // 바늘 다음에 붙여 둔 장비 attached 개와 옮길 이웃 하나 (isUp 이 아니면 이웃이 아래)
            int count = attached + 2;
            int neighbor = isUp ? count - 1 : 1;
            var distances = new float[count];
            var halves = new float[count];
            var last = new float[count];
            for (int i = 0; i < count; i++)
            {
                // 붙인 장비끼리는 제자리에서 닿지 않고(0.16m), 이웃과는 겹침(0.03m)
                int index = isUp ? i - 1 : i - 2;
                distances[i] = i == 0 ? 0f : i == neighbor ? (isUp ? 2f + 0.16f * (attached - 1) + 0.03f : 1.97f) : 2f + 0.16f * index;
                halves[i] = i == 0 ? 0f : i == neighbor ? 0.02f : 0.006f;
                last[i] = float.NaN;
            }

            // 이웃을 먼저 제자리에 두고, 붙이는 장비를 이웃 쪽에서부터 하나씩 놓은 모습
            TackleLayout start = Create();
            for (int i = 0; i < count; i++)
                start.Add(distances[i], halves[i], halves[i], i == 0 ? 0 : System.Math.Abs(i - neighbor) + 1);
            for (int i = 0; i < count; i++)
                last[i] = start.GetPosition(i);
            Assert.AreEqual(start.ToPosition(distances[neighbor]), last[neighbor], 1e-6f);

            // 잡는 순간
            var before = (float[])last.Clone();
            Continue(distances, halves, last, neighbor);
            for (int i = 0; i < count; i++)
                Assert.AreEqual(before[i], last[i], 1e-6f, $"grab {i}");

            // 멀어짐
            float step = isUp ? 0.01f : -0.01f;
            for (int k = 0; k < 120; k++)
            {
                before = (float[])last.Clone();
                distances[neighbor] += step;
                TackleLayout layout = Continue(distances, halves, last, neighbor);
                float moved = System.Math.Abs(layout.ToPosition(0.01f));
                for (int i = 1; i < count; i++)
                {
                    if (i == neighbor)
                        continue;
                    float target = layout.ToPosition(distances[i]);
                    Assert.LessOrEqual(System.Math.Abs(last[i] - before[i]), moved + 1e-5f, $"{k}, {i}");
                    Assert.LessOrEqual(System.Math.Abs(last[i] - target), System.Math.Abs(before[i] - target) + 1e-6f, $"{k}, {i}");
                }
            }
            for (int i = 1; i < count; i++)
                Assert.AreEqual(start.ToPosition(distances[i]), last[i], 1e-5f, $"end {i}");

            // 돌아옴: 이웃만 멈춤
            before = (float[])last.Clone();
            for (int k = 0; k < 119; k++)
            {
                distances[neighbor] -= step;
                Continue(distances, halves, last, neighbor);
                for (int i = 1; i < count; i++)
                {
                    if (i != neighbor)
                        Assert.AreEqual(before[i], last[i], 1e-6f, $"back {k}, {i}");
                }
            }
        }

        // 아무 순서로 놓아도 줄 위 순서대로, 겹치지 않고, 로드 끝을 넘지 않음
        [Test]
        public void AnyPlacedOrderStaysValid()
        {
            var random = new System.Random(7);
            for (int round = 0; round < 500; round++)
            {
                TackleLayout layout = Create();
                int count = random.Next(2, 8);
                float distance = 0f;
                var halves = new float[count];
                for (int i = 0; i < count; i++)
                {
                    halves[i] = 0.002f + 0.013f * (float)random.NextDouble();
                    layout.Add(distance, i == 0 ? 0f : halves[i], halves[i], random.Next(4), random.Next(2) == 0 ? float.NaN : (float)random.NextDouble() * 0.6f - 0.05f);
                    distance += 0.02f + (float)random.NextDouble() * (random.Next(3) == 0 ? 2f : 0.1f);
                    distance = System.Math.Min(distance, MaxDistance);
                }

                Assert.AreEqual(0f, layout.GetPosition(0));
                for (int i = 1; i < count; i++)
                {
                    float gap = layout.GetPosition(i) - halves[i] - layout.GetPosition(i - 1) - halves[i - 1];
                    Assert.GreaterOrEqual(gap, TackleLayout.MinGap - 1e-5f, $"{round}, {i}");
                }
                Assert.LessOrEqual(layout.GetPosition(count - 1) + halves[count - 1], TackleLayout.Length);
            }
        }

        // 맨 위에 여러 개가 몰려도 로드 끝을 넘지 않음
        [Test]
        public void CrowdedTopStaysBelowTip()
        {
            TackleLayout layout = Create();
            layout.Add(0f, 0f, 0f);
            layout.Add(3.9f, 0.006f, 0.006f);
            layout.Add(3.95f, 0.01f, 0.01f);
            layout.Add(4f, 0f, 0.045f);
            layout.Add(8f, 0.003f, 0.003f, 1);
            for (int i = 1; i < layout.Count; i++)
                Assert.Greater(layout.GetPosition(i), layout.GetPosition(i - 1));
            Assert.LessOrEqual(layout.GetPosition(4) + 0.003f, TackleLayout.Length);
        }

        // 깊은 수심: 자리는 맨 위 그대로, 끄는 자리만 위로 이어지고 되돌리면 같은 거리
        [Test]
        public void DeepDistanceStaysAtTop([Values(4.1f, 7f, LimitDistance)] float distance)
        {
            TackleLayout layout = Create();
            layout.Add(0f, 0f, 0f);
            layout.Add(distance, 0.003f, 0.003f, 1);
            Assert.AreEqual(TackleLayout.TopPosition, layout.GetPosition(1), 1e-6f);
            float drag = layout.ToDragPosition(distance);
            Assert.Greater(drag, TackleLayout.TopPosition);
            Assert.AreEqual(distance, layout.ToDistance(drag), 1e-3f);
            Assert.AreEqual(LimitDistance, layout.ToDistance(drag + 1f), 1e-5f);
        }

        // 끄는 자리를 올리면 거리도 줄지 않고 상한까지 늘어남
        [Test]
        public void DragDistanceNeverGoesBack()
        {
            TackleLayout layout = Create();
            float previous = 0f;
            for (float position = -0.1f; position < 0.7f; position += 0.001f)
            {
                float distance = layout.ToDistance(position);
                Assert.GreaterOrEqual(distance, previous);
                previous = distance;
            }
            Assert.AreEqual(LimitDistance, previous, 1e-5f);
        }

        [Test]
        public void InvalidValuesStayFinite()
        {
            var layout = new TackleLayout(float.NaN, float.PositiveInfinity);
            Assert.AreEqual(0f, layout.ToDistance(0f));
            layout.Add(float.NaN, float.NaN, float.PositiveInfinity);
            layout.Add(-3f, -1f, 0f);
            Assert.IsTrue(float.IsFinite(layout.GetPosition(1)));
            Assert.IsTrue(float.IsFinite(layout.ToDistance(float.NaN)));
            Assert.IsTrue(float.IsFinite(layout.ToDistance(1e9f)));
            Assert.IsTrue(float.IsFinite(layout.ToDragPosition(float.PositiveInfinity)));
        }
    }
}
