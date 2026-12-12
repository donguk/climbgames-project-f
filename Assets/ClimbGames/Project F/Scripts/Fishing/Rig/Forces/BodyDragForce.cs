using Unity.Mathematics;

namespace ClimbGames.ProjectF
{
    // 장비 몸체의 공기·물 저항 (몸체를 구로 봄)
    // 잠긴 비율만큼은 물과 물살, 나머지는 공기와 바람 기준으로 계산
    public class BodyDragForce : IRigForce
    {
        public void Apply(RigSimulation simulation, float deltaTime)
        {
            var nodes = simulation.Bodies;     // 줄 점 포함
            for (int i = 0; i < nodes.Count; i++)
            {
                RigNode node = nodes[i];
                if (node.IsKinematic)
                    continue;

                RigShape shape = node.Shape;
                double diameter = shape.Diameter;
                double scale = shape.DragScale;
                if ((diameter > 0.0) == false || (scale > 0.0) == false)
                    continue;

                double wet = node.submersion;
                if (wet < 1.0)
                {
                    double speed = math.length(node.velocity - node.wind);
                    double drag = RigFluid.GetSphereDrag(RigFluid.AirDensity, RigFluid.AirViscosity, diameter, speed);
                    node.AddDrag(drag * scale * (1.0 - wet), node.wind);
                }

                if (wet > 0.0)
                {
                    double speed = math.length(node.velocity - node.current);
                    double drag = RigFluid.GetSphereDrag(RigFluid.WaterDensity, RigFluid.WaterViscosity, diameter, speed);
                    node.AddDrag(drag * scale * wet, node.current);
                }
            }
        }

        public IRigForce Clone()
        {
            return new BodyDragForce();
        }
    }
}
