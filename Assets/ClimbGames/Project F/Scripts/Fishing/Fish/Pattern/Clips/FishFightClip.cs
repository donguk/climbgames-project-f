using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 파이팅 클립 (타입별 하위 클래스). 여러 물고기가 같은 asset 을 같이 쓰고, 물고기별 차이는 FishSpec 의 thrustKg·cruiseSpeed 로 줌
    // 물고기는 목표 장력이 없음: 클립은 "어느 방향으로, 얼마나 빠르게 가고 싶고, 최대 얼마나 세게 미는지" 만 정하고 줄 장력은 물리 결과
    // 이름: 기본은 타입 이름 그대로(Run), 변형은 이름을 덧붙임(Run_Fast)
    public abstract class FishFightClip : FishPatternClip
    {
        [Tooltip("원하는 속도: 물고기 cruiseSpeed 대비 (0~2). 줄에 붙잡혀 이 속도가 안 나오면 추진력 상한까지 밂")]
        [Range(0f, 2f)] public float speedRatio = 1f;
        [Tooltip("추진력 상한: 물고기 지속 최대 추진력(thrustKg) 대비 (0~3, 1 초과 = 순간 질주)")]
        [Range(0f, 3f)] public float thrustRatio = 1f;
        [Tooltip("클립 진행(0~1)에 따른 추진력 상한 배율 (순간 시작, 서서히 가속, 맥동)")]
        public AnimationCurve thrustCurve = AnimationCurve.Constant(0f, 1f, 1f);
        [Tooltip("꼬리 박동 진폭 배율 (물고기 tailBeatAmp 에 곱함): 장력 떨림")]
        [Range(0f, 3f)] public float tailBeatScale = 1f;
        [Tooltip("위아래 추진 각도 (deg, + 아래): 목표 깊이 보정에 더함")]
        [Range(-60f, 60f)] public float pitchAngle = 0f;
        [Tooltip("스스로 수면 위로 드러낼 수 있는 몸 높이 비율 (0 = 몸 전체가 물속, 0.15 = 등지느러미, 머리 흔들기는 더 높게). 줄이 들어 올리는 것은 막지 않음")]
        [Range(0f, 0.5f)] public float surfaceBreach = FishLanding.DefaultSurfaceBreach;
        [Tooltip("클립별 예외 스태미나 소모 배율 (기본 1, 순간 질주 비용은 노력 항이 이미 반영)")]
        [Range(0f, 5f)] public float staminaCost = 1f;
        [Tooltip("목표 깊이 비율 범위 (0 = 수면 바로 아래, 1 = 바닥 / 최대 깊이)")]
        public Vector2 depthRange = new Vector2(0.2f, 0.5f);
        [Tooltip("Random 모드 선택 가중치 (x = 1 - 스태미나)")]
        public AnimationCurve weightByStamina = AnimationCurve.Constant(0f, 1f, 1f);

        // 스태미나(0~1)에 따른 가중치 (음수는 0)
        public override float EvaluateWeight(float stamina)
        {
            return weightByStamina != null ? Mathf.Max(0f, weightByStamina.Evaluate(1f - stamina)) : 1f;
        }

        // 클립 진행 t(0~1) 의 추진력 상한 배율 (음수·NaN 은 0)
        public float EvaluateThrust(float t)
        {
            float value = thrustCurve != null && thrustCurve.length > 0 ? thrustCurve.Evaluate(Mathf.Clamp01(t)) : 1f;
            return MathUtility.NonNegative(value);
        }

#if UNITY_EDITOR
        // 깊이 비율 0~1, x <= y
        protected override void OnValidate()
        {
            base.OnValidate();

            float depthMin = Mathf.Clamp01(Mathf.Min(depthRange.x, depthRange.y));
            depthRange = new Vector2(depthMin, Mathf.Clamp(depthRange.y, depthMin, 1f));
        }
#endif
    }
}
