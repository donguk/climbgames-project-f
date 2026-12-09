using Unity.Mathematics;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 채비 물리의 노드: 로드 팁, 손, 찌, 봉돌, 바늘·물고기처럼 실제 질량을 가진 점
    // 위치는 RigSimulation 만 바꿈 (밖에서는 RigSimulation.Teleport, SetKinematicTarget)
    // 위치·속도는 안에서 double 로 저장하고 밖에는 Vector3 로 줌
    public class RigNode
    {
        public const float MinMass = 1e-6f;     // 질량 하한 (kg)
        public const float LinePointGroundFriction = 0.5f;  // 줄 점의 지면 마찰 계수 (나일론 줄과 흙·풀, 약 0.4 ~ 0.6)

        private readonly string name;           // 진단용 이름
        private float mass;                     // 몸체 질량 (kg)
        private bool isKinematic;               // 위치 고정 노드 (힘·제약으로 움직이지 않고 목표 위치를 따라감)
        private RigBody body;                   // 몸체 크기 (저항·부력·지면 접촉)
        private bool isLinePoint;               // 줄 점: 몸체 질량 0, 질량은 붙은 줄 조각의 줄 질량뿐 (RigSimulation 이 넣고 뺌)
        private RigHangingBody hanging;         // 이 노드(연결구)에 매달린 몸체 (찌, 없으면 null). HangingBodyForce 가 풂

        internal double3 position;
        internal double3 velocity;
        internal double3 force;                 // 이번 서브스텝에 쌓인 힘 (N)
        internal double3 stepStart;             // 서브스텝 시작 위치
        internal double3 kinematicFrom;         // 고정 노드: 스텝 시작 위치
        internal double3 kinematicTarget;       // 고정 노드: 스텝 끝 목표 위치
        internal double lineMass;               // 붙은 구간들의 줄 질량 절반씩의 합 (kg, RigSimulation 이 서브스텝마다 정함)

        // 저항 (힘 모듈이 AddDrag 로 서브스텝마다 쌓음): 힘 = drag × (유체 속도 − 노드 속도)
        internal double3x3 drag;                // 방향별 저항 계수 (N·s/m)
        internal double3 dragForce;             // Σ 저항 계수 × 유체 속도 (N)

        // 환경 조회 결과 (RigSimulation 이 스텝마다 정함)
        internal bool hasWater;
        internal double waterHeight;
        internal bool hasGround;
        internal double3 groundPoint;           // 조회한 위치 바로 아래의 지면 점
        internal double3 groundNormal = new double3(0.0, 1.0, 0.0);
        internal double3 wind;
        internal double3 current;

        // 물·땅 상태 (RigSimulation 이 서브스텝마다 정함)
        internal double submersion;             // 몸체가 물에 잠긴 비율 (0 ~ 1)
        internal bool isOnGround;
        internal double contactPush;            // 이번 서브스텝에 지면이 밀어 올린 거리 합 (m)
        internal double contactFriction;        // 이번 서브스텝에 마찰로 줄인 이동 거리 합 (m)

        // 풀이용 값 (RigSimulation.PrepareSolve 가 서브스텝마다 정함)
        internal double geometricStiffness;     // 팽팽한 구간들이 옆 방향으로 붙잡는 세기 합 (N/m) = Σ 장력 / 구간 거리
        internal double3 referenceVelocity;     // 이웃 노드 속도의 가중 평균 (m/s)
        internal double addedMass;              // 빠른 노드 감쇠가 더한 풀이 질량 (kg)
        internal double3x3 solveInverse;        // 풀이에 쓰는 역질량 = (질량 + addedMass + dt × 저항 계수)⁻¹, 고정 노드는 0
        internal double solveMassRatio = 1.0;   // 실제 질량 / (질량 + addedMass) (1 이면 감쇠 없음)

        public string Name => name;
        // 몸체 질량 (kg)
        public float Mass => mass;
        // 이 노드가 맡은 줄 질량 (kg): 붙은 구간 줄 질량의 절반씩
        public float LineMass => (float)lineMass;
        // 몸체 + 줄 질량 (kg): 중력·관성에 쓰는 값
        public float TotalMass => (float)(mass + lineMass);
        public bool IsKinematic => isKinematic;
        // 줄 점 (장비가 아니라 구간 안의 줄): RigSimulation.Bodies 에만 있고 Nodes 에는 없음
        public bool IsLinePoint => isLinePoint;
        internal double MassValue => mass + lineMass;
        public float InverseMass => isKinematic ? 0f : (float)(1.0 / (mass + lineMass));
        public RigBody Body => body;
        // 매달린 몸체 (없으면 null)
        public RigHangingBody Hanging => hanging;
        // 장비 질량 (kg): 몸체 + 매달린 몸체 (줄 질량 제외)
        public float GearMass => hanging != null ? mass + hanging.Mass : mass;
        public Vector3 Position => RigMath.ToVector(position);
        public Vector3 Velocity => RigMath.ToVector(velocity);
        public Vector3 Force => RigMath.ToVector(force);
        // 빠른 노드 감쇠가 걸린 정도 (0 없음 ~ 1 에 가까울수록 강함)
        public float StiffDamping => (float)(1.0 - solveMassRatio);
        // 몸체가 물에 잠긴 비율 (0 ~ 1)
        public float Submersion => (float)submersion;
        // 몸체나 매달린 몸체가 물에 닿음
        public bool IsInWater => submersion > 0.0 || (hanging != null && hanging.submersion > 0.0);
        public bool IsOnGround => isOnGround;
        // 스텝 시작에 조회한 이 노드 위치의 수면·지면 (없으면 Has 가 false)
        public bool HasWater => hasWater;
        public float WaterHeight => (float)waterHeight;
        public bool HasGround => hasGround;
        public float GroundHeight => (float)groundPoint.y;
        // 스텝 시작에 조회한 이 노드 위치의 바람·물살 (m/s)
        public Vector3 Wind => RigMath.ToVector(wind);
        public Vector3 Current => RigMath.ToVector(current);

        internal RigNode(string name, float mass, double3 position, bool isKinematic)
        {
            this.name = name;
            this.mass = MinMass;
            this.isKinematic = isKinematic;
            this.position = position;
            stepStart = position;
            kinematicFrom = position;
            kinematicTarget = position;
            SetMass(mass);
            solveInverse = isKinematic ? default : double3x3.identity / this.mass;
        }

        // 줄 점: 몸체 질량 0 (질량 하한을 두지 않음: 1mg 하한이 14cm 줄(8mg)에 12% 를 더함), 크기 없는 몸체에 줄 지면 마찰
        // 질량은 RigSimulation 이 서브스텝마다 정하는 lineMass 뿐이므로, 줄 질량이 있는 구간에만 넣음
        internal static RigNode CreateLinePoint(double3 position, double3 velocity)
        {
            var node = new RigNode("Line", MinMass, position, false);
            node.mass = 0f;
            node.isLinePoint = true;
            node.velocity = velocity;
            node.body = new RigBody(0f, 0f, 0f, 0f, 1f, LinePointGroundFriction);
            return node;
        }

        // 몸체 질량 (kg): 유한하고 0 보다 큰 값만 받음 (아니면 지금 값 유지)
        public void SetMass(float value)
        {
            if (isLinePoint)
                return;     // 줄 점은 몸체 질량 0 그대로
            mass = Mathf.Max(MinMass, MathUtility.PositiveOr(value, mass));
        }

        public void SetKinematic(bool value)
        {
            isKinematic = value;
            kinematicFrom = position;
            kinematicTarget = position;
        }

        // 매달린 몸체를 붙이거나(null 이면 뗌) 바꿈. 줄 점에는 붙이지 않음
        public void SetHanging(RigHangingBody value)
        {
            if (isLinePoint == false)
                hanging = value;
        }

        public void SetBody(RigBody value)
        {
            body = value;
        }

        // 힘 모듈이 서브스텝마다 부름 (유한하지 않은 힘은 버림)
        public void AddForce(Vector3 value)
        {
            if (value.IsFinite())
                force += RigMath.ToDouble(value);
        }

        // 방향과 상관없는 저항: 힘 = coefficient × (fluidVelocity − 노드 속도)
        // 힘으로 더하지 않고 계수로 받아 암시적으로 풂 (계수가 아무리 커도 속도가 유체 속도를 지나치지 않음)
        public void AddDrag(float coefficient, Vector3 fluidVelocity)
        {
            if (fluidVelocity.IsFinite())
                AddDrag((double)coefficient, RigMath.ToDouble(fluidVelocity));
        }

        internal void AddForce(double3 value)
        {
            if (RigMath.IsFinite(value))
                force += value;
        }

        internal void AddDrag(double coefficient, double3 fluidVelocity)
        {
            if ((coefficient > 0.0) == false || double.IsInfinity(coefficient) || RigMath.IsFinite(fluidVelocity) == false)
                return;

            drag += double3x3.identity * coefficient;
            dragForce += fluidVelocity * coefficient;
        }

        // 방향에 따라 다른 저항 (줄): axis 방향으로는 along, 그에 수직인 방향으로는 across (N·s/m). axis 는 단위 벡터.
        internal void AddDrag(double3 axis, double along, double across, double3 fluidVelocity)
        {
            if ((along >= 0.0) == false || (across >= 0.0) == false || double.IsInfinity(along) || double.IsInfinity(across))
                return;
            if (RigMath.IsFinite(axis) == false || RigMath.IsFinite(fluidVelocity) == false)
                return;

            // across × I + (along − across) × axis axisᵀ
            double difference = along - across;
            var matrix = new double3x3(axis * (axis.x * difference), axis * (axis.y * difference), axis * (axis.z * difference));
            matrix += double3x3.identity * across;

            drag += matrix;
            dragForce += math.mul(matrix, fluidVelocity);
        }

        internal void ClearForce()
        {
            force = double3.zero;
            drag = default;
            dragForce = double3.zero;
        }

        internal RigNode Clone()
        {
            var clone = new RigNode(name, mass, position, isKinematic);
            clone.mass = mass;
            clone.isLinePoint = isLinePoint;
            clone.body = body;
            clone.hanging = hanging?.Clone();
            clone.velocity = velocity;
            clone.force = force;
            clone.stepStart = stepStart;
            clone.kinematicFrom = kinematicFrom;
            clone.kinematicTarget = kinematicTarget;
            clone.lineMass = lineMass;
            clone.drag = drag;
            clone.dragForce = dragForce;
            clone.hasWater = hasWater;
            clone.waterHeight = waterHeight;
            clone.hasGround = hasGround;
            clone.groundPoint = groundPoint;
            clone.groundNormal = groundNormal;
            clone.wind = wind;
            clone.current = current;
            clone.submersion = submersion;
            clone.isOnGround = isOnGround;
            clone.contactPush = contactPush;
            clone.contactFriction = contactFriction;
            clone.geometricStiffness = geometricStiffness;
            clone.referenceVelocity = referenceVelocity;
            clone.addedMass = addedMass;
            clone.solveInverse = solveInverse;
            clone.solveMassRatio = solveMassRatio;
            return clone;
        }
    }
}
