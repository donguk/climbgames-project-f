using UnityEngine;
using R3;

namespace ClimbGames.ProjectF
{
    public partial class FishLifeStateMachine
    {
        public class LandedState : LifeStateBase
        {
            public LandedState(FishingPlayer player, FishLifeStateMachine fsm) : base(player, fsm)
            {
            }

            protected override void OnEnter()
            {
                Player.MessageBroker.Publish(new FishingEvent.OnFishSubmit() { hookedFish = Player.Fish });
            }
        }
    }
}