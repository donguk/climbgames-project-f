namespace ClimbGames.ProjectF
{
    public partial class FishLifeStateMachine
    {
        public class LifeStateBase : StateBase
        {
            private readonly FishingContext context;
            private readonly FishController fish;

            protected PlayerModel Model => context.Model;
            protected LineTensionModel Tension => context.Model.Tension;
            protected MessageBroker Events => context.Events;
            protected FishingActor Actor => context.Actor;
            protected FishingSpot Spot => context.Spot;
            protected FishController Fish => fish;
            protected FishPattern Pattern => fish.Pattern;

            public LifeStateBase(FishingContext context, FishController fish) : base()
            {
                this.context = context;
                this.fish = fish;
            }
        }
    }
}
