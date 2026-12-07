using NUnit.Framework;
using UnityEngine;

namespace ClimbGames.ProjectF.Tests
{
    // 화면 줄 곡선 잇기(LineSmoothing) 검증
    public class RigLineSmoothingTests
    {
        static Vector3[] Smooth(Vector3[] points, int subdivision)
        {
            var result = new Vector3[LineSmoothing.GetCount(points.Length, subdivision)];
            int written = LineSmoothing.Smooth(points, points.Length, subdivision, result, 0);
            Assert.AreEqual(result.Length, written, "쓴 개수");
            return result;
        }

        // 점에서 꺾은선까지의 거리
        static float DistanceToPolyline(Vector3 point, Vector3[] line)
        {
            float best = float.PositiveInfinity;
            for (int i = 0; i + 1 < line.Length; i++)
            {
                Vector3 offset = line[i + 1] - line[i];
                float length = offset.sqrMagnitude;
                float t = length > 0f ? Mathf.Clamp01(Vector3.Dot(point - line[i], offset) / length) : 0f;
                best = Mathf.Min(best, Vector3.Distance(point, line[i] + offset * t));
            }
            return best;
        }

        // 1. 곡선이 입력 점을 모두 지나고, 쓴 개수 = (count − 1) × subdivision + 1
        [Test]
        public void Curve_PassesThroughPoints([Values(2, 4, 8)] int subdivision)
        {
            var points = new[]
            {
                new Vector3(0f, 2f, 0f), new Vector3(0.1f, 1.5f, 0.05f), new Vector3(0.4f, 1.2f, 0f),
                new Vector3(0.45f, 1.18f, 0.1f), new Vector3(1f, 1.5f, 0f), new Vector3(1.2f, 0f, -0.3f),
            };

            Vector3[] result = Smooth(points, subdivision);

            Assert.AreEqual((points.Length - 1) * subdivision + 1, result.Length);
            for (int i = 0; i < points.Length; i++)
                Assert.AreEqual(points[i], result[i * subdivision], $"점 {i}");
            for (int i = 0; i < result.Length; i++)
                Assert.IsTrue(result[i].IsFinite(), $"결과 {i}");
        }

        // 2. 한 직선 위의 점(간격이 고르지 않아도)은 그 직선 위에 남음
        [Test]
        public void StraightPoints_StayOnLine()
        {
            Vector3 start = new Vector3(0.3f, 2f, -1f);
            Vector3 direction = new Vector3(1f, -2f, 0.5f).normalized;
            float[] distances = { 0f, 0.08f, 0.1f, 0.5f, 0.52f, 1.3f, 2f };
            var points = new Vector3[distances.Length];
            for (int i = 0; i < points.Length; i++)
                points[i] = start + direction * distances[i];

            Vector3[] result = Smooth(points, 4);

            for (int i = 0; i < result.Length; i++)
            {
                Vector3 onLine = start + Vector3.Project(result[i] - start, direction);
                Assert.Less(Vector3.Distance(result[i], onLine), 0.00001f, $"결과 {i} 가 직선에서 벗어난 거리 (m)");
            }
        }

        // 3. 간격이 고르지 않은 꺾인 선(긴 간격 옆에 짧은 간격, 180° 접힘): 튀어나오지 않음
        [Test]
        public void UnevenBentLine_DoesNotOvershoot()
        {
            // 수직으로 내려가다 찌 아래에서 접혀 올라오는 줄 (간격 7.7cm, 접힌 간격 1.2cm)
            var folded = new[]
            {
                new Vector3(0f, 0.167f, 0f), new Vector3(0f, 0.090f, 0f), new Vector3(0f, 0.012f, 0f),
                new Vector3(0f, -0.065f, 0f), new Vector3(0.02f, -0.077f, 0f), new Vector3(0.02f, 0f, 0f),
            };
            // 직각으로 꺾이며 긴 간격과 짧은 간격이 번갈아 나옴
            var zigzag = new[]
            {
                new Vector3(0f, 0f, 0f), new Vector3(0.5f, 0f, 0f), new Vector3(0.5f, 0.01f, 0f),
                new Vector3(1f, 0.01f, 0f), new Vector3(1f, 0.5f, 0f), new Vector3(1.005f, 0.5f, 0.3f),
            };

            foreach (Vector3[] points in new[] { folded, zigzag })
            {
                Vector3[] result = Smooth(points, 8);
                for (int i = 0; i < result.Length; i++)
                {
                    int segment = Mathf.Min(i / 8, points.Length - 2);
                    float gap = Vector3.Distance(points[segment], points[segment + 1]);
                    float neighbor = gap;
                    if (segment > 0)
                        neighbor = Mathf.Max(neighbor, Vector3.Distance(points[segment - 1], points[segment]));
                    if (segment + 2 < points.Length)
                        neighbor = Mathf.Max(neighbor, Vector3.Distance(points[segment + 1], points[segment + 2]));

                    Assert.Less(DistanceToPolyline(result[i], points), neighbor * 0.5f, $"결과 {i} 가 꺾은선에서 벗어난 거리 (m)");
                }
            }
        }

        // 4. 겹친 점, 점 2개, 점 1개, subdivision 1, 모자란 버퍼
        [Test]
        public void EdgeCases_StayFinite()
        {
            var overlapped = new[]
            {
                Vector3.zero, Vector3.zero, new Vector3(0.1f, 0f, 0f), new Vector3(0.1f, 0f, 0f),
                new Vector3(0.1f, 0f, 0f), new Vector3(0.2f, 0.1f, 0f),
            };
            Vector3[] result = Smooth(overlapped, 4);
            for (int i = 0; i < result.Length; i++)
                Assert.IsTrue(result[i].IsFinite(), $"겹친 점 결과 {i}");

            var two = new[] { new Vector3(1f, 2f, 3f), new Vector3(2f, 0f, 3f) };
            result = Smooth(two, 4);
            Assert.AreEqual(5, result.Length);
            for (int i = 0; i < result.Length; i++)
                Assert.Less(Vector3.Distance(result[i], Vector3.Lerp(two[0], two[1], i / 4f)), 0.00001f, $"점 2개 결과 {i}");

            result = Smooth(new[] { Vector3.one }, 4);
            Assert.AreEqual(1, result.Length);
            Assert.AreEqual(Vector3.one, result[0]);

            // subdivision 1 은 입력 그대로
            result = Smooth(overlapped, 1);
            Assert.AreEqual(overlapped.Length, result.Length);
            for (int i = 0; i < result.Length; i++)
                Assert.AreEqual(overlapped[i], result[i]);

            // 버퍼가 모자라면 쓰지 않음
            var small = new Vector3[3];
            Assert.AreEqual(0, LineSmoothing.Smooth(overlapped, overlapped.Length, 4, small, 0));
            Assert.AreEqual(0, LineSmoothing.Smooth(null, 3, 4, small, 0));
        }

        // 5. offset 부터 쓰고 그 앞은 건드리지 않음
        [Test]
        public void Offset_WritesFromThere()
        {
            var points = new[] { Vector3.zero, Vector3.right, new Vector3(1f, 1f, 0f) };
            var result = new Vector3[12];
            for (int i = 0; i < result.Length; i++)
                result[i] = Vector3.one * 9f;

            int written = LineSmoothing.Smooth(points, points.Length, 4, result, 3);

            Assert.AreEqual(9, written);
            Assert.AreEqual(Vector3.one * 9f, result[2]);
            Assert.AreEqual(points[0], result[3]);
            Assert.AreEqual(points[2], result[11]);
        }
    }
}
