using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 줄 끝 노드(바늘)를 한 방향으로 당기는 힘: 입질
    // 줄을 타고 찌까지 전해져 찌가 잠기거나 기울고, 로드 팁도 휨
    // 노드 참조를 들지 않고 RigSimulation.EndNode 를 씀
    public class EndPullForce : IRigForce
    {
        private Vector3 force;      // 당기는 힘 (N)

        public Vector3 Force => force;
        public bool IsPulling => force != Vector3.zero;

        // direction 으로 size(N) 만큼 당김 (음수면 반대로). 방향이 없거나 값이 유한하지 않으면 당기지 않음.
        public void Set(Vector3 direction, float size)
        {
            if (direction.IsFinite() == false || direction.sqrMagnitude < 1e-8f || float.IsFinite(size) == false)
            {
                Clear();
                return;
            }

            force = direction.normalized * size;
        }

        public void Clear()
        {
            force = Vector3.zero;
        }

        public void Apply(RigSimulation simulation, float deltaTime)
        {
            if (force == Vector3.zero)
                return;

            RigNode node = simulation.EndNode;
            if (node != null && node.IsKinematic == false)
                node.AddForce(force);
        }

        public IRigForce Clone()
        {
            var clone = new EndPullForce();
            clone.force = force;
            return clone;
        }
    }
}
