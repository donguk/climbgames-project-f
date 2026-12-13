namespace ClimbGames.ProjectF
{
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
}
