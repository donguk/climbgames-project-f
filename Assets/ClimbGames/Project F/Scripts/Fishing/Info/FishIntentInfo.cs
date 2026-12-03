using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 파이팅 상태가 HookedFish 에 전달하는 물고기의 의도
    // 물고기는 목표 장력이 없음: 방향·원하는 속도·추진력 상한만 정하고, 줄 장력은 줄 물리의 결과
    public struct FishIntentInfo
    {
        public FishPatternState state;

        /// <summary>
        /// 헤엄 방향 (수평, 수역 조향이 끝난 값)
        /// </summary>
        public Vector3 heading;

        /// <summary>
        /// 원하는 속도 (m/s): 줄에 붙잡혀 이 속도가 안 나오면 추진력 상한까지 밂
        /// </summary>
        public float desiredSpeed;

        /// <summary>
        /// 추진력 상한 (N)
        /// </summary>
        public float maxThrust;

        /// <summary>
        /// 목표 깊이 비율 (0 = 수면 바로 아래, 1 = 바닥 / 최대 깊이)
        /// </summary>
        public float depthRatio;

        /// <summary>
        /// 위아래 추진 각도 (deg, + 아래)
        /// </summary>
        public float pitchAngle;

        /// <summary>
        /// 꼬리 박동으로 추진력이 흔들리는 비율 (0~1)
        /// </summary>
        public float tailBeatThrustRatio;

        /// <summary>
        /// 스스로 수면 위로 드러낼 수 있는 몸 높이 비율 (0 = 몸 전체가 물속, 위로 미는 추진력을 그만큼에서 막음)
        /// </summary>
        public float surfaceBreach;
    }
}
