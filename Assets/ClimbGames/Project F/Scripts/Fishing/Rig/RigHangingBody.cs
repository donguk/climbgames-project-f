using Unity.Mathematics;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 줄 위 노드(연결구)에 매달린 강체: 꼬리찌처럼 한 끝(꼬리)이 연결구에 경첩으로 붙고, 무게중심 · 부력 중심이 따로 있음
    // 노드 목록 · 구간에 들어가지 않고 연결구 노드가 가짐 (RigNode.Hanging). 줄 사슬은 그대로
    // 상태는 축 방향(꼬리 → 머리)과 각속도. HangingBodyForce 가 서브스텝마다 힘 · 토크를 계산해 돌리고, 연결구에 경첩이 전하는 힘을 줌
    // 몸체는 길이 Length 의 막대로 봄: 부력은 그 안의 몸통 구간(BodyStart ~ BodyStart + BodyLength, 지름 Diameter)만 가짐 (꼬리 · 안테나 부피는 무시)
    //   잠김 · 부력 중심은 축 위 몸통 구간에서 구함, 저항은 지름의 구
    public class RigHangingBody
    {
        private const float MinLength = 0.001f;     // 길이 하한 (m)

        private readonly string name;
        private readonly float mass;                // 몸체 질량 (kg)
        private readonly float volume;              // 다 잠겼을 때 밀어내는 물의 부피 (m³)
        private readonly float length;              // 꼬리 ~ 머리 길이 (m)
        private readonly float diameter;            // 지름 (m): 저항 · 수평일 때 잠김 높이
        private readonly float centerOfMass;        // 꼬리에서 무게중심까지 (m, 0 ~ length)
        private readonly float bendStiffness;       // 연결 굽힘 강성 (N·m/rad): 축을 줄 방향으로 되돌리는 회전 스프링
        private readonly float bendDamping;         // 연결 굽힘 감쇠 (N·m·s/rad): 회전 속도를 줄임 (고무의 내부 마찰, 고리의 축 마찰). 줄에 반작용을 주지 않으므로 절대 회전 기준
        private readonly float bodyStart;           // 꼬리에서 몸통(부력 구간) 시작까지 (m)
        private readonly float bodyLength;          // 몸통 길이 (m)
        private readonly float surfaceDamping;      // 수면 감쇠 (N·s/m): 수면에 걸친 동안 위아래 움직임을 줄임

        internal double3 direction = new double3(0.0, 1.0, 0.0);   // 축 방향 (꼬리 → 머리, 단위 벡터)
        internal double3 angularVelocity;           // 각속도 (rad/s, 축에 수직)
        internal double3 lastAnchorVelocity;        // 지난 서브스텝의 연결구 속도 (연결구 가속도를 구함)
        internal bool hasLastAnchorVelocity;
        internal double submersion;                 // 몸체가 물에 잠긴 비율 (0 ~ 1)
        internal double buoyancyCenter;             // 꼬리에서 부력 중심까지 (m)

        public string Name => name;
        public float Mass => mass;
        public float Volume => volume;
        public float Length => length;
        public float Diameter => diameter;
        public float CenterOfMass => centerOfMass;
        public float BendStiffness => bendStiffness;
        public float BendDamping => bendDamping;
        public float BodyStart => bodyStart;
        public float BodyLength => bodyLength;
        public float SurfaceDamping => surfaceDamping;
        // 꼬리 둘레 회전 관성 (kg·m²): 무게중심 둘레 (막대 m·L²/12) + m·r²
        public double Inertia => mass * ((double)centerOfMass * centerOfMass + (double)length * length / 12.0);
        // 무게중심 둘레 관성 / 꼬리 둘레 관성: 연결구가 축에 수직으로 움직일 때 느끼는 질량의 비율
        public double PerpendicularMassRatio => Inertia > 0.0 ? mass * ((double)length * length / 12.0) / Inertia : 0.0;
        public Vector3 Direction => RigMath.ToVector(direction);
        public Vector3 AngularVelocity => RigMath.ToVector(angularVelocity);
        public float Submersion => (float)submersion;
        public bool IsInWater => submersion > 0.0;
        public float BuoyancyCenter => (float)buoyancyCenter;

        // mass 질량 (kg), volume 다 잠겼을 때 부피 (m³), length 꼬리 ~ 머리 (m), diameter 지름 (m),
        // centerOfMass 꼬리에서 무게중심 (m), bendStiffness 연결 굽힘 강성 (N·m/rad), surfaceDamping 수면 감쇠 (N·s/m),
        // bendDamping 연결 굽힘 감쇠 (N·m·s/rad), bodyStart 꼬리에서 몸통 시작 (m), bodyLength 몸통 길이 (m, 0 이하면 시작부터 머리까지)
        public RigHangingBody(string name, float mass, float volume, float length, float diameter, float centerOfMass, float bendStiffness,
            float surfaceDamping = 0f, float bendDamping = 0f, float bodyStart = 0f, float bodyLength = 0f)
        {
            this.name = name;
            this.mass = Mathf.Max(RigNode.MinMass, MathUtility.PositiveOr(mass, RigNode.MinMass));
            this.volume = MathUtility.NonNegative(volume);
            this.length = Mathf.Max(MinLength, MathUtility.PositiveOr(length, MinLength));
            this.diameter = MathUtility.NonNegative(diameter);
            this.centerOfMass = Mathf.Clamp(MathUtility.NonNegative(centerOfMass), 0f, this.length);
            this.bendStiffness = MathUtility.NonNegative(bendStiffness);
            this.surfaceDamping = MathUtility.NonNegative(surfaceDamping);
            this.bendDamping = MathUtility.NonNegative(bendDamping);
            this.bodyStart = Mathf.Clamp(MathUtility.NonNegative(bodyStart), 0f, this.length - MinLength);
            float rest = this.length - this.bodyStart;
            this.bodyLength = bodyLength > 0f && float.IsFinite(bodyLength) ? Mathf.Clamp(bodyLength, MinLength, rest) : rest;
        }

        // 축 방향을 정하고 각속도를 없앰 (유한하지 않거나 길이가 0 이면 무시)
        public void SetDirection(Vector3 value)
        {
            double3 axis = RigMath.ToDouble(value);
            double size = math.length(axis);
            if ((size > 1e-9) == false || double.IsInfinity(size))
                return;

            direction = axis / size;
            ResetMotion();
        }

        // 각속도를 정함 (rad/s, 축 방향 성분은 버림). 유한하지 않으면 무시
        public void SetAngularVelocity(Vector3 value)
        {
            double3 omega = RigMath.ToDouble(value);
            if (RigMath.IsFinite(omega) == false)
                return;

            angularVelocity = omega - direction * math.dot(omega, direction);
        }

        // 각속도와 연결구 가속도 기록을 없앰 (순간 이동, 던지기)
        public void ResetMotion()
        {
            angularVelocity = double3.zero;
            hasLastAnchorVelocity = false;
        }

        // anchor 연결구 위치에서의 무게중심 위치
        public Vector3 GetCenter(Vector3 anchor)
        {
            return anchor + Direction * centerOfMass;
        }

        internal RigHangingBody Clone()
        {
            var clone = new RigHangingBody(name, mass, volume, length, diameter, centerOfMass, bendStiffness, surfaceDamping, bendDamping, bodyStart, bodyLength);
            clone.direction = direction;
            clone.angularVelocity = angularVelocity;
            clone.lastAnchorVelocity = lastAnchorVelocity;
            clone.hasLastAnchorVelocity = hasLastAnchorVelocity;
            clone.submersion = submersion;
            clone.buoyancyCenter = buoyancyCenter;
            return clone;
        }
    }
}
