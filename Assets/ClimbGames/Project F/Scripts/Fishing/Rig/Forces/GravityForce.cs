using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 중력: 힘 = (몸체 질량 + 노드가 맡은 줄 질량) × 중력 가속도
    public class GravityForce : IRigForce
    {
        private Vector3 gravity;    // 중력 가속도 (m/s²)

        public Vector3 Gravity => gravity;

        public GravityForce(Vector3 gravity)
        {
            this.gravity = gravity.IsFinite() ? gravity : Vector3.zero;
        }

        public void Apply(RigSimulation simulation, float deltaTime)
        {
            var nodes = simulation.Bodies;     // 줄 점 포함
            for (int i = 0; i < nodes.Count; i++)
            {
                RigNode node = nodes[i];
                if (node.IsKinematic == false)
                    node.AddForce(RigMath.ToDouble(gravity) * node.MassValue);
            }
        }

        public IRigForce Clone()
        {
            return new GravityForce(gravity);
        }
    }
}
