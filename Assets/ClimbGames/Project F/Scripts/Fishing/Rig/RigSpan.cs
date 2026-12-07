using Unity.Mathematics;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 이웃한 두 노드 사이의 줄: 두 노드 거리가 줄 길이보다 길 때만 당김
    public class RigSpan
    {
        public const float MinLength = 0.02f;   // 줄 길이 하한 (m)

        private RigNode upper;                  // 위쪽(팁 쪽) 노드
        private RigNode lower;                  // 아래쪽(바늘 쪽) 노드
        private float restLength;               // 줄 길이 (m)
        private float stiffness;                // 줄 강성 (N, 줄을 1 배 늘리는 힘), 0 이하면 늘어나지 않는 줄
        private float damping;                  // 축 방향 감쇠 (N·s, 늘어나는 속도 비율 1/s 당 힘)
        private float lineDiameter;             // 줄 굵기 (m), 0 이면 줄 자체의 무게·저항·부력 없음
        private float lineDensity;              // 줄 재질 밀도 (kg/m³)
        private float tension;                  // 지난 스텝 장력 평균 (N)
        private float tensionPeak;              // 지난 스텝 장력 최대 (N)

        internal double lambda;                 // 이번 서브스텝에 쌓인 제약 충격량 (당길 때 음수)
        internal double lastTension;            // 지난 서브스텝의 길이 제약 장력 (N): 빠른 노드 감쇠가 씀
        // 줄 하중 (LineLoadForce 가 서브스텝마다 정함)
        internal double wetRatio;               // 물에 닿은 줄 길이 비율 (0 ~ 1)
        internal double sagTension;             // 늘어진 줄이 제 무게·저항으로 양 끝을 당기는 힘 (N)
        internal double3 load;                  // 줄 1m 에 걸리는 하중 (N/m, 시간에 걸쳐 따라가는 값)
        internal bool hasLoad;
        // 장력 상한 (릴이 서브스텝마다 정함): 길이 제약 장력이 이 값(N)을 넘지 않고, 넘으려던 만큼 구간이 늘어난 채 남음
        internal double tensionLimit = double.PositiveInfinity;
        internal bool isLimited;                // 마지막 풀이에서 장력이 상한에 걸렸는지
        private double tensionSum;
        private double tensionMax;

        public RigNode Upper { get => upper; internal set => upper = value; }
        public RigNode Lower { get => lower; internal set => lower = value; }
        public float RestLength => restLength;
        public float Stiffness => stiffness;
        public float Damping => damping;
        public float LineDiameter => lineDiameter;
        public float LineDensity => lineDensity;
        // 줄 1m 의 질량 (kg/m)
        public float LinearDensity => lineDensity * Mathf.PI * lineDiameter * lineDiameter * 0.25f;
        // 이 구간 줄의 질량 (kg)
        public float LineMass => LinearDensity * restLength;
        // 지난 스텝 장력 평균 (N): 길이 제약 장력 + 늘어진 줄의 당김
        public float Tension => tension;
        public float TensionPeak => tensionPeak;
        // 물에 닿은 줄 길이 비율 (0 ~ 1)
        public float WetRatio => (float)wetRatio;
        // 늘어진 줄이 양 끝을 당기는 힘 (N, 마지막 서브스텝)
        public float SagTension => (float)sagTension;
        // 줄 1m 에 걸리는 하중 (N/m, 무게·부력·저항. 시간에 걸쳐 따라가는 값. 아직 계산 전이면 zero)
        public Vector3 Load => hasLoad ? RigMath.ToVector(load) : Vector3.zero;
        // 줄이 1N 에 늘어나는 길이 (m/N)
        public float Compliance => stiffness > 0f ? restLength / stiffness : 0f;
        // 두 노드 거리 (m)
        public float Distance => (float)math.distance(upper.position, lower.position);
        // 줄 길이보다 늘어난 길이 (m, 늘어져 있으면 음수)
        public float Stretch => (float)(math.distance(upper.position, lower.position) - restLength);
        public bool IsTaut => Stretch >= 0f;
        // 길이 제약 장력의 상한 (N, 없으면 무한대)
        public float TensionLimit => (float)tensionLimit;
        // 마지막 풀이에서 장력이 상한에 걸렸는지
        public bool IsAtLimit => isLimited;

        internal RigSpan(RigNode upper, RigNode lower, float restLength, float stiffness, float damping)
        {
            this.upper = upper;
            this.lower = lower;
            this.restLength = MinLength;
            SetRestLength(restLength);
            SetLine(stiffness, damping);
        }

        // 줄 길이 (m): 유한한 값만 받고 하한 아래로 내려가지 않음
        public void SetRestLength(float value)
        {
            restLength = Mathf.Max(MinLength, MathUtility.OrDefault(value, restLength));
        }

        // 줄 강성 (N), 축 방향 감쇠 (N·s)
        public void SetLine(float stiffness, float damping)
        {
            this.stiffness = MathUtility.NonNegative(stiffness);
            this.damping = MathUtility.NonNegative(damping);
        }

        // 줄 굵기 (m), 재질 밀도 (kg/m³): 줄 자체의 질량·저항·부력에 씀. 굵기가 0 이면 없는 것으로 봄.
        public void SetLineBody(float diameter, float density)
        {
            lineDiameter = MathUtility.NonNegative(diameter);
            lineDensity = MathUtility.NonNegative(density);
        }

        internal void BeginStep()
        {
            tensionSum = 0.0;
            tensionMax = 0.0;
        }

        // 서브스텝 끝: 이번 서브스텝의 길이 제약 장력 = -lambda / dt², 여기에 늘어진 줄의 당김을 더해 내보냄
        internal void AccumulateTension(double deltaTime)
        {
            double value = -lambda / (deltaTime * deltaTime);
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0.0)
                value = 0.0;

            lastTension = value;

            double sag = sagTension > 0.0 && double.IsInfinity(sagTension) == false ? sagTension : 0.0;
            tensionSum += value + sag;
            tensionMax = math.max(tensionMax, value + sag);
        }

        internal void EndStep(int subStepCount)
        {
            tension = (float)(tensionSum / math.max(1, subStepCount));
            tensionPeak = (float)tensionMax;
        }

        internal RigSpan Clone(RigNode upper, RigNode lower)
        {
            var clone = new RigSpan(upper, lower, restLength, stiffness, damping);
            clone.lineDiameter = lineDiameter;
            clone.lineDensity = lineDensity;
            clone.tension = tension;
            clone.tensionPeak = tensionPeak;
            clone.lambda = lambda;
            clone.lastTension = lastTension;
            clone.wetRatio = wetRatio;
            clone.sagTension = sagTension;
            clone.load = load;
            clone.hasLoad = hasLoad;
            clone.tensionLimit = tensionLimit;
            clone.isLimited = isLimited;
            clone.tensionSum = tensionSum;
            clone.tensionMax = tensionMax;
            return clone;
        }
    }
}
