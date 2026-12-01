
using R3;

namespace ClimbGames.ProjectF
{
    public partial class FishingStateMachine
    {
        public class CatchingState : FishingStateBase
        {
            public CatchingState(FishingContext context, FishController fish) : base(context, fish)
            {
            }

            protected override void OnEnter()
            {
                Actor.Character.SetTrigger(FishingAnimation.PullOut_Catch);

                Actor.Character.Animator.OnNormalizedTimeReachedAsObservable(FishingAnimation.PullOut_Catch, 0.2f, Actor.Character.BodyLayer).Subscribe(_ =>
                {
                    Events.Publish(new FishingEvent.OnPullOut()
                    {
                        hookedFish = Fish.Body,
                        rod = Actor.Rod
                    });
                }).AddTo(this);

                // 애니메이션 완료
                Actor.Character.Animator.OnStateExitAsObservable(FishingAnimation.PullOut_Catch, Actor.Character.BodyLayer).Subscribe(_ =>
                {
                    Events.Publish(new FishingEvent.OnFishCatched());
                }).AddTo(this);
            }
        }
    }
}