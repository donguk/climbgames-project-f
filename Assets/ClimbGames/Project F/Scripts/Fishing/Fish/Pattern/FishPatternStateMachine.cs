using UnityEngine;

namespace ClimbGames.ProjectF
{
    public enum FishPatternState
    {
        Run,                // 질주: 플레이어 반대쪽으로 강하게
        SideRun,            // 측면 질주: 줄에 수직으로
        Dive,               // 잠수: 바닥 쪽으로
        HeadShake,          // 머리 흔들기: 제자리에서 좌우로
        Rest,               // 휴식: 힘을 빼고 끌려옴
        Bite,               // 입질: 바늘을 당김
        Landed,             // 땅·얕은 물: 퍼덕임 (시퀀스가 아니라 HookedFish.IsStranded 로 끼어듦, 모든 물고기 공통)
        // 새 값은 끝에 추가 (앞에 넣으면 asset·표에 저장된 정수 값이 바뀜)
    }

    // FishPattern 의 클립 시퀀스를 실행하는 상태 머신 (FishPattern 이 하나를 만들어 물고기마다 재사용)
    // - 상태 인스턴스는 타입마다 하나, 클립은 ClipParam 으로 진입할 때 받음
    // - 같은 타입 클립이 이어지면 같은 상태로 다시 진입 (restartIfSame, onChange 는 타입이 바뀔 때만)
    // - 다음 클립 고르기와 전환은 FishPattern 이 함 (MoveNext / BreakOut), 이 머신은 실행만
    public partial class FishPatternStateMachine : FSM<FishPatternState>
    {
        private FishingContext context;
        private HookedFish fish;
        private FishModel model;
        private FishPattern owner;

        public PatternStateBase Current => CurrentState as PatternStateBase;

        public FishPatternStateMachine() : base("<color=cyan>FishPattern</color>", true)
        {
        }

        // 처음 한 번: 상태 등록, 이벤트 구독
        public void Setup(FishingContext context, FishPattern owner)
        {
            this.context = context;
            this.owner = owner;

            Initialize(
                (FishPatternState.Run, new RunState(context)),
                (FishPatternState.SideRun, new SideRunState(context)),
                (FishPatternState.Dive, new DiveState(context)),
                (FishPatternState.HeadShake, new HeadShakeState(context)),
                (FishPatternState.Rest, new RestState(context)),
                (FishPatternState.Bite, new BiteState(context)),
                (FishPatternState.Landed, new LandedState(context)));

            onChange += OnPatternTypeChanged;
        }

        // 시퀀스마다: 물고기와 데이터를 정하고 첫 클립으로 시작 (fish 는 입질 중이면 null)
        public void Play(HookedFish fish, FishModel model, FishPatternClip first)
        {
            this.fish = fish;
            this.model = model;

            Start(first.Type, new ClipParam(first));
        }

        void OnPatternTypeChanged(FishPatternState state)
        {
            model.SetPatternType(state);
            context.Events.Publish(new FishingEvent.OnFightPatternChanged() { state = state });
        }
    }
}
