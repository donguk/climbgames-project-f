
using System;
using R3;

namespace ClimbGames.ProjectF
{
    public partial class FishingStateMachine
    {
        public class RetrievingState : FishingStateBase
        {
            public RetrievingState(FishingPlayer player, FishingStateMachine fsm) : base(player, fsm)
            {
            }

            protected override void OnEnter()
            {
                Actor.Character.SetTrigger(FishingAnimation.PullOut);

                Actor.Character.Animator.OnNormalizedTimeReachedAsObservable(FishingAnimation.PullOut, 0.2f, Actor.Character.BodyLayer).Subscribe(_ =>
                {
                    Player.MessageBroker.Publish(new FishingEvent.OnPullOut() { rod = Actor.Rod });
                }).AddTo(this);

                Actor.Character.Animator.OnNormalizedTimeReachedAsObservable(FishingAnimation.PullOut, 0.9f, Actor.Character.BodyLayer).Subscribe(_ =>
                {
                    fsm.ChangeState(FishingState.Idle);
                }).AddTo(this);

                // 물고기 상태 idle
                Player.FishLifeFsm.ChangeState(FishLifeState.Free);
            }
        }
    }
}