using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 평평한 환경: 수평 수면, 평면 지면(기울기 가능), 어디서나 같은 바람·물살
    // 테스트와, 씬 정보 없이 미리 돌려 보는 계산의 기본값으로 씀
    public class FlatEnvironment : IFishingEnvironment
    {
        private const float MinNormalY = 0.01f;     // 지면 법선의 위쪽 성분 하한 (이보다 누운 면은 수평으로 봄)

        private bool hasWater;
        private float waterHeight;
        private bool hasGround;
        private Vector3 groundPoint;                // 지면이 지나는 한 점
        private Vector3 groundNormal = Vector3.up;
        private Vector3 wind;
        private Vector3 current;

        public bool HasWater => hasWater;
        public float WaterHeight => waterHeight;
        public bool HasGround => hasGround;
        public Vector3 GroundPoint => groundPoint;
        public Vector3 GroundNormal => groundNormal;

        public Vector3 Wind
        {
            get => wind;
            set => wind = value.IsFinite() ? value : Vector3.zero;
        }

        public Vector3 Current
        {
            get => current;
            set => current = value.IsFinite() ? value : Vector3.zero;
        }

        public void SetWater(float height)
        {
            hasWater = float.IsFinite(height);
            waterHeight = hasWater ? height : 0f;
        }

        public void ClearWater()
        {
            hasWater = false;
        }

        // 수평 지면
        public void SetGround(float height)
        {
            SetGround(new Vector3(0f, height, 0f), Vector3.up);
        }

        // point 를 지나고 법선이 normal 인 지면
        public void SetGround(Vector3 point, Vector3 normal)
        {
            hasGround = point.IsFinite();
            groundPoint = hasGround ? point : Vector3.zero;

            bool isValid = normal.IsFinite() && normal.sqrMagnitude > 1e-12f && normal.normalized.y >= MinNormalY;
            groundNormal = isValid ? normal.normalized : Vector3.up;
        }

        public void ClearGround()
        {
            hasGround = false;
        }

        public EnvironmentSample Sample(Vector3 position)
        {
            // 평면 위에서 (x, z) 가 같은 점의 높이
            float groundHeight = groundPoint.y
                - (groundNormal.x * (position.x - groundPoint.x) + groundNormal.z * (position.z - groundPoint.z)) / groundNormal.y;

            return new EnvironmentSample
            {
                HasWater = hasWater,
                WaterHeight = waterHeight,
                HasGround = hasGround,
                GroundHeight = groundHeight,
                GroundNormal = groundNormal,
                Wind = wind,
                Current = current,
            };
        }
    }
}
