using R3;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 플레이어 한 명의 런타임 상태 (UI·연출이 구독, 원격 플레이어 동기화 대상)
    public class PlayerModel
    {
        private readonly int id;
        private readonly FishModel fish;    // 소유는 FishController, 여기서는 상태·UI 가 읽을 참조만 공개
        private FishingGear gear;           // 처음 달 줄·릴·로드 (지금 달린 장비는 FishingRig)
        private RigSetup rig = RigSetup.CreateLeaderRig();   // 처음 달 채비 (줄에 단 장비 조합)
        private readonly FishingInput input = new FishingInput();
        private readonly LineTensionModel tension = new LineTensionModel();

        private ReactiveProperty<float> lineLength = new ReactiveProperty<float>();
        private ReactiveProperty<CastingType> castingType = new ReactiveProperty<CastingType>();
        private ReactiveProperty<FishingState> fishingState = new ReactiveProperty<FishingState>();
        private ReactiveProperty<float> dragKg = new ReactiveProperty<float>();     // 드랙 노브 (kg), 파이팅 중에도 바뀜
        private ReactiveProperty<float> dragWarningKg = new ReactiveProperty<float>(float.MaxValue);  // 줄 강도 (kg): 노브가 이 값 이상이면 드랙이 줄을 지켜 주지 못함
        private float maxDragKg;        // 노브 상한 (kg): 달린 릴의 최대 드랙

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
        public ReadOnlyReactiveProperty<float> DragWarningKg => dragWarningKg;
        public bool IsDragOverLine => dragKg.Value >= dragWarningKg.Value;

        public PlayerModel(int id, FishModel fish, FishingGear gear)
        {
            this.id = id;
            this.fish = fish;
            this.gear = gear;
        }

        // 채비 씬에서 고른 장비와 채비. 다음에 낚시 캐릭터를 만들 때(FishingActor.Initialize) 달림
        public void SetTackle(FishingGear gear, RigSetup rig)
        {
            if (gear == null || rig == null)
                return;

            this.gear = gear;
            this.rig = rig.Clone();
        }

        // 드랙 노브 (kg): 0 ~ 달린 릴의 최대 드랙
        public void SetDrag(float kg)
        {
            if (float.IsFinite(kg))
                dragKg.Value = Mathf.Clamp(kg, 0f, maxDragKg);
        }

        // 달린 장비가 정하는 노브 범위: maxKg 릴 최대 드랙 (릴이 없으면 0), warningKg 줄 강도 (노브가 이 값 이상이면 경고)
        public void SetDragRange(float maxKg, float warningKg)
        {
            maxDragKg = MathUtility.NonNegative(maxKg);
            dragWarningKg.Value = MathUtility.PositiveOr(warningKg, float.MaxValue);
            SetDrag(dragKg.Value);
        }

        // 노브를 steps 칸 돌림 (+: 조임, -: 풂)
        public void AdjustDrag(int steps)
        {
            SetDrag(dragKg.Value + steps * FishingPhysics.DragStepKg);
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
