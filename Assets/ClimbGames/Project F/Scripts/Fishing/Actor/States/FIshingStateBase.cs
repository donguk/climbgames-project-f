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

            // 캐릭터(로드 자세)는 프레임마다 움직임: 고정 스텝에서만 움직이면 렌더 프레임과 어긋나(60fps 에서 6프레임마다 멈춤)
            // 화면이 끊기고, 로드 끝이 멈췄다 튀어 늘어진 화면 줄에 물결이 생김
            protected override void OnUpdate()
            {
                // 회전
                Actor.Character.UpdateRotation(Input.Pan, Input.Tilt);

                // 이동
                Actor.Character.UpdatePosition(Input.Movement, Time.deltaTime);
            }

            protected override void OnFixedUpdate()
            {
                // 채비 물리(FishingRig)는 이 뒤에 자기 FixedUpdate 에서 풀림: 여기서 읽는 줄 길이·장력은 지난 스텝 값
                // 줄 길이 기록 (값이 바뀔 때만 구독자에게 알림)
                Model.SetLineLength(Actor.Rig.LineLength);
            }
        }
    }
}
