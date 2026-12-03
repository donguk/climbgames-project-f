using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 휴식: 힘을 빼고 끌려옴 (세게 당기면 일찍 끝남 RestState.IsRestBreak, 감지 않으면 회복 FishSpec.staminaRecoveryRatePerSec)
    [CreateAssetMenu(menuName = "Project F/Pattern Clip/Rest")]
    public class FishRestClip : FishFightClip
    {
        public override FishPatternState Type => FishPatternState.Rest;
    }
}
