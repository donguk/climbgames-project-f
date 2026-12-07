using R3;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 지금 물고기 한 마리의 메모리 데이터 (FishingPlayer 가 하나를 만들어 재사용)
    // 흐름: Initialize(id) → Begin(바늘 물었을 때) → End(회수·도망)
    // HookedFish 와 FishPatternStateMachine 은 이 데이터로 움직임 (클립 asset 은 FishPattern 이 가짐)
    // - 바뀔 때만 반응하면 되는 값(물고기 유무, 파이팅 상태)은 ReactiveProperty
    // - 매 프레임 바뀌는 값(스태미나)은 plain: UI 는 Update 에서 읽음
    public class FishModel
    {
        private const float ThrustExponent = 1.5f;  // 지치면 속도보다 추진력이 더 빨리 줄어듦

        private FishSpec spec;
        private float stamina;                  // 0~1
        private float taut;                     // 0~1, 줄 당김 세기 (HookedState 가 매 물리 스텝 갱신, 디버그 표시)
        private float noiseSeed;

        private ReactiveProperty<bool> isHooked = new ReactiveProperty<bool>();
        private ReactiveProperty<FishPatternState> patternType = new ReactiveProperty<FishPatternState>();

        public FishSpec Spec => spec;
        public float Stamina => stamina;
        public float Taut => taut;
        public ReadOnlyReactiveProperty<bool> IsHooked => isHooked;
        public ReadOnlyReactiveProperty<FishPatternState> PatternType => patternType;

        // 스태미나에 따른 힘 배율 (지구력 타입별 탈진 바닥값 ~ 1, 타입별 모양): 원하는 속도·추진력의 공통 바탕
        public float PowerScale
        {
            get
            {
                if (spec == null)
                    return 1f;

                float f = EvaluateEndurance(spec.enduranceType, stamina);
                return Mathf.Lerp(GetExhaustedPower(spec.enduranceType), 1f, f);
            }
        }

        // 스태미나에 따른 추진력 배율 (지치면 속도보다 힘이 더 빨리 줄어듦)
        public float ThrustScale => Mathf.Pow(PowerScale, ThrustExponent);

        // 스태미나 100% 지속 최대 추진력 (N): 몸무게 × thrustToWeightRatio
        public float BaseThrustNewton => spec != null ? Mathf.Max(0.01f, spec.thrustToWeightRatio) * MassKg * FishingPhysics.KgToNewton : 0f;

        // 지금 낼 수 있는 지속 최대 추진력 (N): 기본 추진력 × 스태미나 배율 (클립 thrustRatio 를 곱해 패턴별 상한)
        public float ThrustNewton => BaseThrustNewton * ThrustScale;

        // 지금 지속 최대 속도 (m/s): cruiseSpeedMps × 스태미나 배율 (클립 speedRatio 를 곱해 원하는 속도)
        public float CruiseSpeed => spec != null ? Mathf.Max(0.1f, spec.cruiseSpeedMps) * PowerScale : 0f;

        // 물 저항 계수 (N per (m/s)²): 지속 최대 추진력으로 cruiseSpeedMps 를 낼 때 저항과 비김 (스태미나와 무관한 몸 모양 값)
        public float DragCoefficient => spec != null ? BaseThrustNewton / Mathf.Pow(Mathf.Max(0.1f, spec.cruiseSpeedMps), 2f) : 1f;

        // 몸무게 (kg)
        public float MassKg => spec != null ? Mathf.Max(0.01f, spec.massKg) : 1f;

        // 물속에서 움직일 때의 질량 (kg): 몸무게 + 함께 끌리는 물
        public float EffectiveMass => MassKg * (1f + FishingPhysics.FishAddedMassRatio);

        // 방향 전환 속도: 초당 돌 수 있는 각도 (deg/s)
        public float TurnDegreePerSec => spec != null ? Mathf.Max(1f, spec.turnDegreePerSec) : 180f;

        // 물고기 결정: 기본 데이터를 채움 (엑셀이 생기면 표에서 spec 을 받아 오게만 바꿈)
        public void Initialize(int fishId)
        {
            spec = new FishSpec(fishId);
            stamina = 1f;
            noiseSeed = Random.Range(0f, 1000f);
            isHooked.Value = false;
        }

        // 바늘을 물었을 때 (PatternType 은 FishPatternStateMachine 의 상태 전환에서만 씀)
        public void Begin()
        {
            stamina = 1f;
            taut = 0f;
            isHooked.Value = true;
        }

        // 회수·도망
        public void End()
        {
            taut = 0f;
            isHooked.Value = false;
        }

        // 줄 당김 세기 (0~1, FishingGearBalance.EvaluateTaut): 1 이면 스태미나 대응 보너스 최대
        public void SetTaut(float value)
        {
            taut = float.IsFinite(value) ? Mathf.Clamp01(value) : 0f;
        }

        public void SetPatternType(FishPatternState state)
        {
            patternType.Value = state;
        }

        // 표 값이 NaN 이면 스태미나가 영구히 NaN 이 되므로 무시
        public void DecreaseStamina(float value)
        {
            if (float.IsFinite(value))
                stamina = Mathf.Clamp01(stamina - value);
        }

        public void RecoverStamina(float value)
        {
            if (float.IsFinite(value))
                stamina = Mathf.Clamp01(stamina + value);
        }

        // 꼬리 박동 배율: 1 ± thrustRatio (클립 tailBeatThrustRatio, 추진력에 곱함 → 장력 떨림이 줄 물리로 나옴), 주기는 tailBeatsPerSec
        public float GetTailBeat(float time, float thrustRatio)
        {
            if (spec == null)
                return 1f;

            float amp = Mathf.Clamp01(thrustRatio);
            float hz = Mathf.Max(0f, spec.tailBeatsPerSec);
            return Mathf.Max(0f, 1f + amp * Mathf.Sin((time * hz + noiseSeed) * Mathf.PI * 2f));
        }

        // 지구력 타입별 다 지쳤을 때 남는 힘 (속도 배율)
        static float GetExhaustedPower(FishEnduranceType type)
        {
            switch (type)
            {
                case FishEnduranceType.Stubborn:
                    return 0.3f;    // 막판까지 버팀이 남음
                case FishEnduranceType.Sprinter:
                    return 0.1f;    // 초반 뒤로는 거의 끌려옴
                default:
                    return 0.2f;
            }
        }

        // 지구력 타입별 힘 곡선 f(stamina), 0~1
        static float EvaluateEndurance(FishEnduranceType type, float stamina)
        {
            float s = Mathf.Clamp01(stamina);
            switch (type)
            {
                case FishEnduranceType.Stubborn:
                    return Easing.OutCubic(s);      // 끝까지 버티다 막판에 꺾임
                case FishEnduranceType.Sprinter:
                    return Easing.InCubic(s);       // 초반에 강하고 금방 빠짐
                default:
                    return s;
            }
        }
    }
}
