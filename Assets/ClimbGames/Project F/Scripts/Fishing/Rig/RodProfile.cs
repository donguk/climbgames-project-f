using System;

namespace ClimbGames.ProjectF
{
    // 로드 휨 정역학: 로드를 마디마다 휨 강성이 다른 막대(마디에서만 꺾이는 곧은 구간들)로 보고, 팁에 건 힘으로 휜 모양을 계산
    // - 마디 휨 각 = 팁 힘 × 그 마디에서 팁까지의 팔 길이 / 마디 강성. 팔 길이는 휜 모양에서 잼 (크게 휘면 팔이 짧아져 덜 휨)
    // - 마디 강성 = 손잡이 쪽 강성 × 강성 비^(마디 위치 비율 0 ~ 1): 팁으로 갈수록 무름
    // - 힘은 휘지 않은 로드 축에 수직인 한 방향으로 검 (줄 방향에 따라 곡선이 달라지는 것은 반영하지 않음)
    // - 손잡이 쪽 강성과 강성 비는 두 기준점(가벼운 하중의 처짐, 파워 하중의 처짐)을 지나게 풂
    // 결과를 표로 만들어 둠: 팁 처짐 → 스프링 힘 (RodModel 의 휨 스프링), 팁 위치각 → 그립 ~ 팁 거리 (RodModel 의 길이 방향 스프링),
    //                       팁 위치각 → 마디별 휨 각 (화면의 로드 본)
    // 스프링 힘은 팁에 건 힘 그대로가 아님: RodModel 의 휨 스프링은 팁을 앵커(휘지 않은 팁 자리) 쪽으로 당기는데, 크게 휘면 그 방향이
    // 건 힘의 방향과 달라짐. 그래서 스프링이 하는 일이 건 힘이 한 일과 같도록 스프링 힘 = 건 힘 × d(힘 방향 이동) / d(처짐) 으로 둠.
    // (작게 휠 때는 건 힘과 같고, 이렇게 해야 RodModel 에서 같은 힘을 걸었을 때 처짐이 이 계산과 같아짐)
    // 만들 때 한 번만 계산하고, 그 뒤에는 표 조회만 함
    public class RodProfile
    {
        public const int TableSize = 128;
        public const double MinStiffnessRatio = 1e-6;   // 팁 / 손잡이 강성 비 하한
        public const double MaxStiffnessRatio = 1.0;    // 상한 (굵기가 같은 막대)

        private const int SampleCount = 256;            // 표를 만들 때 계산하는 하중 수
        private const double TableForceRatio = 3.0;     // 표가 덮는 하중 = 파워 하중 × 이 값 (넘으면 RodModel 이 직선으로 이어감)
        private const int ShootIterations = 80;
        private const int FitIterations = 50;
        private const double MinTipPitch = 1e-300;      // 팁 구간이 힘 방향과 이루는 각 하한 (rad)

        private readonly double[] offsets;              // 그립에서 각 마디까지 거리 (m), 마지막은 팁
        private readonly double[] stiffness;            // 마디 휨 강성 (N·m/rad)
        private readonly double[] angles;               // 계산용: 마디 휨 각 (rad)
        private readonly int jointCount;

        private float[] forceByDeflection;
        private float[] reachByAngle;
        private float[] bendByAngle;                    // [표 행 × 마디 수 + 마디] 휨 각 (deg)
        private double maxDeflection;
        private double maxAngle;                        // 표가 덮는 팁 위치각 (deg)
        private double initialStiffness;
        private double stiffnessRatio;
        private bool isSolved;
        private double lightDeflection;
        private double powerForce;
        private double powerDeflection;

        public int JointCount => jointCount;
        // 처짐 0 ~ MaxDeflection 을 고르게 나눈 지점마다의 스프링 힘 (N): 앵커 쪽으로 당기는 힘
        public float[] ForceByDeflection => forceByDeflection;
        public float MaxDeflection => (float)maxDeflection;
        // 팁 위치각 0 ~ MaxAngle 을 고르게 나눈 지점마다의 그립 ~ 팁 거리 (m)
        public float[] ReachByAngle => reachByAngle;
        // 표가 덮는 팁 위치각 (deg): 그립에서 본 팁 방향이 로드 축에서 벌어진 각도
        public float MaxAngle => (float)maxAngle;
        // 처짐 0 에서의 팁 강성 (N/m)
        public float InitialStiffness => (float)initialStiffness;
        // 손잡이 쪽 마디 강성 (N·m/rad)
        public float ButtStiffness => (float)stiffness[0];
        // 팁 / 손잡이 강성 비
        public float StiffnessRatio => (float)stiffnessRatio;
        // 두 기준점을 모두 지나는지 (false 면 강성 비가 한계값에 걸려 파워 점이 맞지 않음)
        public bool IsSolved => isSolved;
        // 기준 하중에서의 실제 처짐 (m)
        public float LightDeflection => (float)lightDeflection;
        public float PowerForce => (float)powerForce;
        public float PowerDeflection => (float)powerDeflection;

        private RodProfile(double[] offsets)
        {
            this.offsets = offsets;
            jointCount = offsets.Length - 1;
            stiffness = new double[jointCount];
            angles = new double[jointCount];
        }

        // 두 기준점으로 만듦: lightForce(N) 에서 lightDeflection(m), powerForce(N) 에서 powerDeflection(m) 만큼 팁이 처짐
        // jointOffsets 그립에서 각 마디까지 거리 (m, 커지는 순서), 마지막은 팁
        // 값이 맞지 않으면 null. 두 점을 함께 맞출 수 없으면 가벼운 점만 맞추고 IsSolved 가 false.
        public static RodProfile Create(float[] jointOffsets, float lightForce, float lightDeflection, float powerForce, float powerDeflection)
        {
            double[] offsets = ReadOffsets(jointOffsets);
            if (offsets == null)
                return null;
            if (IsPositive(lightForce) == false || IsPositive(lightDeflection) == false || IsPositive(powerForce) == false || IsPositive(powerDeflection) == false)
                return null;
            if ((lightForce < powerForce) == false || (lightDeflection < powerDeflection) == false)
                return null;

            var profile = new RodProfile(offsets);
            if (profile.Fit(lightForce, lightDeflection, powerForce, powerDeflection) == false)
                return null;

            profile.BuildTables(powerForce);
            return profile;
        }

        // 이 휨 표를 쓰는 로드 값 (RodModel.Configure). 표는 복사하지 않고 함께 씀
        // frequency 하중 없을 때 팁 진동수 (Hz), dampingRatio 감쇠비, airDrag 공기 저항 (1/s), maxTipMass 팁 질량 상한 (kg, 0 이면 없음)
        public RodSettings CreateSettings(float frequency, float dampingRatio, float airDrag, float maxTipMass = 0f)
        {
            return new RodSettings()
            {
                referenceForce = PowerForce,
                referenceDeflection = PowerDeflection,
                maxDeflection = MaxDeflection,
                frequency = frequency,
                dampingRatio = dampingRatio,
                airDrag = airDrag,
                maxTipMass = maxTipMass,
                forceByDeflection = forceByDeflection,
                reachByAngle = reachByAngle,
                reachAngleRange = MaxAngle,
            };
        }

        // 강성을 직접 줘서 만듦 (buttStiffness 손잡이 쪽 마디 강성 N·m/rad, stiffnessRatio 팁 / 손잡이 강성 비, powerForce 파워 하중 N)
        public static RodProfile CreateFromStiffness(float[] jointOffsets, float buttStiffness, float stiffnessRatio, float powerForce)
        {
            double[] offsets = ReadOffsets(jointOffsets);
            if (offsets == null)
                return null;
            if (IsPositive(buttStiffness) == false || IsPositive(stiffnessRatio) == false || IsPositive(powerForce) == false)
                return null;

            var profile = new RodProfile(offsets);
            profile.SetStiffness(buttStiffness, Math.Min(Math.Max(stiffnessRatio, MinStiffnessRatio), MaxStiffnessRatio));
            profile.isSolved = true;
            profile.BuildTables(powerForce);
            return profile;
        }

        // 팁 힘(N)에서의 팁 처짐 (m): 표가 아니라 바로 계산
        public float GetDeflection(float force)
        {
            if (IsPositive(force) == false)
                return 0f;

            Solve(force, out double across, out double along);
            return (float)GetDeflection(across, along);
        }

        // 마디 강성 (N·m/rad)
        public float GetJointStiffness(int index)
        {
            return index >= 0 && index < jointCount ? (float)stiffness[index] : 0f;
        }

        // 팁 위치각(deg)일 때 마디별 휨 각 (deg) 을 result 에 채움 (result 길이는 JointCount 이상). 표 범위를 넘으면 끝값.
        public void GetBendAngles(float angle, float[] result)
        {
            if (result == null || result.Length < jointCount)
                return;

            double position = maxAngle > 0.0 && angle > 0f ? Math.Min(angle / maxAngle, 1.0) * (TableSize - 1) : 0.0;
            if (double.IsNaN(position))
                position = 0.0;

            int row = Math.Min((int)position, TableSize - 2);
            float ratio = (float)(position - row);
            int from = row * jointCount;
            int to = from + jointCount;
            for (int i = 0; i < jointCount; i++)
                result[i] = bendByAngle[from + i] + (bendByAngle[to + i] - bendByAngle[from + i]) * ratio;
        }

        // 팁 위치각(deg)일 때 그립 ~ 팁 거리 (m). 표 범위를 넘으면 끝값.
        public float GetReach(float angle)
        {
            double position = maxAngle > 0.0 && angle > 0f ? Math.Min(angle / maxAngle, 1.0) * (TableSize - 1) : 0.0;
            if (double.IsNaN(position))
                position = 0.0;

            int row = Math.Min((int)position, TableSize - 2);
            return reachByAngle[row] + (reachByAngle[row + 1] - reachByAngle[row]) * (float)(position - row);
        }

        static bool IsPositive(double value)
        {
            return value > 0.0 && double.IsInfinity(value) == false;
        }

        static double[] ReadOffsets(float[] jointOffsets)
        {
            if (jointOffsets == null || jointOffsets.Length < 2)
                return null;

            var offsets = new double[jointOffsets.Length];
            for (int i = 0; i < offsets.Length; i++)
            {
                offsets[i] = jointOffsets[i];
                bool isValid = offsets[i] >= 0.0 && double.IsInfinity(offsets[i]) == false && (i == 0 || offsets[i] > offsets[i - 1]);
                if (isValid == false)
                    return null;
            }
            return offsets;
        }

        void SetStiffness(double butt, double ratio)
        {
            stiffnessRatio = ratio;
            double span = offsets[jointCount - 1] - offsets[0];
            for (int i = 0; i < jointCount; i++)
            {
                double position = span > 0.0 ? (offsets[i] - offsets[0]) / span : 0.0;
                stiffness[i] = butt * Math.Pow(ratio, position);
            }

            // 아주 작은 힘: 처짐 = 힘 × Σ(팔 길이² / 마디 강성)
            double compliance = 0.0;
            for (int i = 0; i < jointCount; i++)
            {
                double arm = offsets[jointCount] - offsets[i];
                compliance += arm * arm / stiffness[i];
            }
            initialStiffness = 1.0 / compliance;
        }

        // 두 기준점을 지나는 손잡이 쪽 강성과 강성 비를 구함
        // 강성 비를 정하면 휜 모양은 힘 / 손잡이 쪽 강성 에만 달려 있으므로, 가벼운 점으로 손잡이 쪽 강성을 정하고 파워 점의 처짐을 봄
        // 파워 점의 처짐은 강성 비가 클수록(팁이 덜 무를수록) 큼 → 강성 비를 이분법으로 찾음
        bool Fit(double lightForce, double lightTarget, double powerForce, double powerTarget)
        {
            this.powerForce = powerForce;

            double low = Math.Log(MinStiffnessRatio);
            double high = Math.Log(MaxStiffnessRatio);
            if (FitButt(MinStiffnessRatio, lightForce, lightTarget) == false)
                return false;

            double lowDeflection = SolveDeflection(powerForce);
            if (lowDeflection >= powerTarget)
            {
                // 가장 무른 팁으로도 파워 점이 목표보다 많이 휨: 한계값으로 둠
                isSolved = Math.Abs(lowDeflection - powerTarget) <= powerTarget * 1e-6;
            }
            else
            {
                if (FitButt(MaxStiffnessRatio, lightForce, lightTarget) == false)
                    return false;

                double highDeflection = SolveDeflection(powerForce);
                if (highDeflection <= powerTarget)
                {
                    // 굵기가 같은 막대로도 파워 점이 목표보다 덜 휨: 한계값으로 둠
                    isSolved = Math.Abs(highDeflection - powerTarget) <= powerTarget * 1e-6;
                }
                else
                {
                    for (int i = 0; i < FitIterations; i++)
                    {
                        double middle = (low + high) * 0.5;
                        if (FitButt(Math.Exp(middle), lightForce, lightTarget) == false)
                            return false;

                        if (SolveDeflection(powerForce) < powerTarget)
                            low = middle;
                        else
                            high = middle;
                    }

                    if (FitButt(Math.Exp((low + high) * 0.5), lightForce, lightTarget) == false)
                        return false;
                    isSolved = true;
                }
            }

            lightDeflection = SolveDeflection(lightForce);
            powerDeflection = SolveDeflection(powerForce);
            return true;
        }

        // 강성 비가 ratio 일 때 가벼운 점을 지나는 손잡이 쪽 강성을 구해 넣음. 그 처짐에 닿을 수 없으면 false.
        bool FitButt(double ratio, double lightForce, double lightTarget)
        {
            // 손잡이 쪽 강성 1 로 두고, 처짐이 목표가 되는 힘을 찾음 (처짐은 힘에 따라 늘기만 함)
            SetStiffness(1.0, ratio);
            double low = Math.Log(1e-12);
            double high = Math.Log(1e12);
            if (SolveDeflection(Math.Exp(high)) < lightTarget)
                return false;

            for (int i = 0; i < FitIterations; i++)
            {
                double middle = (low + high) * 0.5;
                if (SolveDeflection(Math.Exp(middle)) < lightTarget)
                    low = middle;
                else
                    high = middle;
            }

            double unitForce = Math.Exp((low + high) * 0.5);
            double butt = lightForce / unitForce;
            if (IsPositive(butt) == false)
                return false;

            SetStiffness(butt, ratio);
            return true;
        }

        double SolveDeflection(double force)
        {
            Solve(force, out double across, out double along);
            return GetDeflection(across, along);
        }

        // 휘지 않은 팁 자리에서 휜 팁까지 거리
        double GetDeflection(double across, double along)
        {
            double rest = offsets[jointCount];
            return Math.Sqrt(across * across + (along - rest) * (along - rest));
        }

        // 팁 힘(N)에서의 휜 모양: angles 에 마디 휨 각을 채우고, 그립 기준 팁 위치를 줌 (across 힘 방향, along 로드 축 방향)
        // 팁 구간이 힘 방향과 이루는 각(pitch)을 정하면 팁에서 손잡이로 내려가며 마디 휨 각이 차례로 정해짐.
        // 손잡이에서 로드 축과 맞아야 하므로(남는 각 0) pitch 를 이분법으로 찾음. pitch 는 0 에 아주 가까울 수 있어 로그로 나눔.
        void Solve(double force, out double across, out double along)
        {
            if (IsPositive(force) == false)
            {
                Array.Clear(angles, 0, jointCount);
            }
            else
            {
                double low = Math.Log(MinTipPitch);
                double high = Math.Log(Math.PI * 0.5);
                for (int i = 0; i < ShootIterations; i++)
                {
                    double middle = (low + high) * 0.5;
                    if (Shoot(force, Math.Exp(middle)) < 0.0)
                        high = middle;
                    else
                        low = middle;
                }
                Shoot(force, Math.Exp(low));
            }

            across = 0.0;
            along = offsets[0];
            double angle = 0.0;
            for (int i = 0; i < jointCount; i++)
            {
                angle += angles[i];
                double length = offsets[i + 1] - offsets[i];
                across += Math.Sin(angle) * length;
                along += Math.Cos(angle) * length;
            }
        }

        // 팁 구간 pitch 에서 손잡이까지 내려갔을 때 남는 각 (rad): 0 이면 맞는 모양, 넘치면 −1
        double Shoot(double force, double tipPitch)
        {
            double pitch = tipPitch;
            double arm = 0.0;
            for (int i = jointCount - 1; i >= 0; i--)
            {
                arm += (offsets[i + 1] - offsets[i]) * Math.Sin(pitch);
                angles[i] = force * arm / stiffness[i];
                pitch += angles[i];
                if (pitch > Math.PI * 0.5)
                    return -1.0;
            }
            return Math.PI * 0.5 - pitch;
        }

        void BuildTables(double powerForce)
        {
            this.powerForce = powerForce;
            powerDeflection = SolveDeflection(powerForce);

            // 하중을 0 에서 올려 가며 계산 (가벼운 쪽을 촘촘히)
            var forces = new double[SampleCount];
            var acrosses = new double[SampleCount];
            var rawDeflections = new double[SampleCount];
            var deflections = new double[SampleCount];
            var polars = new double[SampleCount];
            var reaches = new double[SampleCount];
            var bends = new double[SampleCount * jointCount];
            double maxForce = powerForce * TableForceRatio;
            for (int k = 0; k < SampleCount; k++)
            {
                double ratio = (double)k / (SampleCount - 1);
                forces[k] = maxForce * ratio * ratio * ratio;
                Solve(forces[k], out double across, out double along);

                // 하중에 따라 늘기만 하도록 (계산 오차로 뒤집히지 않게)
                double deflection = GetDeflection(across, along);
                acrosses[k] = across;
                rawDeflections[k] = deflection;
                double polar = Math.Atan2(across, along) * (180.0 / Math.PI);
                deflections[k] = k > 0 ? Math.Max(deflection, deflections[k - 1]) : 0.0;
                polars[k] = k > 0 ? Math.Max(polar, polars[k - 1]) : 0.0;
                reaches[k] = Math.Sqrt(across * across + along * along);
                for (int i = 0; i < jointCount; i++)
                    bends[k * jointCount + i] = angles[i] * (180.0 / Math.PI);
            }

            // 스프링 힘 = 건 힘 × d(힘 방향 이동) / d(처짐): 이웃 계산값의 차이로 구하고, 늘기만 하도록 둠
            var springs = new double[SampleCount];
            for (int k = 1; k < SampleCount; k++)
            {
                int previous = k - 1;
                int next = Math.Min(k + 1, SampleCount - 1);
                double span = rawDeflections[next] - rawDeflections[previous];
                double slope = span > 0.0 ? (acrosses[next] - acrosses[previous]) / span : 1.0;
                springs[k] = Math.Max(forces[k] * Math.Min(Math.Max(slope, 0.0), 1.0), springs[k - 1]);
            }

            maxDeflection = deflections[SampleCount - 1];
            maxAngle = polars[SampleCount - 1];

            forceByDeflection = new float[TableSize];
            reachByAngle = new float[TableSize];
            bendByAngle = new float[TableSize * jointCount];
            int deflectionIndex = 0;
            int polarIndex = 0;
            for (int row = 0; row < TableSize; row++)
            {
                double ratio = (double)row / (TableSize - 1);

                double weight = Locate(deflections, maxDeflection * ratio, ref deflectionIndex);
                forceByDeflection[row] = (float)(springs[deflectionIndex] + (springs[deflectionIndex + 1] - springs[deflectionIndex]) * weight);

                weight = Locate(polars, maxAngle * ratio, ref polarIndex);
                reachByAngle[row] = (float)(reaches[polarIndex] + (reaches[polarIndex + 1] - reaches[polarIndex]) * weight);
                int from = polarIndex * jointCount;
                int to = from + jointCount;
                for (int i = 0; i < jointCount; i++)
                    bendByAngle[row * jointCount + i] = (float)(bends[from + i] + (bends[to + i] - bends[from + i]) * weight);
            }
        }

        // 늘기만 하는 values 에서 target 이 든 칸을 찾음 (index 부터 앞으로만 감): index 칸과 다음 칸 사이의 비율을 돌려줌
        static double Locate(double[] values, double target, ref int index)
        {
            while (index < values.Length - 2 && values[index + 1] < target)
                index++;

            double span = values[index + 1] - values[index];
            if ((span > 0.0) == false)
                return 0.0;
            return Math.Min(Math.Max((target - values[index]) / span, 0.0), 1.0);
        }
    }
}
