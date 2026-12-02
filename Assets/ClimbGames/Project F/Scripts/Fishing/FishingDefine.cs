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

    // 장비·물고기 힘과 스태미나 압박에 쓰는 공통 값 (밸런싱이 잦아지면 전역 설정 asset 으로 옮김)
    public static class FishingPhysics
    {
        public const float KgToNewton = 9.81f;
        public const float DefaultDragRatio = 0.3f;     // 드랙 노브 기본값 = 줄 강도의 30% (현실 권장 25~33%, 릴 최대 드랙이 더 낮으면 그 값)
        public const float OverTimeRecoverRate = 1f;    // 장력이 줄 강도 아래면 끊김 누적 시간이 초당 줄어드는 양 (떨림으로 바로 0 이 되지 않게)
        public const float FishAddedMassRatio = 0.2f;   // 물고기가 움직일 때 함께 끌리는 물 질량 (몸무게 대비)
        public const float AnaerobicCost = 2f;          // 지속 최대를 넘는 추진(순간 질주, 무산소)이 지속 추진(유산소)보다 몇 배 빨리 지치게 하는지
        public const float FishThrustResponse = 0.3f;   // 물고기가 원하는 속도로 맞추는 응답 시간 (초): 짧을수록 붙잡혔을 때 바로 최대 추진
        public const float DragStepKg = 0.25f;          // 드랙 노브 한 칸 (kg)
        public const float PressureReference = 0.6f;    // 물고기 힘 대비 장력이 이 비율 이상이면 압박 최대
        public const float PressureExponent = 2f;       // 압박이 모자랄 때 소모가 줄어드는 정도 (장비 열세 페널티)
        public const float RodPowerBendAngle = 60f;     // 로드 파워(kg) 하중일 때 휨 각도 (deg)
    }

    public enum CastingType
    {
        Pitching,
        OverHead,
    }
}