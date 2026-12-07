using R3;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishingStateMachine
    {
        public class CastingState : FishingStateBase
        {
            private const float PitchingAngle = 20f;        // 피칭으로 던지는 각도 (deg)
            private const float OverheadAngle = 40f;        // 오버헤드로 던지는 각도 (deg)
            private const float PitchingIntensity = 0.2f;   // 피칭으로 던지는 거리 (캐스팅 범위 안 비율)

            public CastingState(FishingContext context, FishController fish) : base(context, fish)
            {
            }

            protected override void OnEnter()
            {
                // 케스팅 애니메이션
                Actor.Character.SetTrigger(FishingAnimation.Throw);
                Actor.Character.Animator.OnNormalizedTimeReachedAsObservable(FishingAnimation.Throw, 0.4f, Actor.Character.BodyLayer).Subscribe(_ =>
                {
                    Throw();
                }).AddTo(this);

                // 던진 채비가 땅에 닿았을 경우
                Events.Receive<FishingEvent.OnRigGrounded>().Subscribe(_ => fsm.ChangeState(FishingState.Waiting)).AddTo(this);

                // 던진 채비가 물에 닿았을 경우
                Events.Receive<FishingEvent.OnRigLanded>().Subscribe(_ => fsm.ChangeState(FishingState.Waiting)).AddTo(this);
            }

            // 채비를 캐스팅 범위 안 목표로 던짐: 던지는 속도는 채비 물리(CastPlanner)가 채비를 미리 날려 보고 구함
            // 범위 밖이거나 그 각도로 목표에 닿는 속도를 구하지 못하면 던지지 않고 Idle 로
            public void Throw()
            {
                var segmentInfo = Spot.GetCastingArea(Actor.Character.transform);
                if (segmentInfo.IsValid == false)
                {
                    fsm.ChangeState(FishingState.Idle);
                    return;
                }

                bool isPitching = Model.CastingType.CurrentValue == CastingType.Pitching;
                float angle = isPitching ? PitchingAngle : OverheadAngle;
                float intensity = isPitching ? PitchingIntensity : Input.CastingIntensity;
                Vector3 targetPos = Vector3.Lerp(segmentInfo.startPos, segmentInfo.endPos, intensity);

                FishingRig rig = Actor.Rig;
                if (rig.Cast(targetPos, angle) == false)
                {
                    fsm.ChangeState(FishingState.Idle);
                    return;
                }

                Events.Publish(new FishingEvent.OnCastingThrow() { velocity = rig.LastCast.velocity, target = targetPos });
            }
        }
    }
}
