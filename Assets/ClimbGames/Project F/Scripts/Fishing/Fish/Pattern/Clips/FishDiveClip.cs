using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 잠수: 바닥 쪽으로 (깊이는 depthRange)
    [CreateAssetMenu(menuName = "Project F/Pattern Clip/Dive")]
    public class FishDiveClip : FishFightClip
    {
        [Tooltip("목표 깊이에 닿은 뒤 클립의 이 비율 동안은 바닥 쪽으로 계속 밀며 버팀 (0~1, 그 뒤엔 pitch 없이 깊이 유지)")]
        [Range(0f, 1f)] public float bottomHold = 0.5f;

        public override FishPatternState Type => FishPatternState.Dive;
    }
}
