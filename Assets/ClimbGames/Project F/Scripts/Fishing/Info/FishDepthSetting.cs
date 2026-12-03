namespace ClimbGames.ProjectF
{
    // 물고기가 헤엄칠 수 있는 깊이 (런타임 값: HookedFish 가 FishSpec.maxDepthM 과 몸 크기로 만듦)
    public struct FishDepthSetting
    {
        public float maxDepth;          // 수면에서 최대 깊이 (m)
        public float bottomMargin;      // 바닥 위 여유 (m): 입(줄 끝 점) 아래 배까지 + 바닥 여유
        public float minSwimDepth;      // 헤엄칠 수 있는 최소 여유 수심 (m): 이보다 얕으면 수역 밖
    }
}
