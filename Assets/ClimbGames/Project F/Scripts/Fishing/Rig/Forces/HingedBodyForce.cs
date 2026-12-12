using Unity.Mathematics;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 경첩 몸체(RigHingedBody, 꼬리찌)에 서브스텝마다 힘 · 토크를 쌓음. 적분 · 이음 · 땅 접촉은 RigHingedSolver 가 풂
    // - 중력(무게중심), 부력(몸통 구간에서 잠긴 부분의 중심), 공기 · 물 저항(무게중심 속도, 지름의 구)
    // - 연결 굽힘 강성: 축을 연결구의 줄 방향(장력 가중)으로 되돌리는 토크. 반작용 짝힘은 줄에 주지 않음 (줄은 굽힘을 받지 못하는 점 모델)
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
            double extent = UpdateSubmersion(body, axis);
            double wet = body.submersion;

            // 무게중심의 중력, 부력 중심의 부력 (무게중심 둘레 토크)
            double3 lift = up * (gravitySize * RigFluid.WaterDensity * body.Shape.Volume * wet);
            body.force += g * mass + lift;
            body.torque += math.cross(axis * (body.buoyancyCenter - body.CenterOfMass), lift);

            // 연결 굽힘 강성: 축을 줄 방향으로 (강성 × 각도). 강성은 RigHingedSolver 가 암시적으로 다시 풂
            if (body.BendStiffness > 0f)
                body.torque += GetBendTorque(axis, GetLineDirection(simulation, anchor), body.BendStiffness);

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

            // 수면에 걸친 동안: 부력이 잠긴 깊이에 비례하는 스프링(세로), 수면 감쇠
            if (wet > 0.0 && wet < 1.0)
            {
                body.surfaceStiffness += gravitySize * RigFluid.WaterDensity * body.Shape.Volume / extent;
                body.surfaceDamping += body.Material.SurfaceDamping;
            }
        }

        // 잠긴 비율 · 부력 중심을 정하고 잠김을 잰 세로 높이(m)를 돌려줌
        // 몸통(부력 구간)을 막대로 보고, 수면이 막대의 세로 범위(기울면 지름만큼 넓어짐)를 지나는 정도로 잠긴 비율을 구함
        static double UpdateSubmersion(RigHingedBody body, double3 axis)
        {
            double start = body.Shape.BodyStart;
            double length = body.Shape.BodyLength;
            body.submersion = 0.0;
            body.buoyancyCenter = start + length * 0.5;
            if (body.hasWater == false)
                return MinExtent;

            double rise = length * axis.y;
            double side = 0.5 * body.Shape.Diameter * math.sqrt(math.max(0.0, 1.0 - axis.y * axis.y));
            double tail = body.TailPoint.y + start * axis.y;    // 몸통 아래 끝 높이
            double head = tail + rise;
            double low = math.min(tail, head) - side;
            double high = math.max(tail, head) + side;
            double extent = math.max(high - low, MinExtent);
            double ratio = (body.waterHeight - low) / extent;
            body.submersion = math.isfinite(ratio) ? math.saturate(ratio) : 0.0;

            // 부력 중심: 축 위 수면 아래 부분의 가운데. 거의 수평이면 가운데로 섞음
            double center = length * 0.5;
            if (math.abs(rise) > 1e-9)
            {
                double cross = math.saturate((body.waterHeight - tail) / rise);    // 축이 수면을 지나는 비율 자리
                center = rise > 0.0 ? length * cross * 0.5 : length * (1.0 + cross) * 0.5;
            }
            double weight = body.Shape.Diameter > 0f ? math.saturate(math.abs(rise) / body.Shape.Diameter) : 1.0;
            double buoyancyCenter = start + math.lerp(length * 0.5, center, weight);
            body.buoyancyCenter = math.isfinite(buoyancyCenter) ? buoyancyCenter : start + length * 0.5;
            return extent;
        }

        // 연결 굽힘 강성 토크: 축을 줄 방향으로 되돌림, 크기 = 강성 × 각도 (줄 방향이 zero 면 없음)
        static double3 GetBendTorque(double3 axis, double3 line, double stiffness)
        {
            if ((stiffness > 0.0) == false || double.IsInfinity(stiffness) || math.lengthsq(line) < 0.5)
                return double3.zero;

            double3 turn = math.cross(axis, line);
            double size = math.length(turn);
            if ((size > 1e-9) == false)
                return double3.zero;    // 이미 줄 방향이거나 정반대 (방향을 정할 수 없음)

            double angle = math.acos(math.clamp(math.dot(axis, line), -1.0, 1.0));
            return turn / size * (stiffness * angle);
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
