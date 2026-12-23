using Unity.Mathematics;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    public enum ReelMode
    {
        Locked,     // 풀리지 않음
        Drag,       // 장력이 드랙 힘을 넘으면 풀림
        FreeSpool,  // 장력이 스풀 마찰을 넘으면 풀림 (베일 열림, 캐스팅)
    }

    // 릴: 풀린 줄 길이의 유일한 주인. 팁 쪽 구간 하나를 맡아 그 구간의 줄 길이만 바꿈.
    // - 드랙·프리스풀: 맡은 구간의 길이 제약 장력에 상한을 걸고(SpanSolver 가 상한에서 자름), 그래서 남은 늘어남만큼 줄 길이를 늘림
    // - 감기: 서브스텝마다 감기 속도 × dt 만큼 줄 길이를 줄임. 장력이 상한을 넘으면 같은 서브스텝에 다시 풀리므로(슬립) 따로 분기하지 않음.
    // - 낚시 상태는 모드와 값만 바꿈 (상태별 분기 없음)
    // RigSimulation.AttachReel 로 만듦
    public class ReelModel
    {
        private readonly RigSimulation simulation;
        private RigSpan span;                   // 팁 쪽 구간
        private ReelMode mode = ReelMode.Locked;
        private float dragForce;                // 드랙 힘 (N)
        private float spoolFriction;            // 프리스풀일 때 스풀 마찰 (N)
        private float retrieveSpeed;            // 감기 속도 (m/s, 0 이면 감지 않음)
        private float maxLength = float.PositiveInfinity;   // 전체 줄 길이 상한 (m): 스풀에 감긴 양, 서밍

        private double releasedLength;          // 이번 스텝에 풀린 길이 (m)
        private double retrievedLength;         // 이번 스텝에 감은 길이 (m)
        private double releaseSpeed;            // 마지막 서브스텝에 풀린 속도 (m/s)

        public RigSpan Span => span;
        public ReelMode Mode { get => mode; set => mode = value; }
        public float DragForce => dragForce;
        public float SpoolFriction => spoolFriction;
        public float RetrieveSpeed => retrieveSpeed;
        public float MaxLength => maxLength;
        // 풀린 줄 전체 길이 (m): 모든 구간의 줄 길이 합
        public float LineLength => simulation.TotalLength;
        // 지난 스텝에 풀린 길이 / 감은 길이 (m)
        public float ReleasedLength => (float)releasedLength;
        public float RetrievedLength => (float)retrievedLength;
        // 마지막 서브스텝에 줄이 풀린 속도 (m/s)
        public float ReleaseSpeed => (float)releaseSpeed;
        // 지난 스텝에 장력이 상한을 넘어 줄이 풀렸는지
        public bool IsSlipping => releasedLength > 0.0;
        // 지금 모드에서 줄이 풀리기 시작하는 장력 (N, 잠금이거나 길이 상한에 닿았으면 무한대)
        public float TensionLimit => (float)GetTensionLimit();

        internal ReelModel(RigSimulation simulation, RigSpan span)
        {
            this.simulation = simulation;
            this.span = span;
        }

        // 드랙 힘 (N): 0 이면 드랙 모드에서 저항 없이 풀림
        public void SetDrag(float force)
        {
            dragForce = MathUtility.NonNegative(force);
        }

        // 프리스풀일 때 스풀 마찰 (N)
        public void SetSpoolFriction(float force)
        {
            spoolFriction = MathUtility.NonNegative(force);
        }

        // 감기 속도 (m/s): 0 이면 감지 않음. 프리스풀에서는 감기지 않음.
        public void SetRetrieveSpeed(float speed)
        {
            retrieveSpeed = MathUtility.NonNegative(speed);
        }

        // 전체 줄 길이 상한 (m): 이 길이에 닿으면 더 풀리지 않음. 유한하지 않거나 0 이하면 상한 없음.
        public void SetMaxLength(float length)
        {
            maxLength = MathUtility.IsPositive(length) ? length : float.PositiveInfinity;
        }

        internal void BeginStep()
        {
            releasedLength = 0.0;
            retrievedLength = 0.0;
            releaseSpeed = 0.0;
        }

        // 서브스텝의 제약 풀이 전: 이번 서브스텝의 장력 상한을 구간에 걸고, 감기 속도만큼 줄 길이를 줄임
        internal void Wind(double deltaTime)
        {
            if (IsAttached() == false)
                return;

            // 줄 점이 있으면 팁 쪽 조각을 감고 풂 (RigSimulation 이 그 조각이 짧아지면 점을 합침)
            RigSpan span = this.span.Head;

            span.tensionLimit = GetTensionLimit();

            if (mode == ReelMode.FreeSpool || (retrieveSpeed > 0f) == false)
                return;

            double length = span.RestLength;
            double target = math.max(RigSpan.MinLength, length - retrieveSpeed * deltaTime);
            if (target < length)
            {
                span.SetRestLength((float)target);
                retrievedLength += length - span.RestLength;
            }
        }

        // 서브스텝의 제약 풀이 뒤: 장력이 상한에 걸렸으면, 상한 장력에서의 늘어남을 넘은 만큼 줄 길이를 늘림 (줄이 풀림)
        // 줄 길이 = 두 노드 거리 / (1 + 상한 / 줄 강성). 노드 위치는 바꾸지 않으므로 튀지 않음.
        internal void Release(double deltaTime)
        {
            releaseSpeed = 0.0;
            if (IsAttached() == false)
                return;

            RigSpan span = this.span.Head;
            if (span.isLimited == false)
                return;

            double limit = span.tensionLimit;
            if (double.IsNaN(limit) || double.IsInfinity(limit))
                return;

            double distance = math.distance(span.Upper.position, span.Lower.UpperLinePoint);
            double stiffness = span.Stiffness;
            double target = stiffness > 0.0 ? distance / (1.0 + math.max(0.0, limit) / stiffness) : distance;
            double length = span.RestLength;
            double release = math.min(target - length, (double)maxLength - simulation.TotalLength);
            if ((release > 0.0) == false || double.IsInfinity(release))
                return;

            span.SetRestLength((float)(length + release));
            release = span.RestLength - length;
            releasedLength += release;
            if (deltaTime > 0.0)
                releaseSpeed = release / deltaTime;
        }

        internal ReelModel Clone(RigSimulation simulation, RigSpan span)
        {
            var clone = new ReelModel(simulation, span);
            clone.mode = mode;
            clone.dragForce = dragForce;
            clone.spoolFriction = spoolFriction;
            clone.retrieveSpeed = retrieveSpeed;
            clone.maxLength = maxLength;
            clone.releasedLength = releasedLength;
            clone.retrievedLength = retrievedLength;
            clone.releaseSpeed = releaseSpeed;
            return clone;
        }

        // 맡은 구간이 아직 시뮬레이션에 있는지 (끝 노드를 빼면 구간도 빠짐)
        bool IsAttached()
        {
            if (span == null)
                return false;

            var spans = simulation.Spans;
            for (int i = 0; i < spans.Count; i++)
            {
                if (spans[i] == span)
                    return true;
            }

            return false;
        }

        double GetTensionLimit()
        {
            if (mode == ReelMode.Locked)
                return double.PositiveInfinity;
            if (simulation.TotalLength >= maxLength)
                return double.PositiveInfinity;

            return mode == ReelMode.FreeSpool ? spoolFriction : dragForce;
        }
    }
}
