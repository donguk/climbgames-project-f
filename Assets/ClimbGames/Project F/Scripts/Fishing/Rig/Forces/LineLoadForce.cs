using System;
using Unity.Mathematics;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 줄 자체가 받는 힘: 부력, 공기·물 저항, 늘어진 줄이 양 끝을 당기는 힘, 늘어진 줄이 펴지거나 처질 때의 저항 (GetSlackDrag)
    // 줄 무게는 여기서 주지 않음: 구간의 줄 질량을 양 끝 노드가 절반씩 맡고(RigSimulation) 중력이 그 질량에 작용
    // 구간마다 계산해 양 끝 노드에 절반씩 줌. 굵기가 0 인 구간은 건너뜀.
    //
    // 늘어진 줄의 당김: 양 끝 사이에 늘어진 줄은 제 무게·저항(줄 1m 당 하중 w)으로 양 끝을 서로 당김
    // - 당김 H = w·d·√((1 + 0.3ε) / (24ε)), d = 두 노드 거리, ε = 줄 길이 / d − 1 (늘어진 비율)
    //   (포물선 근사 w·d / √(24ε) 에 현수선 보정 0.3ε 을 넣은 것)
    // - ε 이 0 에 가까우면 H 가 끝없이 커지므로 하한을 둠 (GetMinSlack)
    // - 하중은 LoadTime 에 걸쳐 따라가는 값과 지금 값 중 작은 쪽을 씀 (속도에 따라 급하게 느는 저항이 당김으로 바로 되돌아오지 않게, 줄 때는 바로)
    public class LineLoadForce : IRigForce
    {
        private const int WetSampleCount = 8;           // 젖은 비율을 재는 지점 수
        private const double LoadTime = 0.1;            // 하중이 따라가는 시간 (초)
        private const double MinDistance = 1e-7;
        private const double MinSlack = 1e-9;
        private const double MinSlackDragSlack = 0.001; // 늘어진 줄의 저항을 계산할 때의 늘어진 비율 하한
        // 당김이 거리에 따라 바뀌는 세기 × dt² × 역질량 합의 상한 (이보다 크면 가벼운 노드가 서브스텝마다 떨림)
        private const double SagStiffnessLimit = 0.25;

        private Vector3 gravity;    // 중력 가속도 (m/s²)

        public Vector3 Gravity => gravity;

        public LineLoadForce(Vector3 gravity)
        {
            this.gravity = gravity.IsFinite() ? gravity : Vector3.zero;
        }

        public void Apply(RigSimulation simulation, float deltaTime)
        {
            double3 gravityValue = RigMath.ToDouble(gravity);
            double follow = deltaTime > 0f ? 1.0 - Math.Exp(-deltaTime / LoadTime) : 1.0;

            var spans = simulation.Segments;   // 줄 점이 있으면 조각마다
            for (int i = 0; i < spans.Count; i++)
                Apply(spans[i], gravityValue, deltaTime, follow);
        }

        public IRigForce Clone()
        {
            return new LineLoadForce(gravity);
        }

        void Apply(RigSpan span, double3 gravityValue, double deltaTime, double follow)
        {
            span.sagTension = 0.0;
            span.wetRatio = 0.0;

            double diameter = span.LineDiameter;
            if ((diameter > 0.0) == false)
            {
                span.hasLoad = false;
                return;
            }

            RigNode upper = span.Upper;
            RigNode lower = span.Lower;
            double3 offset = lower.UpperLinePoint - upper.position;
            double distance = math.length(offset);
            if (math.isfinite(distance) == false)
                return;

            bool hasAxis = distance > MinDistance;
            double3 axis = hasAxis ? offset / distance : new double3(0.0, -1.0, 0.0);
            double length = span.RestLength;
            double slack = hasAxis ? math.max(0.0, length / distance - 1.0) : 0.0;

            double wet = GetWetRatio(span, distance, slack, gravityValue);
            span.wetRatio = wet;

            // 무게와 부력 (줄 1m 당). 물보다 가벼운 줄은 무게까지만 받음 (수면 위로 들리지 않음).
            double area = math.PI_DBL * 0.25 * diameter * diameter;
            double density = span.LineDensity;
            double3 buoyancy = -gravityValue * (math.min(RigFluid.WaterDensity, density) * area * wet);
            double3 staticLoad = gravityValue * (density * area) + buoyancy;
            double3 load = staticLoad;

            double3 halfBuoyancy = buoyancy * (length * 0.5);
            upper.AddForce(halfBuoyancy);
            lower.AddUpperLineForce(halfBuoyancy);

            // 저항: 마른 부분은 공기와 바람, 젖은 부분은 물과 물살
            double3 velocity = (upper.velocity + lower.UpperLineVelocity) * 0.5;
            if (wet < 1.0)
            {
                double3 wind = (upper.wind + lower.wind) * 0.5;
                load += AddDrag(span, axis, velocity, wind, RigFluid.AirDensity, RigFluid.AirViscosity, 1.0 - wet);
            }
            if (wet > 0.0)
            {
                double3 current = (upper.current + lower.current) * 0.5;
                load += AddDrag(span, axis, velocity, current, RigFluid.WaterDensity, RigFluid.WaterViscosity, wet);
            }

            if (RigMath.IsFinite(load) == false)
                return;

            // 따라가는 값은 무게·부력에서 시작 (저항 몫은 0 에서 따라 올라감)
            span.load = math.lerp(span.hasLoad ? span.load : staticLoad, load, follow);
            span.hasLoad = true;

            if (hasAxis == false)
                return;

            double pull = GetSagPull(span, axis, load, distance, deltaTime);
            if (pull > 0.0)
            {
                upper.AddForce(axis * pull);
                lower.AddUpperLineForce(-axis * pull);
            }

            // 늘어진 줄의 저항은 두 끝이 멀어질 때 안쪽으로 당기고(+), 가까워질 때 바깥으로 밂(−)
            double resist = GetSlackDrag(span, axis, distance, wet, deltaTime);
            if (resist != 0.0)
            {
                upper.AddForce(axis * resist);
                lower.AddUpperLineForce(-axis * resist);
            }

            span.sagTension = math.max(0.0, pull + resist);
        }

        // 늘어진 줄의 당김 (N): 구간 방향에 수직인 하중만 줄을 휘게 함
        // 하중은 따라간 값과 지금 값 중 작은 쪽: 늘 때는 천천히, 줄 때는 바로
        // (저항이 사라졌는데 당김이 남으면 가벼운 두 끝이 서로 끌려감)
        static double GetSagPull(RigSpan span, double3 axis, double3 load, double distance, double deltaTime)
        {
            double followed = math.length(span.load - axis * math.dot(span.load, axis));
            double current = math.length(load - axis * math.dot(load, axis));
            double weight = math.min(followed, current);
            if ((weight > 0.0) == false)
                return 0.0;

            double ratio = math.max(span.RestLength / distance - 1.0, GetMinSlack(span, weight, distance, deltaTime));
            double pull = weight * distance * Math.Sqrt((1.0 + 0.3 * ratio) / (24.0 * ratio));
            return pull > 0.0 && double.IsInfinity(pull) == false ? pull : 0.0;
        }

        // 늘어진 줄의 저항 (N, 두 끝이 멀어지는 것을 막을 때 +): 두 끝이 줄 방향으로 멀어지면 처진 줄이 펴지고 가까워지면 더 처짐
        // 그때 줄 가운데가 옆으로 움직이며 받는 공기·물 저항을, 두 끝의 상대 속도를 줄이는 힘으로 넣음
        // - 처진 깊이 s = ½√(L² − d²) 이므로 두 끝이 ḋ 로 움직이면 ṡ = −d / (2√(L² − d²)) · ḋ (거의 펴진 줄일수록 큼)
        // - 줄의 옆 방향 평균 속력을 ⅔|ṡ| 로 보고, 줄 전체가 받는 저항의 일률을 |ḋ| 로 나눈 값이 힘
        // - 한 서브스텝에 상대 속도를 0 으로 만드는 크기를 넘지 않음 (속도가 뒤집히지 않음)
        // - 줄 강성 × 남은 늘어진 비율 (L − d) / L 을 넘지 않음: 처진 줄을 움직이지 않고 줄을 그만큼 늘이는 힘보다 클 수 없음
        //   (거의 펴진 줄에서 식이 끝없이 커지는 것을 막고, 다 펴지면 0 이 되어 길이 제약으로 이어짐)
        // - 팽팽한 줄(d ≥ L)에는 넣지 않음 (길이 제약이 맡음)
        static double GetSlackDrag(RigSpan span, double3 axis, double distance, double wet, double deltaTime)
        {
            double length = span.RestLength;
            if (distance >= length || (deltaTime > 0.0) == false)
                return 0.0;

            RigNode upper = span.Upper;
            RigNode lower = span.Lower;
            double rate = math.dot(lower.UpperLineVelocity - upper.velocity, axis);
            double speed = math.abs(rate);
            if ((speed > 0.0) == false || double.IsInfinity(speed))
                return 0.0;

            double gap = math.max(length * length - distance * distance, 2.0 * MinSlackDragSlack * length * length);
            double gain = distance / (2.0 * Math.Sqrt(gap));
            double side = gain * speed * (2.0 / 3.0);

            double diameter = span.LineDiameter;
            double drag = RigFluid.GetLineNormalDrag(RigFluid.WaterDensity, RigFluid.WaterViscosity, diameter, side) * wet
                + RigFluid.GetLineNormalDrag(RigFluid.AirDensity, RigFluid.AirViscosity, diameter, side) * (1.0 - wet);
            double force = drag * length * side * side / speed;

            double inverseMass = 0.0;
            if (upper.IsKinematic == false)
                inverseMass += 1.0 / upper.MassValue;
            if (lower.IsKinematic == false)
                inverseMass += 1.0 / lower.MassValue;
            if (inverseMass > 0.0)
                force = math.min(force, speed / (deltaTime * inverseMass));

            double stiffness = span.Stiffness;
            if (stiffness > 0.0)
                force = math.min(force, stiffness * (length - distance) / length);

            if ((force > 0.0) == false || double.IsInfinity(force))
                return 0.0;

            return rate > 0.0 ? force : -force;
        }

        // 한 유체의 줄 저항을 양 끝 노드에 절반씩 넣고, 줄 1m 당 저항 힘 (N/m) 을 돌려줌
        // 옆 방향은 가는 원기둥 식, 길이 방향은 표면 마찰 (RigFluid)
        static double3 AddDrag(RigSpan span, double3 axis, double3 velocity, double3 fluidVelocity, double density, double viscosity, double share)
        {
            double diameter = span.LineDiameter;
            double3 relative = velocity - fluidVelocity;
            double alongSpeed = math.dot(relative, axis);
            double3 acrossVelocity = relative - axis * alongSpeed;

            double across = RigFluid.GetLineNormalDrag(density, viscosity, diameter, math.length(acrossVelocity)) * share;
            double along = RigFluid.GetLineAxialDrag(density, diameter, math.abs(alongSpeed)) * share;

            double half = span.RestLength * 0.5;
            span.Upper.AddDrag(axis, along * half, across * half, fluidVelocity);
            span.Lower.AddDrag(axis, along * half, across * half, fluidVelocity);

            return -(acrossVelocity * across + axis * (alongSpeed * along));
        }

        // 물에 닿은 줄 길이 비율: 늘어진 줄을 포물선으로 보고 고르게 나눈 지점의 높이를 수면과 비교
        // 처진 깊이 = d·√(3ε/8), 처지는 방향은 지난 하중의 수직 성분 (없으면 중력 방향)
        static double GetWetRatio(RigSpan span, double distance, double slack, double3 gravityValue)
        {
            RigNode upper = span.Upper;
            RigNode lower = span.Lower;
            if (upper.hasWater == false && lower.hasWater == false)
                return 0.0;

            double upperWater = upper.hasWater ? upper.waterHeight : lower.waterHeight;
            double lowerWater = lower.hasWater ? lower.waterHeight : upper.waterHeight;

            double sagY = 0.0;
            if (slack > 0.0)
            {
                double3 direction = span.hasLoad ? span.load : gravityValue;
                if (distance > MinDistance)
                {
                    double3 axis = (lower.UpperLinePoint - upper.position) / distance;
                    direction -= axis * math.dot(direction, axis);
                }

                double size = math.length(direction);
                if (size > 0.0 && math.isfinite(size))
                    sagY = direction.y / size * distance * Math.Sqrt(3.0 * slack / 8.0);
            }

            int count = 0;
            for (int i = 0; i < WetSampleCount; i++)
            {
                double t = (i + 0.5) / WetSampleCount;
                double height = math.lerp(upper.position.y, lower.UpperLinePoint.y, t) + sagY * 4.0 * t * (1.0 - t);
                if (height < math.lerp(upperWater, lowerWater, t))
                    count++;
            }

            return (double)count / WetSampleCount;
        }

        // 늘어진 비율 ε 의 하한: 다음 둘 중 큰 값
        // - 줄이 늘어나는 것을 넣은 값: 실제 줄은 ε = 0 에서도 늘어나며 처지므로 당김이 H₀ = ³√(줄 강성 × (w·d)² / 24) 를 넘지 않음
        // - 수치 안정: 당김이 거리에 따라 바뀌는 세기 w / (2√24 · ε^1.5) 가 가벼운 노드를 서브스텝마다 떨게 하지 않는 값
        static double GetMinSlack(RigSpan span, double weight, double distance, double deltaTime)
        {
            double result = MinSlack;

            double stiffness = span.Stiffness;
            if (stiffness > 0.0)
            {
                double force = weight * distance;
                double pull = Math.Pow(stiffness * force * force / 24.0, 1.0 / 3.0);
                if (pull > 0.0)
                    result = math.max(result, force * force / (24.0 * pull * pull));
            }

            double inverseMass = 0.0;
            if (span.Upper.IsKinematic == false)
                inverseMass += 1.0 / span.Upper.MassValue;
            if (span.Lower.IsKinematic == false)
                inverseMass += 1.0 / span.Lower.MassValue;
            if (inverseMass > 0.0)
            {
                double stable = weight * deltaTime * deltaTime * inverseMass / (2.0 * Math.Sqrt(24.0) * SagStiffnessLimit);
                result = math.max(result, Math.Pow(stable, 2.0 / 3.0));
            }

            return math.isfinite(result) ? result : 1.0;
        }
    }
}
