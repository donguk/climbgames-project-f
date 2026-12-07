using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 물고기가 스텝마다 넣는 헤엄 값
    public struct FishThrustInput
    {
        public Vector3 direction;           // 원하는 추진 방향 (단위 벡터가 아니어도 됨)
        public float speed;                 // 원하는 속도 (m/s)
        public float maxThrust;             // 추진력 상한 (N)
        public float turnSpeed;             // 방향을 돌리는 빠르기 (deg/s)
        public float dragCoefficient;       // 물 저항 계수 (N per (m/s)²)
        public float responseTime;          // 원하는 속도로 맞추는 응답 시간 (초)
        public float tailBeatRatio;         // 꼬리 박동: 추진력이 1 ± 이 비율로 흔들림 (0 ~ 1)
        public float tailBeatFrequency;     // 꼬리 박동 수 (Hz)
        public float surfaceLimit;          // 스스로 올라갈 수 있는 노드 높이 상한 (m, 없으면 +무한대)
        public float floor;                 // 스스로 내려갈 수 있는 노드 높이 하한 (m, 없으면 −무한대)
        public float bodyHeight;            // 몸 높이 (m): 상한·하한에 이만큼 남았을 때부터 그쪽으로 미는 힘을 줄임
        public float damping;               // 속도 감쇠 (1/s): 물 밖에 매달려 있을 때 흔들림을 줄임 (0 이면 없음)
    }

    // 줄 끝 노드(바늘을 문 물고기)의 추진과 물 저항
    // - 원하는 속도로 맞추려고 밀다가, 줄에 붙잡혀 그 속도가 안 나오면 추진력 상한까지 밂 (속도 제어)
    //   추진력 = clamp(c × v원함² + m × (v원함 − v진행) / τ, 0, 상한) × 꼬리 박동 × 잠긴 비율
    // - 헤엄 범위: 위치는 막지 않고, 수면 상한 위·바닥 아래로 미는 세로 성분만 남은 여유만큼 줄임
    // - 물 저항 c × v × |v| 는 저항 계수로 넘겨 암시적으로 풂 (빠르거나 서브스텝이 길어도 발산하지 않음)
    // - 퍼덕임(AddImpulse)은 순간 속도 변화가 아니라 짧은 시간에 나눈 힘으로 줌 (줄 장력이 튀지 않게)
    // 켜져 있지 않으면(Activate 전) 아무것도 하지 않음. 노드 참조를 들지 않고 RigSimulation.EndNode 를 씀.
    public class FishThrustForce : IRigForce
    {
        public const float ImpulseDuration = 0.05f;     // 퍼덕임 충격을 나눠 주는 시간 (초)
        private const float MinResponseTime = 0.01f;
        private const float MinBodyHeight = 0.01f;

        private bool isActive;
        private FishThrustInput input;
        private Vector3 facing = Vector3.forward;   // 지금 추진 방향 (단위 벡터)
        private float thrust;                       // 마지막 서브스텝 추진력 (N)
        private float beatPhase;                    // 꼬리 박동 위상 (회)
        private Vector3 impulse;                    // 아직 주지 않은 충격 (N·s)
        private float impulseTime;                  // 남은 충격을 나눠 줄 시간 (초)

        public bool IsActive => isActive;
        public Vector3 Facing => facing;
        public float Thrust => thrust;
        public bool HasImpulse => impulseTime > 0f;

        // 추진을 켬: facing 은 처음 추진 방향, beatPhase 는 꼬리 박동 시작 위상 (물고기마다 다르게)
        public void Activate(Vector3 facing, float beatPhase = 0f)
        {
            isActive = true;
            input = default;
            this.facing = facing.IsFinite() && facing.sqrMagnitude > 1e-6f ? facing.normalized : Vector3.forward;
            this.beatPhase = MathUtility.OrDefault(beatPhase, 0f);
            thrust = 0f;
            ClearImpulse();
        }

        public void Deactivate()
        {
            isActive = false;
            input = default;
            thrust = 0f;
            ClearImpulse();
        }

        public void SetInput(in FishThrustInput value)
        {
            input = value;
        }

        // 충격 (N·s = 질량 × 속도 변화): ImpulseDuration 동안 나눈 힘으로 줌. 아직 남은 충격은 버림.
        public void AddImpulse(Vector3 value)
        {
            if (value.IsFinite() == false)
                return;

            impulse = value;
            impulseTime = ImpulseDuration;
        }

        public void ClearImpulse()
        {
            impulse = Vector3.zero;
            impulseTime = 0f;
        }

        public void Apply(RigSimulation simulation, float deltaTime)
        {
            if (isActive == false || (deltaTime > 0f) == false)
                return;

            RigNode node = simulation.EndNode;
            if (node == null || node.IsKinematic)
                return;

            float submersion = Mathf.Clamp01(node.Submersion);
            Vector3 velocity = node.Velocity;
            Vector3 current = node.Current;

            // 추진 방향: 원하는 방향으로 turnSpeed 만큼 돌림
            Vector3 desired = input.direction.IsFinite() && input.direction.sqrMagnitude > 1e-6f ? input.direction.normalized : facing;
            Vector3 turned = Vector3.RotateTowards(facing, desired, MathUtility.NonNegative(input.turnSpeed) * Mathf.Deg2Rad * deltaTime, 0f);
            facing = turned.IsFinite() && turned.sqrMagnitude > 1e-6f ? turned.normalized : desired;

            // 물 저항 (물 밖에서는 없음: 공기 중에는 진자처럼 흔들림)
            float drag = MathUtility.NonNegative(input.dragCoefficient) * submersion;
            float relativeSpeed = (velocity - current).magnitude;
            if (drag > 0f && float.IsFinite(relativeSpeed))
                node.AddDrag(drag * relativeSpeed, current);

            // 속도 감쇠 (회수 중 매달린 물고기)
            float mass = node.TotalMass;
            float damping = MathUtility.NonNegative(input.damping);
            if (damping > 0f)
                node.AddDrag(damping * mass, Vector3.zero);

            // 추진력 (속도 제어, 상한): 물을 밀어야 나아가므로 잠긴 비율만큼
            float speed = MathUtility.NonNegative(input.speed);
            float along = Vector3.Dot(velocity, facing);
            float wanted = drag * speed * speed + mass * (speed - along) / Mathf.Max(MinResponseTime, MathUtility.OrDefault(input.responseTime, 0f));
            beatPhase += MathUtility.NonNegative(input.tailBeatFrequency) * deltaTime;
            if (beatPhase > 1024f)
                beatPhase -= 1024f;
            float beat = Mathf.Max(0f, 1f + Mathf.Clamp01(MathUtility.OrDefault(input.tailBeatRatio, 0f)) * Mathf.Sin(beatPhase * Mathf.PI * 2f));
            thrust = Mathf.Clamp(MathUtility.OrDefault(wanted, 0f), 0f, MathUtility.NonNegative(input.maxThrust)) * beat * submersion;

            // 헤엄 범위: 상한 위·바닥 아래로 미는 세로 성분을 남은 여유(몸 높이 기준)만큼 줄임
            Vector3 push = facing;
            float height = Mathf.Max(MinBodyHeight, MathUtility.OrDefault(input.bodyHeight, 0f));
            float y = node.Position.y;
            if (push.y > 0f)
            {
                if (float.IsNaN(input.surfaceLimit) == false)
                    push.y *= Mathf.Clamp01((input.surfaceLimit - y) / height);
            }
            else if (float.IsNaN(input.floor) == false)
            {
                push.y *= Mathf.Clamp01((y - input.floor) / height);
            }

            node.AddForce(push * thrust);

            // 퍼덕임: 남은 충격을 남은 시간에 나눠 줌
            if (impulseTime > 0f)
            {
                float step = Mathf.Min(deltaTime, impulseTime);
                Vector3 portion = impulse * (step / impulseTime);
                node.AddForce(portion / deltaTime);
                impulse -= portion;
                impulseTime -= step;
                if (impulseTime <= 1e-6f)
                    ClearImpulse();
            }
        }

        public IRigForce Clone()
        {
            var clone = new FishThrustForce();
            clone.isActive = isActive;
            clone.input = input;
            clone.facing = facing;
            clone.thrust = thrust;
            clone.beatPhase = beatPhase;
            clone.impulse = impulse;
            clone.impulseTime = impulseTime;
            return clone;
        }
    }
}
