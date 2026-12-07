
using R3;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishingStateMachine
    {
        public class IdleState : FishingStateBase
        {
            public IdleState(FishingContext context, FishController fish) : base(context, fish)
            {
            }

            protected override void OnEnter()
            {
                PlayerModel model = Model;
                model.CastingType.Subscribe(_ => ChangeCastingMotion(_)).AddTo(this);

                Actor.Character.SetTrigger(FishingAnimation.Idle);
                Events.Receive<FishingEvent.OnCastingStarted>().Subscribe(_ => fsm.ChangeState(FishingState.Casting)).AddTo(this);
            }

            // Idle 진입 때 (처음, 회수 후 복귀 포함)와 캐스팅 타입이 바뀔 때: 채비를 대기 자세로
            // 피칭은 왼손이 바늘 위 줄을 잡고, 오버헤드는 손을 놓고 줄을 짧게 감음
            void ChangeCastingMotion(CastingType type)
            {
                Actor.Character.SetParameter(FishingAnimation.CastingType, (int)type);

                FishingRig rig = Actor.Rig;
                rig.DetachFish();
                rig.ClearEndPull();
                rig.SetRetrieveSpeed(0f);
                if (type != CastingType.Pitching || rig.HoldByHand(Actor.Character.LeftHandle) == false)
                    rig.ReleaseHand();

                Events.Publish(new FishingEvent.OnCastingTypeChanged() { type = type });
            }
        }
    }
}