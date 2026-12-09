using Unity.Mathematics;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 노드에 매달린 몸체(RigHangingBody, 꼬리찌)를 서브스텝마다 풂: 꼬리(연결구 노드)에 경첩으로 붙은 강체
    // - 몸체에 걸리는 힘: 중력(무게중심), 부력(몸통 구간에서 잠긴 부분의 중심), 공기 · 물 저항(무게중심 속도, 지름의 구),
    //   연결 굽힘 강성(축을 줄 방향으로), 연결 굽힘 감쇠(회전 속도를 줄임, 절대 회전 기준)
    // - 회전: 꼬리 둘레 관성으로 각속도를 구하고 축을 돌림. 저항 · 굽힘 감쇠 · 굽힘 강성은 암시적으로 풂. 연결구 가속도는 지난 서브스텝 값
    // - 연결구에 주는 힘: 경첩이 전하는 힘 = 외력 − (m·r / I)·(토크 × 축) + 원심력 m·r·|ω|²·축 (돌린 뒤의 축 · 각속도로)
    //   관성은 축 방향 m, 수직 방향 m·I무게중심/I 를 계수로 풀이 질량에 넣음 (가벼운 연결구에 무거운 찌가 붙어도 늦은 힘으로 발산하지 않게)
    //   굽힘 강성 · 감쇠 토크의 반작용 짝힘은 줄에 주지 않음 (줄은 굽힘을 받지 못하는 점 모델)
    // 연결구 노드의 몸체 질량 · 몸체에는 찌 값을 넣지 않음 (중력 · 부력 · 저항 모듈은 연결구 자신만 다룸)
    public class HangingBodyForce : IRigForce
    {
        private const double MinExtent = 1e-3;     // 잠김을 재는 세로 높이 하한 (m)
        private const double MaxTurnPerStep = 0.5; // 한 서브스텝에 도는 각도 상한 (rad): 기본 서브스텝 2.5ms 에서 200 rad/s
        private const double MinLineSize = 0.1;    // 줄 방향을 정하는 두 이웃 방향(장력 가중) 합의 길이 하한, 장력 합에 대한 비율 (이보다 작으면 줄이 접힌 자리)
        private const double MinLineTension = 1e-6; // 두 구간 장력 합이 이보다 작으면(N) 줄 방향 없음 (굽힘 강성 토크 없음)
        private const double MaxDampingStep = 0.25; // 굽힘 감쇠 상한: c·dt / I. 감쇠 반작용이 연결구 힘으로 명시적으로 나가 한 서브스텝 늦게 가속도 토크로 돌아오므로, 크면 과보정으로 발산 (측정: 가벼운 연결구에서 0.61 안정, 0.85 발산)

        private Vector3 gravity;    // 중력 가속도 (m/s²)

        public Vector3 Gravity => gravity;

        public HangingBodyForce(Vector3 gravity)
        {
            this.gravity = gravity.IsFinite() ? gravity : Vector3.zero;
        }

        public void Apply(RigSimulation simulation, float deltaTime)
        {
            if ((deltaTime > 0f) == false || float.IsInfinity(deltaTime))
                return;

            var nodes = simulation.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                RigHangingBody body = nodes[i].Hanging;
                if (body != null)
                    Apply(simulation, nodes[i], body, deltaTime);
            }
        }

        void Apply(RigSimulation simulation, RigNode anchor, RigHangingBody body, double deltaTime)
        {
            double inertia = body.Inertia;
            if ((inertia > 0.0) == false || double.IsInfinity(inertia))
                return;

            double3 g = RigMath.ToDouble(gravity);
            double gravitySize = math.length(g);
            double3 up = gravitySize > 0.0 ? -g / gravitySize : new double3(0.0, 1.0, 0.0);

            double3 axis = SafeNormalize(body.direction);
            if (math.lengthsq(axis) < 0.5)
                axis = up;
            double3 omega = RigMath.IsFinite(body.angularVelocity) ? body.angularVelocity : double3.zero;

            // 연결구 가속도 (지난 서브스텝 속도 변화)
            double3 anchorVelocity = anchor.velocity;
            double3 anchorAcceleration = body.hasLastAnchorVelocity ? (anchorVelocity - body.lastAnchorVelocity) / deltaTime : double3.zero;
            if (RigMath.IsFinite(anchorAcceleration) == false)
                anchorAcceleration = double3.zero;
            body.lastAnchorVelocity = anchorVelocity;
            body.hasLastAnchorVelocity = true;

            double mass = body.Mass;
            double centerOfMass = body.CenterOfMass;
            double diameter = body.Diameter;
            double3 arm = axis * centerOfMass;

            double extent = UpdateSubmersion(anchor, body, axis);
            double wet = body.submersion;

            // 외력 (무게중심의 중력, 부력 중심의 부력)과 굽힘 강성 토크
            double3 weight = g * mass;
            double3 lift = up * (gravitySize * RigFluid.WaterDensity * body.Volume * wet);
            double3 line = body.BendStiffness > 0f ? GetLineDirection(simulation, anchor) : double3.zero;
            double3 torque = GetTorque(body, axis, weight, lift, line);

            // 굽힘 감쇠: 회전 속도를 줄임 = −c·ω (절대 회전 기준, 항상 에너지를 뺌)
            // 줄 방향 기준(−c·(ω − 줄 방향 회전 속도))으로 하면 반작용 짝힘을 줄에 주지 않으므로, 늘어진 줄의 가벼운 줄 점이
            // 흔들릴 때 그 흔들림을 찌에 일로 넣어 찌가 멈추지 않고 돌았음 (world 씬 오버헤드 대기에서 10 ~ 20 rad/s)
            double damping = math.min((double)body.BendDamping, MaxDampingStep * inertia / deltaTime);

            // 저항: 무게중심 속도 기준 (지름의 구, 잠긴 만큼 물)
            double3 centerVelocity = anchorVelocity + math.cross(omega, arm);
            double airDrag = wet < 1.0 ? RigFluid.GetSphereDrag(RigFluid.AirDensity, RigFluid.AirViscosity, diameter, math.length(centerVelocity - anchor.wind)) * (1.0 - wet) : 0.0;
            double waterDrag = wet > 0.0 ? RigFluid.GetSphereDrag(RigFluid.WaterDensity, RigFluid.WaterViscosity, diameter, math.length(centerVelocity - anchor.current)) * wet : 0.0;
            double drag = airDrag + waterDrag;
            double3 fluid = drag > 0.0 ? (anchor.wind * airDrag + anchor.current * waterDrag) / drag : double3.zero;
            if (RigMath.IsFinite(fluid) == false || (drag >= 0.0) == false || double.IsInfinity(drag))
            {
                drag = 0.0;
                fluid = double3.zero;
            }

            // 회전: I·ω' = I·ω + dt·(토크 + 연결구 저항 · 가속도 토크), 회전 저항 c·r² · 굽힘 감쇠 · 굽힘 강성은 암시적
            double3 rotationTorque = torque
                + math.cross(arm, (fluid - anchorVelocity) * drag)
                - math.cross(arm, anchorAcceleration * mass);
            double denominator = inertia + deltaTime * (drag * centerOfMass * centerOfMass + damping) + deltaTime * deltaTime * body.BendStiffness;
            double3 nextOmega = (omega * inertia + rotationTorque * deltaTime) / denominator;
            nextOmega -= axis * math.dot(nextOmega, axis);
            if (RigMath.IsFinite(nextOmega) == false)
                nextOmega = double3.zero;

            // 보호: 한 서브스텝 회전을 MaxTurnPerStep 안으로 (중력 · 부력 토크와 원심력이 명시적이라 너무 빨리 돌면 발산)
            double speed = math.length(nextOmega);
            double maxSpeed = MaxTurnPerStep / deltaTime;
            if (speed > maxSpeed)
                nextOmega *= maxSpeed / speed;

            double3 nextAxis = Rotate(axis, nextOmega, deltaTime);
            ApplyGround(anchor, body, ref nextAxis, ref nextOmega);
            body.direction = nextAxis;
            body.angularVelocity = nextOmega;

            if (anchor.IsKinematic)
                return;

            // 경첩이 연결구에 전하는 힘: 돌린 뒤의 축 · 각속도로 구함 (연결구는 이 뒤에 풀리므로)
            // 돌리기 전 축으로 넘기면, 다음 서브스텝에서 원심력으로 생긴 연결구 가속도가 새 축에 수직 성분을 가져
            // 가속도 토크로 각속도를 더 키움 (빠르게 돌 때 기하급수로 발산)
            double3 hingeTorque = GetTorque(body, nextAxis, weight, lift, line) - nextOmega * damping;
            double ratio = mass * centerOfMass / inertia;
            double3 hinge = weight + lift - math.cross(hingeTorque, nextAxis) * ratio + nextAxis * (mass * centerOfMass * math.lengthsq(nextOmega));
            anchor.AddForce(hinge);

            // 관성 · 저항은 계수로 (축 방향 전부, 수직 방향은 무게중심 둘레 관성 비율만큼)
            double perpendicular = body.PerpendicularMassRatio;
            anchor.AddDrag(nextAxis, mass / deltaTime, mass * perpendicular / deltaTime, anchorVelocity);
            if (drag > 0.0)
                anchor.AddDrag(nextAxis, drag, drag * perpendicular, fluid);

            // 수면에 걸친 동안: 부력이 잠긴 깊이에 비례하는 스프링(세로), 수면 감쇠
            if (wet > 0.0 && wet < 1.0)
            {
                double stiffness = gravitySize * RigFluid.WaterDensity * body.Volume / extent;
                anchor.AddDrag(up, stiffness * deltaTime, 0.0, double3.zero);
                if (body.SurfaceDamping > 0f)
                    anchor.AddDrag(up, body.SurfaceDamping, 0.0, anchor.current);
            }
        }

        // 잠긴 비율 · 부력 중심을 정하고 잠김을 잰 세로 높이(m)를 돌려줌
        // 몸통(부력 구간)을 막대로 보고, 수면이 막대의 세로 범위(기울면 지름만큼 넓어짐)를 지나는 정도로 잠긴 비율을 구함
        static double UpdateSubmersion(RigNode anchor, RigHangingBody body, double3 axis)
        {
            double start = body.BodyStart;
            double length = body.BodyLength;
            body.submersion = 0.0;
            body.buoyancyCenter = start + length * 0.5;
            if (anchor.hasWater == false)
                return MinExtent;

            double rise = length * axis.y;
            double side = 0.5 * body.Diameter * math.sqrt(math.max(0.0, 1.0 - axis.y * axis.y));
            double tail = anchor.position.y + start * axis.y;    // 몸통 아래 끝 높이
            double head = tail + rise;
            double low = math.min(tail, head) - side;
            double high = math.max(tail, head) + side;
            double extent = math.max(high - low, MinExtent);
            double ratio = (anchor.waterHeight - low) / extent;
            body.submersion = math.isfinite(ratio) ? math.saturate(ratio) : 0.0;

            // 부력 중심: 축 위 수면 아래 부분의 가운데. 거의 수평이면 가운데로 섞음
            double center = length * 0.5;
            if (math.abs(rise) > 1e-9)
            {
                double cross = math.saturate((anchor.waterHeight - tail) / rise);    // 축이 수면을 지나는 비율 자리
                center = rise > 0.0 ? length * cross * 0.5 : length * (1.0 + cross) * 0.5;
            }
            double weight = body.Diameter > 0f ? math.saturate(math.abs(rise) / body.Diameter) : 1.0;
            double buoyancyCenter = start + math.lerp(length * 0.5, center, weight);
            body.buoyancyCenter = math.isfinite(buoyancyCenter) ? buoyancyCenter : start + length * 0.5;
            return extent;
        }

        // 꼬리 둘레 토크: 무게중심의 중력, 부력 중심의 부력, 연결 굽힘 강성
        static double3 GetTorque(RigHangingBody body, double3 axis, double3 weight, double3 lift, double3 line)
        {
            return math.cross(axis * body.CenterOfMass, weight) + math.cross(axis * body.buoyancyCenter, lift) + GetBendTorque(axis, line, body.BendStiffness);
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
                line += SafeNormalize(bodies[index - 1].position - anchor.position) * upperTension;
            if (index + 1 < bodies.Count)
                line -= SafeNormalize(bodies[index + 1].position - anchor.position) * lowerTension;
            return math.length(line) >= MinLineSize * total ? SafeNormalize(line) : double3.zero;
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

        // 머리가 연결구의 지면 평면 아래로 가면 축을 위로 돌리고, 땅 쪽으로 도는 각속도를 없앰
        static void ApplyGround(RigNode anchor, RigHangingBody body, ref double3 axis, ref double3 omega)
        {
            if (anchor.hasGround == false)
                return;

            double3 normal = SafeNormalize(anchor.groundNormal);
            if (math.lengthsq(normal) < 0.5)
                return;

            double length = body.Length;
            double radius = 0.5 * body.Diameter;
            double height = math.dot(anchor.position - anchor.groundPoint, normal);
            double rise = math.dot(axis, normal);
            if (height + length * rise - radius >= 0.0)
                return;

            double wanted = math.clamp((radius - height) / length, -1.0, 1.0);
            if (rise >= wanted)
                return;

            double3 tangent = SafeNormalize(axis - normal * rise);
            if (math.lengthsq(tangent) < 0.5)
                tangent = SafeNormalize(math.cross(normal, new double3(1.0, 0.0, 0.0)));
            if (math.lengthsq(tangent) < 0.5)
                tangent = SafeNormalize(math.cross(normal, new double3(0.0, 0.0, 1.0)));
            axis = SafeNormalize(tangent * math.sqrt(math.max(0.0, 1.0 - wanted * wanted)) + normal * wanted);

            if (math.dot(math.cross(omega, axis), normal) < 0.0)
                omega = double3.zero;
        }

        // 축을 각속도 × dt 만큼 돌림 (로드리게스 회전)
        static double3 Rotate(double3 axis, double3 omega, double deltaTime)
        {
            double speed = math.length(omega);
            double angle = speed * deltaTime;
            if ((angle > 1e-12) == false || double.IsInfinity(angle))
                return axis;

            double3 turn = omega / speed;
            double cos = math.cos(angle);
            double sin = math.sin(angle);
            double3 rotated = axis * cos + math.cross(turn, axis) * sin + turn * (math.dot(turn, axis) * (1.0 - cos));
            double3 result = SafeNormalize(rotated);
            return math.lengthsq(result) > 0.5 ? result : axis;
        }

        static double3 SafeNormalize(double3 value)
        {
            double size = math.length(value);
            return size > 1e-12 && double.IsInfinity(size) == false ? value / size : double3.zero;
        }

        public IRigForce Clone()
        {
            return new HangingBodyForce(gravity);
        }
    }
}
