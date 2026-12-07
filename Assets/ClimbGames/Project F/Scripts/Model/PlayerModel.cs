using R3;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 플레이어 한 명의 런타임 상태 (UI·연출이 구독, 원격 플레이어 동기화 대상)
    public class PlayerModel
    {
        private readonly int id;
        private readonly FishModel fish;    // 소유는 FishController, 여기서는 상태·UI 가 읽을 참조만 공개
        private readonly FishingGear gear;  // 지금 쓰는 줄·릴·로드
        private RigSetup rig = RigSetup.CreateBobberRig();   // 지금 쓰는 채비 (줄에 단 장비 조합)
        private readonly FishingInput input = new FishingInput();
        private readonly LineTensionModel tension = new LineTensionModel();

        private ReactiveProperty<float> lineLength = new ReactiveProperty<float>();
        private ReactiveProperty<CastingType> castingType = new ReactiveProperty<CastingType>();
        private ReactiveProperty<FishingState> fishingState = new ReactiveProperty<FishingState>();
        private ReactiveProperty<float> dragKg = new ReactiveProperty<float>();     // 드랙 노브 (kg), 파이팅 중에도 바뀜
        private float dragWarningKg = float.MaxValue;                               // 노브가 이 값 이상이면 드랙이 줄을 지켜 주지 못함

        public int ID => id;
        public FishModel Fish => fish;
        public FishingGear Gear => gear;
        public RigSetup Rig => rig;
        public FishingInput Input => input;
        public LineTensionModel Tension => tension;
        public ReadOnlyReactiveProperty<float> LineLength => lineLength;
        public ReadOnlyReactiveProperty<CastingType> CastingType => castingType;
        public ReadOnlyReactiveProperty<FishingState> FishingState => fishingState;
        public ReadOnlyReactiveProperty<float> DragKg => dragKg;
        public float DragWarningKg => dragWarningKg;
        public bool IsDragOverLine => dragKg.Value >= dragWarningKg;

        public PlayerModel(int id, FishModel fish, FishingGear gear)
        {
            this.id = id;
            this.fish = fish;
            this.gear = gear;
            ResetDrag();
        }

        // 드랙 노브를 장비 기본값으로 (줄 강도 × DefaultDragRatio, 릴 최대 드랙 이하)
        public void ResetDrag()
        {
            SetDrag(gear != null ? gear.DefaultDragKg : 0f);
        }

        // 드랙 노브 (kg): 0 ~ 릴 최대 드랙
        public void SetDrag(float kg)
        {
            if (float.IsFinite(kg) == false)
                return;

            float max = gear != null ? gear.MaxDragKg : float.MaxValue;   // 장비가 없으면 릴 컴포넌트가 상한을 막음
            dragKg.Value = Mathf.Clamp(kg, 0f, max);
        }

        // 노브를 steps 칸 돌림 (+: 조임, -: 풂)
        public void AdjustDrag(int steps)
        {
            SetDrag(dragKg.Value + steps * FishingPhysics.DragStepKg);
        }

        // 줄 강도 (kg): 노브가 이 값 이상이면 경고
        public void SetDragWarning(float kg)
        {
            dragWarningKg = MathUtility.PositiveOr(kg, float.MaxValue);
        }

        // 채비를 바꿈: 다음에 채비를 만들 때(FishingActor.Initialize)부터 적용
        public void SetRig(RigSetup value)
        {
            if (value != null)
                rig = value;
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
