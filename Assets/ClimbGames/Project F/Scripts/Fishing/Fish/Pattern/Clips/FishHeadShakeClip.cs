using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 머리 흔들기: 제자리에서 좌우로
    [CreateAssetMenu(menuName = "Project F/Pattern Clip/Head Shake")]
    public class FishHeadShakeClip : FishFightClip
    {
        [Tooltip("플레이어 반대 방향 기준 좌우로 흔드는 각도 (도)")]
        [Range(0f, 90f)] public float shakeAngle = 50f;
        [Tooltip("흔드는 빠르기 (Hz)")]
        [Range(0.2f, 8f)] public float shakeHz = 2.5f;

        public override FishPatternState Type => FishPatternState.HeadShake;
    }
}
