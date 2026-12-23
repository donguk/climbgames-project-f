using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 캐스팅 계획의 결과
    public struct CastPlan
    {
        public bool isValid;            // 목표에 닿는 속도가 있음
        public Vector3 velocity;        // 채비에 줄 출발 속도 (m/s)
        public float flightTime;        // 비행 시간 (초)
        public float distance;          // 목표까지 수평 거리 (m)
        public float lineLength;        // 팁에서 목표까지 직선거리 (m): 줄 길이 상한의 기준
    }

    // 캐스팅 출발 속도를 정함: 던지는 각도는 고정, 속력은 저항 없는 포물선 공식
    // - 줄과 공기에 잃는 속도는 날아가는 동안 CastGuideForce 가 채워 줌 (같은 목표 · 비행 시간으로 켬)
    //   복제본을 미리 날려 보고 속력을 찾던 방식은 던지는 프레임이 0.1초 넘게 멈춰서 뺌
    // - 넘겨받은 시뮬레이션은 바꾸지 않음
    public static class CastPlanner
    {
        public const float MaxSpeed = 60f;              // 출발 속력 상한 (m/s): 넘으면 실패
        public const float MinAngle = 1f;               // 던지는 각도 범위 (deg)
        public const float MaxAngle = 89f;

        private const float MinDistance = 0.01f;        // 이보다 가까운 목표(m)는 던질 수 없는 것으로 봄
        private const float AimBlendHeight = 0.05f;     // 조준점을 섞는 높이 (m): 가장 낮은 장비보다 이만큼 높을 때마다 비중이 1/e
        private const float AimRelativeTime = 0.4f;     // 장비끼리의 상대 움직임이 이어진다고 보는 시간 (초): 줄에 묶여 돌므로 더 멀리는 맞지 않음

        // 던지기 준비: 늘어난 줄을 풀고 릴을 프리스풀로 (상한 없음, 감기 0)
        // 손 노드는 부르는 쪽이 먼저 뺌
        public static void Prepare(RigSimulation simulation, float spoolFriction)
        {
            if (simulation == null || simulation.Nodes.Count == 0)
                return;

            simulation.RelaxStretch(simulation.Nodes[0]);

            ReelModel reel = simulation.Reel;
            if (reel == null)
                return;

            reel.Mode = ReelMode.FreeSpool;
            reel.SetSpoolFriction(spoolFriction);
            reel.SetRetrieveSpeed(0f);
            reel.SetMaxLength(float.PositiveInfinity);
        }

        // 팁 아래 채비(위치 고정 노드와 로드 팁을 뺀 모든 노드)에 같은 속도를 줌
        // 노드마다 다른 속도를 주면 채비가 서로 벌어지며 줄이 당겨져 출발 속도가 흐트러짐
        public static void Launch(RigSimulation simulation, Vector3 velocity)
        {
            if (simulation == null)
                return;

            var nodes = simulation.Bodies;     // 줄 점이 있으면 함께
            for (int i = 0; i < nodes.Count; i++)
            {
                if (IsLaunched(simulation, nodes[i]))
                    simulation.SetVelocity(nodes[i], velocity);     // 경첩 몸체도 같은 속도 (SetVelocity 가 몸체 속도를 맞추고 각속도를 0 으로)
            }
        }

        // prepared(Prepare 를 마친 시뮬레이션)의 채비를 target 에 떨어뜨릴 속도를 구함. 못 구하면 false (plan.isValid 도 false)
        // angle 은 수평 위로 던지는 각도 (deg)
        public static bool TryPlan(RigSimulation prepared, Vector3 target, float angle, out CastPlan plan)
        {
            plan = default;
            if (prepared == null || target.IsFinite() == false || float.IsFinite(angle) == false)
                return false;
            if (TryGetAim(prepared, 0f, out Vector3 origin) == false)
                return false;

            Vector3 offset = target - origin;
            float height = offset.y;
            Vector3 flat = offset.Flatten();
            float distance = flat.magnitude;
            if (float.IsFinite(distance) == false || distance < MinDistance)
                return false;

            plan.distance = distance;

            // 저항 없는 포물선. 이 각도로 닿을 수 없는 높이거나 너무 빨라야 하면 실패.
            float radians = Mathf.Clamp(angle, MinAngle, MaxAngle) * Mathf.Deg2Rad;
            float gravity = GetGravity(prepared);
            float cos = Mathf.Cos(radians);
            float drop = distance * Mathf.Tan(radians) - height;
            if (gravity <= 0f || drop <= 0f)
                return false;

            float speed = Mathf.Sqrt(gravity * distance * distance / (2f * cos * cos * drop));
            if (MathUtility.IsPositive(speed) == false || speed > MaxSpeed)
                return false;

            plan.velocity = flat / distance * (speed * cos) + Vector3.up * (speed * Mathf.Sin(radians));
            plan.flightTime = distance / (speed * cos);
            plan.lineLength = Vector3.Distance(prepared.Nodes[0].Position, target);
            plan.isValid = plan.velocity.IsFinite() && MathUtility.IsPositive(plan.flightTime) && float.IsFinite(plan.lineLength);
            return plan.isValid;
        }

        // time(초) 뒤에 먼저 닿을(가장 낮을) 장비의 예상 위치. 중력으로 떨어지는 거리는 넣지 않음. 던질 것이 없으면 false
        // - 예상 위치 = 지금 위치 + 질량 중심 속도 × time + 질량 중심에 대한 속도 × min(time, AimRelativeTime)
        // - 질량 중심이나 지금 가장 낮은 장비를 맞추면, 채비가 비행 중에 뒤집혀 다른 장비가 먼저 닿을 때 빗나감 (찌 채비 9m 피칭에서 최대 20%)
        // - 가장 낮은 장비 하나만 고르면 비행 중에 바뀔 때 힘이 튀어, 낮을수록 비중을 크게 해서 섞음
        internal static bool TryGetAim(RigSimulation simulation, float time, out Vector3 point)
        {
            point = Vector3.zero;
            if (TryGetVelocity(simulation, out Vector3 velocity) == false)
                return false;

            var nodes = simulation.Nodes;
            float relativeTime = Mathf.Min(time, AimRelativeTime);
            float bottom = float.PositiveInfinity;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (IsLaunched(simulation, nodes[i]))
                    bottom = Mathf.Min(bottom, Predict(nodes[i]).y);
            }

            Vector3 sum = Vector3.zero;
            float weightSum = 0f;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (IsLaunched(simulation, nodes[i]) == false)
                    continue;

                Vector3 predicted = Predict(nodes[i]);
                float weight = Mathf.Exp((bottom - predicted.y) / AimBlendHeight);
                sum += predicted * weight;
                weightSum += weight;
            }

            if ((weightSum > 0f) == false)
                return false;

            point = sum / weightSum;
            return point.IsFinite();

            Vector3 Predict(RigNode node) => node.Position + velocity * time + (node.Velocity - velocity) * relativeTime;
        }

        // 던져지는 장비 전체의 질량 중심 속도 (경첩 몸체 포함). 던질 것이 없으면 false
        static bool TryGetVelocity(RigSimulation simulation, out Vector3 velocity)
        {
            var nodes = simulation.Nodes;
            Vector3 momentum = Vector3.zero;
            float mass = 0f;
            for (int i = 0; i < nodes.Count; i++)
            {
                RigNode node = nodes[i];
                if (IsLaunched(simulation, node) == false)
                    continue;

                momentum += node.Velocity * node.Mass;
                mass += node.Mass;

                RigHingedBody hinged = simulation.GetHingedBody(node);
                if (hinged != null)
                {
                    momentum += hinged.Velocity * hinged.Mass;
                    mass += hinged.Mass;
                }
            }

            velocity = mass > 0f ? momentum / mass : Vector3.zero;
            return mass > 0f && velocity.IsFinite();
        }

        internal static bool IsLaunched(RigSimulation simulation, RigNode node)
        {
            return node.IsKinematic == false && (simulation.Rod == null || simulation.Rod.Tip != node);
        }

        static float GetGravity(RigSimulation simulation)
        {
            var forces = simulation.Forces;
            for (int i = 0; i < forces.Count; i++)
            {
                if (forces[i] is GravityForce gravity)
                    return gravity.Gravity.magnitude;
            }

            return 0f;
        }
    }
}
