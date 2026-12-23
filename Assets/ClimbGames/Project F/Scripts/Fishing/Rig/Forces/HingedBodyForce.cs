using Unity.Mathematics;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 경첩 몸체(RigHingedBody, 꼬리찌)에 서브스텝마다 힘 · 토크를 쌓음. 적분 · 이음 · 땅 접촉은 RigHingedSolver 가 풂
    // - 중력(무게중심), 부력(몸통 타원체에서 잠긴 부분의 중심), 공기 · 물 저항(무게중심 속도, 지름의 구)
    // - 연결 굽힘 강성: 축을 연결구의 줄 방향(장력 가중)으로 되돌리는 토크 (강성 × sin 각도). 반작용 짝힘은 줄에 주지 않음 (줄은 굽힘을 받지 못하는 점 모델)
    // - 줄이 몸통을 지나는 찌: 위 줄이 위 구멍을 직접 당기므로(SpanSolver) 세우는 토크는 넣지 않음. 그 줄이 세우는 강성만 계수로 넣음 (장력 × 길이, 암시적으로 풀도록)
    // - 수면에 걸친 동안 부력 스프링 · 수면 감쇠 (세로, 암시적으로 풀도록 계수로)
    // 연결구 노드의 질량 · 모양에는 찌 값을 넣지 않음 (중력 · 부력 · 저항 모듈은 연결구 자신만 다룸). 찌 무게는 이음 제약으로 연결구에 전해짐
    public class HingedBodyForce : IRigForce
    {
        private const double MinExtent = 1e-3;      // 잠김을 재는 세로 높이 하한 (m)
        private const double MinLineSize = 0.1;     // 줄 방향을 정하는 두 이웃 방향(장력 가중) 합의 길이 하한, 장력 합에 대한 비율 (이보다 작으면 줄이 접힌 자리)
        private const double MinLineTension = 1e-6; // 두 구간 장력 합이 이보다 작으면(N) 줄 방향 없음 (굽힘 강성 토크 없음)

        private Vector3 gravity;    // 중력 가속도 (m/s²)

        public Vector3 Gravity => gravity;

        public HingedBodyForce(Vector3 gravity)
        {
            this.gravity = gravity.IsFinite() ? gravity : Vector3.zero;
        }

        public void Apply(RigSimulation simulation, float deltaTime)
        {
            if ((deltaTime > 0f) == false || float.IsInfinity(deltaTime))
                return;

            var bodies = simulation.HingedBodies;
            for (int i = 0; i < bodies.Count; i++)
            {
                RigHingedBody body = bodies[i];
                if (body.Node != null)
                    Apply(simulation, body.Node, body);
            }
        }

        void Apply(RigSimulation simulation, RigNode anchor, RigHingedBody body)
        {
            double3 g = RigMath.ToDouble(gravity);
            double gravitySize = math.length(g);
            double3 up = gravitySize > 0.0 ? -g / gravitySize : new double3(0.0, 1.0, 0.0);

            double3 axis = RigMath.SafeNormalize(body.direction);
            if (math.lengthsq(axis) < 0.5)
                axis = up;

            double mass = body.Mass;
            double diameter = body.Shape.Diameter;
            double slope = UpdateSubmersion(body, axis);
            double wet = body.submersion;

            // 무게중심의 중력, 부력 중심의 부력 (무게중심 둘레 토크)
            double3 lift = up * (gravitySize * RigFluid.WaterDensity * body.Shape.Volume * wet);
            body.force += g * mass + lift;
            body.torque += math.cross(body.buoyancyCenter - axis * body.CenterOfMass, lift);

            // 연결 굽힘 강성: 축을 줄 방향으로 (강성 × sin 각도). 강성은 RigHingedSolver 가 암시적으로 다시 풂
            if (body.BendStiffness > 0f)
                body.torque += GetBendTorque(axis, GetLineDirection(simulation, anchor), body.BendStiffness);

            // 줄이 몸통을 지나는 찌: 팽팽한 줄이 축을 줄 방향으로 세우는 강성 (위 줄 장력 × 길이). 힘은 줄 풀이가 구멍에 직접 줌
            // 이 강성을 회전 관성에 넣지 않으면 가벼운 찌가 팽팽한 줄에서 서브스텝마다 뒤집히며 떨림
            if (anchor.hasLineHole)
            {
                GetAnchorTensions(simulation, anchor, out double tension, out _);
                body.lineStiffness += tension * body.Shape.Length;
            }

            // 저항: 무게중심 속도 기준 (지름의 구, 잠긴 만큼 물)
            double speedAir = math.length(body.velocity - body.wind);
            double speedWater = math.length(body.velocity - body.current);
            double airDrag = wet < 1.0 ? RigFluid.GetSphereDrag(RigFluid.AirDensity, RigFluid.AirViscosity, diameter, speedAir) * (1.0 - wet) : 0.0;
            double waterDrag = wet > 0.0 ? RigFluid.GetSphereDrag(RigFluid.WaterDensity, RigFluid.WaterViscosity, diameter, speedWater) * wet : 0.0;
            double drag = airDrag + waterDrag;
            double3 fluid = drag > 0.0 ? (body.wind * airDrag + body.current * waterDrag) / drag : double3.zero;
            if (RigMath.IsFinite(fluid) && drag > 0.0 && double.IsInfinity(drag) == false)
            {
                body.fluid = (body.fluid * body.drag + fluid * drag) / (body.drag + drag);
                body.drag += drag;
            }

            // 수면에 걸친 동안: 잠긴 깊이에 따라 부력이 바뀌는 스프링(세로), 수면 감쇠
            if (wet > 0.0 && wet < 1.0)
            {
                body.surfaceStiffness += gravitySize * RigFluid.WaterDensity * body.Shape.Volume * slope;
                body.surfaceDamping += body.Material.SurfaceDamping;
            }
        }

        // 잠긴 비율 · 부력 중심을 정하고, 깊이 1m 에 잠긴 비율이 바뀌는 정도(1/m)를 돌려줌
        // 몸통(부력 구간)을 길이 · 지름의 타원체로 봄. 셋이 한 모양에서 나와 수면에서 까딱이는 찌에 에너지를 넣지 않음
        // 부력 중심을 축 위에만 두면 둥근 찌를 세우는 힘(잠긴 쪽으로 옮겨 간 부력)이 없어, 줄이 당기지 않는 알찌도 67° 로 누웠음
        static double UpdateSubmersion(RigHingedBody body, double3 axis)
        {
            double halfLength = body.Shape.BodyLength * 0.5;
            double radius = body.Shape.Diameter * 0.5;
            double3 center = axis * (body.Shape.BodyStart + halfLength);    // 꼬리 → 몸통 가운데
            body.submersion = 0.0;
            body.buoyancyCenter = center;
            if (body.hasWater == false)
                return 0.0;

            // 몸통 가운데에서 가장 높은 점까지의 높이와, 그 높이에 놓인 점들의 방향 (타원체의 접점)
            double3 along = axis * axis.y;
            double3 across = new double3(0.0, 1.0, 0.0) - along;
            double halfExtent = math.sqrt(halfLength * halfLength * axis.y * axis.y + radius * radius * math.lengthsq(across));
            halfExtent = math.max(halfExtent, MinExtent * 0.5);
            double3 top = (along * (halfLength * halfLength) + across * (radius * radius)) / halfExtent;

            // 수면이 세로 범위를 지나는 비율 s → 잠긴 부피 비율 s²(3 − 2s), 잠긴 부분의 중심은 가운데에서 top 반대쪽으로 3(1 − s)² / (3 − 2s) 배
            double level = (body.waterHeight - body.TailPoint.y - center.y + halfExtent) / (2.0 * halfExtent);
            if (math.isfinite(level) == false)
                return 0.0;
            level = math.saturate(level);
            double shift = 3.0 * (1.0 - level) * (1.0 - level) / (3.0 - 2.0 * level);
            body.submersion = level * level * (3.0 - 2.0 * level);
            body.buoyancyCenter = center - top * shift;
            return 3.0 * level * (1.0 - level) / halfExtent;
        }

        // 연결 굽힘 강성 토크: 축을 줄 방향으로 되돌림, 크기 = 강성 × sin(각도) (줄 방향이 zero 면 없음)
        // 강성 × 각도로 하면 찌가 줄과 반대로 매달린 자세(약 180°)에서 가장 크고 방향은 조금만 움직여도 바뀌어,
        // 반작용이 없는 이 토크가 찌에 에너지를 계속 넣었음 (봉돌이 땅에 닿은 대기 자세에서 연결구가 1Hz · 14mm 로 멈추지 않음)
        static double3 GetBendTorque(double3 axis, double3 line, double stiffness)
        {
            if ((stiffness > 0.0) == false || double.IsInfinity(stiffness) || math.lengthsq(line) < 0.5)
                return double3.zero;

            return math.cross(axis, line) * stiffness;
        }

        // 연결구의 줄 방향 (위 장력 × 위 이웃 쪽 방향 − 아래 장력 × 아래 이웃 쪽 방향, 단위 벡터). 정할 수 없으면 zero
        // 양쪽 이웃이 같은 쪽에 있어 줄이 접힌 자리면 (합이 장력 합 × MinLineSize 미만) 방향이 서브스텝마다 흔들리므로 zero
        static double3 GetLineDirection(RigSimulation simulation, RigNode anchor)
        {
            var bodies = simulation.Bodies;
            int index = -1;
            for (int i = 0; i < bodies.Count; i++)
            {
                if (bodies[i] == anchor)
                {
                    index = i;
                    break;
                }
            }
            if (index < 0)
                return double3.zero;

            // 이웃 방향을 그쪽 구간 장력으로 가중: 늘어진 줄은 굽힘을 받지 못해 고무를 굽히지 못함
            // (가중하지 않으면 착수 뒤 물 위에 누운 늘어진 위 줄이 찌를 그쪽으로 기울였음, world 씬 6.8°)
            GetAnchorTensions(simulation, anchor, out double upperTension, out double lowerTension);
            double total = upperTension + lowerTension;
            if ((total >= MinLineTension) == false)
                return double3.zero;

            double3 line = double3.zero;
            if (index > 0)
                line += RigMath.SafeNormalize(bodies[index - 1].position - anchor.position) * upperTension;
            if (index + 1 < bodies.Count)
                line -= RigMath.SafeNormalize(bodies[index + 1].position - anchor.position) * lowerTension;
            return math.length(line) >= MinLineSize * total ? RigMath.SafeNormalize(line) : double3.zero;
        }

        // 연결구 위 · 아래 구간의 장력 (N, 지난 스텝 평균, 없으면 0)
        static void GetAnchorTensions(RigSimulation simulation, RigNode anchor, out double upper, out double lower)
        {
            upper = 0.0;
            lower = 0.0;
            var spans = simulation.Spans;
            for (int i = 0; i < spans.Count; i++)
            {
                RigSpan span = spans[i];
                double tension = span.Tension;
                if (tension > 0.0 && double.IsInfinity(tension) == false)
                {
                    if (span.Lower == anchor)
                        upper = tension;
                    else if (span.Upper == anchor)
                        lower = tension;
                }
            }
        }

        public IRigForce Clone()
        {
            return new HingedBodyForce(gravity);
        }
    }
}
