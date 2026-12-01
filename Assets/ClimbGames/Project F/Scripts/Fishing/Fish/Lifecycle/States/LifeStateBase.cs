namespace ClimbGames.ProjectF
{
    public partial class FishLifeStateMachine
    {
        public class LifeStateBase : StateBase
        {
            protected FishingPlayer Player { get; private set; }
            protected FishingActor Actor => Player.Actor;
            protected FishPattern Pattern => ((FishLifeStateMachine)fsm).Pattern;

            public LifeStateBase(FishingPlayer player, FishLifeStateMachine fsm) : base(fsm)
            {
                Player = player;
            }
        }
    }
}