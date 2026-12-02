using UnityEngine;
using R3;

namespace ClimbGames.ProjectF
{
    public partial class FishLifeStateMachine
    {
        public class LandedState : LifeStateBase
        {
            public LandedState(FishingContext context, FishController fish) : base(context, fish)
            {
            }

            protected override void OnEnter()
            {
                Events.Publish(new FishingEvent.OnFishCaught() { hookedFish = Fish.Body });
            }
        }
    }
}