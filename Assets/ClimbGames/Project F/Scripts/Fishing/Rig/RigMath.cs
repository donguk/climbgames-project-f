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
    }
}
