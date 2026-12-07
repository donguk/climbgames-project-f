using System;

namespace ClimbGames.ProjectF
{
    // 공기·물 상수와 저항 식
    // 저항은 "저항 계수 (N·s/m) × 유체 기준 상대 속도" 로 쓰도록 계수만 돌려줌 (RigNode.AddDrag 가 받아 암시적으로 풂)
    public static class RigFluid
    {
        public const float AirDensity = 1.2f;           // kg/m³
        public const float AirViscosity = 0.000015f;    // 공기 동점성 계수 (m²/s)
        public const float WaterDensity = 1000f;        // kg/m³
        public const float WaterViscosity = 0.000001f;  // 물 동점성 계수 (m²/s)
        public const float LineAxialDrag = 0.02f;       // 줄이 길이 방향으로 움직일 때의 저항 계수 (기준 면적 = 굵기 × 길이, 추정값)
        private const double MinReynolds = 0.1;

        // 구의 저항 계수 (N·s/m): 힘 = 이 값 × 상대 속도
        // Cd = 24/Re + 6/(1 + √Re) + 0.4 (White 근사), Re = 속력 × 지름 / 동점성
        public static double GetSphereDrag(double density, double viscosity, double diameter, double speed)
        {
            if ((diameter > 0.0) == false || (speed > 0.0) == false || (viscosity > 0.0) == false)
                return 0.0;

            double reynolds = Math.Max(MinReynolds, speed * diameter / viscosity);
            double coefficient = 24.0 / reynolds + 6.0 / (1.0 + Math.Sqrt(reynolds)) + 0.4;
            double area = Math.PI * diameter * diameter * 0.25;
            return 0.5 * density * coefficient * area * speed;
        }

        // 줄 1m 가 옆으로 움직일 때의 저항 계수 (N·s/m²): 힘 = 이 값 × 길이 × 옆 방향 상대 속도
        // 가는 원기둥 Cd = 1 + 10 / Re^(2/3), Re = 속력 × 굵기 / 동점성
        public static double GetLineNormalDrag(double density, double viscosity, double diameter, double speed)
        {
            if ((diameter > 0.0) == false || (speed > 0.0) == false || (viscosity > 0.0) == false)
                return 0.0;

            double reynolds = Math.Max(MinReynolds, speed * diameter / viscosity);
            double coefficient = 1.0 + 10.0 / Math.Pow(reynolds, 2.0 / 3.0);
            return 0.5 * density * coefficient * diameter * speed;
        }

        // 줄 1m 가 길이 방향으로 움직일 때의 저항 계수 (N·s/m²): 표면 마찰만
        public static double GetLineAxialDrag(double density, double diameter, double speed)
        {
            if ((diameter > 0.0) == false || (speed > 0.0) == false)
                return 0.0;

            return 0.5 * density * LineAxialDrag * diameter * speed;
        }
    }
}
