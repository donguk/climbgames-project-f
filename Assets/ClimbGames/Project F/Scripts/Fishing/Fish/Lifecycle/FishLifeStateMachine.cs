namespace ClimbGames.ProjectF
{
    public enum FishLifeState
    {
        Free,
        Lured,          // 입질: 끝나면 확률로 바늘을 완전히 물거나(Fight) 놓고 떠남(Idle)
        Hooked,         // 바늘을 문 물고기의 파이팅
        Landed,
        Escaped,
    }

    // 물고기의 생애 주기. 각 단계는 OnEnter 에서 FishPattern 의 시퀀스를 다시 설정해서 행동함
    public partial class FishLifeStateMachine : FSM<FishLifeState>
    {
        private readonly FishPattern pattern = new FishPattern();

        public FishPattern Pattern => pattern;

        public FishLifeStateMachine() : base("<color=blue>Fish</color>", false)
        {
        }

        public virtual void InitializeAndStart(FishingPlayer player)
        {
            Initialize(
                (FishLifeState.Free, new FreeState(player, this)),
                (FishLifeState.Lured, new LuredState(player, this)),
                (FishLifeState.Hooked, new HookedState(player, this)),
                (FishLifeState.Landed, new LandedState(player, this)),
                (FishLifeState.Escaped, new EscapedState(player, this)));

            Start(FishLifeState.Free);
        }
    }
}
