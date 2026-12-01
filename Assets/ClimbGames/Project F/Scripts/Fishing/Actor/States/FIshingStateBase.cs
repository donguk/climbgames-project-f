using UnityEngine;

namespace ClimbGames.ProjectF
{
    public partial class FishingStateMachine : FSM<FishingState>
    {
        public abstract class FishingStateBase : StateBase
        {
            private readonly FishingContext context;
            private readonly FishController fish;

            protected PlayerModel Model => context.Model;
            protected FishingInput Input => context.Model.Input;
            protected LineTensionModel Tension => context.Model.Tension;
            protected MessageBroker Events => context.Events;
            protected FishingActor Actor => context.Actor;
            protected FishingSpot Spot => context.Spot;
            protected FishController Fish => fish;

            protected FishingStateBase(FishingContext context, FishController fish) : base()
            {
                this.context = context;
                this.fish = fish;
            }

            protected override void OnFixedUpdate()
            {
                // 회전
                Actor.Character.UpdateRotation(Input.Pan, Input.Tilt);

                // 이동
                Actor.Character.UpdatePosition(Input.Movement, Time.fixedDeltaTime);

                // 라인 업데이트 (로드 팁 휨도 같이 풂)
                Actor.Line.UpdateLine(Time.fixedDeltaTime);

                // 줄 길이 기록 (값이 바뀔 때만 구독자에게 알림, 상태가 이 뒤에 감고 푼 양은 다음 스텝에 반영)
                Model.SetLineLength(Actor.Line.TotalLength);
            }
        }
    }
}
