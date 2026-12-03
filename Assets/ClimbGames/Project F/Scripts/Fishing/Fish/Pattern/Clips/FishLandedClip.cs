using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 땅·얕은 물에 올라왔을 때: 퍼덕여 깊은 물 쪽으로 돌아가려 함 (FishSpec.landedClip, 파이팅 시퀀스에는 넣지 않음)
    // 추진 값(speedRatio, thrustRatio)은 몸이 잠긴 만큼만 들어가는 얕은 물 몸부림, 마른 땅에서는 퍼덕임(flop)만
    [CreateAssetMenu(menuName = "Project F/Pattern Clip/Landed")]
    public class FishLandedClip : FishFightClip
    {
        [Tooltip("퍼덕임 간격 범위 (초): 지칠수록 길어짐")]
        public ClipDuration flopInterval = new ClipDuration(0.5f, 1.5f);
        [Tooltip("한 번 퍼덕일 때 튀는 거리: 몸길이 대비 (힘 배율을 곱함)")]
        [Range(0f, 2f)] public float flopDistance = 0.3f;
        [Tooltip("퍼덕임 방향의 위쪽 비율 (0 = 수평으로 미끄러짐, 1 = 제자리 튀기)")]
        [Range(0.05f, 0.95f)] public float flopUpRatio = 0.4f;
        [Tooltip("깊은 물 쪽으로 향하는 정도 (0 = 무작위, 1 = 항상 깊은 쪽)")]
        [Range(0f, 1f)] public float deepBias = 0.7f;
        [Tooltip("땅에서 미끄러지는 정도: 땅에 닿은 스텝마다 줄어드는 속도 비율 (0 = 미끄러움, 1 = 멈춤)")]
        [Range(0f, 1f)] public float groundFriction = 0.6f;

        public override FishPatternState Type => FishPatternState.Landed;

#if UNITY_EDITOR
        protected override void OnValidate()
        {
            base.OnValidate();
            flopInterval = flopInterval.Validated();
        }
#endif
    }
}
