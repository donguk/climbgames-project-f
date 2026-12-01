using UnityEngine;
using R3;

namespace ClimbGames.ProjectF
{
    public partial class FishingStateMachine
    {
        public class WaitingState : FishingStateBase
        {
            public WaitingState(FishingContext context, FishController fish) : base(context, fish)
            {
            }

            protected override void OnEnter()
            {
                // 물고기가 물었을때
                Events.Receive<FishingEvent.OnFishBite>().Subscribe(_ => fsm.ChangeState(FishingState.Fighting)).AddTo(this);
            }

            protected override void OnFixedUpdate()
            {
                base.OnFixedUpdate();

                float reelingValue = Input.Reel;
                if (reelingValue > 0f)
                {
                    // 릴 감기
                    if (Actor.Line.Reeling(reelingValue * Actor.Reel.RetrieveSpeed * Time.fixedDeltaTime) < 1f)
                        fsm.ChangeState(FishingState.Retrieving);
                }

                // 줄에 들려 찌 점이 물에서 빠지면 찌를 줄에 다시 매단다
                if (Actor.Bobber.ShouldBreakOut)
                {
                    Actor.Bobber.BreakOut();
                    Events.Publish(new FishingEvent.OnBaitLifted());
                }

                // 인풋이 없는 경우 약간씩 풀림
                // LineLengthInfo lengthInfo = Actor.Bobber.IsFloating ? Actor.Line.GetLengthInfo(Actor.Bobber.transform) : LineLengthInfo.Default;
                // if (reelingValue <= 0f)
                // {
                //     if (lengthInfo.IsTensioned)
                //         Actor.Line.Release(0.002f);
                // }
            }
        }
    }
}