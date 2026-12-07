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

                // 채비 물리(FishingRig)는 이 뒤에 자기 FixedUpdate 에서 풀림: 여기서 읽는 줄 길이·장력은 지난 스텝 값
                // 줄 길이 기록 (값이 바뀔 때만 구독자에게 알림)
                Model.SetLineLength(Actor.Rig.LineLength);
            }
        }
    }
}
