
using System;
using R3;

namespace ClimbGames.ProjectF
{
    public partial class FishingStateMachine
    {
        public class RetrievingState : FishingStateBase
        {
            public RetrievingState(FishingContext context, FishController fish) : base(context, fish)
            {
            }

            protected override void OnEnter()
            {
                Actor.Character.SetTrigger(FishingAnimation.PullOut);

                Actor.Character.Animator.OnNormalizedTimeReachedAsObservable(FishingAnimation.PullOut, 0.2f, Actor.Character.BodyLayer).Subscribe(_ =>
                {
                    Events.Publish(new FishingEvent.OnPullOut() { rod = Actor.Rod });
                }).AddTo(this);

                Actor.Character.Animator.OnNormalizedTimeReachedAsObservable(FishingAnimation.PullOut, 0.9f, Actor.Character.BodyLayer).Subscribe(_ =>
                {
                    fsm.ChangeState(FishingState.Idle);
                }).AddTo(this);

                // 물고기 놓아줌 (생애 주기 머신이 Free 로)
                Events.Publish(new FishingEvent.OnRigRetrieved());
            }
        }
    }
}