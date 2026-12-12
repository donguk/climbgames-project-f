using Unity.Mathematics;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 코어 안의 double 값과 바깥의 Vector3 사이 변환
    // 코어는 위치·속도를 double 로 저장: float 는 원점에서 수백 m 떨어지면 서브스텝 한 번의 이동량(약 0.06mm)을 표현하지 못함
    internal static class RigMath
    {
        public static double3 ToDouble(Vector3 value)
        {
            return new double3(value.x, value.y, value.z);
        }

        public static Vector3 ToVector(double3 value)
        {
            return new Vector3((float)value.x, (float)value.y, (float)value.z);
        }

        public static bool IsFinite(double3x3 value)
        {
            return IsFinite(value.c0) && IsFinite(value.c1) && IsFinite(value.c2);
        }

        public static bool IsZero(double3x3 value)
        {
            return math.all(value.c0 == 0.0) && math.all(value.c1 == 0.0) && math.all(value.c2 == 0.0);
        }

        public static bool IsFinite(double3 value)
        {
            return math.all(math.isfinite(value));
        }

        // 단위 벡터 (길이가 0 에 가깝거나 유한하지 않으면 zero)
        public static double3 SafeNormalize(double3 value)
        {
            double size = math.length(value);
            return size > 1e-12 && double.IsInfinity(size) == false ? value / size : double3.zero;
        }

        // 단위 벡터 axis 를 회전 벡터 turn (방향 = 회전축, 크기 = 각도 rad) 만큼 돌림 (로드리게스). 돌릴 수 없으면 axis 그대로
        public static double3 Rotate(double3 axis, double3 turn)
        {
            double angle = math.length(turn);
            if ((angle > 1e-12) == false || double.IsInfinity(angle))
                return axis;

            double3 unit = turn / angle;
            double cos = math.cos(angle);
            double sin = math.sin(angle);
            double3 rotated = axis * cos + math.cross(unit, axis) * sin + unit * (math.dot(unit, axis) * (1.0 - cos));
            double3 result = SafeNormalize(rotated);
            return math.lengthsq(result) > 0.5 ? result : axis;
        }
    }
}
