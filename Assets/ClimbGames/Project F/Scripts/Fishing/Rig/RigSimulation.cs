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

        private const int SagSampleCount = 64;  // 줄 점을 놓을 포물선의 길이를 재는 점 수
        private const double HoleLengthTolerance = 1e-5;    // 몸통 안 줄 길이를 맞추는 허용 차이 (m)
        private const double TurnTolerance = 1e-3;          // 위 줄이 이보다 더 늘어나면 찌를 줄 방향으로 돌림 (m)
        private const double MinPointDistance = 1e-6;

        private readonly List<RigNode> nodes = new List<RigNode>();
        private readonly List<RigSpan> spans = new List<RigSpan>();
        private readonly List<RigNode> bodies = new List<RigNode>();       // 실제로 푸는 노드: 장비 노드 + 줄 점 (줄 순서)
        private readonly List<RigSpan> segments = new List<RigSpan>();     // 실제로 푸는 구간: 줄 점이 없는 구간 그대로, 있으면 그 조각들
        private readonly List<IRigForce> forces = new List<IRigForce>();
        private readonly List<RigHingedBody> hingedBodies = new List<RigHingedBody>();    // 노드에 경첩으로 붙은 몸체 (찌)
        private readonly List<RigLineMark> marks = new List<RigLineMark>();     // 줄 위 표시 (찌멈춤): 미끄러지는 노드의 위 · 아래 멈춤
        private readonly SpanSolver solver = new SpanSolver();
        private readonly double3[] sagPoints = new double3[SagSampleCount + 1];
        private readonly double[] sagLengths = new double[SagSampleCount + 1];
        private readonly double3[] placedPoints = new double3[LinePointSettings.MaxPointLimit];  // PlaceOnSag 결과
        private LinePointSettings linePoints = new LinePointSettings();
        private IFishingEnvironment environment;    // 수면·지면·바람·물살 (없으면 물도 땅도 없음)
        private ReelModel reel;                     // 릴 (없으면 줄 길이가 바뀌지 않음)
        private RodModel rod;                       // 로드 (없으면 팁은 보통 노드)
        private int subStepCount = 8;
        private int iterationCount = 4;             // 2 번이면 여유 없는 줄이 다 맞지 않아 떨고, 줄을 타고 내려가는 장비가 느려짐 (전유동 바닥까지 평균 7.7초, 4 번이면 5.2초)
        private float time;
        private int invalidCount;

        // 장비 노드 (팁·손·찌·봉돌·바늘·물고기, 줄 순서)와 그 사이 구간. 줄 점은 들어 있지 않음.
        public IReadOnlyList<RigNode> Nodes => nodes;
        public IReadOnlyList<RigSpan> Spans => spans;
        // 실제로 푸는 노드와 구간: 줄 점이 없으면 Nodes · Spans 와 같고, 있으면 줄 점과 그 조각이 들어감 (힘 모듈·진단용)
        public IReadOnlyList<RigNode> Bodies => bodies;
        public IReadOnlyList<RigSpan> Segments => segments;
        // 줄 점 설정 (기본 꺼짐)
        public LinePointSettings LinePoints => linePoints;
        public IReadOnlyList<IRigForce> Forces => forces;
        // 노드에 경첩으로 붙은 몸체 (찌, 붙인 순서)
        public IReadOnlyList<RigHingedBody> HingedBodies => hingedBodies;
        // 줄 위 표시 (찌멈춤, 단 순서)
        public IReadOnlyList<RigLineMark> Marks => marks;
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

        // 구간이 줄 순서로 이어져 있으면 3중 대각으로 풂 (false 면 밀집 풀이, 두 풀이를 대조할 때)
        public bool UseChainSolver
        {
            get => solver.AllowChain;
            set => solver.AllowChain = value;
        }

        // 모든 구간의 줄 길이 합 (m)
        public float TotalLength
        {
            get
            {
                float length = 0f;
                for (int i = 0; i < spans.Count; i++)
                    length += spans[i].RestLength + spans[i].Lower.HoleLength;
                return length;
            }
        }

        public RigNode AddNode(string name, float mass, Vector3 position, bool isKinematic = false)
        {
            var node = new RigNode(name, mass, RigMath.ToDouble(position.IsFinite() ? position : Vector3.zero), isKinematic);
            nodes.Add(node);
            RebuildBodies();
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
            RebuildBodies();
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
                reel.Span.Head.tensionLimit = double.PositiveInfinity;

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

        // 경첩 몸체(찌)를 노드에 붙임: 꼬리가 node 에 붙고 node 를 중심으로 돎. 노드 하나에 하나만.
        // 노드가 이 시뮬레이션에 없거나, 줄 점이거나, 이미 몸체가 있거나, 몸체가 다른 노드에 붙어 있으면 false
        public bool AttachHingedBody(RigNode node, RigHingedBody body)
        {
            if (node == null || body == null || body.node != null || node.IsLinePoint || nodes.Contains(node) == false || GetHingedBody(node) != null)
                return false;

            body.node = node;
            body.PlaceTail(node.position);
            body.ResetMotion();
            hingedBodies.Add(body);
            return true;
        }

        // 경첩 몸체만 뗌 (노드는 남음, 몸통 안에 있던 줄은 위 구간으로 돌아감). 이 시뮬레이션에 붙어 있지 않으면 false
        public bool DetachHingedBody(RigHingedBody body)
        {
            if (body == null || hingedBodies.Remove(body) == false)
                return false;

            body.node.hasLineHole = false;
            ReturnHoleLength(FindSpanAbove(body.node), body.node);
            body.node = null;
            return true;
        }

        // 노드에 붙은 경첩 몸체 (없으면 null)
        public RigHingedBody GetHingedBody(RigNode node)
        {
            if (node == null)
                return null;

            for (int i = 0; i < hingedBodies.Count; i++)
            {
                if (hingedBodies[i].node == node)
                    return hingedBodies[i];
            }
            return null;
        }

        // 줄 위 표시를 바늘에서 distance(m) 자리에 둠: 미끄러지는 노드는 바로 위 · 아래 표시를 넘지 못함 (RigSlider)
        public RigLineMark AddMark(float distance)
        {
            var mark = new RigLineMark(distance);
            marks.Add(mark);
            return mark;
        }

        public bool RemoveMark(RigLineMark mark)
        {
            return marks.Remove(mark);
        }

        // 노드나 그 노드에 붙은 경첩 몸체가 물에 닿음 (착수 판정: 찌가 먼저 닿아도 연결구가 물에 들어간 것으로 봄)
        public bool IsInWater(RigNode node)
        {
            if (node == null)
                return false;
            if (node.IsInWater)
                return true;

            RigHingedBody body = GetHingedBody(node);
            return body != null && body.IsInWater;
        }

        // 구간을 둘로 나누고 그 사이에 노드를 넣음 (위쪽 구간 길이 upperLength, 두 길이의 합은 그대로)
        // 노드는 두 노드를 잇는 직선 위 같은 비율 위치에, 같은 비율로 섞은 속도로 놓임 (줄 점이 있으면 그 자리가 들어가는 조각 위, 점 목록도 둘로 나눔)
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

            // 줄 점이 있으면 점 목록 · 조각을 그 자리에서 둘로 나눔 (줄 모양이 그대로 남음)
            if (span.HasPoints)
            {
                var pointNode = new RigNode(name, mass, span.Upper.position, isKinematic);
                RigSpan below = span.Split(pointNode, upperLength);
                if (below != null)
                {
                    nodes.Insert(nodes.IndexOf(span.Upper) + 1, pointNode);
                    spans.Insert(index + 1, below);
                    pointNode.stepStart = pointNode.position;
                    pointNode.kinematicFrom = pointNode.position;
                    pointNode.kinematicTarget = pointNode.position;
                    RebuildBodies();
                    return pointNode;
                }
                ClearPoints(span);
            }

            upperLength = Mathf.Clamp(upperLength, RigSpan.MinLength, length - RigSpan.MinLength);
            float ratio = upperLength / length;

            RigNode lower = span.Lower;
            var node = new RigNode(name, mass, math.lerp(span.Upper.position, lower.UpperLinePoint, (double)ratio), isKinematic);
            node.velocity = math.lerp(span.Upper.velocity, lower.UpperLineVelocity, (double)ratio);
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
            RebuildBodies();
            return node;
        }

        // 노드를 빼고 양쪽 구간을 하나로 합침 (줄 길이 합은 그대로). 끝 노드면 그 구간도 뺌.
        // 줄 점을 쓰는 두 구간 사이 노드면 그 자리에 줄 점을 두고 이음 (줄 모양이 그대로 남음, 손 노드를 놓을 때)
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

            ReturnHoleLength(above, node);

            // 두 구간 사이 노드이고 줄 점을 쓰면: 그 자리에 줄 점을 두고 두 구간을 이음 (줄 모양이 그대로 남음)
            if (above != null && below != null && CanKeepPoints(above) && CanKeepPoints(below))
            {
                RigNode point = RigNode.CreateLinePoint(node.position, node.IsKinematic ? double3.zero : node.velocity);
                above.Join(below, point);
                spans.Remove(below);
                DetachHingedBodies(node);
                nodes.Remove(node);
                RebuildBodies();
                return true;
            }

            ClearPoints(above);
            ClearPoints(below);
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

            DetachHingedBodies(node);
            nodes.Remove(node);
            RebuildBodies();
            return true;
        }

        // 노드를 줄을 따라 옮김: 아래쪽 구간의 줄 길이를 amount 만큼 위쪽 구간으로 넘김 (양수면 노드가 바늘 쪽으로, 줄 길이 합은 그대로)
        // 노드 위치는 바꾸지 않음. 구간이 최소 길이에 닿으면 거기서 멈춤. 줄 점이 있으면 노드 옆 조각끼리 주고받고, 하한에 닿은 조각의 끝 점은 합침. 실제로 옮긴 양을 돌려줌 (양쪽에 구간이 없으면 0)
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

            // 노드 옆 조각끼리 줄 길이를 주고받음: 줄어드는 조각이 하한에 닿으면 그 끝 점을 합침 (장비가 점을 지나 미끄러지지 않고, 한꺼번에 지우지 않음)
            bool hadPoints = above.HasPoints || below.HasPoints;
            int pointCount = above.Points.Count + below.Points.Count;
            float upperLength = Mathf.Clamp(above.RestLength + amount, RigSpan.MinLength, total - RigSpan.MinLength);
            float moved = upperLength - above.RestLength;
            above.ChangeEnd(moved, false);
            below.ChangeEnd(-moved, true);
            if (hadPoints && above.Points.Count + below.Points.Count != pointCount)
                RebuildBodies();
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

            // 나아가는 쪽 노드 옆 조각 (줄 점이 있으면 그 끝 조각, 없으면 구간): 노드는 그 조각의 반대 끝(줄 점이나 노드)을 향해 감
            RigSpan piece = ahead.HasPoints ? (amount > 0f ? ahead.pieces[0] : ahead.pieces[ahead.pieces.Count - 1]) : ahead;
            float length = piece.RestLength;
            Vector3 position = node.Position;
            Vector3 target = amount > 0f ? piece.LowerPosition : piece.Upper.Position;

            float moved = ShiftLength(node, amount);
            if (moved == 0f || node.IsKinematic || (length > 0f) == false)
                return moved;

            // 줄 점을 빼지 않고 옮김 (Teleport 는 장비 노드를 옮기면 붙은 구간의 점을 뺌)
            Place(node, Vector3.LerpUnclamped(position, target, Mathf.Clamp01(Mathf.Abs(moved) / length)), node.Velocity);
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

                // 줄 점이 있으면 조각마다 (점은 그대로 둠)
                if (span.HasPoints)
                {
                    for (int k = 0; k < span.pieces.Count; k++)
                        total += RelaxSegment(span.pieces[k]);
                    span.lambda = 0.0;
                    span.lastTension = 0.0;
                }
                else
                    total += RelaxSegment(span);

                if (span.Lower == lower)
                    break;
            }
            return total;
        }

        // 풀리는 구간(조각) 하나의 늘어난 줄 길이를 두 끝 거리로 늘리고 장력 상태를 지움. 늘린 길이를 돌려줌
        static float RelaxSegment(RigSpan segment)
        {
            float added = 0f;
            float stretch = segment.Stretch;
            if (float.IsFinite(stretch) && stretch > 0f)
            {
                float length = segment.RestLength;
                segment.SetRestLength(length + stretch);
                added = segment.RestLength - length;
            }
            if (stretch >= 0f || float.IsFinite(stretch) == false)
            {
                segment.lambda = 0.0;
                segment.lastTension = 0.0;
            }
            return added;
        }

        // 노드의 속도만 정함 (던지기). 위치 고정 노드와 유한하지 않은 값은 무시 (false)
        // 그 노드의 경첩 몸체도 같은 속도로 두고 회전을 멈춤 (채비가 통째로 날아가게)
        public bool SetVelocity(RigNode node, Vector3 velocity)
        {
            if (node == null || node.IsKinematic || velocity.IsFinite() == false)
                return false;

            node.velocity = RigMath.ToDouble(velocity);
            GetHingedBody(node)?.ResetMotion();
            return true;
        }

        // 위치를 직접 옮김: 속도를 함께 정하므로 옮긴 거리가 속도로 바뀌지 않음
        // 위치·속도가 유한하지 않으면 무시 (false)
        public bool Teleport(RigNode node, Vector3 position, Vector3 velocity = default)
        {
            if (node == null || position.IsFinite() == false || velocity.IsFinite() == false)
                return false;

            // 장비 노드를 옮기면 붙은 구간의 줄 점을 뺌 (순간 이동은 줄 모양을 알 수 없음. 점이 제자리에 남아 줄이 늘어나지 않게)
            // 빠진 구간은 다음 스텝에 두 끝 사이 포물선 위로 다시 들어감
            if (node.IsLinePoint == false && ClearAttachedPoints(node))
                RebuildBodies();

            Place(node, position, velocity);
            return true;
        }

        // 위치 · 속도를 정함 (줄 점은 그대로). 위치 고정 노드는 속도 0, 그 노드의 경첩 몸체는 꼬리를 노드에 두고 노드 속도 · 각속도 0
        void Place(RigNode node, Vector3 position, Vector3 velocity)
        {
            node.position = RigMath.ToDouble(position);
            node.velocity = node.IsKinematic ? double3.zero : RigMath.ToDouble(velocity);
            node.stepStart = node.position;
            node.kinematicFrom = node.position;
            node.kinematicTarget = node.position;
            RigHingedBody body = GetHingedBody(node);
            if (body != null)
            {
                body.PlaceTail(node.position);
                body.ResetMotion();
            }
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

            UpdateLineHoles();
            UpdateLinePoints(deltaTime);
            RebuildBodies();

            for (int i = 0; i < bodies.Count; i++)
            {
                RigNode node = bodies[i];
                if (node.IsKinematic)
                {
                    node.kinematicFrom = node.position;
                    node.velocity = (node.kinematicTarget - node.kinematicFrom) / deltaTime;
                }
            }

            SampleEnvironment();
            for (int i = 0; i < hingedBodies.Count; i++)
                RigHingedSolver.Sample(hingedBodies[i], environment);

            for (int i = 0; i < segments.Count; i++)
                segments[i].BeginStep();
            reel?.BeginStep();
            rod?.BeginStep(deltaTime);
            RigSlider.BeginStep(nodes);
            bool canSlide = RigSlider.HasSliding(nodes) && IsChain();

            for (int subStep = 0; subStep < subSteps; subStep++)
            {
                Integrate(subDeltaTime, (double)subStep / subSteps, (subStep + 1.0) / subSteps);
                reel?.Wind(subDeltaTime);

                for (int i = 0; i < segments.Count; i++)
                    segments[i].lambda = 0.0;
                for (int iteration = 0; iteration < iterations; iteration++)
                {
                    BeginLineSolve();
                    solver.Solve(segments, subDeltaTime);
                    EndLineSolve();
                    SolveContacts();
                    SolveHingedBodies();
                }

                reel?.Release(subDeltaTime);
                // 미끄러짐: 줄 풀이 뒤, 한 서브스텝 내다본 위치에서 장력을 맞춤 (RigSlider). 미끄러진 조각은 다음 풀이에서 감쇠하지 않음
                // 미끄러지는 노드가 없어져도 지난 표시가 남지 않게 늘 비움
                for (int i = 0; i < segments.Count; i++)
                    segments[i].isSlid = false;
                if (canSlide)
                    RigSlider.Solve(this, spans, marks, subDeltaTime);
                UpdateVelocities(subDeltaTime);
                for (int i = 0; i < hingedBodies.Count; i++)
                {
                    if (RigHingedSolver.UpdateVelocity(hingedBodies[i], subDeltaTime) == false)
                        invalidCount++;
                }

                for (int i = 0; i < segments.Count; i++)
                    segments[i].AccumulateTension(subDeltaTime);
            }

            for (int i = 0; i < segments.Count; i++)
                segments[i].EndStep(subSteps);
            for (int i = 0; i < spans.Count; i++)
                spans[i].EndOuterStep();
            rod?.EndStep();

            time += deltaTime;
        }

        // 줄이 몸통을 지나는 찌: 연결구에 위 구멍을 두고, 몸통 안에 들어가는 줄(머리 ~ 꼬리 길이)을 위 구간에서 뺌. 찌를 떼거나 연결 방식이 바뀌면 돌려줌
        // 위 구간이 하한이라 다 빼지 못한 몫은 다음 스텝에 마저 뺌 (풀린 줄 길이 합 TotalLength 은 늘 그대로)
        void UpdateLineHoles()
        {
            for (int i = 0; i < nodes.Count; i++)
                nodes[i].hasLineHole = false;
            for (int i = 0; i < hingedBodies.Count; i++)
            {
                TurnIntoLine(hingedBodies[i]);
                RigHingedSolver.PrepareLineHole(hingedBodies[i]);
            }

            for (int i = 0; i < spans.Count; i++)
            {
                RigNode node = spans[i].Lower;
                double wanted = node.hasLineHole ? GetHingedBody(node).Shape.Length : 0.0;
                double change = node.holeLength - wanted;
                if (math.isfinite(change) == false || math.abs(change) < HoleLengthTolerance)
                    continue;

                float before = spans[i].RestLength;
                spans[i].ChangeEnd((float)change, false);
                node.holeLength = math.max(0.0, node.holeLength + before - spans[i].RestLength);
            }
        }

        // 줄이 이제 막 몸통을 지나게 된 찌: 위 구멍을 그대로 두면 위 줄이 늘어나는 자세(거꾸로 매달림 등)일 때 꼬리를 둔 채 위 줄 방향으로 돌림
        // 돌리지 않으면 최대 찌 길이의 2배만큼 늘어난 줄이 가벼운 찌를 한 번에 당겨 튐
        void TurnIntoLine(RigHingedBody body)
        {
            RigNode node = body.node;
            if (body.IsLinePassing == false || node.holeLength > 0.0)
                return;

            RigSpan above = FindSpanAbove(node);
            if (above == null)
                return;

            double3 upper = above.Upper.position;
            if (math.distance(upper, body.HeadPoint) > math.max(0.0, above.RestLength - body.Shape.Length) + TurnTolerance)
                body.SetDirection(RigMath.ToVector(upper - node.position));
        }

        // 몸통 안에 있던 줄을 위 구간으로 돌려줌
        static void ReturnHoleLength(RigSpan above, RigNode node)
        {
            if (above == null || node.holeLength <= 0.0)
                return;

            above.ChangeEnd((float)node.holeLength, false);
            node.holeLength = 0.0;
        }

        // node 에서 끝나는 구간 (없으면 null)
        RigSpan FindSpanAbove(RigNode node)
        {
            for (int i = 0; i < spans.Count; i++)
            {
                if (spans[i].Lower == node)
                    return spans[i];
            }
            return null;
        }

        // 노드 위치의 수면·지면·바람·물살을 조회해 노드에 저장 (스텝당 노드마다 한 번)
        // 지면은 조회한 위치 바로 아래 점을 지나는 평면으로 보고 스텝 동안 씀
        void SampleEnvironment()
        {
            for (int i = 0; i < bodies.Count; i++)
            {
                RigNode node = bodies[i];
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

            for (int i = 0; i < bodies.Count; i++)
            {
                RigNode node = bodies[i];
                node.stepStart = node.position;

                if (node.IsKinematic)
                {
                    node.position = math.lerp(node.kinematicFrom, node.kinematicTarget, kinematicRatio);
                    continue;
                }

                // 빠른 노드는 풀이 질량에 addedMass 가 더해져 있고, 그만큼 이웃 속도 평균 쪽으로 끌림 (PrepareSolve)
                double3 momentum = node.velocity * node.MassValue
                    + node.referenceVelocity * node.addedMass
                    + node.sideMomentum
                    + (node.force + node.dragForce) * deltaTime;
                double3 velocity = math.mul(node.solveInverse, momentum);
                if (RigMath.IsFinite(velocity) == false)
                    velocity = double3.zero;

                node.velocity = velocity;
                node.position = node.stepStart + velocity * deltaTime;
            }

            for (int i = 0; i < hingedBodies.Count; i++)
                RigHingedSolver.Integrate(hingedBodies[i], deltaTime);
        }

        // 서브스텝 시작: 쌓인 힘·저항을 비우고, 노드가 맡은 줄 질량과 물에 잠긴 비율을 다시 구함
        void PrepareNodes()
        {
            for (int i = 0; i < hingedBodies.Count; i++)
                RigHingedSolver.Prepare(hingedBodies[i]);

            for (int i = 0; i < bodies.Count; i++)
            {
                RigNode node = bodies[i];
                node.ClearForce();
                node.lineMass = 0.0;
                node.isOnGround = false;
                node.contactPush = 0.0;
                node.contactFriction = 0.0;

                node.submersion = 0.0;
                if (node.hasWater)
                {
                    RigShape shape = node.Shape;
                    double height = shape.SubmergeHeight;
                    double bottom = node.position.y + shape.Center - height * 0.5;
                    double ratio = (node.waterHeight - bottom) / height;
                    if (math.isfinite(ratio))
                        node.submersion = math.saturate(ratio);
                }
            }

            // 구간의 줄 질량은 양 끝 노드가 절반씩 맡음 (고정 노드가 맡은 몫은 쓰이지 않음)
            for (int i = 0; i < segments.Count; i++)
            {
                RigSpan span = segments[i];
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
        // - 미끄러지는 노드에 붙은 구간은 줄에 수직인 방향에만 (AddSideStiffness): 노드와 옆 줄은 줄을 따라 서로 다른 속도로 움직이므로(줄이 구멍을 지나감)
        //   줄 방향 속도까지 끌어당기면 미끄러짐이 막히고, 통째로 빼면 노드 사이 줄 점이 떨며 노드를 붙잡음
        void PrepareSolve(double deltaTime)
        {
            for (int i = 0; i < bodies.Count; i++)
            {
                bodies[i].geometricStiffness = 0.0;
                bodies[i].referenceVelocity = double3.zero;
                bodies[i].sideStiffness = default;
                bodies[i].sideVelocity = double3.zero;
                bodies[i].sideMomentum = double3.zero;
            }

            for (int i = 0; i < segments.Count; i++)
            {
                RigSpan span = segments[i];
                if ((span.lastTension > 0.0) == false)
                    continue;
                if (span.Upper.IsSliding || span.Lower.IsSliding)
                {
                    AddSideStiffness(span);
                    continue;
                }

                double distance = math.max(RigSpan.MinLength, math.distance(span.Upper.position, span.Lower.UpperLinePoint));
                if (math.isfinite(distance) == false)
                    continue;

                double stiffness = span.lastTension / distance;
                span.Upper.geometricStiffness += stiffness;
                span.Upper.referenceVelocity += span.Lower.velocity * stiffness;
                span.Lower.geometricStiffness += stiffness;
                span.Lower.referenceVelocity += span.Upper.velocity * stiffness;
            }

            double square = deltaTime * deltaTime;
            for (int i = 0; i < bodies.Count; i++)
            {
                RigNode node = bodies[i];
                if (node.IsKinematic)
                {
                    node.addedMass = 0.0;
                    node.solveInverse = default;
                    node.solveMassRatio = 1.0;
                    continue;
                }

                double mass = node.MassValue;
                // 수직 방향 세기 합의 대각합은 구간마다 2k
                double side = 0.5 * (node.sideStiffness.c0.x + node.sideStiffness.c1.y + node.sideStiffness.c2.z);
                if (side > 0.0)
                {
                    PrepareSideSolve(node, mass, side, deltaTime);
                    continue;
                }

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

        // 미끄러지는 노드에 붙은 구간: 양 끝 노드에 줄(n)에 수직인 방향의 세기 k·(I − n nᵀ) 와 상대 노드 속도 몫을 쌓음
        static void AddSideStiffness(RigSpan span)
        {
            double3 offset = span.Lower.UpperLinePoint - span.Upper.position;
            double distance = math.length(offset);
            double3 normal = offset / distance;
            double stiffness = span.lastTension / math.max(RigSpan.MinLength, distance);
            if (RigMath.IsFinite(normal) == false || math.isfinite(stiffness) == false)
                return;

            double3x3 side = (double3x3.identity - new double3x3(normal * normal.x, normal * normal.y, normal * normal.z)) * stiffness;
            span.Upper.sideStiffness += side;
            span.Upper.sideVelocity += math.mul(side, span.Lower.UpperLineVelocity);
            if (span.Lower.hasLineHole)
                return;     // 위 줄은 연결구가 아니라 찌를 붙잡음 (찌를 세우는 강성: HingedBodyForce)
            span.Lower.sideStiffness += side;
            span.Lower.sideVelocity += math.mul(side, span.Upper.velocity);
        }

        // 수직 방향 세기가 쌓인 노드의 풀이 역질량: 방향 구분 없는 세기(geometricStiffness)까지 합쳐 3×3 으로 풂. 가중치는 PrepareSolve 와 같음
        // side 는 붙은 구간들의 k 합
        static void PrepareSideSolve(RigNode node, double mass, double side, double deltaTime)
        {
            double square = deltaTime * deltaTime;
            double stiffness = node.geometricStiffness + side;
            double weight = math.smoothstep(StiffStart, StiffFull, stiffness * square / mass) * square;
            double3x3 added = (node.sideStiffness + double3x3.identity * node.geometricStiffness) * weight;
            double3 momentum = (node.sideVelocity + node.referenceVelocity) * weight;
            double3x3 inverse = math.inverse(double3x3.identity * mass + added + node.drag * deltaTime);

            node.addedMass = 0.0;
            node.referenceVelocity = double3.zero;
            if (RigMath.IsFinite(inverse) && RigMath.IsFinite(momentum))
            {
                node.sideMomentum = momentum;
                node.solveInverse = inverse;
                node.solveMassRatio = mass / (mass + stiffness * weight);
                return;
            }

            // 풀 수 없으면 이번 서브스텝은 감쇠 · 저항 없이
            node.drag = default;
            node.dragForce = double3.zero;
            node.solveInverse = double3x3.identity / mass;
            node.solveMassRatio = 1.0;
        }

        // 지면 접촉: 지면 평면 아래로 내려간 노드를 법선 방향으로 올리고, 올린 거리 × 마찰 계수만큼 접선 방향 이동을 줄임
        // (올린 거리 / dt 가 지면이 없앤 법선 속도이므로, 쿨롱 마찰이 없앨 수 있는 접선 속도는 그 마찰 계수 배)
        void SolveContacts()
        {
            for (int i = 0; i < bodies.Count; i++)
            {
                RigNode node = bodies[i];
                if (node.IsKinematic || node.hasGround == false)
                    continue;

                RigShape shape = node.Shape;
                double3 normal = node.groundNormal;
                double height = math.dot(node.position - node.groundPoint, normal) - shape.BottomOffset;
                if (math.isfinite(height) == false)
                    continue;

                if (height < 0.0)
                {
                    // 서브스텝을 시작할 때 이미 지면 아래였던 깊이(몸체가 커짐, 지면 높이가 바뀜, 지면 아래로 옮김)는 속도로 바꾸지 않음
                    // 시작 위치도 같이 올림: 올린 거리 / dt 가 그대로 속도가 되면 노드가 지면에서 튀어 오름
                    double startHeight = math.dot(node.stepStart - node.groundPoint, normal) - shape.BottomOffset;
                    if (startHeight < 0.0)
                        node.stepStart -= normal * math.max(height, startHeight);

                    node.position -= normal * height;
                    node.contactPush -= height;
                    node.isOnGround = true;
                }

                if (node.isOnGround == false)
                    continue;

                double available = node.Material.GroundFriction * node.contactPush - node.contactFriction;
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

        // 줄 풀이 앞뒤: 연결구가 매달린 경첩 몸체 무게까지 가진 것으로 줄을 풀고, 연결구가 움직인 만큼 몸체를 따라 옮김
        void BeginLineSolve()
        {
            for (int i = 0; i < hingedBodies.Count; i++)
                RigHingedSolver.BeginLineSolve(hingedBodies[i]);
        }

        void EndLineSolve()
        {
            for (int i = 0; i < hingedBodies.Count; i++)
                RigHingedSolver.EndLineSolve(hingedBodies[i]);
        }

        // 경첩 몸체: 꼬리 ↔ 연결구 이음, 머리 ↔ 땅 접촉 (줄 · 노드 접촉 풀이 뒤, 반복마다)
        void SolveHingedBodies()
        {
            for (int i = 0; i < hingedBodies.Count; i++)
                RigHingedSolver.Solve(hingedBodies[i]);
        }

        // 노드에 붙은 경첩 몸체를 뺌 (노드를 뺄 때)
        void DetachHingedBodies(RigNode node)
        {
            for (int i = hingedBodies.Count - 1; i >= 0; i--)
            {
                if (hingedBodies[i].node == node)
                {
                    hingedBodies[i].node = null;
                    hingedBodies.RemoveAt(i);
                }
            }
        }

        // 제약으로 바뀐 위치에서 속도를 다시 구함. 유한하지 않은 위치는 서브스텝 시작으로 되돌림.
        void UpdateVelocities(double deltaTime)
        {
            for (int i = 0; i < bodies.Count; i++)
            {
                RigNode node = bodies[i];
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

        // 지금 상태를 그대로 복사한 독립된 시뮬레이션 (실제 채비를 건드리지 않고 시험해 볼 때)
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
            clone.UseChainSolver = UseChainSolver;

            for (int i = 0; i < nodes.Count; i++)
                clone.nodes.Add(nodes[i].Clone());

            for (int i = 0; i < spans.Count; i++)
            {
                RigSpan span = spans[i];
                RigNode upper = clone.nodes[nodes.IndexOf(span.Upper)];
                RigNode lower = clone.nodes[nodes.IndexOf(span.Lower)];
                RigSpan copy = span.Clone(upper, lower);
                clone.spans.Add(copy);

                // 줄 점과 조각: 점 k 는 조각 k 의 아래 끝, 조각 k + 1 의 위 끝
                for (int k = 0; k < span.points.Count; k++)
                    copy.points.Add(span.points[k].Clone());
                for (int k = 0; k < span.pieces.Count; k++)
                {
                    RigNode pieceUpper = k == 0 ? upper : copy.points[k - 1];
                    RigNode pieceLower = k < copy.points.Count ? copy.points[k] : lower;
                    copy.pieces.Add(span.pieces[k].Clone(pieceUpper, pieceLower));
                }
            }
            clone.linePoints = linePoints.Clone();
            clone.RebuildBodies();

            for (int i = 0; i < marks.Count; i++)
                clone.marks.Add(marks[i].Clone());
            for (int i = 0; i < nodes.Count; i++)
            {
                int index = nodes[i].stopMark != null ? marks.IndexOf(nodes[i].stopMark) : -1;
                if (index >= 0)
                    clone.nodes[i].stopMark = clone.marks[index];
                index = nodes[i].lowMark != null ? marks.IndexOf(nodes[i].lowMark) : -1;
                if (index >= 0)
                    clone.nodes[i].lowMark = clone.marks[index];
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

            // 경첩 몸체: 상태까지 복사하고 복제본의 같은 자리 노드에 이음
            for (int i = 0; i < hingedBodies.Count; i++)
            {
                int index = nodes.IndexOf(hingedBodies[i].node);
                if (index >= 0)
                    clone.hingedBodies.Add(hingedBodies[i].Clone(clone.nodes[index]));
            }

            return clone;
        }

        // 실제로 푸는 목록을 다시 만듦: 장비 노드 뒤에 그 노드가 위 끝인 구간의 줄 점 (줄 순서). 줄 점이 없는 구간은 그대로, 있으면 조각들.
        void RebuildBodies()
        {
            bodies.Clear();
            segments.Clear();
            for (int i = 0; i < nodes.Count; i++)
            {
                RigNode node = nodes[i];
                bodies.Add(node);
                for (int j = 0; j < spans.Count; j++)
                {
                    if (spans[j].Upper == node)
                        bodies.AddRange(spans[j].points);
                }
            }

            for (int i = 0; i < spans.Count; i++)
            {
                RigSpan span = spans[i];
                if (span.HasPoints)
                    segments.AddRange(span.pieces);
                else
                    segments.Add(span);
            }
        }

        // 구간의 줄 점을 모두 뺌. 목록은 부르는 쪽이 RebuildBodies.
        static void ClearPoints(RigSpan span)
        {
            if (span == null || span.HasPoints == false)
                return;

            span.ClearPoints();
        }

        // 노드에 붙은 구간의 줄 점을 뺌. 뺀 구간이 있으면 true.
        bool ClearAttachedPoints(RigNode node)
        {
            bool isChanged = false;
            for (int i = 0; i < spans.Count; i++)
            {
                RigSpan span = spans[i];
                if ((span.Upper == node || span.Lower == node) && span.HasPoints)
                {
                    ClearPoints(span);
                    isChanged = true;
                }
            }
            return isChanged;
        }

        // 스텝 시작: 구간마다 줄 점을 고정 최소 간격으로 넣고 고르게 맞춤 (LinePointSettings). 장력이 올라도 빼지 않음.
        // 목표 간격 h = max(MinSpacing, 줄 길이 / (MaxPointCount + 1))
        // 밀집 풀이(사슬이 아니거나 UseChainSolver 가 꺼짐)에서는 넣지 않음: 조각 수³ 이라 점이 많으면 멈춘 것처럼 느려짐
        void UpdateLinePoints(double deltaTime)
        {
            bool canInsert = linePoints.Enabled && UseChainSolver && IsChain();
            for (int i = 0; i < spans.Count; i++)
            {
                RigSpan span = spans[i];
                double density = span.LinearDensity;
                if (canInsert == false || (density > 0.0) == false || double.IsInfinity(density) || float.IsFinite(span.TensionPeak) == false)
                {
                    ClearPoints(span);
                    continue;
                }

                double spacing = GetPointSpacing(span.RestLength);
                if (span.HasPoints)
                    KeepPoints(span, spacing, deltaTime);
                else
                    InsertPoints(span, spacing, GetWindLimit(span, deltaTime));
            }
        }

        // 목표 간격 (m): 간격 하한과, 점 수 상한으로 나눈 줄 길이 중 큰 쪽
        double GetPointSpacing(double length)
        {
            double spacing = length / (linePoints.MaxPointCount + 1.0);
            return double.IsFinite(spacing) ? math.max(linePoints.MinSpacing, spacing) : linePoints.MinSpacing;
        }

        // 릴 합침 기준 길이 (m): 조각 하한 + 이번 스텝에 감길 길이의 2배 (릴이 감는 구간만, 아니면 조각 하한)
        double GetWindLimit(RigSpan span, double deltaTime)
        {
            double wind = reel != null && reel.Span == span && reel.Mode != ReelMode.FreeSpool ? reel.RetrieveSpeed * deltaTime : 0.0;
            return RigSpan.MinLength + (double.IsFinite(wind) ? math.max(0.0, wind) : 0.0) * 2.0;
        }

        // 이 구간에 줄 점을 둘 수 있는지 (UpdateLinePoints 가 넣는 조건과 같음)
        bool CanKeepPoints(RigSpan span)
        {
            double density = span.LinearDensity;
            return linePoints.Enabled && UseChainSolver && IsChain() && density > 0.0 && double.IsInfinity(density) == false;
        }

        // 구간 i 의 아래 노드가 구간 i + 1 의 위 노드인지 (줄 순서로 이어진 채비)
        bool IsChain()
        {
            for (int i = 0; i + 1 < spans.Count; i++)
            {
                if (spans[i].Lower != spans[i + 1].Upper)
                    return false;
            }
            return true;
        }

        // 점이 있는 구간을 목표 간격 h 에 맞춤
        // 1. 릴 합침: 팁 쪽 조각이 0.5h 나 이번 스텝 감기 길이의 2배 + 하한보다 짧으면 첫 점을 합침 (조각이 하한에 닿아 감기가 멈추지 않게)
        // 2. 합침: 양쪽 조각 합이 h 보다 짧은 점 중 합이 가장 짧은 점 하나를 뺌 (줄을 풀어 h 가 커지면 성기게)
        // 3. 나눔: 2h 보다 긴 조각 중 가장 긴 조각 하나를 반으로 나눔. 점 수가 상한이면 합이 가장 짧은 점을 먼저 뺌 (줄을 풀어 팁 쪽 조각만 길어질 때)
        // 합침 기준(< h)과 나눔 기준(> 2h)이 겹치지 않아 나누고 합치기를 되풀이하지 않음
        void KeepPoints(RigSpan span, double spacing, double deltaTime)
        {
            double windLimit = GetWindLimit(span, deltaTime);
            while (span.points.Count > 0)
            {
                double first = span.pieces[0].RestLength;
                if (first >= spacing * 0.5 && first >= windLimit)
                    break;
                span.MergePoint(0);
            }
            if (span.HasPoints == false)
                return;

            int merge = FindShortestPair(span, spacing);
            if (merge >= 0)
            {
                span.MergePoint(merge);
                if (span.HasPoints == false)
                    return;
            }

            int split = FindLongestPiece(span, spacing * 2.0, windLimit);
            if (split < 0)
                return;

            // 점 수가 상한이면 합이 가장 짧은 두 조각을 먼저 합쳐 자리를 만듦
            // (상한에서는 목표 간격 ≈ 줄 길이 / 조각 수 라 가장 짧은 합은 보통 2h 이하. 조각이 한쪽에 몰려 있으면 합친 조각이 다시 나뉠 수 있지만,
            //  나눌 때마다 가장 긴 조각이 반이 되므로 몇 스텝 안에 모든 조각이 2h 이하로 고르게 됨)
            if (span.points.Count >= linePoints.MaxPointCount)
            {
                if (merge >= 0)
                    return;     // 이번 스텝에 이미 합침: 다음 스텝에 나눔
                span.MergePoint(FindShortestPair(span, double.PositiveInfinity));
                if (span.HasPoints == false)
                    return;
                split = FindLongestPiece(span, spacing * 2.0, windLimit);
                if (split < 0)
                    return;
            }
            SplitPiece(span, split);
        }

        // 양쪽 조각 합이 limit 보다 짧은 점 중 합이 가장 짧은 점 번호 (없으면 −1)
        static int FindShortestPair(RigSpan span, double limit)
        {
            int index = -1;
            for (int k = 0; k < span.points.Count; k++)
            {
                double pair = span.pieces[k].RestLength + span.pieces[k + 1].RestLength;
                if (pair < limit)
                {
                    limit = pair;
                    index = k;
                }
            }
            return index;
        }

        // limit 보다 긴 조각 중 가장 긴 조각 번호 (없으면 −1). 팁 쪽 조각은 나눈 반쪽이 릴 합침 기준(windLimit)보다 길 때만
        static int FindLongestPiece(RigSpan span, double limit, double windLimit)
        {
            int index = -1;
            for (int k = 0; k < span.pieces.Count; k++)
            {
                double length = span.pieces[k].RestLength;
                if (length > limit && (k > 0 || length * 0.5 >= windLimit))
                {
                    limit = length;
                    index = k;
                }
            }
            return index;
        }

        // 조각 k 가운데(구간 포물선 위)에 점을 하나 넣어 반으로 나눔
        void SplitPiece(RigSpan span, int k)
        {
            RigSpan piece = span.pieces[k];
            float length = piece.RestLength;
            if (length < RigSpan.MinLength * 2f)
                return;

            PlaceOnSag(piece.Upper, piece.Lower, length, span, 1);
            RigNode point = RigNode.CreateLinePoint(placedPoints[0], math.lerp(piece.Upper.velocity, piece.Lower.UpperLineVelocity, 0.5));
            RigSpan lowerPiece = span.CreatePiece(point, piece.Lower, length * 0.5f);
            lowerPiece.lastTension = piece.lastTension;
            lowerPiece.isSlid = piece.isSlid;
            piece.Lower = point;
            piece.SetRestLength(length * 0.5f);
            span.points.Insert(k, point);
            span.pieces.Insert(k + 1, lowerPiece);
        }

        // 점이 없는 구간: 간격이 목표 간격 이상이 되는 가장 많은 점(MinPointCount 이상, 상한 MaxPointCount)을 같은 줄 길이로 넣음
        // 점은 두 끝 사이 포물선(화면 줄 곡선과 같은 처짐) 위에 줄 길이로 고르게, 속도는 두 끝 속도를 비율로 섞음
        // 조각 길이가 릴 합침 기준(windLimit)보다 짧으면 넣지 않음 (빨리 감는 짧은 구간에서 넣자마자 합쳐 빠지고 다시 넣기를 되풀이하지 않게)
        void InsertPoints(RigSpan span, double spacing, double windLimit)
        {
            float length = span.RestLength;
            double count = System.Math.Floor(length / spacing) - 1.0;
            if (double.IsFinite(count) == false || count < LinePointSettings.MinPointCount)
                return;

            int pointCount = (int)math.min(count, linePoints.MaxPointCount);
            float pieceLength = length / (pointCount + 1);
            if (pieceLength < RigSpan.MinLength || pieceLength < windLimit)
                return;

            RigNode upper = span.Upper;
            RigNode lower = span.Lower;
            PlaceOnSag(upper, lower, length, span, pointCount);

            RigNode pieceUpper = upper;
            for (int k = 0; k < pointCount; k++)
            {
                double ratio = (k + 1.0) / (pointCount + 1.0);
                RigNode point = RigNode.CreateLinePoint(placedPoints[k], math.lerp(upper.velocity, lower.UpperLineVelocity, ratio));
                span.points.Add(point);
                span.pieces.Add(span.CreatePiece(pieceUpper, point, pieceLength));
                pieceUpper = point;
            }
            span.pieces.Add(span.CreatePiece(pieceUpper, lower, pieceLength));
        }

        // 두 노드 사이 포물선 위에 줄 길이로 고르게 count 개 점을 placedPoints[0 ~ count − 1] 에 놓음 (sagPoints · sagLengths 는 길이를 재는 버퍼)
        // 처진 깊이 = 거리 × √(3ε/8), ε = 줄 길이 / 거리 − 1, 처지는 방향 = 구간 하중의 옆 성분 (없으면 아래)
        void PlaceOnSag(RigNode upper, RigNode lower, double length, RigSpan span, int count)
        {
            double3 start = upper.position;
            double3 end = lower.UpperLinePoint;
            double3 offset = end - start;
            double distance = math.length(offset);

            double3 sag = double3.zero;
            if (distance > MinPointDistance && length > distance)
            {
                double3 axis = offset / distance;
                double3 direction = span.hasLoad ? span.load : new double3(0.0, -1.0, 0.0);
                direction -= axis * math.dot(direction, axis);
                double size = math.length(direction);
                if ((size > MinPointDistance) == false || double.IsFinite(size) == false)
                {
                    direction = new double3(0.0, -1.0, 0.0) - axis * -axis.y;
                    size = math.length(direction);
                }
                if (size > MinPointDistance && double.IsFinite(size))
                    sag = direction / size * (distance * System.Math.Sqrt(3.0 * (length / distance - 1.0) / 8.0));
            }

            // 포물선 길이를 재서 같은 길이 간격으로 놓음
            sagLengths[0] = 0.0;
            for (int i = 0; i <= SagSampleCount; i++)
            {
                double t = (double)i / SagSampleCount;
                sagPoints[i] = math.lerp(start, end, t) + sag * (4.0 * t * (1.0 - t));
                if (i > 0)
                    sagLengths[i] = sagLengths[i - 1] + math.distance(sagPoints[i - 1], sagPoints[i]);
            }

            double total = sagLengths[SagSampleCount];
            int index = 0;
            for (int k = 0; k < count; k++)
            {
                double ratio = (k + 1.0) / (count + 1.0);
                double3 position = math.lerp(start, end, ratio);
                if (total > MinPointDistance)
                {
                    double target = total * ratio;
                    while (index < SagSampleCount - 1 && sagLengths[index + 1] < target)
                        index++;
                    double piece = sagLengths[index + 1] - sagLengths[index];
                    double fraction = piece > 0.0 ? math.saturate((target - sagLengths[index]) / piece) : 0.0;
                    double t = (index + fraction) / SagSampleCount;
                    position = math.lerp(start, end, t) + sag * (4.0 * t * (1.0 - t));
                }

                placedPoints[k] = position;
            }
        }
    }
}
