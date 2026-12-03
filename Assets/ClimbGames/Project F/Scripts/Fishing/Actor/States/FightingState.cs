
using UnityEngine;
using R3;

namespace ClimbGames.ProjectF
{
    public partial class FishingStateMachine
    {
        // 파이팅: 물고기는 줄 끝 질점이라 줄 물리가 장력·드랙·로드 휨을 같이 품
        // 여기서는 드랙 한계(노브)를 넘기고, 감기 입력으로 줄 길이를 줄이고, 장력 판정을 갱신
        public class FightingState : FishingStateBase
        {
            private const float MinDragForce = 0.01f;   // 드랙 노브를 다 풀었을 때 (N)

            public FightingState(FishingContext context, FishController fish) : base(context, fish)
            {
            }

            protected override void OnEnter()
            {
                // 데이터 초기화
                Tension.Reset();

                // 물고기 도망
                Events.Receive<FishingEvent.OnFishFlee>().Subscribe(_ => fsm.ChangeState(FishingState.Waiting)).AddTo(this);

                // 물고기 잡음
                Events.Receive<FishingEvent.OnFishCaught>().Subscribe(_ => fsm.ChangeState(FishingState.Catching)).AddTo(this);
            }

            protected override void OnExit()
            {
                Actor.Rod.ClearLoad();
                Actor.Line.Body.SetTensionRelease(0f);
                Tension.Clear();
            }

            protected override void OnFixedUpdate()
            {
                FishingLine line = Actor.Line;

                // 드랙 한계는 줄 물리(아래 base 에서 푸는) 안에서 동작: 장력이 드랙 힘을 넘으면 넘은 만큼 팁에서 줄이 풀림
                // 노브는 파이팅 중에도 바뀌므로 매 스텝 넘김
                // (노브 0 이 "드랙 없음 = 잠금" 이 되지 않게 아주 작은 값으로)
                line.Body.SetTensionRelease(Mathf.Max(MinDragForce, Actor.Reel.DragForce));

                base.OnFixedUpdate();

                if (Fish.Body == null)
                    return;

                // 텐션: 이번 Step 팁 장력 최대값 (N, 짧은 충격까지)
                Tension.Tick(Time.fixedDeltaTime, line.Body.Tip.LowerTension, line.Body.ReleasedLength, Actor);

                // 감기: 줄 길이를 줄임 (드랙이 미끄러지는 중이면 그만큼 다시 풀려 나가 결과적으로 덜 감김)
                float reelingValue = Input.Reel;
                if (reelingValue > 0f)
                    line.Reeling(reelingValue * Actor.Reel.RetrieveSpeed * Time.fixedDeltaTime);

                // 로드 휨은 줄 물리의 팁 스프링이 실제 장력으로 만듦 (따로 SetLoad 하지 않음)
            }
        }
    }
}
