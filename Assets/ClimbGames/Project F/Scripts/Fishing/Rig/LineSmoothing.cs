using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 꺾은선을 곡선으로 이음: 구심(centripetal) Catmull-Rom
    // 입력 점을 모두 지나고, 점 간격이 고르지 않아도(짧은 간격 옆에 긴 간격) 튀어나오거나 고리를 만들지 않음
    public static class LineSmoothing
    {
        public const int MinSubdivision = 1;
        public const int MaxSubdivision = 8;

        private const float MinInterval = 1e-5f;    // 이보다 짧은 매듭 간격(√m)은 겹친 점으로 봄

        // 점 사이를 subdivision 개로 나눠 result[offset] 부터 씀. 쓴 개수 = (count − 1) × subdivision + 1
        // subdivision 이 1 이면 입력 그대로. result 가 모자라면 쓰지 않고 0.
        public static int Smooth(Vector3[] points, int count, int subdivision, Vector3[] result, int offset)
        {
            if (points == null || result == null || count <= 0 || offset < 0)
                return 0;

            count = Mathf.Min(count, points.Length);
            subdivision = Mathf.Clamp(subdivision, MinSubdivision, MaxSubdivision);
            int total = GetCount(count, subdivision);
            if (offset + total > result.Length)
                return 0;

            int written = offset;
            for (int i = 0; i + 1 < count; i++)
            {
                Vector3 from = points[i];
                Vector3 to = points[i + 1];
                result[written++] = from;
                if (subdivision == 1)
                    continue;

                // 끝에서는 이웃 점이 없으므로 끝 점을 바깥으로 되비춘 점을 씀
                Vector3 before = i > 0 ? points[i - 1] : from * 2f - to;
                Vector3 after = i + 2 < count ? points[i + 2] : to * 2f - from;
                for (int k = 1; k < subdivision; k++)
                    result[written++] = Evaluate(before, from, to, after, (float)k / subdivision);
            }
            result[written++] = points[count - 1];
            return written - offset;
        }

        // Smooth 가 쓰는 점 개수
        public static int GetCount(int count, int subdivision)
        {
            if (count <= 0)
                return 0;
            return (count - 1) * Mathf.Clamp(subdivision, MinSubdivision, MaxSubdivision) + 1;
        }

        // from ~ to 사이의 곡선 위 점 (ratio 0 ~ 1). 매듭 간격 = 점 사이 거리의 제곱근 (Barry-Goldman 식)
        static Vector3 Evaluate(Vector3 before, Vector3 from, Vector3 to, Vector3 after, float ratio)
        {
            Vector3 straight = Vector3.LerpUnclamped(from, to, ratio);
            float middle = Mathf.Sqrt(Vector3.Distance(from, to));
            if (float.IsFinite(middle) == false || middle < MinInterval)
                return straight;

            // 이웃 점이 겹쳐 있으면 되비춘 점으로 바꿈
            float first = Mathf.Sqrt(Vector3.Distance(before, from));
            if (float.IsFinite(first) == false || first < MinInterval)
            {
                before = from * 2f - to;
                first = middle;
            }
            float last = Mathf.Sqrt(Vector3.Distance(to, after));
            if (float.IsFinite(last) == false || last < MinInterval)
            {
                after = to * 2f - from;
                last = middle;
            }

            float t1 = first;
            float t2 = t1 + middle;
            float t3 = t2 + last;
            float t = t1 + middle * ratio;

            Vector3 a1 = before * ((t1 - t) / t1) + from * (t / t1);
            Vector3 a2 = from * ((t2 - t) / middle) + to * ((t - t1) / middle);
            Vector3 a3 = to * ((t3 - t) / last) + after * ((t - t2) / last);
            Vector3 b1 = a1 * ((t2 - t) / t2) + a2 * (t / t2);
            Vector3 b2 = a2 * ((t3 - t) / (t3 - t1)) + a3 * ((t - t1) / (t3 - t1));
            Vector3 point = b1 * ((t2 - t) / middle) + b2 * ((t - t1) / middle);
            return point.IsFinite() ? point : straight;
        }
    }
}
