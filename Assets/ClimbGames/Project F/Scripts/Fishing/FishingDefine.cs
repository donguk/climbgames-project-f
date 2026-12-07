using UnityEngine;

namespace ClimbGames.ProjectF
{
    public static class FishingLayer
    {
        public static int Water = LayerMask.NameToLayer("Water");
        public static int Ground = LayerMask.NameToLayer("Ground");
    }

    public static class FishingAnimation
    {
        public const string BodyLayer = "Full Body";
        public const string ArmsLayer = "Arms";

        public const string CastingType = "CastingType";
        public const string Idle = "Idle";
        public const string Throw = "Throw";
        public const string PullOut = "PullOut";
        public const string PullOut_Catch = "PullOut_Catch";
    }

    // 장비·물고기 힘에 쓰는 공통 값 (밸런싱이 잦아지면 전역 설정 asset 으로 옮김)
    public static class FishingPhysics
    {
        public const float KgToNewton = 9.81f;
        public const float DefaultDragRatio = 0.3f;     // 드랙 노브 기본값 = 줄 강도의 30% (현실 권장 25~33%, 릴 최대 드랙이 더 낮으면 그 값)
        public const float OverTimeRecoverRate = 1f;    // 장력이 줄 강도 아래면 끊김 누적 시간이 초당 줄어드는 양 (떨림으로 바로 0 이 되지 않게)
        public const float FishAddedMassRatio = 0.2f;   // 물고기가 움직일 때 함께 끌리는 물 질량 (몸무게 대비)
        public const float FishThrustResponse = 0.3f;   // 물고기가 원하는 속도로 맞추는 응답 시간 (초): 짧을수록 붙잡혔을 때 바로 최대 추진
        public const float DragStepKg = 0.25f;          // 드랙 노브 한 칸 (kg)
        public const float RodPowerBendAngle = 60f;     // 로드 파워(kg) 하중일 때 휨 각도 (deg)
        public const float RodLightDeflectionRatio = 0.03f; // 로드 적정 채비 무게(g) 하중일 때 팁 처짐 / 로드 길이 (새 채비 물리)
        public const float RodPowerDeflectionRatio = 0.6f;  // 로드 파워(kg) 하중일 때 팁 처짐 / 로드 길이 (새 채비 물리)
        public const float FishBottomClearance = 0.1f;  // 물고기 배 아래 바닥 여유 (m): 입 기준 등 높이에 더해 바닥 여유가 됨
        public const float FishMinSwimBodyRatio = 1f;   // 헤엄칠 수 있는 최소 여유 수심 (몸 높이 배수): 작은 물고기일수록 얕은 물로 들어감
    }

    // 장비(줄 당김)가 물고기에 주는 영향 값
    public static class FishingGearBalance
    {
        public const float CounterDrainMultiplier = 2f; // 패턴에 대응하며 줄이 팽팽할 때 스태미나가 몇 배 빨리 닳는지
        public const float TautTensionRatio = 0.3f;     // 물고기 줄 점 장력이 기준 장력의 이 비율 이상이면 완전히 팽팽 (스태미나 보너스 최대)
        public const float MinReferenceLineRatio = 0.1f; // 기준 장력 하한: 줄 강도의 이 비율 (드랙을 다 풀어도 이만큼은 당겨야 팽팽)

        // 기준 장력 (N): 지금 장비로 걸 수 있는 최대 장력 (팁 장력이 드랙을 넘으면 줄이 풀리므로 드랙, 줄 강도를 넘지 않음)
        // 드랙을 거의 다 풀어도 줄 강도 × MinReferenceLineRatio 는 당겨야 팽팽하게 (드랙을 풀어 스태미나를 빼는 꼼수 방지)
        public static float GetReferenceForce(float dragForce, float breakForce)
        {
            float lineMax = MathUtility.IsPositive(breakForce) ? breakForce : 0.1f * FishingPhysics.KgToNewton;
            float drag = MathUtility.NonNegative(dragForce);   // NaN 은 0 (드랙을 다 푼 것과 같게 → 하한)
            return Mathf.Clamp(drag, lineMax * MinReferenceLineRatio, lineMax);
        }

        // 스태미나 보너스용 팽팽함 (0~1): 물고기 줄 점 장력이 기준 장력 × TautTensionRatio 이상이면 1 (물고기 힘과 무관, 줄·장비만 봄)
        public static float EvaluateTaut(float fishLineTension, float referenceForce)
        {
            float reference = referenceForce * TautTensionRatio;
            if (MathUtility.IsPositive(reference) == false)
                return 1f;
            return Mathf.Clamp01(MathUtility.NonNegative(fishLineTension) / reference);
        }
    }

    // 물가 랜딩(수면 노출, 땅에 올라옴, 잡힘 판정)과 눕는 연출 값 (추후 Excel 데이터로 이동)
    public static class FishLanding
    {
        // 수면
        public const float DefaultSurfaceBreach = 0.15f;    // 스스로 수면 위로 드러낼 수 있는 몸 높이 비율 (등지느러미만), 클립 surfaceBreach 기본값

        // 땅에 올라옴 (Landed 진입·탈출, 히스테리시스)
        public const float StrandDepthRatio = 0.3f;         // 수심이 몸 높이의 이 비율보다 얕으면 올라옴
        public const float StrandSubmerged = 0.2f;          // 또는 몸 잠김 비율이 이보다 낮으면 올라옴
        public const float StrandEnterTime = 0.2f;          // 올라옴 조건이 이 시간(초) 이어지면 진입
        public const float UnstrandDepthRatio = 1.3f;       // 수심이 몸 높이의 이 비율보다 깊으면 물로 돌아감
        public const float UnstrandSubmerged = 0.5f;        // 그리고 몸 잠김 비율이 이 이상이면 돌아감 (진입 기준과 간격을 둬 깜빡이지 않게)
        public const float UnstrandExitTime = 0.5f;         // 돌아감 조건이 이 시간(초) 이어지면 탈출
        public const float MaxFlopSpeed = 8f;               // 퍼덕임 속도 상한 (m/s): 큰 물고기·낮은 각도에서 줄이 튀지 않게

        // 잡힘 (생애 주기 Hooked → Caught)
        public const float CaughtLineLength = 2.5f;         // 줄을 이 길이(m, 로드 길이 약 2m + 여분) 이하로 감으면 잡힘 (찌 때문에 더 못 감으면 FishingRig.IsFullyReeled 가 대신)

        // 눕는 연출 (보이는 회전만)
        public const float LieRollAngle = 90f;              // 옆으로 눕는 굴림 각 (deg)
        public const float LieDownSpeed = 2f;               // 눕고 일어서는 회전 빠르기 (1/s)
        public const float FlopRollKick = 30f;              // 퍼덕일 때 잠깐 줄어드는 굴림 각 (deg)
    }

    public enum CastingType
    {
        Pitching,
        OverHead,
    }
}