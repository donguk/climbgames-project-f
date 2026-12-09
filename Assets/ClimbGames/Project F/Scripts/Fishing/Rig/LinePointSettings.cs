using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 줄 점 설정: 구간에 질량 있는 줄 점(RigNode)을 고정 최소 간격으로 넣음 (RigSimulation.UpdateLinePoints). 장력이 올라도 빼지 않음.
    // 목표 간격 h = max(minSpacing, 구간 줄 길이 / (maxPointCount + 1))
    // - 넣기: 점이 없는 구간에 floor(줄 길이 / h) − 1 개(MinPointCount 이상)를 같은 길이로 넣음.
    // - 고르게: 스텝마다 점 양쪽 조각 합이 h 보다 짧은 점 하나를 빼고(합침), 2h 보다 긴 조각 하나를 반으로 나눔(나눔)
    // 간격 하한 근거 (서브스텝 8, 반복 2, 나일론 0.28mm 2.4m 줄, 팁 0.3m · 1.5Hz 흔들기): 7.5cm 이하는 추 무게에 따라 줄이 가짜로 늘어지고 장력이 튐
    // (반복이 모자라 짧은 조각을 다 못 품. 반복 8 이나 서브스텝 32 면 사라짐). 15cm 이상은 추 2g ~ 2kg 모두 기준 계산과 같음. 장력과는 상관없음.
    public class LinePointSettings
    {
        public const int MinPointCount = 1;
        public const int MaxPointLimit = 128;

        private bool enabled;
        private float minSpacing = 0.15f;
        private int maxPointCount = 48;

        // 켜기 (끄면 다음 스텝에 모든 점을 뺌)
        public bool Enabled { get => enabled; set => enabled = value; }
        // 간격 하한 (m): 이보다 짧은 조각은 반복 2번으로 다 풀리지 않음 (위 근거)
        public float MinSpacing { get => minSpacing; set => minSpacing = Mathf.Max(RigSpan.MinLength, MathUtility.OrDefault(value, minSpacing)); }
        // 구간당 점 수 상한 (긴 구간은 간격이 줄 길이 / (상한 + 1) 로 넓어짐)
        public int MaxPointCount { get => maxPointCount; set => maxPointCount = Mathf.Clamp(value, MinPointCount, MaxPointLimit); }

        internal LinePointSettings Clone()
        {
            return (LinePointSettings)MemberwiseClone();
        }
    }
}
