using R3;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishingStateMachine
    {
        // 대기: 채비가 물(또는 땅)에 있고 입질을 기다림. 릴을 감으면 채비가 끌려오고, 다 감으면 회수.
        // 찌가 줄에 들려 물에서 빠지는 것은 채비 물리의 사건(FishingRig.RigLifted → OnBaitLifted)으로 나감
        public class WaitingState : FishingStateBase
        {
            private const float RetrieveLineLength = 1f;    // 줄을 이 길이(m) 아래로 감으면 회수

            public WaitingState(FishingContext context, FishController fish) : base(context, fish)
            {
            }

            protected override void OnEnter()
            {
                // 물고기가 물었을때
                Events.Receive<FishingEvent.OnFishBite>().Subscribe(_ => fsm.ChangeState(FishingState.Fighting)).AddTo(this);
            }

            protected override void OnExit()
            {
                Actor.Rig.SetRetrieveSpeed(0f);
            }

            protected override void OnFixedUpdate()
            {
                base.OnFixedUpdate();

                // 릴 감기 (감기 시작하면 던진 뒤의 프리스풀은 끝남)
                FishingRig rig = Actor.Rig;
                float reelingValue = Mathf.Max(0f, Input.Reel);
                rig.SetRetrieveSpeed(reelingValue * Actor.Reel.RetrieveSpeed);

                // 다 감았으면 회수: 찌 채비는 찌 위치까지만 감기므로 줄 길이만으로는 판정할 수 없음
                if (reelingValue > 0f && (rig.IsFullyReeled || rig.LineLength < RetrieveLineLength))
                    fsm.ChangeState(FishingState.Retrieving);
            }
        }
    }
}
