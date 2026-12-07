using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 채비 물리 코어: 노드 몇 개와 그 사이 구간(줄)을 고정 간격으로 풂
    // - Unity 객체(MonoBehaviour, Transform, Physics, Time)를 쓰지 않음: 복제해서 미리 돌려 볼 수 있고 EditMode 테스트가 가능
    // - 위치를 직접 바꾸는 길은 Teleport 하나 (속도를 함께 정함)
    public class RigSimulation
    {
        public const int MinSubStepCount = 1;
        public const int MaxSubStepCount = 64;
        public const int MinIterationCount = 1;
        public const int MaxIterationCount = 8;
        public const float MaxDeltaTime = 0.1f;     // 한 스텝 시간 상한 (초)
        // 빠른 노드 감쇠 (PrepareStiffNodes): 옆 방향 떨림 각진동수² × 서브스텝 시간² 이 Start 이하면 없음, Full 이상이면 전부
        private const double StiffStart = 0.25;
        private const double StiffFull = 1.0;

        private readonly List<RigNode> nodes = new List<RigNode>();
        private readonly List<RigSpan> spans = new List<RigSpan>();
        private readonly List<IRigForce> forces = new List<IRigForce>();
        private readonly SpanSolver solver = new SpanSolver();
        private IFishingEnvironment environment;    // 수면·지면·바람·물살 (없으면 물도 땅도 없음)
        private ReelModel reel;                     // 릴 (없으면 줄 길이가 바뀌지 않음)
        private RodModel rod;                       // 로드 (없으면 팁은 보통 노드)
        private int subStepCount = 8;
        private int iterationCount = 2;
        private float time;
        private int invalidCount;

        public IReadOnlyList<RigNode> Nodes => nodes;
        public IReadOnlyList<RigSpan> Spans => spans;
        public IReadOnlyList<IRigForce> Forces => forces;
        // 줄 끝 노드 (바늘, 바늘을 문 물고기). 노드가 없으면 null.
        public RigNode EndNode => nodes.Count > 0 ? nodes[nodes.Count - 1] : null;
        // 복제본(Clone)은 같은 환경 객체를 함께 씀
        public IFishingEnvironment Environment { get => environment; set => environment = value; }
        public ReelModel Reel => reel;
        public RodModel Rod => rod;
        public float Time => time;
        // 노드 위치가 유한하지 않게 되어 되돌린 횟수 (0 이 정상)
        public int InvalidCount => invalidCount;

        public int SubStepCount
        {
            get => subStepCount;
            set => subStepCount = Mathf.Clamp(value, MinSubStepCount, MaxSubStepCount);
        }

        public int IterationCount
        {
            get => iterationCount;
            set => iterationCount = Mathf.Clamp(value, MinIterationCount, MaxIterationCount);
        }

        // 모든 구간의 줄 길이 합 (m)
        public float TotalLength
        {
            get
            {
                float length = 0f;
                for (int i = 0; i < spans.Count; i++)
                    length += spans[i].RestLength;
                return length;
            }
        }

        public RigNode AddNode(string name, float mass, Vector3 position, bool isKinematic = false)
        {
            var node = new RigNode(name, mass, RigMath.ToDouble(position.IsFinite() ? position : Vector3.zero), isKinematic);
            nodes.Add(node);
            return node;
        }

        // 두 노드를 줄로 이음. 노드가 이 시뮬레이션에 없거나 같은 노드면 null.
        public RigSpan AddSpan(RigNode upper, RigNode lower, float restLength, float stiffness, float damping = 0f)
        {
            if (upper == null || lower == null || upper == lower)
                return null;
            if (nodes.Contains(upper) == false || nodes.Contains(lower) == false)
                return null;

            var span = new RigSpan(upper, lower, restLength, stiffness, damping);
            spans.Add(span);
            return span;
        }

        public void AddForce(IRigForce force)
        {
            if (force != null)
                forces.Add(force);
        }

        // 릴을 붙임: span 은 팁 쪽 구간 (릴이 이 구간의 줄 길이를 바꿈). 구간이 이 시뮬레이션에 없으면 null.
        // 이미 릴이 있으면 새 릴로 바뀜
        public ReelModel AttachReel(RigSpan span)
        {
            if (span == null || spans.Contains(span) == false)
                return null;

            if (reel != null && reel.Span != null)
                reel.Span.tensionLimit = double.PositiveInfinity;

            reel = new ReelModel(this, span);
            return reel;
        }

        // 로드를 붙임: tip 은 로드 팁 노드 (힘·제약으로 움직이는 노드가 됨). 노드가 이 시뮬레이션에 없으면 null.
        // 로드 값은 RodModel.Configure, 자세는 RodModel.Teleport · SetPose 로 줌
        public RodModel AttachRod(RigNode tip)
        {
            if (tip == null || nodes.Contains(tip) == false)
                return null;

            tip.SetKinematic(false);
            rod = new RodModel(this, tip);
            return rod;
        }

        // 구간을 둘로 나누고 그 사이에 노드를 넣음 (위쪽 구간 길이 upperLength, 두 길이의 합은 그대로)
        // 노드는 두 노드를 잇는 직선 위 같은 비율 위치에, 같은 비율로 섞은 속도로 놓임
        // 노드 목록에서는 위쪽 노드 바로 뒤에 들어감 (노드 순서 = 줄을 따라가는 순서)
        // 구간이 너무 짧아 나눌 수 없으면 null
        public RigNode InsertNode(RigSpan span, string name, float mass, float upperLength, bool isKinematic = false)
        {
            int index = spans.IndexOf(span);
            if (index < 0)
                return null;

            float length = span.RestLength;
            if (length < RigSpan.MinLength * 2f || float.IsFinite(upperLength) == false)
                return null;

            upperLength = Mathf.Clamp(upperLength, RigSpan.MinLength, length - RigSpan.MinLength);
            float ratio = upperLength / length;

            RigNode lower = span.Lower;
            var node = new RigNode(name, mass, math.lerp(span.Upper.position, lower.position, (double)ratio), isKinematic);
            node.velocity = math.lerp(span.Upper.velocity, lower.velocity, (double)ratio);
            nodes.Insert(nodes.IndexOf(span.Upper) + 1, node);

            // 나뉜 두 구간은 원래 구간의 장력 상태를 이어받음 (넣는 순간 빠른 노드 감쇠가 끊기지 않게)
            var lowerSpan = new RigSpan(node, lower, length - upperLength, span.Stiffness, span.Damping);
            lowerSpan.SetLineBody(span.LineDiameter, span.LineDensity);
            lowerSpan.lambda = span.lambda;
            lowerSpan.lastTension = span.lastTension;
            lowerSpan.wetRatio = span.wetRatio;
            lowerSpan.load = span.load;
            lowerSpan.hasLoad = span.hasLoad;

            span.Lower = node;
            span.SetRestLength(upperLength);
            spans.Insert(index + 1, lowerSpan);
            return node;
        }

        // 노드를 빼고 양쪽 구간을 하나로 합침 (줄 길이 합은 그대로). 끝 노드면 그 구간도 뺌.
        // 구간이 셋 이상 붙은 노드는 빼지 않음 (false)
        public bool RemoveNode(RigNode node)
        {
            if (node == null || nodes.Contains(node) == false)
                return false;

            RigSpan above = null;   // 이 노드가 아래 끝인 구간
            RigSpan below = null;   // 이 노드가 위 끝인 구간
            int attached = 0;
            for (int i = 0; i < spans.Count; i++)
            {
                RigSpan span = spans[i];
                if (span.Lower == node)
                {
                    above = span;
                    attached++;
                }
                if (span.Upper == node)
                {
                    below = span;
                    attached++;
                }
            }

            if (attached > 2 || (attached == 2 && (above == null || below == null)))
                return false;

            if (above != null && below != null)
            {
                above.Lower = below.Lower;
                above.SetRestLength(above.RestLength + below.RestLength);
                spans.Remove(below);
            }
            else if (above != null)
            {
                spans.Remove(above);
            }
            else if (below != null)
            {
                spans.Remove(below);
            }

            nodes.Remove(node);
            return true;
        }

        // 노드를 줄을 따라 옮김: 아래쪽 구간의 줄 길이를 amount 만큼 위쪽 구간으로 넘김 (양수면 노드가 바늘 쪽으로, 줄 길이 합은 그대로)
        // 노드 위치는 바꾸지 않음. 구간이 최소 길이에 닿으면 거기서 멈춤. 실제로 옮긴 양을 돌려줌 (양쪽에 구간이 없으면 0)
        public float ShiftLength(RigNode node, float amount)
        {
            if (node == null || float.IsFinite(amount) == false || amount == 0f)
                return 0f;

            RigSpan above = null;
            RigSpan below = null;
            for (int i = 0; i < spans.Count; i++)
            {
                if (spans[i].Lower == node)
                    above = spans[i];
                if (spans[i].Upper == node)
                    below = spans[i];
            }
            if (above == null || below == null)
                return 0f;

            float total = above.RestLength + below.RestLength;
            if (total < RigSpan.MinLength * 2f)
                return 0f;

            float upperLength = Mathf.Clamp(above.RestLength + amount, RigSpan.MinLength, total - RigSpan.MinLength);
            float moved = upperLength - above.RestLength;
            above.SetRestLength(upperLength);
            below.SetRestLength(total - upperLength);
            return moved;
        }

        // 노드를 줄을 따라 옮김: ShiftLength 로 줄 길이를 옮기고, 노드 위치도 나아가는 쪽 구간을 따라 같은 만큼 옮김
        // (옮긴 줄 길이 / 그 구간 줄 길이 비율만큼: 그 구간의 늘어난 정도가 그대로 남음). 속도는 그대로라 옮긴 거리가 속도로 바뀌지 않음.
        // 양쪽 줄이 팽팽할 때 씀 (손이 줄을 잡고 있을 때): 줄 길이만 옮기면 노드가 장력에 끌려가다 멈출 때 지나쳐 줄이 남음.
        // 늘어진 줄이나 물에 뜬 장비처럼 어느 쪽이 움직일지 힘이 정해야 할 때는 ShiftLength.
        // 위치 고정 노드는 줄 길이만 옮김. 실제로 옮긴 양을 돌려줌.
        public float SlideNode(RigNode node, float amount)
        {
            if (node == null || float.IsFinite(amount) == false || amount == 0f)
                return 0f;

            // 나아가는 쪽: 양수면 아래쪽 구간(바늘 쪽), 음수면 위쪽 구간
            RigSpan ahead = null;
            for (int i = 0; i < spans.Count; i++)
            {
                if (amount > 0f ? spans[i].Upper == node : spans[i].Lower == node)
                    ahead = spans[i];
            }
            if (ahead == null)
                return 0f;

            float length = ahead.RestLength;
            Vector3 position = node.Position;
            Vector3 target = amount > 0f ? ahead.Lower.Position : ahead.Upper.Position;

            float moved = ShiftLength(node, amount);
            if (moved == 0f || node.IsKinematic || (length > 0f) == false)
                return moved;

            Teleport(node, Vector3.LerpUnclamped(position, target, Mathf.Clamp01(Mathf.Abs(moved) / length)), node.Velocity);
            return moved;
        }

        // upper 에서 lower 까지(둘 다 포함한 사이)의 구간 중 늘어난 구간의 줄 길이를 지금 두 노드 거리로 늘려 장력을 없앰
        // (잡고 있던 줄을 놓거나 던질 때 늘어난 줄이 고무줄처럼 채비를 튕기지 않게). lower 가 null 이면 줄 끝까지.
        // 늘린 길이의 합을 돌려줌. 노드 위치·속도는 바꾸지 않음.
        public float RelaxStretch(RigNode upper, RigNode lower = null)
        {
            float total = 0f;
            bool isInside = false;
            for (int i = 0; i < spans.Count; i++)
            {
                RigSpan span = spans[i];
                if (span.Upper == upper)
                    isInside = true;
                if (isInside == false)
                    continue;

                float stretch = span.Stretch;
                if (float.IsFinite(stretch) && stretch > 0f)
                {
                    float length = span.RestLength;
                    span.SetRestLength(length + stretch);
                    total += span.RestLength - length;
                }
                if (stretch >= 0f || float.IsFinite(stretch) == false)
                {
                    span.lambda = 0.0;
                    span.lastTension = 0.0;
                }

                if (span.Lower == lower)
                    break;
            }
            return total;
        }

        // 노드의 속도만 정함 (던지기). 위치 고정 노드와 유한하지 않은 값은 무시 (false)
        public bool SetVelocity(RigNode node, Vector3 velocity)
        {
            if (node == null || node.IsKinematic || velocity.IsFinite() == false)
                return false;

            node.velocity = RigMath.ToDouble(velocity);
            return true;
        }

        // 위치를 직접 옮김: 속도를 함께 정하므로 옮긴 거리가 속도로 바뀌지 않음
        // 위치·속도가 유한하지 않으면 무시 (false)
        public bool Teleport(RigNode node, Vector3 position, Vector3 velocity = default)
        {
            if (node == null || position.IsFinite() == false || velocity.IsFinite() == false)
                return false;

            node.position = RigMath.ToDouble(position);
            node.velocity = node.IsKinematic ? double3.zero : RigMath.ToDouble(velocity);
            node.stepStart = node.position;
            node.kinematicFrom = node.position;
            node.kinematicTarget = node.position;
            return true;
        }

        // 위치 고정 노드가 다음 Step 끝에 있을 위치 (Step 안에서 서브스텝마다 고르게 이동)
        public bool SetKinematicTarget(RigNode node, Vector3 position)
        {
            if (node == null || node.IsKinematic == false || position.IsFinite() == false)
                return false;

            node.kinematicTarget = RigMath.ToDouble(position);
            return true;
        }

        public void Step(float deltaTime)
        {
            if (MathUtility.IsPositive(deltaTime) == false)
                return;

            deltaTime = Mathf.Min(deltaTime, MaxDeltaTime);
            int subSteps = Mathf.Clamp(subStepCount, MinSubStepCount, MaxSubStepCount);
            int iterations = Mathf.Clamp(iterationCount, MinIterationCount, MaxIterationCount);
            double subDeltaTime = (double)deltaTime / subSteps;

            for (int i = 0; i < nodes.Count; i++)
            {
                RigNode node = nodes[i];
                if (node.IsKinematic)
                {
                    node.kinematicFrom = node.position;
                    node.velocity = (node.kinematicTarget - node.kinematicFrom) / deltaTime;
                }
            }

            SampleEnvironment();

            for (int i = 0; i < spans.Count; i++)
                spans[i].BeginStep();
            reel?.BeginStep();
            rod?.BeginStep(deltaTime);

            for (int subStep = 0; subStep < subSteps; subStep++)
            {
                Integrate(subDeltaTime, (double)subStep / subSteps, (subStep + 1.0) / subSteps);
                reel?.Wind(subDeltaTime);

                for (int i = 0; i < spans.Count; i++)
                    spans[i].lambda = 0.0;
                for (int iteration = 0; iteration < iterations; iteration++)
                {
                    solver.Solve(spans, subDeltaTime);
                    SolveContacts();
                }

                reel?.Release(subDeltaTime);
                UpdateVelocities(subDeltaTime);

                for (int i = 0; i < spans.Count; i++)
                    spans[i].AccumulateTension(subDeltaTime);
            }

            for (int i = 0; i < spans.Count; i++)
                spans[i].EndStep(subSteps);
            rod?.EndStep();

            time += deltaTime;
        }

        // 노드 위치의 수면·지면·바람·물살을 조회해 노드에 저장 (스텝당 노드마다 한 번)
        // 지면은 조회한 위치 바로 아래 점을 지나는 평면으로 보고 스텝 동안 씀
        void SampleEnvironment()
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                RigNode node = nodes[i];
                node.hasWater = false;
                node.hasGround = false;
                node.wind = double3.zero;
                node.current = double3.zero;

                if (environment == null)
                    continue;

                EnvironmentSample sample = environment.Sample(node.Position);

                if (sample.HasWater && float.IsFinite(sample.WaterHeight))
                {
                    node.hasWater = true;
                    node.waterHeight = sample.WaterHeight;
                }

                if (sample.HasGround && float.IsFinite(sample.GroundHeight))
                {
                    Vector3 normal = sample.GroundNormal;
                    bool isValid = normal.IsFinite() && normal.sqrMagnitude > 1e-12f && normal.y > 0f;
                    node.hasGround = true;
                    node.groundPoint = new double3(node.position.x, sample.GroundHeight, node.position.z);
                    node.groundNormal = isValid ? math.normalize(RigMath.ToDouble(normal)) : new double3(0.0, 1.0, 0.0);
                }

                if (sample.Wind.IsFinite())
                    node.wind = RigMath.ToDouble(sample.Wind);
                if (sample.Current.IsFinite())
                    node.current = RigMath.ToDouble(sample.Current);
            }
        }

        // 힘 → 속도 → 위치 예측. 고정 노드는 목표 위치 쪽으로 kinematicRatio 만큼 이동.
        // 속도는 저항을 암시적으로 풀어 구함: (질량 + dt × 저항 계수) × 새 속도 = 질량 × 속도 + dt × (힘 + 저항 계수 × 유체 속도)
        // startRatio 는 이번 서브스텝 시작 시점의 스텝 진행 비율 (로드 자세 보간)
        void Integrate(double deltaTime, double startRatio, double kinematicRatio)
        {
            PrepareNodes();
            for (int i = 0; i < forces.Count; i++)
                forces[i].Apply(this, (float)deltaTime);
            rod?.Apply(startRatio, deltaTime);

            PrepareSolve(deltaTime);

            for (int i = 0; i < nodes.Count; i++)
            {
                RigNode node = nodes[i];
                node.stepStart = node.position;

                if (node.IsKinematic)
                {
                    node.position = math.lerp(node.kinematicFrom, node.kinematicTarget, kinematicRatio);
                    continue;
                }

                // 빠른 노드는 풀이 질량에 addedMass 가 더해져 있고, 그만큼 이웃 속도 평균 쪽으로 끌림 (PrepareSolve)
                double3 momentum = node.velocity * node.MassValue
                    + node.referenceVelocity * node.addedMass
                    + (node.force + node.dragForce) * deltaTime;
                double3 velocity = math.mul(node.solveInverse, momentum);
                if (RigMath.IsFinite(velocity) == false)
                    velocity = double3.zero;

                node.velocity = velocity;
                node.position = node.stepStart + velocity * deltaTime;
            }
        }

        // 서브스텝 시작: 쌓인 힘·저항을 비우고, 노드가 맡은 줄 질량과 물에 잠긴 비율을 다시 구함
        void PrepareNodes()
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                RigNode node = nodes[i];
                node.ClearForce();
                node.lineMass = 0.0;
                node.isOnGround = false;
                node.contactPush = 0.0;
                node.contactFriction = 0.0;

                node.submersion = 0.0;
                if (node.hasWater)
                {
                    RigBody body = node.Body;
                    double height = body.SubmergeHeight;
                    double bottom = node.position.y + body.Center - height * 0.5;
                    double ratio = (node.waterHeight - bottom) / height;
                    if (math.isfinite(ratio))
                        node.submersion = math.saturate(ratio);
                }
            }

            // 구간의 줄 질량은 양 끝 노드가 절반씩 맡음 (고정 노드가 맡은 몫은 쓰이지 않음)
            for (int i = 0; i < spans.Count; i++)
            {
                RigSpan span = spans[i];
                double diameter = span.LineDiameter;
                double half = 0.5 * span.LineDensity * math.PI_DBL * 0.25 * diameter * diameter * span.RestLength;
                if ((half > 0.0) == false || double.IsInfinity(half))
                    continue;

                span.Upper.lineMass += half;
                span.Lower.lineMass += half;
            }
        }

        // 풀이용 역질량을 정함: (질량 + 빠른 노드 감쇠가 더한 질량 + dt × 저항 계수)⁻¹
        // 길이 제약 풀이도 이 값을 써야 저항이 큰 물속에서 정지 장력이 실제 힘과 맞음
        //
        // 빠른 노드 감쇠: 팽팽한 구간이 노드를 옆으로 붙잡는 세기가 서브스텝으로 표현할 수 없을 만큼 크면
        // (가벼운 노드가 짧고 팽팽한 구간 사이에 있을 때) 그 노드가 서브스텝마다 좌우로 뒤집히며 떨림
        // - 옆 방향 세기 k = Σ 장력 / 구간 거리 (지난 서브스텝 장력), 빠르기 x = k·dt² / 질량 (떨림 각진동수² × dt²)
        // - x 가 StiffStart 이하면 그대로, StiffFull 이상이면 풀이 질량 = 질량 + k·dt² (옆 방향 스프링을 암시적으로 푼 것과 같음)
        // - 예측 단계에서 이웃 속도 평균 기준 상대 속도를 (질량 / 풀이 질량) 배로 줄임 → 정지 장력은 바뀌지 않음
        // - 장력이 0 이면 아무 것도 하지 않으므로 늘어진 줄·자유 낙하·느린 진자는 영향 없음
        void PrepareSolve(double deltaTime)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                nodes[i].geometricStiffness = 0.0;
                nodes[i].referenceVelocity = double3.zero;
            }

            for (int i = 0; i < spans.Count; i++)
            {
                RigSpan span = spans[i];
                if ((span.lastTension > 0.0) == false)
                    continue;

                double distance = math.max(RigSpan.MinLength, math.distance(span.Upper.position, span.Lower.position));
                if (math.isfinite(distance) == false)
                    continue;

                double stiffness = span.lastTension / distance;
                span.Upper.geometricStiffness += stiffness;
                span.Upper.referenceVelocity += span.Lower.velocity * stiffness;
                span.Lower.geometricStiffness += stiffness;
                span.Lower.referenceVelocity += span.Upper.velocity * stiffness;
            }

            double square = deltaTime * deltaTime;
            for (int i = 0; i < nodes.Count; i++)
            {
                RigNode node = nodes[i];
                if (node.IsKinematic)
                {
                    node.addedMass = 0.0;
                    node.solveInverse = default;
                    node.solveMassRatio = 1.0;
                    continue;
                }

                double mass = node.MassValue;
                double added = 0.0;
                if (node.geometricStiffness > 0.0 && math.isfinite(node.geometricStiffness))
                {
                    double speed = node.geometricStiffness * square / mass;
                    double weight = math.smoothstep(StiffStart, StiffFull, speed);
                    added = node.geometricStiffness * square * weight;
                    node.referenceVelocity /= node.geometricStiffness;
                    if (RigMath.IsFinite(node.referenceVelocity) == false)
                        added = 0.0;
                }
                if (added == 0.0)
                    node.referenceVelocity = double3.zero;

                node.addedMass = added;
                node.solveMassRatio = mass / (mass + added);
                node.solveInverse = double3x3.identity / (mass + added);

                if (RigMath.IsZero(node.drag))
                    continue;

                double3x3 inverse = math.inverse(double3x3.identity * (mass + added) + node.drag * deltaTime);
                if (RigMath.IsFinite(inverse))
                {
                    node.solveInverse = inverse;
                }
                else
                {
                    // 저항을 풀 수 없으면 이번 서브스텝은 저항 없이
                    node.drag = default;
                    node.dragForce = double3.zero;
                }
            }
        }

        // 지면 접촉: 지면 평면 아래로 내려간 노드를 법선 방향으로 올리고, 올린 거리 × 마찰 계수만큼 접선 방향 이동을 줄임
        // (올린 거리 / dt 가 지면이 없앤 법선 속도이므로, 쿨롱 마찰이 없앨 수 있는 접선 속도는 그 마찰 계수 배)
        void SolveContacts()
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                RigNode node = nodes[i];
                if (node.IsKinematic || node.hasGround == false)
                    continue;

                RigBody body = node.Body;
                double3 normal = node.groundNormal;
                double height = math.dot(node.position - node.groundPoint, normal) - body.BottomOffset;
                if (math.isfinite(height) == false)
                    continue;

                if (height < 0.0)
                {
                    // 서브스텝을 시작할 때 이미 지면 아래였던 깊이(몸체가 커짐, 지면 높이가 바뀜, 지면 아래로 옮김)는 속도로 바꾸지 않음
                    // 시작 위치도 같이 올림: 올린 거리 / dt 가 그대로 속도가 되면 노드가 지면에서 튀어 오름
                    double startHeight = math.dot(node.stepStart - node.groundPoint, normal) - body.BottomOffset;
                    if (startHeight < 0.0)
                        node.stepStart -= normal * math.max(height, startHeight);

                    node.position -= normal * height;
                    node.contactPush -= height;
                    node.isOnGround = true;
                }

                if (node.isOnGround == false)
                    continue;

                double available = body.GroundFriction * node.contactPush - node.contactFriction;
                if ((available > 0.0) == false)
                    continue;

                double3 move = node.position - node.stepStart;
                double3 slide = move - normal * math.dot(move, normal);
                double length = math.length(slide);
                if ((length > 1e-12) == false)
                    continue;

                double reduce = math.min(length, available);
                node.position -= slide * (reduce / length);
                node.contactFriction += reduce;
            }
        }

        // 제약으로 바뀐 위치에서 속도를 다시 구함. 유한하지 않은 위치는 서브스텝 시작으로 되돌림.
        void UpdateVelocities(double deltaTime)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                RigNode node = nodes[i];
                if (node.IsKinematic)
                    continue;

                if (RigMath.IsFinite(node.position) == false)
                {
                    node.position = RigMath.IsFinite(node.stepStart) ? node.stepStart : double3.zero;
                    node.velocity = double3.zero;
                    invalidCount++;
                    continue;
                }

                node.velocity = (node.position - node.stepStart) / deltaTime;
            }
        }

        // 지금 상태를 그대로 복사한 독립된 시뮬레이션 (캐스팅 예측처럼 미리 돌려 볼 때)
        public RigSimulation Clone()
        {
            var clone = new RigSimulation
            {
                subStepCount = subStepCount,
                iterationCount = iterationCount,
                time = time,
                invalidCount = invalidCount,
                environment = environment,
            };

            for (int i = 0; i < nodes.Count; i++)
                clone.nodes.Add(nodes[i].Clone());

            for (int i = 0; i < spans.Count; i++)
            {
                RigSpan span = spans[i];
                RigNode upper = clone.nodes[nodes.IndexOf(span.Upper)];
                RigNode lower = clone.nodes[nodes.IndexOf(span.Lower)];
                clone.spans.Add(span.Clone(upper, lower));
            }

            for (int i = 0; i < forces.Count; i++)
            {
                IRigForce force = forces[i].Clone();
                if (force != null)
                    clone.forces.Add(force);
            }

            if (reel != null)
            {
                int index = spans.IndexOf(reel.Span);
                if (index >= 0)
                    clone.reel = reel.Clone(clone, clone.spans[index]);
            }

            if (rod != null)
            {
                int index = nodes.IndexOf(rod.Tip);
                if (index >= 0)
                    clone.rod = rod.Clone(clone, clone.nodes[index]);
            }

            return clone;
        }
    }
}
