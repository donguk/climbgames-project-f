using R3;

namespace ClimbGames.ProjectF
{
    public enum FishLifeState
    {
        Free,
        Lured,          // 입질: 끝나면 확률로 바늘을 완전히 물거나(Hooked) 놓고 떠남(Free)
        Hooked,         // 바늘을 문 물고기의 파이팅
        Caught,         // 잡힘: 회수(pull-out)로
        Escaped,
    }

    // 물고기의 생애 주기. 각 단계는 OnEnter 에서 FishPattern 의 시퀀스를 다시 설정해서 행동함
    public partial class FishLifeStateMachine : FSM<FishLifeState>
    {
        private readonly FishingContext context;

        public FishLifeStateMachine(FishingContext context) : base("<color=blue>Fish</color>", true)
        {
            this.context = context;

            // 어느 상태에서든 적용되는 전환: 머신이 살아 있는 동안 한 번만 구독 (Dispose 에서 해제)
            // 채비를 회수하면 물고기를 놓아줌 (멈춘 머신은 다시 시작하지 않음)
            context.Events.Receive<FishingEvent.OnRigRetrieved>().Subscribe(_ =>
            {
                if (IsRunning)
                    ChangeState(FishLifeState.Free);
            }).AddTo(this);
        }

        public virtual void InitializeAndStart(FishController fish)
        {
            Initialize(
                (FishLifeState.Free, new FreeState(context, fish)),
                (FishLifeState.Lured, new LuredState(context, fish)),
                (FishLifeState.Hooked, new HookedState(context, fish)),
                (FishLifeState.Caught, new CaughtState(context, fish)),
                (FishLifeState.Escaped, new EscapedState(context, fish)));

            Start(FishLifeState.Free);
        }
    }
}
