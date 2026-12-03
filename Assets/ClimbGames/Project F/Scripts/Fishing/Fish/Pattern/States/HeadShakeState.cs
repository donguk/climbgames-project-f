using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishPatternStateMachine
    {
        // 머리 흔들기: 수면 근처 제자리에서 좌우로 (장력 떨림은 꼬리 박동 tailBeatThrustRatio 와 급한 방향 전환으로)
        public class HeadShakeState : FightStateBase
        {
            private float elapsed;
            private float phase;

            protected override FishPatternState State => FishPatternState.HeadShake;
            FishHeadShakeClip Data => Clip as FishHeadShakeClip;

            public HeadShakeState(FishingContext context) : base(context)
            {
            }

            protected override void OnEnter(ClipParam param)
            {
                base.OnEnter(param);

                elapsed = 0f;
                phase = Random.Range(0f, Mathf.PI * 2f);
            }

            protected override Vector3 GetDesiredHeading()
            {
                elapsed += Time.fixedDeltaTime;
                float shakeAngle = Data != null ? Data.shakeAngle : 50f;
                float shakeHz = Data != null ? Data.shakeHz : 2.5f;
                float angle = Mathf.Sin(elapsed * shakeHz * Mathf.PI * 2f + phase) * shakeAngle;
                return Quaternion.AngleAxis(angle, Vector3.up) * AwayDirection;
            }

            // 정답: 감지 않음
            public override bool IsCountered() => IsReeling == false;
        }
    }
}
