using System;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 물고기가 헤엄칠 수 있는 깊이 설정
    [Serializable]
    public struct FishDepthSetting
    {
        [Tooltip("수면에서 최대 깊이 (m)")]
        [Min(0.1f)] public float maxDepth;
        [Tooltip("바닥 위 여유 (m)")]
        [Min(0f)] public float bottomMargin;
        [Tooltip("수면 아래 여유 (m): 몸(등) 위에 더 두는 여유")]
        [Min(0f)] public float surfaceMargin;
        [Tooltip("이보다 얕은 곳은 헤엄칠 수 없는 곳 (m)")]
        [Min(0f)] public float minSwimDepth;
    }

    // 물고기 한 종의 기본 데이터 (엑셀 한 행 모양: 열은 평탄하게, 기본 타입·enum·패턴 목록만)
    // 표 데이터이므로 읽기 전용으로 씀
    [Serializable]
    public class FishSpec
    {
        public int id;
        public string name;

        // 크기
        [Range(1f, 1000f)] public float lengthCm = 40f;             // 체장 (cm, 입 끝 ~ 꼬리 끝): 모델을 이 길이에 맞춰 스케일

        // 몸·힘 (물고기는 목표 장력이 없음: 추진력·질량·물 저항으로 헤엄치고, 줄 장력은 줄 물리의 결과)
        [Min(0.01f)] public float massKg = 1f;            // 몸무게 (kg): 관성, 충격 크기
        [Min(0.01f)] public float thrustKg = 0.8f;        // 스태미나 100% 지속 최대 추진력 (kg → N), 클립 thrustRatio 를 곱함 (1 초과 = 순간 질주)
        [Min(0.1f)] public float cruiseSpeed = 1.5f;      // 지속 최대 추진으로 내는 최고 속도 (m/s): 물 저항 계수 = 추진력 / 속도²
        [Min(1f)] public float turnRate = 180f;           // 방향 전환 속도 (deg/s): 큰 물고기일수록 느림
        [Min(0f)] public float tailBeatHz = 4f;           // 꼬리 박동 주기 (Hz)
        [Range(0f, 1f)] public float tailBeatAmp = 0.15f; // 꼬리 박동으로 추진력이 흔들리는 비율 (클립 tailBeatScale 을 곱함)
        public FishEnduranceType endurance = FishEnduranceType.Steady;
        [Range(0f, 1f)] public float minPowerScale = 0.2f;      // 완전히 지쳤을 때 힘 배율 (속도·추진력 바탕, 0~1)

        // 스태미나 (0~1 비율로 닳음)
        // 초당 소모 = 클립 staminaCost × [유산소 min(노력, 1) + 무산소 AnaerobicCost × max(0, 노력 − 1)] × (대응 성공 1 / 실패 missDrainRatio) × 압박 계수(장력 / 추진력) / fightTime
        // 노력 = 지금 추진력 / 지금 낼 수 있는 지속 최대 추진력
        [Min(1f)] public float fightTime = 30f;                 // 완벽 대응·압박 유지·노력 1 로 1 → 0 까지 시간 (초)
        [Range(0f, 1f)] public float missDrainRatio = 0.3f;     // 대응 실패 시 소모 비율 (낮을수록 실수에 엄격 = 어려움)
        [Range(0f, 20f)] public float restRecoverPercent = 2.5f;    // Rest 중 감지 않으면 초당 회복 (%)

        // 깊이
        [Min(0.1f)] public float maxDepth = 3f;
        [Min(0f)] public float bottomMargin = 0.2f;
        [Min(0f)] public float surfaceMargin = 0.05f;           // 몸(등) 위 수면까지 추가 여유 (m)
        [Min(0f)] public float minSwimDepth = 0.3f;

        // 행동 시퀀스: 클립 키(asset 이름) 목록, 순서대로 실행 (엑셀에서는 한 칸 "Run,SideRun,Rest" 처럼)
        public string[] biteClips = { "Bite" };                     // 입질 시퀀스 (Once 로 한 번 재생)
        [Range(0f, 1f)] public float biteChance = 1f;             // 입질이 끝났을 때 바늘을 완전히 물 확률 (나머지는 놓고 떠남)
        public string[] fightClips;                                 // 파이팅 시퀀스 (중복 가능)
        public FishPatternEndMode fightEndMode = FishPatternEndMode.Loop;       // Loop 또는 Random (Once 는 파이팅에 쓰지 않음)
        public string landedClip = "Landed";                        // 땅·얕은 물에 올라왔을 때 끼어드는 클립 (FishLandedClip, 필수)

        public FishDepthSetting Depth => new FishDepthSetting()
        {
            maxDepth = Mathf.Max(0.1f, maxDepth),   // 표 값은 인스펙터 범위를 거치지 않으므로 여기서도 막음
            bottomMargin = Mathf.Max(0f, bottomMargin),
            surfaceMargin = Mathf.Max(0f, surfaceMargin),
            minSwimDepth = Mathf.Max(0f, minSwimDepth),
        };

        public FishSpec(int fishId)
        {
            SetupTempSpec(fishId);
        }

        void SetupTempSpec(int fishId)
        {
            id = 0;
            name = "기본";
            lengthCm = 40f;
            massKg = 1f;        // 40cm 중형 (현실 수치: 지속 추진은 몸무게 이하, 순간 질주만 클립 thrustRatio 로 수 배)
            thrustKg = 2f; //0.8f;
            cruiseSpeed = 1.5f;
            turnRate = 180f;
            tailBeatHz = 4f;
            tailBeatAmp = 0.15f;
            endurance = FishEnduranceType.Steady;
            minPowerScale = 0.2f;
            fightTime = 30f;
            missDrainRatio = 0.3f;
            restRecoverPercent = 2.5f;
            maxDepth = 3f;
            bottomMargin = 0.2f;
            surfaceMargin = 0.05f;
            minSwimDepth = 0.3f;
            biteClips = new string[] { "Bite" };
            biteChance = 1f;
            fightClips = new string[] { "Run_Fast", /*"Run", "SideRun", "Dive", "HeadShake", "Rest"*/ };
            fightEndMode = FishPatternEndMode.Loop;
            landedClip = "Landed";
        }
    }
}