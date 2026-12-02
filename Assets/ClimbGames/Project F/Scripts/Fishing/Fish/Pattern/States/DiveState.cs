using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishPatternStateMachine
    {
        // 잠수: 수평은 지금 방향을 유지하고 바닥 쪽으로 (깊이는 depthRange, 기울기는 pitchAngle)
        // 목표 깊이에 닿은 뒤 남은 시간의 bottomHold 비율 동안은 계속 아래로 밀며 버팀, 그 뒤엔 깊이만 유지
        public class DiveState : FightStateBase
        {
            private const float ReachDistance = 0.2f;   // 목표 깊이에 닿았다고 보는 거리 (m)

            private Vector3 diveDirection;
            private float reachedProgress;              // 목표 깊이에 닿은 클립 진행 (음수면 아직)

            protected override FishPatternState State => FishPatternState.Dive;
            FishDiveClip Data => Clip as FishDiveClip;

            public DiveState(FishingContext context) : base(context)
            {
            }

            protected override void OnEnter(ClipParam param)
            {
                base.OnEnter(param);

                // 지금 방향이 플레이어 쪽이면 바깥으로 꺾음
                Vector3 forward = FishForward;
                diveDirection = Vector3.Dot(forward, AwayDirection) >= 0f ? forward : Vector3.Reflect(forward, AwayDirection);
                reachedProgress = -1f;
            }

            protected override Vector3 GetDesiredHeading() => diveDirection;

            protected override float GetPitchAngle()
            {
                float pitch = base.GetPitchAngle();
                if (Fish == null)
                    return pitch;

                if (reachedProgress < 0f)
                {
                    if (Mathf.Abs(Fish.DepthError) <= ReachDistance)
                        reachedProgress = Progress;
                    return pitch;
                }

                float hold = Data != null ? Mathf.Clamp01(Data.bottomHold) : 0.5f;
                return Progress <= reachedProgress + hold * (1f - reachedProgress) ? pitch : 0f;
            }

            // 정답: 릴을 멈춤
            public override bool IsCountered() => IsReeling == false;
        }
    }
}
