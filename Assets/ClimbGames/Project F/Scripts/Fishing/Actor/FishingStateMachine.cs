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

        public virtual void InitializeAndStart(FishingPlayer player)
        {
            Initialize(
                (FishingState.Idle, new IdleState(player, this)),
                (FishingState.Casting, new CastingState(player, this)),
                (FishingState.Waiting, new WaitingState(player, this)),
                (FishingState.Fighting, new FightingState(player, this)),
                (FishingState.Catching, new CatchingState(player, this)),
                (FishingState.Retrieving, new RetrievingState(player, this)));

            Start(FishingState.Idle);
        }
    }
}