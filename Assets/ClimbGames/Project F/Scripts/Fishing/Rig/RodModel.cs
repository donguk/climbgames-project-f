using System;
using Unity.Mathematics;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 로드 값 (연결 코드가 로드 스펙과 본 체인에서 만들어 넘김)
    [Serializable]
    public struct RodSettings
    {
        public float referenceForce;        // 기준 하중 (N): 이 힘에서 referenceDeflection 만큼 휨
        public float referenceDeflection;   // 기준 하중일 때 팁 처짐 (m)
        public float maxDeflection;         // 최대 처짐 (m): 가까워질수록 단단해짐
        public float frequency;             // 하중 없을 때 팁 고유 진동수 (Hz)
        public float dampingRatio;          // 앵커 기준 감쇠비
        public float airDrag;               // 공기 저항 (1/s)
        public float maxTipMass;            // 팁 유효 질량 상한 (kg, 0 이하면 상한 없음)

        // 휨 스프링의 힘 표 (없으면 식으로 계산): 처짐 0 ~ maxDeflection 을 고르게 나눈 지점마다의 힘 (N), 첫 값은 0 이고 늘기만 함
        // 로드 정역학(RodProfile)으로 만든 표를 넘김. 있으면 referenceForce / referenceDeflection 은 길이 방향 스프링 세기에만 씀.
        public float[] forceByDeflection;

        // 휜 로드의 팁이 닿는 자리 (없으면 그립에서 앵커까지 거리로 일정)
        // 로드 축에서 벌어진 각도 0 ~ reachAngleRange 를 고르게 나눈 지점마다의 그립 ~ 팁 거리 (m): 휠수록 팁이 그립에 가까워짐
        public float[] reachByAngle;
        public float reachAngleRange;       // 표가 덮는 각도 범위 (deg)
    }

    // 로드: 팁은 질량이 있는 노드이고, 로드가 휘지 않았을 때의 팁 위치(앵커)에 스프링으로 묶임
    // - 휨 스프링: 처짐 d 에서의 힘. 처음엔 무르고 휠수록 단단함. 둘 중 하나로 정함
    //   · 힘 표(forceByDeflection)가 있으면 표를 보간. 표 끝(maxDeflection)을 넘으면 마지막 기울기로 이어지는 직선
    //   · 없으면 식: 힘 = F₀ · −ln(1 − d / 최대 처짐), F₀ 은 기준 하중에서 기준 처짐이 되게 정함.
    //     최대 처짐의 KneeRatio 를 넘으면 그 점의 기울기로 이어지는 직선 (힘이 무한대로 가지 않게)
    // - 길이 방향: 로드는 길이 방향으로 늘거나 줄지 않으므로 그립 ~ 팁 거리를 뻣뻣한 스프링으로 잡음
    //   (로드가 물고기를 똑바로 가리키면 완충이 없고, 옆으로 당겨질 때만 휨)
    // - 두 스프링 모두 힘과 함께 세기 × dt 를 저항 계수로 넘겨 암시적으로 풂 (서브스텝이 길거나 로드가 단단해도 발산하지 않고,
    //   길이 제약 풀이가 쓰는 역질량에 로드의 무름이 들어가 줄 장력과 맞음)
    // - 팁 질량 = 처음 강성 / (2π · 진동수)², maxTipMass 를 넘지 않음
    // - 팁 노드 자체 질량의 중력은 상쇄: 로드 자중 처짐은 앵커에 이미 들어 있음 (팁이 맡은 줄 무게는 그대로 걸림)
    // RigSimulation.AttachRod 로 만듦
    public class RodModel
    {
        private const double KneeRatio = 0.9;           // 이 비율(처짐 / 최대 처짐)을 넘으면 직선으로 이어감
        private const double MinReferenceRatio = 0.001; // 기준 처짐 / 최대 처짐 하한
        private const double RadialStiffnessRatio = 100.0;  // 길이 방향 스프링 세기 / 휨 세기 (식: F₀ / 최대 처짐, 표: 기준 하중 / 기준 처짐)
        private const double MinDistance = 1e-9;
        private const int PulledTipIterations = 32;         // 당겨진 팁 자리를 찾는 이분법 횟수
        private const double PulledTipAngleStep = 1e-4;     // 궤적의 접선을 잴 때의 각도 간격 (rad)
        private const double PulledTipMinLength = 1e-4;     // 이보다 짧은 거리(m)로는 방향을 정하지 않음
        private const double PulledTipMinLever = 0.01;      // 줄 방향의 접선 성분이 이보다 작으면 줄이 로드를 휘게 하지 못하는 것으로 봄

        private readonly RigSimulation simulation;
        private RigNode tip;
        private RodSettings settings;
        private bool isValid;
        private double curveForce;          // F₀ (N): 식 갈래의 곡선 세기
        private double baseStiffness;       // 처짐 0 에서의 휨 강성 (N/m)
        private double radialStiffness;     // 길이 방향 스프링 세기 (N/m)
        private float[] forceTable;         // 힘 표 (없으면 null: 식 갈래)
        private double tableStep;           // 힘 표 한 칸의 처짐 (m)
        private double tipMass;             // 팁 유효 질량 (kg)

        // 자세: 스텝 시작(from)에서 끝(target)까지 서브스텝마다 고르게 이동
        private double3 gripFrom, gripTarget;
        private double3 axisFrom, axisTarget;
        private double3 anchorFrom, anchorTarget;
        private double3 gripVelocity;
        private double3 anchorVelocity;
        private bool hasPose;

        private double springForce;         // 마지막 서브스텝의 휨 스프링 힘 (N)

        public RigNode Tip => tip;
        public RodSettings Settings => settings;
        // 값이 맞게 들어와 스프링이 동작하는지
        public bool IsValid => isValid && hasPose;
        public float TipMass => (float)tipMass;
        // 처짐 0 에서의 휨 강성 (N/m)
        public float InitialStiffness => (float)baseStiffness;
        // 휨 스프링을 힘 표로 계산하는지 (false 면 식)
        public bool UsesTable => forceTable != null;
        // 하중 없을 때 실제 팁 진동수 (Hz): 팁 질량 상한에 걸리면 설정 값보다 높음
        public float Frequency => tipMass > 0.0 ? (float)(Math.Sqrt(baseStiffness / tipMass) / (2.0 * Math.PI)) : 0f;
        public Vector3 Grip => RigMath.ToVector(gripTarget);
        public Vector3 Anchor => RigMath.ToVector(anchorTarget);
        // 팁 처짐 (m): 앵커에서 팁까지 거리
        public float Deflection => hasPose ? (float)math.distance(tip.position, anchorTarget) : 0f;
        // 휨 스프링 힘 (N, 마지막 서브스텝)
        public float SpringForce => (float)springForce;

        // 팁이 앵커에서 deflection(m) 만큼 벗어났을 때의 휨 스프링 힘 (N): 스텝에서 쓰는 것과 같은 곡선
        // 로드 값이 맞지 않거나 입력이 유한하지 않거나 0 이하면 0
        public float GetSpringForce(float deflection)
        {
            if (isValid == false || float.IsFinite(deflection) == false || deflection <= 0f)
                return 0f;

            double force = GetForce(deflection);
            return math.isfinite(force) ? (float)math.max(0.0, force) : 0f;
        }

        // pullPoint 에서 줄로 당겨 팁 처짐이 deflection(m) 이 되는 팁 자리와 그때의 줄 장력(N)을 구함
        // - 팁은 그립, 앵커, pullPoint 를 지나는 평면 안에서 로드가 닿는 거리(각도별 거리 표)를 따라 움직임
        // - 장력: 팁이 움직이는 방향(궤적의 접선)으로 줄이 당기는 힘과 휨 스프링 힘이 같아야 함
        //   (궤적에 수직인 성분은 길이 방향 스프링이 받음)
        // - 줄에 달린 것의 무게는 넣지 않음
        // 못 구하면 false (tipPosition 은 앵커, tension 은 0): 로드 값이 맞지 않음, pullPoint 가 로드 축 위,
        // pullPoint 쪽으로는 그만큼 휠 수 없음, 줄이 궤적에 거의 수직
        public bool TryGetPulledTip(Vector3 pullPoint, float deflection, out Vector3 tipPosition, out float tension)
        {
            tipPosition = Anchor;
            tension = 0f;
            if (IsValid == false || pullPoint.IsFinite() == false || float.IsFinite(deflection) == false)
                return false;
            if (deflection <= 0f)
                return true;

            double3 toAnchor = anchorTarget - gripTarget;
            double straight = math.length(toAnchor);
            if ((straight > PulledTipMinLength) == false)
                return false;

            // 평면의 두 축: forward 그립 → 앵커, side 는 그에 수직이고 pullPoint 쪽
            double3 forward = toAnchor / straight;
            double3 toPull = RigMath.ToDouble(pullPoint) - gripTarget;
            double3 side = toPull - forward * math.dot(toPull, forward);
            double sideLength = math.length(side);
            if ((sideLength > PulledTipMinLength) == false)
                return false;
            side /= sideLength;

            // 팁이 갈 수 있는 끝: 그립에서 본 pullPoint 방향 (그 너머로는 줄이 당기지 못함)
            double maxAngle = math.atan2(sideLength, math.dot(toPull, forward));
            if ((math.distance(GetTipAt(forward, side, maxAngle, straight), anchorTarget) >= deflection) == false)
                return false;

            double low = 0.0;
            double high = maxAngle;
            for (int i = 0; i < PulledTipIterations; i++)
            {
                double middle = (low + high) * 0.5;
                if (math.distance(GetTipAt(forward, side, middle, straight), anchorTarget) < deflection)
                    low = middle;
                else
                    high = middle;
            }

            double angle = (low + high) * 0.5;
            double3 position = GetTipAt(forward, side, angle, straight);
            double3 tangent = GetTipAt(forward, side, angle + PulledTipAngleStep, straight) - GetTipAt(forward, side, angle - PulledTipAngleStep, straight);
            double3 fromAnchor = position - anchorTarget;
            double3 line = RigMath.ToDouble(pullPoint) - position;
            double tangentLength = math.length(tangent);
            double distance = math.length(fromAnchor);
            double lineLength = math.length(line);
            if ((tangentLength > MinDistance && distance > MinDistance && lineLength > PulledTipMinLength) == false)
                return false;

            tangent /= tangentLength;
            double lever = math.dot(line / lineLength, tangent);
            if ((lever > PulledTipMinLever) == false)
                return false;

            double pull = GetForce(distance) * math.max(0.0, math.dot(fromAnchor / distance, tangent)) / lever;
            if (math.isfinite(pull) == false || RigMath.IsFinite(position) == false)
                return false;

            tipPosition = RigMath.ToVector(position);
            tension = (float)pull;
            return true;
        }

        // 그립, 앵커를 지나는 평면에서 forward 로부터 angle(rad) 만큼 side 쪽으로 돌아간 방향의 팁 자리 (로드가 닿는 거리만큼)
        double3 GetTipAt(double3 forward, double3 side, double angle, double straight)
        {
            double3 direction = forward * math.cos(angle) + side * math.sin(angle);
            double along = math.dot(direction, axisTarget);
            double across = math.length(direction - axisTarget * along);
            return gripTarget + direction * GetReach(across, along, straight, out _);
        }

        internal RodModel(RigSimulation simulation, RigNode tip)
        {
            this.simulation = simulation;
            this.tip = tip;
        }

        // 로드 값을 정하고 팁 노드 질량을 맞춤. 값이 맞지 않으면 false (스프링이 동작하지 않음).
        public bool Configure(RodSettings value)
        {
            settings = value;
            isValid = MathUtility.IsPositive(value.referenceForce)
                && MathUtility.IsPositive(value.referenceDeflection)
                && MathUtility.IsPositive(value.maxDeflection)
                && MathUtility.IsPositive(value.frequency);
            if (isValid == false)
                return false;

            double max = value.maxDeflection;
            forceTable = IsValidTable(value.forceByDeflection) ? value.forceByDeflection : null;
            if (forceTable != null)
            {
                tableStep = max / (forceTable.Length - 1);
                curveForce = 0.0;
                baseStiffness = forceTable[1] / tableStep;
                radialStiffness = (double)value.referenceForce / value.referenceDeflection * RadialStiffnessRatio;
            }
            else
            {
                double ratio = math.clamp((double)value.referenceDeflection / max, MinReferenceRatio, KneeRatio);
                tableStep = 0.0;
                curveForce = value.referenceForce / -Math.Log(1.0 - ratio);
                baseStiffness = curveForce / max;
                radialStiffness = baseStiffness * RadialStiffnessRatio;
            }

            double omega = 2.0 * Math.PI * value.frequency;
            tipMass = baseStiffness / (omega * omega);
            if (MathUtility.IsPositive(value.maxTipMass))
                tipMass = math.min(tipMass, value.maxTipMass);

            isValid = tipMass > 0.0 && math.isfinite(tipMass) && math.isfinite(baseStiffness) && math.isfinite(curveForce) && math.isfinite(radialStiffness);
            if (isValid)
                tip.SetMass((float)tipMass);
            return isValid;
        }

        // 로드 자세를 바로 정함 (처음 놓을 때, 순간 이동): 스텝 안에서 보간하지 않음. 팁 노드는 옮기지 않음 (RigSimulation.Teleport).
        // grip 그립 위치, axis 로드 축 방향, anchor 로드가 휘지 않았을 때의 팁 위치
        public bool Teleport(Vector3 grip, Vector3 axis, Vector3 anchor)
        {
            if (SetPose(grip, axis, anchor) == false)
                return false;

            gripFrom = gripTarget;
            axisFrom = axisTarget;
            anchorFrom = anchorTarget;
            gripVelocity = double3.zero;
            anchorVelocity = double3.zero;
            return true;
        }

        // 다음 Step 끝의 로드 자세 (Step 안에서 서브스텝마다 고르게 이동)
        public bool SetPose(Vector3 grip, Vector3 axis, Vector3 anchor)
        {
            if (grip.IsFinite() == false || axis.IsFinite() == false || anchor.IsFinite() == false)
                return false;

            gripTarget = RigMath.ToDouble(grip);
            anchorTarget = RigMath.ToDouble(anchor);

            // 축이 없으면 그립 → 앵커 방향
            double3 direction = RigMath.ToDouble(axis);
            if ((math.lengthsq(direction) > MinDistance) == false)
                direction = anchorTarget - gripTarget;
            axisTarget = (math.lengthsq(direction) > MinDistance) ? math.normalize(direction) : new double3(0.0, 1.0, 0.0);

            if (hasPose == false)
            {
                gripFrom = gripTarget;
                axisFrom = axisTarget;
                anchorFrom = anchorTarget;
                hasPose = true;
            }

            return true;
        }

        internal void BeginStep(double deltaTime)
        {
            gripVelocity = (gripTarget - gripFrom) / deltaTime;
            anchorVelocity = (anchorTarget - anchorFrom) / deltaTime;
            if (RigMath.IsFinite(gripVelocity) == false || RigMath.IsFinite(anchorVelocity) == false)
            {
                gripVelocity = double3.zero;
                anchorVelocity = double3.zero;
            }
        }

        internal void EndStep()
        {
            gripFrom = gripTarget;
            axisFrom = axisTarget;
            anchorFrom = anchorTarget;
        }

        // 서브스텝의 힘 계산 단계: ratio 는 이번 서브스텝 시작 시점의 스텝 진행 비율 (0 ~ 1)
        internal void Apply(double ratio, double deltaTime)
        {
            springForce = 0.0;
            if (IsValid == false || tip.IsKinematic)
                return;

            double3 grip = math.lerp(gripFrom, gripTarget, ratio);
            double3 anchor = math.lerp(anchorFrom, anchorTarget, ratio);
            double3 axis = math.lerp(axisFrom, axisTarget, ratio);
            axis = (math.lengthsq(axis) > MinDistance) ? math.normalize(axis) : axisTarget;

            ApplyBend(anchor, deltaTime);
            ApplyReach(grip, anchor, axis, deltaTime);

            // 감쇠: 앵커 기준 (2ζω × 질량), 공기 기준 (airDrag × 질량)
            double omega = Math.Sqrt(baseStiffness / tipMass);
            tip.AddDrag(2.0 * math.max(0.0, (double)settings.dampingRatio) * omega * tipMass, anchorVelocity);
            tip.AddDrag(math.max(0.0, (double)settings.airDrag) * tipMass, tip.wind);

            // 로드 자중은 앵커에 들어 있으므로 팁 노드 자체 질량의 중력을 상쇄
            var forces = simulation.Forces;
            for (int i = 0; i < forces.Count; i++)
            {
                if (forces[i] is GravityForce gravity)
                    tip.AddForce(-RigMath.ToDouble(gravity.Gravity) * (double)tip.Mass);
            }
        }

        // 휨 스프링: 앵커 쪽으로 F(처짐). 암시적 항은 처짐 방향으로 접선 강성, 그에 수직으로 할선 강성 (힘 / 처짐).
        void ApplyBend(double3 anchor, double deltaTime)
        {
            double3 offset = tip.position - anchor;
            double distance = math.length(offset);
            if (math.isfinite(distance) == false)
                return;

            if (distance < MinDistance)
            {
                tip.AddDrag(baseStiffness * deltaTime, anchorVelocity);
                return;
            }

            double3 direction = offset / distance;
            double force = GetForce(distance);
            springForce = force;
            tip.AddForce(-direction * force);
            tip.AddDrag(direction, GetStiffness(distance) * deltaTime, force / distance * deltaTime, anchorVelocity);
        }

        // 길이 방향 스프링: 그립 ~ 팁 거리를 로드가 닿는 거리로
        // 닿는 거리가 팁 방향 각도에 따라 달라지면(거리 표) 팁이 움직일 수 있는 궤적은 원이 아니므로, 그립 쪽이 아니라 궤적에 수직으로 당김:
        //   방향 = (거리 − 닿는 거리(각도)) 의 기울기 = 그립에서 본 팁 방향 − (닿는 거리의 각도 기울기 / 거리) × 각도가 커지는 방향
        // (그립 쪽으로만 당기면 궤적을 따라 미끄러지는 방향의 힘이 남아, 같은 하중에서 정역학 계산보다 더 휨)
        void ApplyReach(double3 grip, double3 anchor, double3 axis, double deltaTime)
        {
            double3 offset = tip.position - grip;
            double distance = math.length(offset);
            if (math.isfinite(distance) == false || distance < MinDistance)
                return;

            double3 direction = offset / distance;
            double along = math.dot(direction, axis);
            double3 lateral = direction - axis * along;
            double across = math.length(lateral);
            double reach = GetReach(across, along, math.distance(anchor, grip), out double slope);
            if ((reach > 0.0) == false)
                return;

            double3 normal = direction;
            double scale = 1.0;
            if (slope != 0.0 && across > MinDistance)
            {
                double3 turn = lateral / across * along - axis * across;    // 각도가 커지는 방향 (단위 벡터)
                normal = direction - turn * (slope / distance);
                scale = math.length(normal);
                if (math.isfinite(scale) == false || scale < MinDistance)
                    return;
                normal /= scale;
            }

            double stiffness = radialStiffness * scale * scale;
            tip.AddForce(-normal * (radialStiffness * scale * (distance - reach)));
            tip.AddDrag(normal, stiffness * deltaTime, 0.0, gripVelocity);
        }

        // 휜 각도별 거리 표가 있으면 그 값, 없으면 그립 ~ 앵커 거리. slope 는 닿는 거리의 각도 기울기 (m/rad, 표가 없거나 범위를 넘으면 0)
        // across, along: 그립에서 본 팁 방향의 로드 축 수직·평행 성분
        double GetReach(double across, double along, double straight, out double slope)
        {
            slope = 0.0;
            float[] table = settings.reachByAngle;
            if (table == null || table.Length < 2 || (settings.reachAngleRange > 0.001f) == false)
                return straight;

            double angle = math.degrees(math.atan2(across, along));
            if (math.isfinite(angle) == false)
                return straight;

            double position = math.saturate(angle / settings.reachAngleRange) * (table.Length - 1);
            int index = math.clamp((int)position, 0, table.Length - 2);
            double reach = math.lerp((double)table[index], (double)table[index + 1], position - index);
            if ((reach > 0.0 && math.isfinite(reach)) == false)
                return straight;

            if (angle < settings.reachAngleRange)
                slope = ((double)table[index + 1] - table[index]) / math.radians((double)settings.reachAngleRange / (table.Length - 1));
            return reach;
        }

        // 힘 표를 쓸 수 있는지: 2칸 이상, 첫 값 0, 값이 유한하고 늘기만 함 (첫 칸은 반드시 늘어야 처음 강성이 있음)
        static bool IsValidTable(float[] table)
        {
            if (table == null || table.Length < 3)
                return false;
            if (table[0] != 0f || (table[1] > 0f) == false)
                return false;

            for (int i = 1; i < table.Length; i++)
            {
                if (float.IsFinite(table[i]) == false || table[i] < table[i - 1])
                    return false;
            }
            return true;
        }

        // 처짐에서의 휨 스프링 힘 (N)
        double GetForce(double distance)
        {
            double max = settings.maxDeflection;
            if (forceTable != null)
            {
                int last = forceTable.Length - 1;
                if (distance >= max)
                    return forceTable[last] + (forceTable[last] - forceTable[last - 1]) / tableStep * (distance - max);

                double position = distance / tableStep;
                int index = math.clamp((int)position, 0, last - 1);
                return math.lerp((double)forceTable[index], (double)forceTable[index + 1], position - index);
            }

            double ratio = distance / max;
            if (ratio <= KneeRatio)
                return curveForce * -Math.Log(1.0 - ratio);

            double kneeForce = curveForce * -Math.Log(1.0 - KneeRatio);
            double kneeSlope = curveForce / max / (1.0 - KneeRatio);
            return kneeForce + kneeSlope * (distance - KneeRatio * max);
        }

        // 처짐에서의 접선 강성 (N/m)
        double GetStiffness(double distance)
        {
            double max = settings.maxDeflection;
            if (forceTable != null)
            {
                // 칸 가운데를 기준으로 이웃 칸의 기울기와 보간 (칸 경계에서 값이 튀지 않게)
                int cells = forceTable.Length - 1;
                double position = math.clamp(distance / tableStep - 0.5, 0.0, cells - 1.0);
                int index = math.clamp((int)position, 0, math.max(cells - 2, 0));
                double from = (forceTable[index + 1] - forceTable[index]) / tableStep;
                double to = cells > 1 ? (forceTable[index + 2] - forceTable[index + 1]) / tableStep : from;
                return math.lerp(from, to, position - index);
            }

            double ratio = math.min(distance / max, KneeRatio);
            return curveForce / max / (1.0 - ratio);
        }

        internal RodModel Clone(RigSimulation simulation, RigNode tip)
        {
            var clone = new RodModel(simulation, tip);
            clone.settings = settings;
            clone.isValid = isValid;
            clone.curveForce = curveForce;
            clone.radialStiffness = radialStiffness;
            clone.forceTable = forceTable;
            clone.tableStep = tableStep;
            clone.baseStiffness = baseStiffness;
            clone.tipMass = tipMass;
            clone.gripFrom = gripFrom;
            clone.gripTarget = gripTarget;
            clone.axisFrom = axisFrom;
            clone.axisTarget = axisTarget;
            clone.anchorFrom = anchorFrom;
            clone.anchorTarget = anchorTarget;
            clone.gripVelocity = gripVelocity;
            clone.anchorVelocity = anchorVelocity;
            clone.hasPose = hasPose;
            clone.springForce = springForce;
            return clone;
        }
    }
}
