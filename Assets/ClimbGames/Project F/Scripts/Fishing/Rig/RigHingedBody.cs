using Unity.Mathematics;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 줄 위 노드(연결구: 찌고무 · 찌홀더 · 구멍, BobberData.mount)에 경첩으로 붙은 강체: 꼬리찌처럼 한 끝(꼬리)이 연결구에 붙고, 무게중심 · 부력 중심이 따로 있음
    // 노드를 참조만 하고 RigSimulation 이 가짐 (AttachHingedBody)
    // 상태는 무게중심 위치 · 속도, 축 방향(꼬리 → 머리) · 각속도 (축 대칭이라 축을 도는 회전은 없음). 관성은 무게중심 둘레 막대 m·L²/12
    // 풀이는 줄과 같은 XPBD 반복 안에서 (RigHingedSolver): 꼬리 ↔ 연결구 점 이음, 머리 ↔ 땅 위치 접촉 · 마찰
    // 힘은 HingedBodyForce 가 쌓음: 중력, 부력(몸통 타원체), 저항(지름의 구), 연결 굽힘 강성 · 감쇠, 줄이 몸통을 지나는 찌는 줄이 세우는 강성
    // 모양은 막대(RigShape.Stick): 부력은 그 안의 몸통 구간(타원체)만 가짐 (꼬리 · 안테나 부피는 무시), 머리는 지름의 구로 땅에 닿음
    public class RigHingedBody
    {
        private readonly string name;
        private float mass;                         // 몸체 질량 (kg)
        private float centerOfMass;                 // 꼬리에서 무게중심까지 (m, 0 ~ 길이)
        private RigShape shape;                     // 막대 모양 (길이 · 몸통 구간 · 지름 · 부피)
        private RigMaterial material;               // 머리 지면 마찰 · 수면 감쇠
        private float bendStiffness;                // 연결 굽힘 강성 (N·m/rad): 축을 줄 방향으로 되돌리는 회전 스프링
        private float bendDamping;                  // 연결 굽힘 감쇠 (N·m·s/rad): 회전 속도를 줄임 (고무의 내부 마찰, 고리의 축 마찰). 줄에 반작용을 주지 않으므로 절대 회전 기준

        private bool isLinePassing;                 // 줄이 머리(위 구멍)로 들어와 몸통을 지나 꼬리(아래 구멍)로 나감. 연결구가 미끄러질 때만 (구멍찌)

        internal RigNode node;                      // 꼬리가 붙은 연결구 노드 (RigSimulation.AttachHingedBody 가 정함)
        internal double3 position;                  // 무게중심 위치 (m)
        internal double3 velocity;                  // 무게중심 속도 (m/s)
        internal double3 direction = new double3(0.0, 1.0, 0.0);   // 축 방향 (꼬리 → 머리, 단위 벡터)
        internal double3 angularVelocity;           // 각속도 (rad/s, 축에 수직)

        // 서브스텝 상태 (RigHingedSolver)
        internal double3 stepPosition;              // 서브스텝 시작의 무게중심 위치 (속도 갱신)
        internal double3 stepDirection;             // 서브스텝 시작의 축 방향 (각속도 갱신)
        internal double3 headStart;                 // 서브스텝 시작의 머리 위치 (마찰이 되돌리는 기준)
        internal double3 force;                     // 이번 서브스텝에 쌓인 힘 (N, 무게중심)
        internal double3 torque;                    // 이번 서브스텝에 쌓인 토크 (N·m, 무게중심 둘레)
        internal double drag;                       // 저항 계수 (N·s/m): 힘 = drag × (fluid − 속도), 암시적으로 풂
        internal double3 fluid;                     // 저항 기준 유체 속도 (m/s)
        internal double surfaceStiffness;           // 수면에 걸친 동안 세로 부력 스프링 (N/m), 암시적으로 풂
        internal double surfaceDamping;             // 수면에 걸친 동안 세로 감쇠 (N·s/m), 기준은 물살 세로 속도
        internal double lineStiffness;              // 몸통을 지나는 줄이 축을 위 줄 방향으로 세우는 강성 (N·m/rad, 위 줄 장력 × 길이): 구멍찌만, 암시적으로 풂
        internal double3x3 nodeInverse;             // 줄을 푸는 동안 보관하는 연결구 자신의 풀이 역질량 (BeginLineSolve ~ EndLineSolve)
        internal bool isInLineSolve;                // 연결구의 풀이 역질량에 이 몸체가 들어가 있음 (BeginLineSolve ~ EndLineSolve)
        internal double turnInertia;                // 이번 서브스텝에 이음 · 접촉이 몸체를 돌릴 때 쓰는 관성 (kg·m²): 관성 + dt·굽힘 감쇠 + dt²·굽힘 강성
        internal double contactPush;                // 이번 서브스텝에 땅이 머리를 민 거리 합 (m)
        internal double contactImpulse;             // 이번 서브스텝에 땅이 법선으로 민 양 (kg·m, ÷ dt² 이 받침 힘)
        internal bool isHeadOnGround;               // 머리가 땅에 닿음 (마지막 서브스텝)
        internal bool isHeadHeld;                   // 정지 마찰이 머리 미끄럼을 다 되돌림 (마지막 서브스텝)
        internal double groundSupport;              // 땅이 머리를 받치는 힘 (N, 마지막 서브스텝, 닿지 않으면 0)

        // 환경 (스텝마다 머리 자리에서 한 번 조회)
        internal bool hasWater;
        internal double waterHeight;
        internal bool hasGround;
        internal double3 groundPoint;
        internal double3 groundNormal = new double3(0.0, 1.0, 0.0);
        internal double3 wind;
        internal double3 current;
        internal double submersion;                 // 몸체가 물에 잠긴 비율 (0 ~ 1)
        internal double3 buoyancyCenter;            // 꼬리에서 부력 중심까지 (m, 월드 방향): 둥근 몸통이 기울면 잠긴 쪽으로 옮겨 가 축을 벗어남

        public string Name => name;
        public RigNode Node => node;
        public float Mass => mass;
        public float CenterOfMass => centerOfMass;
        public RigShape Shape => shape;
        public RigMaterial Material => material;
        public float BendStiffness => bendStiffness;
        public float BendDamping => bendDamping;
        // 줄이 몸통을 지나는 찌로 풂: 위 줄이 머리에, 아래 줄이 꼬리에 닿음 (미끄러지지 않는 연결구에서는 꼬리 한 점)
        public bool IsLinePassing => isLinePassing && node != null && node.IsSliding;
        // 무게중심 둘레 회전 관성 (kg·m², 축에 수직): 막대 m·L²/12
        public double Inertia => mass * ((double)shape.Length * shape.Length / 12.0);
        public Vector3 Position => RigMath.ToVector(position);
        public Vector3 Velocity => RigMath.ToVector(velocity);
        public Vector3 Direction => RigMath.ToVector(direction);
        public Vector3 AngularVelocity => RigMath.ToVector(angularVelocity);
        // 꼬리 · 머리 위치 (몸체 기준. 꼬리는 이음 풀이로 연결구와 거의 같음)
        public Vector3 Tail => RigMath.ToVector(TailPoint);
        public Vector3 Head => RigMath.ToVector(HeadPoint);
        public float Submersion => (float)submersion;
        public bool IsInWater => submersion > 0.0;
        // 꼬리에서 부력 중심까지 축을 따라 잰 거리 (m)
        public float BuoyancyCenter => (float)math.dot(buoyancyCenter, direction);
        // 땅이 머리를 받치는 힘 (N, 마지막 서브스텝, 닿지 않으면 0)
        public float GroundSupport => (float)groundSupport;
        // 머리가 땅에 닿아 있는지 · 정지 마찰로 붙잡혔는지 (마지막 서브스텝)
        public bool IsHeadOnGround => isHeadOnGround;
        public bool IsHeadHeld => isHeadHeld;
        // 머리 자리에서 조회한 지면 (스텝마다)
        public bool HasGround => hasGround;
        public Vector3 GroundPoint => RigMath.ToVector(groundPoint);
        public Vector3 GroundNormal => RigMath.ToVector(groundNormal);

        internal double3 TailPoint => position - direction * centerOfMass;
        internal double3 HeadPoint => position + direction * (shape.Length - (double)centerOfMass);

        // mass 질량 (kg), centerOfMass 꼬리에서 무게중심 (m), shape 막대 모양 (RigShape.Stick, 다른 모양이면 막대로 맞춤),
        // material 머리 지면 마찰 · 수면 감쇠, bendStiffness 연결 굽힘 강성 (N·m/rad), bendDamping 연결 굽힘 감쇠 (N·m·s/rad), isLinePassing 줄이 몸통을 지남
        public RigHingedBody(string name, float mass, float centerOfMass, RigShape shape, RigMaterial material, float bendStiffness, float bendDamping = 0f, bool isLinePassing = false)
        {
            this.name = name;
            SetValues(mass, centerOfMass, shape, material, bendStiffness, bendDamping, isLinePassing);
            position = direction * this.centerOfMass;
        }

        // 값을 바꿈 (인자는 생성자와 같음): 꼬리 자리 · 축 · 회전 속도는 그대로, 무게중심만 새 자리로
        public void Configure(float mass, float centerOfMass, RigShape shape, RigMaterial material, float bendStiffness, float bendDamping = 0f, bool isLinePassing = false)
        {
            double3 tail = TailPoint;
            double3 tailVelocity = velocity - math.cross(angularVelocity, direction * (double)this.centerOfMass);
            SetValues(mass, centerOfMass, shape, material, bendStiffness, bendDamping, isLinePassing);
            position = tail + direction * this.centerOfMass;
            velocity = tailVelocity + math.cross(angularVelocity, direction * (double)this.centerOfMass);
        }

        void SetValues(float mass, float centerOfMass, RigShape shape, RigMaterial material, float bendStiffness, float bendDamping, bool isLinePassing)
        {
            this.mass = Mathf.Max(RigNode.MinMass, MathUtility.PositiveOr(mass, RigNode.MinMass));
            this.shape = RigShape.Stick(shape.Length, shape.Diameter, shape.Volume, shape.BodyStart, shape.BodyLength);
            this.centerOfMass = Mathf.Clamp(MathUtility.NonNegative(centerOfMass), 0f, this.shape.Length);
            this.material = material;
            this.bendStiffness = MathUtility.NonNegative(bendStiffness);
            this.bendDamping = MathUtility.NonNegative(bendDamping);
            this.isLinePassing = isLinePassing;
        }

        // 축 방향을 정하고 움직임을 멈춤: 꼬리는 그 자리 (붙어 있으면 연결구 자리)에 둠. 유한하지 않거나 길이가 0 이면 무시
        public void SetDirection(Vector3 value)
        {
            double3 axis = RigMath.ToDouble(value);
            double size = math.length(axis);
            if ((size > 1e-9) == false || double.IsInfinity(size))
                return;

            double3 tail = node != null ? node.position : TailPoint;
            direction = axis / size;
            position = tail + direction * centerOfMass;
            buoyancyCenter = direction * (shape.BodyStart + shape.BodyLength * 0.5);
            ResetMotion();
        }

        // 각속도를 정함 (rad/s, 축 방향 성분은 버림): 꼬리를 중심으로 도는 것으로 보고 무게중심 속도도 맞춤. 유한하지 않으면 무시
        public void SetAngularVelocity(Vector3 value)
        {
            double3 omega = RigMath.ToDouble(value);
            if (RigMath.IsFinite(omega) == false)
                return;

            angularVelocity = omega - direction * math.dot(omega, direction);
            double3 tailVelocity = node != null ? node.velocity : double3.zero;
            velocity = tailVelocity + math.cross(angularVelocity, direction * centerOfMass);
        }

        // 움직임을 없앰: 무게중심 속도는 연결구 속도로 (붙어 있지 않으면 0), 각속도 0, 접촉 기록 지움 (순간 이동, 던지기)
        public void ResetMotion()
        {
            velocity = node != null ? node.velocity : double3.zero;
            angularVelocity = double3.zero;
            groundSupport = 0.0;
            isHeadOnGround = false;
            isHeadHeld = false;
        }

        // 꼬리를 tail 에 두도록 몸체를 옮김 (축은 그대로)
        internal void PlaceTail(double3 tail)
        {
            position = tail + direction * centerOfMass;
            stepPosition = position;
            stepDirection = direction;
            headStart = HeadPoint;
        }

        // 상태까지 복사한 몸체. 노드는 복제본 시뮬레이션의 노드로 잇게 target 으로 받음
        internal RigHingedBody Clone(RigNode target)
        {
            var clone = new RigHingedBody(name, mass, centerOfMass, shape, material, bendStiffness, bendDamping, isLinePassing);
            clone.node = target;
            clone.position = position;
            clone.velocity = velocity;
            clone.direction = direction;
            clone.angularVelocity = angularVelocity;
            clone.stepPosition = stepPosition;
            clone.stepDirection = stepDirection;
            clone.headStart = headStart;
            clone.isHeadOnGround = isHeadOnGround;
            clone.isHeadHeld = isHeadHeld;
            clone.groundSupport = groundSupport;
            clone.hasWater = hasWater;
            clone.waterHeight = waterHeight;
            clone.hasGround = hasGround;
            clone.groundPoint = groundPoint;
            clone.groundNormal = groundNormal;
            clone.wind = wind;
            clone.current = current;
            clone.submersion = submersion;
            clone.buoyancyCenter = buoyancyCenter;
            return clone;
        }
    }
}
