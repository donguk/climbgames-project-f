using UnityEngine;
using UnityEngine.InputSystem;

namespace ClimbGames.ProjectF
{
    public enum FishingState
    {
        Idle,
        Casting,            // 캐스팅 동작
        Waiting,            // 기다림
        Fighting,           // 힘겨루기
        Catching,           // 잡음 연출
        Retrieving,         // 낚시대 회수
    }

    public partial class FishingStateMachine : FSM<FishingState>
    {
        public FishingStateMachine() : base("<color=green>Actor</color>", true)
        {
        }

        public virtual void InitializeAndStart(FishingContext context, FishController fish)
        {
            Initialize(
                (FishingState.Idle, new IdleState(context, fish)),
                (FishingState.Casting, new CastingState(context, fish)),
                (FishingState.Waiting, new WaitingState(context, fish)),
                (FishingState.Fighting, new FightingState(context, fish)),
                (FishingState.Catching, new CatchingState(context, fish)),
                (FishingState.Retrieving, new RetrievingState(context, fish)));

            Start(FishingState.Idle);
        }
    }
}