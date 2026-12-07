using R3;
using UnityEngine;
using UnityEngine.InputSystem;

namespace ClimbGames.ProjectF
{
    public partial class FishLifeStateMachine
    {
        public class FreeState : LifeStateBase
        {
            public FreeState(FishingContext context, FishController fish) : base(context, fish)
            {
            }

            protected override void OnEnter()
            {
                // 삭제
                Fish.Despawn();

                // 물고기가 bite 가능한 경우 접근
                //Events.Receive<FishingEvent.OnHookGrounded>().Subscribe(_ => fsm.ChangeState(FishLifeState.Lured)).AddTo(this);
                //Events.Receive<FishingEvent.OnBobberLandedWater>().Subscribe(_ => fsm.ChangeState(FishLifeState.Lured)).AddTo(this);
            }
        }
    }
}