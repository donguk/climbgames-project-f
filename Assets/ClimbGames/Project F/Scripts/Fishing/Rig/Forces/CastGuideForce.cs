using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 던진 채비를 목표로 이끄는 힘: 풀려 나가는 줄을 끌고 공기를 가르느라 잃는 속도를 날아가는 동안 채워 줌
    // (CastPlanner 는 줄도 공기도 없는 포물선으로 던지므로, 이 힘이 없으면 3 ~ 42% 짧게 떨어짐)
    // - 빗나감 = 목표 − 예상 위치 − ½·중력·t², 가속도 = Gain × 빗나감 / t²
    //   (t: 남은 비행 시간, 예상 위치: 그때 먼저 닿을 장비가 있을 자리, CastPlanner.TryGetAim)
    // - 던져진 장비와 매달린 찌에 같은 가속도를 줌: 서로 벌어지지 않아 채비 안의 줄이 당겨지지 않음. 줄 점에는 주지 않음.
    // - 실제로는 없는 힘이라 비행 중에만 켬. 착수하거나 던지기가 끝나면 부르는 쪽이 끔 (남은 시간이 다 되면 스스로 꺼짐).
    public class CastGuideForce : IRigForce
    {
        public const float MaxAcceleration = 30f;   // 가속도 상한 (m/s²): 20 이면 봉돌 2g 을 30m 던질 때 5%, 10 이면 13% 짧아짐
        public const float EndTime = 0.05f;         // 남은 비행 시간이 이보다 짧으면(초) 끔
        private const float MinTime = 0.1f;         // 나누는 남은 시간의 하한 (초): 착수 직전에 힘이 커지지 않게
        private const float Gain = 3f;              // 처음에 크게, 끝에 작게 고치는 값 (2 이면 착수 직전에 몰려 상한에 걸림)

        private Vector3 gravity;        // 중력 가속도 (m/s²)
        private bool isActive;
        private Vector3 target;
        private float remainingTime;    // 남은 비행 시간 (초)
        private Vector3 acceleration;   // 마지막 서브스텝에 준 가속도 (m/s²)
        private float peakAcceleration; // 켠 뒤 가장 컸던 가속도 (m/s²)

        public bool IsActive => isActive;
        public Vector3 Target => target;
        public Vector3 Acceleration => acceleration;
        public float PeakAcceleration => peakAcceleration;

        public CastGuideForce(Vector3 gravity)
        {
            this.gravity = gravity.IsFinite() ? gravity : Vector3.zero;
        }

        // 켬: flightTime(초) 뒤에 먼저 닿을 장비가 target 에 오게 함. 값이 유한하지 않으면 켜지 않고 false
        public bool Activate(Vector3 target, float flightTime)
        {
            Deactivate();
            peakAcceleration = 0f;
            if (target.IsFinite() == false || MathUtility.IsPositive(flightTime) == false)
                return false;

            this.target = target;
            remainingTime = flightTime;
            isActive = true;
            return true;
        }

        public void Deactivate()
        {
            isActive = false;
            remainingTime = 0f;
            acceleration = Vector3.zero;
        }

        public void Apply(RigSimulation simulation, float deltaTime)
        {
            if (isActive == false || (deltaTime > 0f) == false)
                return;
            if (remainingTime <= EndTime || CastPlanner.TryGetAim(simulation, remainingTime, out Vector3 point) == false)
            {
                Deactivate();
                return;
            }

            Vector3 miss = target - point - gravity * (0.5f * remainingTime * remainingTime);
            float time = Mathf.Max(MinTime, remainingTime);
            Vector3 wanted = miss * (Gain / (time * time));
            acceleration = wanted.IsFinite() ? Vector3.ClampMagnitude(wanted, MaxAcceleration) : Vector3.zero;
            peakAcceleration = Mathf.Max(peakAcceleration, acceleration.magnitude);
            remainingTime -= deltaTime;

            var nodes = simulation.Nodes;
            for (int i = 0; i < nodes.Count; i++)
            {
                if (CastPlanner.IsLaunched(simulation, nodes[i]) == false)
                    continue;

                nodes[i].AddForce(acceleration * nodes[i].TotalMass);
                RigHingedBody hinged = simulation.GetHingedBody(nodes[i]);
                if (hinged != null)
                    hinged.force += RigMath.ToDouble(acceleration) * hinged.Mass;
            }
        }

        public IRigForce Clone()
        {
            return (CastGuideForce)MemberwiseClone();
        }
    }
}
