using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 휴식: 힘을 빼고 끌려옴
    [CreateAssetMenu(menuName = "Project F/Pattern Clip/Rest")]
    public class FishRestClip : FishFightClip
    {
        [Tooltip("줄 장력이 물고기 최대 당김(pullKg)의 이 비율을 넘으면 휴식을 끝내고 다시 도망 (Run 우선)")]
        [Range(0f, 1f)] public float breakOutTension = 0.9f;

        public override FishPatternState Type => FishPatternState.Rest;
    }
}
