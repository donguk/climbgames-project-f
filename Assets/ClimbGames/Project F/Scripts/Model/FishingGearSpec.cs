using System;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 로드 액션: 휘는 정도가 끊김 유예 시간(쿠션)을 정함
    public enum FishingRodAction
    {
        Fast,       // 끝만 휨: 쿠션 적음
        Regular,
        Slow,       // 깊게 휨: 가는 줄에 관대
    }

    // 줄 한 종의 기본 데이터 (엑셀 한 행 모양)
    [Serializable]
    public class FishingLineSpec
    {
        public int id;
        public string name;
        [Min(0.1f)] public float breakKg = 1f;          // 줄 강도 (kg)

        public FishingLineSpec(int lineId)
        {
            SetupTempSpec(lineId);
        }

        void SetupTempSpec(int lineId)
        {
            id = 0;
            name = "기본 줄";
            breakKg = 1f;       // 지금 줄 물리(강성·로드 휨)가 맞춰진 크기 (≈ 9.8N)
        }
    }

    // 릴 한 종의 기본 데이터
    [Serializable]
    public class FishingReelSpec
    {
        public int id;
        public string name;
        [Min(0.1f)] public float maxDragKg = 5f;        // 최대 드랙 (kg)
        [Min(0f)] public float dragSpeed = 1.5f;        // 드랙 성능: 장력 1 일 때 줄이 풀리는 속도 (m/s)
        [Range(0f, 1f)] public float dragReelScale = 0.3f;  // 드랙 중 감기 효율
        [Min(0.1f)] public float retrieveSpeed = 1f;    // 감기 속도 (m/s)

        public FishingReelSpec(int reelId)
        {
            SetupTempSpec(reelId);
        }

        void SetupTempSpec(int reelId)
        {
            id = 0;
            name = "기본 릴";
            maxDragKg = 5f;
            dragSpeed = 1.5f;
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

        // 끊김 한계를 넘은 채 버티는 시간 (초)
        public float BreakTime => action switch
        {
            FishingRodAction.Fast => 1.2f,
            FishingRodAction.Slow => 2.0f,
            _ => 1.5f,
        };

        public FishingRodSpec(int rodId)
        {
            SetupTempSpec(rodId);
        }

        void SetupTempSpec(int rodId)
        {
            id = 0;
            name = "기본 로드";
            action = FishingRodAction.Regular;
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

        public float BreakKg => Mathf.Max(0.1f, line.breakKg);
        public float BreakForce => BreakKg * FishingPhysics.KgToNewton;
        // 드랙이 걸리는 장력 (줄 강도 대비 0~1): 줄 강도 × DragRatio 와 릴 최대 드랙 중 낮은 값
        public float DragThreshold => Mathf.Clamp01(Mathf.Min(Mathf.Max(0f, reel.maxDragKg), BreakKg * FishingPhysics.DragRatio) / BreakKg);
        public float DragSpeed => Mathf.Clamp(reel.dragSpeed, 0f, 10f);
        public float DragReelScale => Mathf.Clamp01(reel.dragReelScale);
        public float RetrieveSpeed => Mathf.Clamp(reel.retrieveSpeed, 0.1f, 10f);
        public float BreakTime => rod.BreakTime;

        public FishingGear(int lineId, int reelId, int rodId)
        {
            line = new FishingLineSpec(lineId);
            reel = new FishingReelSpec(reelId);
            rod = new FishingRodSpec(rodId);
        }
    }
}
