using System;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 로드 액션: 로드가 휘는 형태
    public enum FishingRodAction
    {
        Fast,       // 끝만 휨
        Regular,
        Slow,       // 깊게 휨
    }

    // 줄 재질: 밀도(물에 뜨고 가라앉음, 무게)를 정함
    public enum FishingLineMaterial
    {
        Mono,       // 나일론
        Fluoro,     // 플로로카본: 무거워 가라앉음
        Braid,      // 합사(PE): 가벼워 뜸
    }

    // 줄 한 종의 기본 데이터 (엑셀 한 행 모양)
    // 사람이 읽는 값(재질, 늘어남 %, 굵기 mm)만 적고, 물리 값(강성, 밀도)은 FishingGear 가 계산
    [Serializable]
    public class FishingLineSpec
    {
        public int id;
        public string name;
        public FishingLineMaterial material = FishingLineMaterial.Mono;
        [Min(0.1f)] public float breakKg = 4f;              // 줄 강도 (kg)
        [Min(1f)] public float stretchPercent = 25f;        // 끊어질 때 늘어난 비율 (%, 모노 25 / 플로로 20 / 합사 4)
        [Min(0.01f)] public float diameterMm = 0.28f;       // 굵기 (mm)
        [Min(0.1f)] public float breakTime = 1.5f;          // 끊김 한계를 넘은 채 버티는 시간 (초)

        // 재질 밀도 (kg/m³)
        public float MaterialDensity => material switch
        {
            FishingLineMaterial.Fluoro => 1780f,
            FishingLineMaterial.Braid => 980f,
            _ => 1140f,
        };

        public FishingLineSpec(int lineId)
        {
            SetupTempSpec(lineId);
        }

        void SetupTempSpec(int lineId)
        {
            id = 0;
            name = "나일론 4kg";
            material = FishingLineMaterial.Mono;
            breakKg = 4f;
            stretchPercent = 25f;
            diameterMm = 0.28f;
            breakTime = 1.5f;
        }
    }

    // 릴 한 종의 기본 데이터
    [Serializable]
    public class FishingReelSpec
    {
        public int id;
        public string name;
        [Min(0.1f)] public float maxDragKg = 5f;        // 최대 드랙 (kg)
        [Min(0f)] public float dragSpeed = 2f;          // 드랙 성능: 장력 1 일 때 줄이 풀리는 속도 (m/s)
        [Range(0f, 1f)] public float dragReelScale = 0.3f;  // 드랙 중 감기 효율
        [Min(0.1f)] public float retrieveSpeed = 1f;    // 감기 속도 (m/s)

        public FishingReelSpec(int reelId)
        {
            SetupTempSpec(reelId);
        }

        void SetupTempSpec(int reelId)
        {
            id = 0;
            name = "중형 릴";
            maxDragKg = 5f;
            dragSpeed = 2f;
            dragReelScale = 0.3f;
            retrieveSpeed = 1f;
        }
    }

    // 낚싯대 한 종의 기본 데이터
    [Serializable]
    public class FishingRodSpec
    {
        public int id;
        public string name;
        public FishingRodAction action = FishingRodAction.Regular;
        [Min(0.1f)] public float powerKg = 5f;          // 파워: 이 하중(kg)에서 로드가 RodPowerBendAngle 만큼 휨

        public FishingRodSpec(int rodId)
        {
            SetupTempSpec(rodId);
        }

        void SetupTempSpec(int rodId)
        {
            id = 0;
            name = "미디엄 2.1m";
            action = FishingRodAction.Regular;
            powerKg = 5f;
        }
    }

    // 지금 쓰는 장비 묶음과 그 조합으로 정해지는 값
    // 표 값은 인스펙터 범위를 거치지 않으므로 계산할 때 막음
    public class FishingGear
    {
        private FishingLineSpec line;
        private FishingReelSpec reel;
        private FishingRodSpec rod;

        public FishingLineSpec Line => line;
        public FishingReelSpec Reel => reel;
        public FishingRodSpec Rod => rod;

        // 줄 (FishingLine)
        public float BreakKg => Clamp(line.breakKg, 0.1f, 100f, 4f);
        public float BreakForce => BreakKg * FishingPhysics.KgToNewton;
        public float BreakTime => Clamp(line.breakTime, 0.1f, 10f, 1.5f);
        // 줄 강성 (N, 줄을 1 배 늘리는 힘): 줄 강도에서 stretchPercent 만큼 늘어나게
        public float LineStiffness => BreakForce / (Clamp(line.stretchPercent, 1f, 100f, 25f) * 0.01f);
        public float LineDiameter => Clamp(line.diameterMm, 0.01f, 5f, 0.3f) * 0.001f;
        // 줄 1m 의 질량 (kg/m) = 재질 밀도 × 단면적
        public float LineDensity => line.MaterialDensity * Mathf.PI * LineDiameter * LineDiameter * 0.25f;

        // 릴 (FishingReel)
        // 드랙 노브 상한 (kg)
        public float MaxDragKg => Clamp(reel.maxDragKg, 0.1f, 100f, 5f);
        // 장비를 바꿀 때 드랙 노브 기본값 (kg): 줄 강도 × DefaultDragRatio 와 릴 최대 드랙 중 낮은 값
        public float DefaultDragKg => Mathf.Min(MaxDragKg, BreakKg * FishingPhysics.DefaultDragRatio);
        public float DragSpeed => Mathf.Clamp(reel.dragSpeed, 0f, 10f);
        public float DragReelScale => Mathf.Clamp01(reel.dragReelScale);
        public float RetrieveSpeed => Mathf.Clamp(reel.retrieveSpeed, 0.1f, 10f);

        // 로드 (FishingRod)
        // 로드 휨 기준 하중 (N)
        public float RodReferenceForce => Clamp(rod.powerKg, 0.1f, 100f, 5f) * FishingPhysics.KgToNewton;

        public FishingGear(int lineId, int reelId, int rodId)
        {
            line = new FishingLineSpec(lineId);
            reel = new FishingReelSpec(reelId);
            rod = new FishingRodSpec(rodId);
        }

        // 표 값이 NaN 이면 Mathf.Clamp 로 걸러지지 않으므로 기본값으로
        static float Clamp(float value, float min, float max, float fallback)
        {
            return float.IsFinite(value) ? Mathf.Clamp(value, min, max) : fallback;
        }
    }
}
