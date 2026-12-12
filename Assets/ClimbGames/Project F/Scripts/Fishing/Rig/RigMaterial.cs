namespace ClimbGames.ProjectF
{
    // 장비 몸체가 땅 · 수면에 닿았을 때의 반응 값: 노드와 경첩 몸체(찌)가 함께 씀
    // 기본값(default)은 마찰 · 감쇠 없음
    public readonly struct RigMaterial
    {
        public readonly float GroundFriction;   // 지면 마찰 계수 (정지 · 미끄럼 같은 값)
        public readonly float SurfaceDamping;   // 수면 감쇠 (N·s/m): 수면에 걸쳐 있는 동안 세로 속도에 비례하는 저항 (물결로 잃는 에너지)

        public RigMaterial(float groundFriction, float surfaceDamping = 0f)
        {
            GroundFriction = MathUtility.NonNegative(groundFriction);
            SurfaceDamping = MathUtility.NonNegative(surfaceDamping);
        }
    }
}
