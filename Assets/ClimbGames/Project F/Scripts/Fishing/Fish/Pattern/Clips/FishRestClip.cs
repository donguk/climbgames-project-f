using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 휴식: 힘을 빼고 끌려옴
    [CreateAssetMenu(menuName = "Project F/Pattern Clip/Rest")]
    public class FishRestClip : FishFightClip
    {
        [Tooltip("줄 장력이 물고기 지속 최대 추진력의 이 배율을 넘으면 휴식을 끝내고 다시 도망 (다른 타입 클립으로)")]
        [Range(0f, 5f)] public float breakOutRatio = 1.2f;

        public override FishPatternState Type => FishPatternState.Rest;
    }
}
