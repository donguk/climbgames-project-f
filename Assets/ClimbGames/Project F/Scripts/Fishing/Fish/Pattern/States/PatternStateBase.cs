using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 패턴 상태에 넘기는 클립
    public readonly struct ClipParam : FSM.IStateParam
    {
        public readonly FishPatternClip clip;

        public ClipParam(FishPatternClip clip)
        {
            this.clip = clip;
        }
    }

    public partial class FishPatternStateMachine : FSM<FishPatternState>
    {
        // 모든 클립 공통: 클립, 재생 타이머
        public abstract class PatternStateBase : StateBase<ClipParam>
        {
            private readonly FishingContext context;
            private NormalizedTimer timer = new NormalizedTimer();

            protected FishingInput Input => context.Model.Input;
            protected FishingGear Gear => context.Model.Gear;
            protected LineTensionModel Tension => context.Model.Tension;
            protected FishingActor Actor => context.Actor;
            protected FishingSpot Spot => context.Spot;
            protected FishPatternStateMachine Machine => fsm as FishPatternStateMachine;
            protected FishPattern Pattern => Machine.owner;
            protected FishModel Model => Machine.model;
            protected FishSpec Spec => Machine.model.Spec;

            public FishPatternClip Clip { get; private set; }

            protected abstract FishPatternState State { get; }

            public PatternStateBase(FishingContext context) : base()
            {
                this.context = context;
            }

            // 클립 시작: 다른 타입에서 들어올 때도, 같은 타입을 다시 시작할 때도 여기로
            // 하위 상태는 override 해서 첫 줄에서 base.OnEnter(param) 를 부르고 (Clip, 타이머 준비) 자기 시작 값을 정함
            protected override void OnEnter(ClipParam param)
            {
                Clip = param.clip;
                timer.Reset(Clip != null ? Clip.duration.Pick() : 1f);
            }

            // 순서 고정: 타이머 → OnProgress → (하위 상태가 바꾸지 않았고) 끝났으면 다음 클립 (MoveNext 는 항상 마지막)
            protected sealed override void OnFixedUpdate()
            {
                timer.Update(Time.fixedDeltaTime);

                // 하위 상태가 이미 다음 패턴으로 바꿨으면 (Rest 탈출 등) 끝
                if (OnProgress(timer.Value))
                    return;

                if (timer.IsCompleted)
                    Pattern.MoveNext();
            }

            // 매 스텝, t = 클립 진행률 0~1 (타이머 갱신 뒤). 이 안에서 패턴을 바꿨으면 true
            protected virtual bool OnProgress(float t) => false;
        }
    }
}
