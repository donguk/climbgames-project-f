using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 노드에 달린 장비 몸체(찌·봉돌·바늘)의 크기 값: 저항·부력·지면 접촉 계산에 씀
    // 질량은 RigNode 가 가짐. 기본값(default)은 크기가 없는 점 (저항·부력 없음)
    public readonly struct RigBody
    {
        public const float MinHeight = 0.001f;  // 잠긴 비율을 재는 높이 하한 (m)

        public readonly float Diameter;         // 저항을 계산하는 구의 지름 (m), 0 이면 저항 없음
        public readonly float DragScale;        // 저항 배율 (구가 아닌 모양 보정)
        public readonly float Volume;           // 다 잠겼을 때 밀어내는 물의 부피 (m³), 0 이면 부력 없음
        public readonly float Height;           // 세로 길이 (m): 수면이 이 구간을 지나는 동안 잠긴 비율이 0 → 1
        public readonly float Center;           // 몸체 중심이 노드보다 위에 있는 높이 (m, 아래면 음수)
        public readonly float GroundFriction;   // 지면 마찰 계수
        public readonly float SurfaceDamping;   // 수면 감쇠 (N·s/m): 수면에 걸쳐 있는 동안 세로 속도에 비례하는 저항 (물결로 잃는 에너지)

        // 잠긴 비율을 재는 높이 (하한 적용)
        public float SubmergeHeight => Mathf.Max(MinHeight, Height);
        // 몸체 바닥이 노드보다 아래에 있는 거리 (m): 지면에서 노드를 이만큼 띄움
        public float BottomOffset => Mathf.Max(0f, Height * 0.5f - Center);

        public RigBody(float diameter, float volume, float height, float center = 0f, float dragScale = 1f, float groundFriction = 0f, float surfaceDamping = 0f)
        {
            Diameter = MathUtility.NonNegative(diameter);
            Volume = MathUtility.NonNegative(volume);
            Height = MathUtility.NonNegative(height);
            Center = MathUtility.OrDefault(center, 0f);
            DragScale = MathUtility.NonNegative(dragScale);
            GroundFriction = MathUtility.NonNegative(groundFriction);
            SurfaceDamping = MathUtility.NonNegative(surfaceDamping);
        }

        // 같은 부피의 구로 만든 몸체 (봉돌처럼 재질 밀도가 정해진 장비)
        public static RigBody Sphere(float mass, float density, float groundFriction = 0f)
        {
            if (MathUtility.IsPositive(mass) == false || MathUtility.IsPositive(density) == false)
                return default;

            float volume = mass / density;
            float diameter = 2f * Mathf.Pow(volume * 3f / (4f * Mathf.PI), 1f / 3f);
            return new RigBody(diameter, volume, diameter, 0f, 1f, groundFriction);
        }
    }
}
