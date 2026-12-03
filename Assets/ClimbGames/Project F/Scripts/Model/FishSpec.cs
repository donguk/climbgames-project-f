using System;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 물고기 한 종의 기본 데이터 (엑셀 한 행 모양: 열은 평탄하게, 기본 타입·enum·패턴 목록만)
    // 이름에 단위를 붙여, 값만 보고 이 물고기의 크기·힘·움직임을 짐작할 수 있게 함
    // 표 데이터이므로 읽기 전용으로 씀
    [Serializable]
    public class FishSpec
    {
        public int id;
        public string name;

        // 몸 (아래 값들은 이 체장의 대표 개체 기준)
        [Range(1f, 1000f)] public float lengthCm = 40f;         // 기준 체장 (cm, 입 끝 ~ 꼬리 끝): 모델을 이 길이에 맞춰 스케일
        [Min(0.01f)] public float massKg = 1f;                  // 몸무게 (kg): 관성, 충격 크기

        // 힘·움직임 (물고기는 목표 장력이 없음: 추진력·질량·물 저항으로 헤엄치고, 줄 장력은 줄 물리의 결과)
        [Min(0.01f)] public float thrustToWeightRatio = 0.8f;   // 몸무게 대비 지속 최대 추진력 (배, 스태미나 100%): 클립 thrustRatio 를 곱함 (1 초과 = 순간 질주)
        [Min(0.1f)] public float cruiseSpeedMps = 1.5f;         // 지속 최대 추진으로 내는 최고 속도 (m/s): 물 저항 계수 = 추진력 / 속도²
        [Min(1f)] public float turnDegreePerSec = 180f;         // 방향 전환 속도: 클립이 정한 방향으로 초당 돌 수 있는 각도 (deg/s), 큰 물고기일수록 느림
        [Min(0f)] public float tailBeatsPerSec = 4f;            // 초당 꼬리 치는 횟수: 장력 떨림 주기 (떨림 크기는 클립 tailBeatThrustRatio)

        // 스태미나 (0~1 비율로 닳음)
        // 초당 소모 = 클립 staminaCost / staminaDurationSec × (대응 성공이면 1 + (CounterDrainMultiplier − 1) × 팽팽함, 실패면 1)
        // 팽팽함 = 물고기 줄 점 장력 / (기준 장력 × TautTensionRatio), 0~1, 기준 장력 = 지금 드랙 (줄 강도 × 0.1 ~ 줄 강도) (FishingGearBalance)
        public FishEnduranceType enduranceType = FishEnduranceType.Steady;   // 지칠 때 힘이 빠지는 모양과 다 지쳤을 때 남는 힘
        [Min(1f)] public float staminaDurationSec = 40f;        // 대응을 못 해도 이 시간이면 지침: staminaCost 1 클립으로 스태미나 100% → 0% 까지 시간 (초, Rest 회복이 있으면 더 김)
        [Range(0f, 0.2f)] public float staminaRecoveryRatePerSec = 0.025f;  // Rest 중 플레이어가 대응하지 않으면(감지 않으면) 초당 회복하는 스태미나 비율 (0.025 = 초당 2.5%)

        // 깊이
        [Min(0.1f)] public float maxDepthM = 3f;                // 파이팅 중 내려가는 최대 수심 (m, 실제 바닥이 더 얕으면 바닥까지)

        // 행동 시퀀스: 클립 키(asset 이름) 목록, 순서대로 실행 (엑셀에서는 한 칸 "Run,SideRun,Rest" 처럼)
        public string[] biteClips = { "Bite" };                 // 입질 시퀀스 (Once 로 한 번 재생)
        [Range(0f, 1f)] public float takeChance = 1f;           // 입질이 끝났을 때 바늘을 완전히 물 확률 (나머지는 놓고 떠남)
        public string[] fightClips;                             // 파이팅 시퀀스 (중복 가능)
        public FishPatternEndMode fightEndMode = FishPatternEndMode.Loop;   // Loop 또는 Random (Once 는 파이팅에 쓰지 않음)
        public string landedClip = "Landed";                    // 땅·얕은 물에 올라왔을 때 끼어드는 클립 (FishLandedClip, 필수)

        public FishSpec(int fishId)
        {
            SetupTempSpec(fishId);
        }

        void SetupTempSpec(int fishId)
        {
            id = 0;
            name = "기본";
            lengthCm = 40f;
            massKg = 1f;                // 40cm 중형 (현실 수치: 지속 추진은 몸무게 이하, 순간 질주만 클립 thrustRatio 로 수 배)
            thrustToWeightRatio = 0.8f;
            cruiseSpeedMps = 1.5f;
            turnDegreePerSec = 180f;
            tailBeatsPerSec = 4f;
            enduranceType = FishEnduranceType.Steady;
            staminaDurationSec = 40f;
            staminaRecoveryRatePerSec = 0.025f;
            maxDepthM = 3f;
            biteClips = new string[] { "Bite" };
            takeChance = 1f;
            fightClips = new string[] { "Run_Fast", /*"Run", "SideRun", "Dive", "HeadShake", "Rest"*/ };
            fightEndMode = FishPatternEndMode.Loop;
            landedClip = "Landed";
        }
    }
}
