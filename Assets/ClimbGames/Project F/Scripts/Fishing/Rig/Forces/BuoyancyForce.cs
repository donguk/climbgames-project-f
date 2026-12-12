using Unity.Mathematics;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 장비 몸체의 부력: 힘 = 잠긴 비율 × 물 밀도 × 몸체 부피 × 중력 가속도 (중력 반대 방향)
    // 잠긴 비율은 수면이 몸체 높이를 지나는 동안 0 → 1 로 바뀌므로, 찌는 무게와 부력이 맞는 깊이에서 멈춤
    // 수면에 걸친 동안에는 노드 재질의 수면 감쇠(RigMaterial.SurfaceDamping)도 함께 넣음
    public class BuoyancyForce : IRigForce
    {
        private Vector3 gravity;    // 중력 가속도 (m/s²)

        public Vector3 Gravity => gravity;

        public BuoyancyForce(Vector3 gravity)
        {
            this.gravity = gravity.IsFinite() ? gravity : Vector3.zero;
        }

        // 수면에 걸친 동안은 부력이 잠긴 깊이에 비례하는 스프링 (세기 = 물 밀도 × 부피 × g / 높이)
        // 스프링 세기 × dt 를 세로 방향 저항 계수로 함께 넘겨 암시적으로 풂: 서브스텝이 길거나 높이가 작아도 발산하지 않고, 멈추는 깊이는 그대로
        public void Apply(RigSimulation simulation, float deltaTime)
        {
            double3 lift = -RigMath.ToDouble(gravity) * RigFluid.WaterDensity;
            double liftSize = math.length(lift);
            if ((liftSize > 0.0) == false)
                return;

            double3 up = lift / liftSize;
            var nodes = simulation.Bodies;     // 줄 점 포함
            for (int i = 0; i < nodes.Count; i++)
            {
                RigNode node = nodes[i];
                if (node.IsKinematic || (node.submersion > 0.0) == false)
                    continue;

                RigShape shape = node.Shape;
                double volume = shape.Volume;
                if ((volume > 0.0) == false)
                    continue;

                node.AddForce(lift * (volume * node.submersion));

                if (node.submersion < 1.0)
                {
                    double stiffness = liftSize * volume / shape.SubmergeHeight;
                    node.AddDrag(up, stiffness * deltaTime, 0.0, double3.zero);

                    // 수면 감쇠: 수면에 걸친 몸체가 위아래로 움직이며 물결로 잃는 에너지
                    float damping = node.Material.SurfaceDamping;
                    if (damping > 0f)
                        node.AddDrag(up, damping, 0.0, node.current);
                }
            }
        }

        public IRigForce Clone()
        {
            return new BuoyancyForce(gravity);
        }
    }
}
