
using R3;
using UnityEngine;
using UnityEngine.InputSystem;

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

            void ChangeCastingMotion(CastingType type)
            {
                Actor.Character.SetParameter(FishingAnimation.CastingType, (int)type);
                Events.Publish(new FishingEvent.OnCastingTypeChanged() { type = type, leftHandle = Actor.Character.LeftHandle });
            }


            protected override void OnFixedUpdate()
            {
                base.OnFixedUpdate();

                float reelingValue = Input.Reel;
                if (reelingValue > 0f)
                {
                    if (Keyboard.current != null && Keyboard.current.ctrlKey.isPressed)
                    {
                        Actor.Line.Release(reelingValue * Time.fixedDeltaTime);
                    }
                    else
                    {
                        // 릴 감기
                        if (Actor.Line.TotalLength > 1f)
                            Actor.Line.Reeling(reelingValue * Time.fixedDeltaTime);
                    }
                }
            }
        }
    }
}