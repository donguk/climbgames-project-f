
using UnityEngine;
using R3;

namespace ClimbGames.ProjectF
{
    public partial class FishingStateMachine
    {
        public class FightingState : FishingStateBase
        {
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
                Events.Receive<FishingEvent.OnFishSubmit>().Subscribe(_ => fsm.ChangeState(FishingState.Catching)).AddTo(this);
            }

            protected override void OnExit()
            {
                Actor.Rod.ClearLoad();
                Tension.Clear();

                // 파이팅이 끝나면 지난 줄 힘이 남아 물고기를 계속 끌지 않게
                if (Fish.Body != null)
                    Fish.Body.ClearLineForce();
            }

            protected override void OnFixedUpdate()
            {
                base.OnFixedUpdate();

                HookedFish hookedFish = Fish.Body;
                FishingReel reel = Actor.Reel;
                FishingLine line = Actor.Line;
                if (hookedFish == null)
                    return;

                float reelingValue = Input.Reel;

                // 텐션: 줄 물리(위 base 에서 푼)의 실제 팁 장력(N, 서브스텝 평균)
                // 물고기 장력 노이즈는 HookedFish 가 움직임에 넣어 이 장력에 이미 들어 있음
                Tension.Tick(Time.fixedDeltaTime, line.Body.TipTension, Actor);

                // 드랙: 드랙 힘을 넘으면 넘은 만큼 줄이 풀리고, 그동안 릴링은 약해짐 (장력은 드랙 힘이 상한이라 감아도 끊기지 않음)
                if (Tension.IsDragging)
                {
                    line.Release(reel.DragSpeed * Tension.DragExcess * Time.fixedDeltaTime);
                    reelingValue *= reel.DragReelScale;
                }

                if (reelingValue > 0f)
                    line.Reeling(reelingValue * reel.RetrieveSpeed * Time.fixedDeltaTime);

                // 물고기는 줄 끝(바늘) 구간의 실제 장력으로 위쪽 줄 방향으로 끌려옴
                // 늘어난 양 ≈ 장력 · 줄 길이 / 강성 (줄 전체가 같은 장력으로 늘어난다고 봄, 길이는 solver 의 실제 줄 길이)
                var body = line.Body;
                float endForce = body.GetTension(body.SpanCount - 1);
                float stretch = endForce * Mathf.Max(0.01f, body.Length) / Mathf.Max(0.0001f, line.Stiffness);
                hookedFish.SetLineForce(line.EndPoint.LineDirection, endForce, stretch);

                // 로드 휨은 줄 물리의 팁 스프링이 실제 장력으로 만듦 (따로 SetLoad 하지 않음)
            }
        }
    }
}
