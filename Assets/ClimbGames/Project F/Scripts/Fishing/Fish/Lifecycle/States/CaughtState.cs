using UnityEngine;
using R3;

namespace ClimbGames.ProjectF
{
    public partial class FishLifeStateMachine
    {
        // 잡힘: 낚시 동작이 회수(Catching)로 넘어가게 알림
        public class CaughtState : LifeStateBase
        {
            public CaughtState(FishingContext context, FishController fish) : base(context, fish)
            {
            }

            protected override void OnEnter()
            {
                Events.Publish(new FishingEvent.OnFishCaught() { hookedFish = Fish.Body });
            }
        }
    }
}
