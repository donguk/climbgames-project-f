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

        // 힘
        [Min(0.1f)] public float pullKg = 3f;      // 최대 당김 (kg): 클립 pullForce 비율을 곱해 줄을 당김, 장비 줄 강도·드랙(kg)과 비교
        [Min(0f)] public float speedScale = 1f;           // 같은 패턴 asset 에 곱하는 물고기별 배율
        public FishEnduranceType endurance = FishEnduranceType.Steady;
        [Range(0f, 1f)] public float minPowerScale = 0.2f;      // 완전히 지쳤을 때 속도 배율 (0~1)

        // 스태미나 (0~1 비율로 닳음)
        // 초당 소모 = 클립 staminaCost × (대응 성공 1 / 실패 missDrainRatio) × 압박 계수(장력) / fightTime
        [Min(1f)] public float fightTime = 25f;                 // 충분히 압박하며 완벽히 대응할 때 다 닳는 시간 (초, Rest 제외)
        [Range(0f, 1f)] public float missDrainRatio = 0.3f;     // 대응 실패 시 소모 비율 (낮을수록 실수에 엄격 = 어려움)
        [Range(0f, 20f)] public float restRecoverPercent = 2.5f;    // Rest 중 감지 않으면 초당 회복 (%)

        // 장력 노이즈
        [Range(0f, 0.2f)] public float tensionJitterIntensity = 0.05f;      // 물고기 최대 당김 대비 흔들림 (0~0.2)
        [Min(0f)] public float tensionJitterFrequency = 10f;

        // 이동·깊이
        [Min(0.01f)] public float verticalSpeed = 1f;        // 최대 상하 속도 (m/s)
        [Min(0.1f)] public float maxDepth = 3f;
        [Min(0f)] public float bottomMargin = 0.2f;
        [Min(0f)] public float surfaceMargin = 0.05f;           // 몸(등) 위 수면까지 추가 여유 (m)
        [Min(0f)] public float minSwimDepth = 0.3f;

        // 행동 시퀀스: 클립 키(asset 이름) 목록, 순서대로 실행 (엑셀에서는 한 칸 "Run,SideRun,Rest" 처럼)
        public string[] biteClips = { "Bite" };                     // 입질 시퀀스 (Once 로 한 번 재생)
        [Range(0f, 1f)] public float biteChance = 1f;             // 입질이 끝났을 때 바늘을 완전히 물 확률 (나머지는 놓고 떠남)
        public string[] fightClips;                                 // 파이팅 시퀀스 (중복 가능)
        public FishPatternEndMode fightEndMode = FishPatternEndMode.Loop;       // Loop 또는 Random (Once 는 파이팅에 쓰지 않음)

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
            pullKg = 3f;        // 중형: 기본 장비(4kg 줄, 드랙 3kg)와 궁합 g = 드랙 3kg ÷ 3kg = 1.0 (정석), Run 장력 ≈ 0.53
            speedScale = 1f;
            endurance = FishEnduranceType.Steady;
            minPowerScale = 0.2f;
            fightTime = 25f;
            missDrainRatio = 0.3f;
            restRecoverPercent = 2.5f;
            tensionJitterIntensity = 0.05f;
            tensionJitterFrequency = 10f;
            verticalSpeed = 1f;
            maxDepth = 3f;
            bottomMargin = 0.2f;
            surfaceMargin = 0.05f;
            minSwimDepth = 0.3f;
            biteClips = new string[] { "Bite" };
            biteChance = 1f;
            fightClips = new string[] { "Run"/*, "SideRun", "Dive", "HeadShake", "Rest"*/ };
            fightEndMode = FishPatternEndMode.Loop;
        }
    }
}