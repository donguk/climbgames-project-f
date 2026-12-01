using R3;

namespace ClimbGames.ProjectF
{
    // 플레이어 한 명의 런타임 상태 (UI·연출이 구독, 원격 플레이어 동기화 대상)
    public class PlayerModel
    {
        private readonly int id;
        private readonly FishModel fish;    // 소유는 FishController, 여기서는 상태·UI 가 읽을 참조만 공개
        private readonly FishingGear gear;  // 지금 쓰는 줄·릴·로드
        private readonly FishingInput input = new FishingInput();
        private readonly LineTensionModel tension = new LineTensionModel();

        private ReactiveProperty<float> lineLength = new ReactiveProperty<float>();
        private ReactiveProperty<CastingType> castingType = new ReactiveProperty<CastingType>();
        private ReactiveProperty<FishingState> fishingState = new ReactiveProperty<FishingState>();

        public int ID => id;
        public FishModel Fish => fish;
        public FishingGear Gear => gear;
        public FishingInput Input => input;
        public LineTensionModel Tension => tension;
        public ReadOnlyReactiveProperty<float> LineLength => lineLength;
        public ReadOnlyReactiveProperty<CastingType> CastingType => castingType;
        public ReadOnlyReactiveProperty<FishingState> FishingState => fishingState;

        public PlayerModel(int id, FishModel fish, FishingGear gear)
        {
            this.id = id;
            this.fish = fish;
            this.gear = gear;
        }

        public void SetLineLength(float value)
        {
            lineLength.Value = value;
        }

        public void ChangeCastingType(CastingType value)
        {
            castingType.Value = value;
        }

        public void ChangeActorState(FishingState value)
        {
            fishingState.Value = value;
        }
    }
}
