using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 캐스팅 계획의 결과
    public struct CastPlan
    {
        public bool isValid;            // 목표에 맞는 속도를 찾음
        public Vector3 velocity;        // 채비에 줄 출발 속도 (m/s)
        public Vector3 landing;         // 예측한 착수(착지) 지점
        public float flightTime;        // 예측한 비행 시간 (초)
        public float lineLength;        // 예측한 착수 때 풀린 줄 길이 (m)
        public float distance;          // 목표까지 수평 거리 (m)
        public float error;             // 예측 착수 거리 − 목표 거리 (m)
        public int iterations;          // 미리 돌려 본 횟수
    }

    // 캐스팅 출발 속도를 정함: 시뮬레이션을 복제해 던진 뒤를 미리 돌려 보고, 착수 거리를 보며 속력을 고침
    // - 던지는 각도는 고정. 첫 속력은 저항 없는 포물선 공식.
    // - 로드 자세는 던지는 순간 그대로 둠 (팔로스루는 반영하지 않음)
    // - 넘겨받은 시뮬레이션은 바꾸지 않음
    public static class CastPlanner
    {
        public const int MaxIterations = 6;             // 미리 돌려 보는 횟수 상한
        public const float StopTolerance = 0.02f;       // 착수 오차가 목표 거리의 이 비율 안이면 멈춤
        public const float AcceptTolerance = 0.1f;      // 횟수를 다 써도 이 비율 안이면 받아들임
        public const float MaxSpeed = 60f;              // 출발 속력 상한 (m/s)
        public const float MaxFlightTime = 8f;          // 이 시간(초) 안에 착수하지 않으면 실패
        public const float StepTime = 0.02f;            // 미리 돌릴 때의 스텝 간격 (초, 게임의 FixedUpdate 와 같게)
        public const float MinAngle = 1f;               // 던지는 각도 범위 (deg)
        public const float MaxAngle = 89f;

        private const float MinDistance = 0.01f;        // 이보다 가까운 목표(m)는 던질 수 없는 것으로 봄
        private const float MinSpeed = 0.1f;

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
                if (IsLaunched(simulation, nodes[i]) && simulation.SetVelocity(nodes[i], velocity))
                    nodes[i].Hanging?.ResetMotion();    // 매달린 몸체도 같은 속도 (각속도 0)
            }
        }

        // prepared(Prepare 를 마친 시뮬레이션)의 채비를 target 에 떨어뜨릴 속도를 구함. 못 구하면 false (plan.isValid 도 false)
        // angle 은 수평 위로 던지는 각도 (deg)
        public static bool TryPlan(RigSimulation prepared, Vector3 target, float angle, out CastPlan plan)
        {
            plan = default;
            if (prepared == null || target.IsFinite() == false || float.IsFinite(angle) == false)
                return false;
            if (GetOrigin(prepared, out Vector3 origin) == false)
                return false;

            Vector3 offset = target - origin;
            float height = offset.y;
            Vector3 flat = offset.Flatten();
            float distance = flat.magnitude;
            if (float.IsFinite(distance) == false || distance < MinDistance)
                return false;

            Vector3 forward = flat / distance;
            float radians = Mathf.Clamp(angle, MinAngle, MaxAngle) * Mathf.Deg2Rad;
            Vector3 direction = forward * Mathf.Cos(radians) + Vector3.up * Mathf.Sin(radians);
            plan.distance = distance;

            // 첫 속력: 저항 없는 포물선. 이 각도로 닿을 수 없는 높이면 실패.
            float gravity = GetGravity(prepared);
            float cos = Mathf.Cos(radians);
            float drop = distance * Mathf.Tan(radians) - height;
            if (gravity <= 0f || drop <= 0f)
                return false;

            float speed = Mathf.Sqrt(gravity * distance * distance / (2f * cos * cos * drop));
            if (float.IsFinite(speed) == false)
                return false;
            speed = Mathf.Clamp(speed, MinSpeed, MaxSpeed);

            // 지난 두 번의 (속력, 착수 거리)로 다음 속력을 정함 (할선법). 처음에는 포물선의 비례(거리 ∝ 속력²)로.
            float lastSpeed = 0f;
            float lastLanded = 0f;
            bool hasLast = false;
            float bestError = float.PositiveInfinity;

            for (int iteration = 1; iteration <= MaxIterations; iteration++)
            {
                plan.iterations = iteration;
                if (Simulate(prepared, direction * speed, out Vector3 landing, out float flightTime, out float lineLength) == false)
                    break;

                float landed = Vector3.Dot((landing - origin).Flatten(), forward);
                float error = landed - distance;
                if (float.IsFinite(error) == false)
                    break;

                if (Mathf.Abs(error) < Mathf.Abs(bestError))
                {
                    bestError = error;
                    plan.velocity = direction * speed;
                    plan.landing = landing;
                    plan.flightTime = flightTime;
                    plan.lineLength = lineLength;
                    plan.error = error;
                }
                if (Mathf.Abs(error) <= distance * StopTolerance)
                    break;

                float next;
                if (hasLast && Mathf.Abs(landed - lastLanded) > 1e-4f && Mathf.Abs(speed - lastSpeed) > 1e-4f)
                    next = speed + (distance - landed) * (speed - lastSpeed) / (landed - lastLanded);
                else if (landed > MinDistance)
                    next = speed * Mathf.Sqrt(distance / landed);
                else
                    next = speed * 2f;

                // 한 번에 너무 멀리 가지 않게 (할선이 평평한 곳에서 튀는 것을 막음)
                next = Mathf.Clamp(MathUtility.OrDefault(next, speed), speed * 0.5f, speed * 2f);
                next = Mathf.Clamp(next, MinSpeed, MaxSpeed);

                lastSpeed = speed;
                lastLanded = landed;
                hasLast = true;
                if (Mathf.Approximately(next, speed))
                    break;      // 속력 상한·하한에 닿아 더 고칠 수 없음

                speed = next;
            }

            plan.isValid = Mathf.Abs(bestError) <= distance * AcceptTolerance;
            return plan.isValid;
        }

        // 던지는 기준 위치: 던져지는 노드의 질량 중심 (매달린 몸체는 그 무게중심 위치에 질량을 둠)
        static bool GetOrigin(RigSimulation simulation, out Vector3 origin)
        {
            Vector3 sum = Vector3.zero;
            float mass = 0f;
            var nodes = simulation.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (IsLaunched(simulation, nodes[i]) == false)
                    continue;

                sum += nodes[i].Position * nodes[i].Mass;
                mass += nodes[i].Mass;

                RigHangingBody hanging = nodes[i].Hanging;
                if (hanging != null)
                {
                    sum += hanging.GetCenter(nodes[i].Position) * hanging.Mass;
                    mass += hanging.Mass;
                }
            }

            origin = mass > 0f ? sum / mass : Vector3.zero;
            return mass > 0f && origin.IsFinite();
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

        static bool IsLaunched(RigSimulation simulation, RigNode node)
        {
            return node.IsKinematic == false && (simulation.Rod == null || simulation.Rod.Tip != node);
        }

        // 복제본에 velocity 를 주고 채비가 처음 물이나 땅에 닿을 때까지 돌림
        static bool Simulate(RigSimulation prepared, Vector3 velocity, out Vector3 landing, out float flightTime, out float lineLength)
        {
            landing = Vector3.zero;
            flightTime = 0f;
            lineLength = 0f;

            RigSimulation clone = prepared.Clone();
            Launch(clone, velocity);

            var tracker = new RigContactTracker();
            tracker.Arm(clone);

            int steps = Mathf.CeilToInt(MaxFlightTime / StepTime);
            for (int step = 1; step <= steps; step++)
            {
                clone.Step(StepTime);
                if (clone.InvalidCount > prepared.InvalidCount)
                    return false;

                tracker.Update(clone);
                var contacts = tracker.Contacts;
                for (int i = 0; i < contacts.Count; i++)
                {
                    if (contacts[i].Kind == RigContactKind.LeftWater)
                        continue;

                    landing = contacts[i].Position;
                    flightTime = step * StepTime;
                    lineLength = clone.TotalLength;
                    return landing.IsFinite();
                }
            }

            return false;
        }
    }
}
