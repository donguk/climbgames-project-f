using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 이웃한 두 노드 사이의 줄: 두 노드 거리가 줄 길이보다 길 때만 당김
    public class RigSpan
    {
        public const float MinLength = 0.02f;   // 줄 길이 하한 (m)

        private RigNode upper;                  // 위쪽(팁 쪽) 노드
        private RigNode lower;                  // 아래쪽(바늘 쪽) 노드
        private float restLength;               // 줄 길이 (m)
        private float stiffness;                // 줄 강성 (N, 줄을 1 배 늘리는 힘), 0 이하면 늘어나지 않는 줄
        private float damping;                  // 축 방향 감쇠 (N·s, 늘어나는 속도 비율 1/s 당 힘)
        private float lineDiameter;             // 줄 굵기 (m), 0 이면 줄 자체의 무게·저항·부력 없음
        private float lineDensity;              // 줄 재질 밀도 (kg/m³)
        private float tension;                  // 지난 스텝 장력 평균 (N)
        private float tensionPeak;              // 지난 스텝 장력 최대 (N)

        internal double lambda;                 // 이번 서브스텝에 쌓인 제약 충격량 (당길 때 음수)
        internal double lastTension;            // 지난 서브스텝의 길이 제약 장력 (N): 빠른 노드 감쇠가 씀
        internal bool isSlid;                   // 지난 줄 풀이 뒤 줄이 구멍을 지나 줄 길이가 바뀜 (RigSlider): 거리 변화가 늘어남이 아니므로 다음 풀이에서 감쇠하지 않음
        // 줄 하중 (LineLoadForce 가 서브스텝마다 정함)
        internal double wetRatio;               // 물에 닿은 줄 길이 비율 (0 ~ 1)
        internal double sagTension;             // 늘어진 줄이 제 무게·저항으로 양 끝을 당기는 힘 (N)
        internal double3 load;                  // 줄 1m 에 걸리는 하중 (N/m, 시간에 걸쳐 따라가는 값)
        internal bool hasLoad;
        // 장력 상한 (릴이 서브스텝마다 정함): 길이 제약 장력이 이 값(N)을 넘지 않고, 넘으려던 만큼 구간이 늘어난 채 남음
        internal double tensionLimit = double.PositiveInfinity;
        internal bool isLimited;                // 마지막 풀이에서 장력이 상한에 걸렸는지
        private double tensionSum;
        private double tensionMax;

        // 줄 점 (RigSimulation.UpdateLinePoints 가 넣고 뺌): 점이 있으면 이 구간은 풀지 않고 조각들(pieces)을 풂
        // pieces[0].Upper == upper, pieces[k].Lower == points[k] == pieces[k + 1].Upper, 마지막 조각의 Lower == lower
        internal readonly List<RigNode> points = new List<RigNode>();
        internal readonly List<RigSpan> pieces = new List<RigSpan>();

        public RigNode Upper { get => upper; internal set => upper = value; }
        public RigNode Lower { get => lower; internal set => lower = value; }
        // 줄 길이 (m): 줄 점이 있으면 조각 줄 길이의 합
        public float RestLength => pieces.Count > 0 ? GetPieceLength() : restLength;
        // 구간 안의 줄 점 (팁 쪽부터)
        public IReadOnlyList<RigNode> Points => points;
        public bool HasPoints => pieces.Count > 0;
        // 실제로 푸는 팁 쪽 조각 (점이 없으면 이 구간)
        internal RigSpan Head => pieces.Count > 0 ? pieces[0] : this;
        public float Stiffness => stiffness;
        public float Damping => damping;
        public float LineDiameter => lineDiameter;
        public float LineDensity => lineDensity;
        // 줄 1m 의 질량 (kg/m)
        public float LinearDensity => lineDensity * Mathf.PI * lineDiameter * lineDiameter * 0.25f;
        // 이 구간 줄의 질량 (kg)
        public float LineMass => LinearDensity * RestLength;
        // 지난 스텝 장력 평균 (N): 길이 제약 장력 + 늘어진 줄의 당김
        public float Tension => tension;
        public float TensionPeak => tensionPeak;
        // 물에 닿은 줄 길이 비율 (0 ~ 1)
        public float WetRatio => (float)wetRatio;
        // 늘어진 줄이 양 끝을 당기는 힘 (N, 마지막 서브스텝)
        public float SagTension => (float)sagTension;
        // 줄 1m 에 걸리는 하중 (N/m, 무게·부력·저항. 시간에 걸쳐 따라가는 값. 아직 계산 전이면 zero)
        public Vector3 Load => hasLoad ? RigMath.ToVector(load) : Vector3.zero;
        // 줄이 1N 에 늘어나는 길이 (m/N)
        public float Compliance => stiffness > 0f ? RestLength / stiffness : 0f;
        // 이 구간의 아래 끝 위치: 아래 노드, 줄이 몸통을 지나는 찌면 위 구멍
        public Vector3 LowerPosition => RigMath.ToVector(lower.UpperLinePoint);
        // 구간 두 끝의 거리 (m)
        public float Distance => (float)math.distance(upper.position, lower.UpperLinePoint);
        // 줄 길이보다 늘어난 길이 (m, 늘어져 있으면 음수). 줄 점이 있으면 점을 잇는 꺾은선 길이 − 줄 길이
        public float Stretch => pieces.Count > 0 ? GetPieceStretch() : (float)(math.distance(upper.position, lower.UpperLinePoint) - restLength);
        public bool IsTaut => Stretch >= 0f;
        // 길이 제약 장력의 상한 (N, 없으면 무한대)
        public float TensionLimit => (float)tensionLimit;
        // 마지막 풀이에서 장력이 상한에 걸렸는지
        public bool IsAtLimit => isLimited;

        internal RigSpan(RigNode upper, RigNode lower, float restLength, float stiffness, float damping)
        {
            this.upper = upper;
            this.lower = lower;
            this.restLength = MinLength;
            SetRestLength(restLength);
            SetLine(stiffness, damping);
        }

        // 줄 길이 (m): 유한한 값만 받고 하한 아래로 내려가지 않음
        // 줄 점이 있으면 바뀐 만큼을 팁 쪽 조각에서 늘이거나 줄임 (릴·대기 자세는 팁 쪽 줄을 바꿈). 그 조각이 하한보다 짧아지면 첫 점을 합치며 줄임.
        // 점이 합쳐져도 RigSimulation 의 Bodies · Segments 는 다음 Step 시작에 다시 만들어짐 (그 사이에는 합친 점이 남아 보임)
        public void SetRestLength(float value)
        {
            if (pieces.Count > 0 && float.IsFinite(value))
            {
                ChangeEnd(Mathf.Max(MinLength, value) - GetPieceLength(), true);
                return;
            }

            restLength = Mathf.Max(MinLength, MathUtility.OrDefault(value, restLength));
        }

        // 한쪽 끝 조각(atHead 면 팁 쪽, 아니면 바늘 쪽)의 줄 길이를 delta(m) 만큼 바꿈 (줄 점이 없으면 이 구간 줄 길이)
        // 줄일 때 그 조각이 하한보다 짧아지면 끝 점을 합쳐(옆 조각을 흡수) 줄임: 노드가 점을 지나가지 않고, 한꺼번에 지우지 않고 하나씩 합침
        // 많이 줄여 점이 다 합쳐지면 조각 없는 구간으로 돌아감. 하한 아래로는 줄지 않음.
        internal void ChangeEnd(float delta, bool atHead)
        {
            if (float.IsFinite(delta) == false || delta == 0f)
                return;

            while (points.Count > 0)
            {
                RigSpan piece = atHead ? pieces[0] : pieces[pieces.Count - 1];
                float length = piece.restLength + delta;
                if (length >= MinLength)
                {
                    piece.SetRestLength(length);
                    return;
                }
                MergePoint(atHead ? 0 : points.Count - 1);
            }

            float next = restLength + delta;
            if (float.IsFinite(next))
                restLength = Mathf.Max(MinLength, next);
        }

        // 점 k 를 빼고 양쪽 조각(k, k + 1)을 조각 k 하나로 (줄 길이 합은 그대로, 조각 k 의 장력 상한 · 하중은 그대로, 지난 장력은 큰 쪽)
        // 점이 다 빠지면 구간 하나로 돌아감. 노드 목록(Bodies)은 RigSimulation 이 다시 만듦
        internal void MergePoint(int k)
        {
            if (pieces.Count < 2 || k < 0 || k >= points.Count)
            {
                ClearPoints();
                return;
            }

            RigSpan piece = pieces[k];
            RigSpan next = pieces[k + 1];
            float length = piece.restLength + next.restLength;
            piece.lower = next.lower;
            piece.SetRestLength(length);
            piece.lastTension = math.max(piece.lastTension, next.lastTension);
            piece.isSlid |= next.isSlid;
            pieces.RemoveAt(k + 1);
            points.RemoveAt(k);
            if (points.Count == 0)
                ClearPoints();
        }

        // 바로 아래 구간 below 를 이 구간 뒤에 이음: 둘 사이 노드 자리에 줄 점 point 를 두고 [이 구간 조각, point, below 조각] 을 이 구간의 조각으로
        // (점이 없던 쪽은 그 구간을 조각 하나로). 줄 모양이 그대로 남음. below 는 쓰지 않게 됨
        internal void Join(RigSpan below, RigNode point)
        {
            if (pieces.Count == 0)
            {
                RigSpan piece = CreatePiece(upper, point, restLength);
                piece.lambda = lambda;
                piece.tensionLimit = tensionLimit;
                pieces.Add(piece);
            }
            else
                pieces[pieces.Count - 1].lower = point;
            points.Add(point);

            if (below.pieces.Count == 0)
            {
                RigSpan piece = below.CreatePiece(point, below.lower, below.restLength);
                piece.lambda = below.lambda;
                pieces.Add(piece);
            }
            else
            {
                below.pieces[0].upper = point;
                pieces.AddRange(below.pieces);
                points.AddRange(below.points);
            }

            lower = below.lower;
            below.pieces.Clear();
            below.points.Clear();
        }

        // 줄 점이 있는 구간을 팁에서 줄 길이 upperLength(m) 자리에서 둘로 나눔: 그 자리에 node 를 두고, 아래쪽 줄을 새 구간으로 돌려줌
        // node 는 그 자리가 들어가는 조각 위 같은 비율 위치 · 속도로 놓임. 나뉜 조각이 하한보다 짧지 않게 자리를 조각 안으로 당김.
        // 한쪽에 점이 남지 않으면 그쪽은 조각 없는 구간이 됨. 나눌 수 없으면(조각이 하한의 2배보다 짧음) null
        internal RigSpan Split(RigNode node, float upperLength)
        {
            int k = 0;
            float start = 0f;
            while (k < pieces.Count - 1 && start + pieces[k].restLength <= upperLength)
            {
                start += pieces[k].restLength;
                k++;
            }

            RigSpan piece = pieces[k];
            float length = piece.restLength;
            if (length < MinLength * 2f)
                return null;

            float local = Mathf.Clamp(upperLength - start, MinLength, length - MinLength);
            double ratio = local / length;
            node.position = math.lerp(piece.upper.position, piece.lower.UpperLinePoint, ratio);
            node.velocity = math.lerp(piece.upper.velocity, piece.lower.UpperLineVelocity, ratio);

            var below = new RigSpan(node, lower, MinLength, stiffness, damping);
            below.lineDiameter = lineDiameter;
            below.lineDensity = lineDensity;
            below.lastTension = lastTension;
            below.wetRatio = wetRatio;
            below.load = load;
            below.hasLoad = hasLoad;

            RigSpan lowerPiece = CreatePiece(node, piece.lower, length - local);
            lowerPiece.lastTension = piece.lastTension;
            lowerPiece.lambda = piece.lambda;
            lowerPiece.isSlid = piece.isSlid;
            below.pieces.Add(lowerPiece);
            for (int i = k + 1; i < pieces.Count; i++)
                below.pieces.Add(pieces[i]);
            for (int i = k; i < points.Count; i++)
                below.points.Add(points[i]);

            piece.lower = node;
            piece.SetRestLength(local);
            pieces.RemoveRange(k + 1, pieces.Count - k - 1);
            points.RemoveRange(k, points.Count - k);
            lower = node;

            // 점이 남지 않은 쪽은 조각 하나뿐: 조각 없는 구간으로
            if (points.Count == 0)
                ClearPoints();
            if (below.points.Count == 0)
                below.ClearPoints();
            return below;
        }

        float GetPieceLength()
        {
            float sum = 0f;
            for (int i = 0; i < pieces.Count; i++)
                sum += pieces[i].restLength;
            return sum;
        }

        float GetPieceStretch()
        {
            float sum = 0f;
            for (int i = 0; i < pieces.Count; i++)
                sum += pieces[i].Stretch;
            return sum;
        }

        // 조각을 이 구간 값으로 만듦 (줄 값과 장력 · 하중 상태를 이어받음)
        internal RigSpan CreatePiece(RigNode pieceUpper, RigNode pieceLower, float length)
        {
            var piece = new RigSpan(pieceUpper, pieceLower, length, stiffness, damping);
            piece.lineDiameter = lineDiameter;
            piece.lineDensity = lineDensity;
            piece.lastTension = lastTension;
            piece.isSlid = isSlid;
            piece.wetRatio = wetRatio;
            piece.load = load;
            piece.hasLoad = hasLoad;
            // 장력 상한은 넣지 않음: 릴이 서브스텝마다 팁 쪽 조각에만 검 (다른 조각이 드랙에 걸리면 풀리지 않은 채 늘어남)
            return piece;
        }

        // 줄 점을 모두 뺌 (줄 길이 합은 그대로). 팁 쪽 조각의 장력 상한·하중과 조각 중 가장 큰 장력을 이어받음.
        // 노드 목록(Bodies)은 RigSimulation 이 다시 만듦
        internal void ClearPoints()
        {
            if (pieces.Count == 0)
                return;

            RigSpan head = pieces[0];
            restLength = Mathf.Max(MinLength, GetPieceLength());
            tensionLimit = head.tensionLimit;
            load = head.load;
            hasLoad = head.hasLoad;
            isSlid = false;
            double last = 0.0;
            double wet = 0.0;
            for (int i = 0; i < pieces.Count; i++)
            {
                last = math.max(last, pieces[i].lastTension);
                isSlid |= pieces[i].isSlid;
                wet += pieces[i].wetRatio * pieces[i].restLength;
            }
            lastTension = last;
            wetRatio = restLength > 0f ? wet / restLength : 0.0;
            lambda = 0.0;
            pieces.Clear();
            points.Clear();
        }

        // 스텝 끝: 조각 값을 이 구간 값으로 모음 (장력은 조각 중 가장 큰 값, 젖은 비율은 길이 가중 평균, 상한 걸림은 팁 쪽 조각)
        void GatherPieces()
        {
            float mean = 0f;
            float peak = 0f;
            double sag = 0.0;
            double wet = 0.0;
            double length = 0.0;
            for (int i = 0; i < pieces.Count; i++)
            {
                RigSpan piece = pieces[i];
                mean = Mathf.Max(mean, piece.tension);
                peak = Mathf.Max(peak, piece.tensionPeak);
                sag = math.max(sag, piece.sagTension);
                wet += piece.wetRatio * piece.restLength;
                length += piece.restLength;
            }

            tension = mean;
            tensionPeak = peak;
            sagTension = sag;
            wetRatio = length > 0.0 ? wet / length : 0.0;
            load = pieces[0].load;
            hasLoad = pieces[0].hasLoad;
            isLimited = pieces[0].isLimited;
            tensionLimit = pieces[0].tensionLimit;
        }

        // 줄 강성 (N), 축 방향 감쇠 (N·s)
        public void SetLine(float stiffness, float damping)
        {
            this.stiffness = MathUtility.NonNegative(stiffness);
            this.damping = MathUtility.NonNegative(damping);
            for (int i = 0; i < pieces.Count; i++)
                pieces[i].SetLine(stiffness, damping);
        }

        // 줄 굵기 (m), 재질 밀도 (kg/m³): 줄 자체의 질량·저항·부력에 씀. 굵기가 0 이면 없는 것으로 봄.
        public void SetLineBody(float diameter, float density)
        {
            lineDiameter = MathUtility.NonNegative(diameter);
            lineDensity = MathUtility.NonNegative(density);
            for (int i = 0; i < pieces.Count; i++)
                pieces[i].SetLineBody(diameter, density);
        }

        internal void BeginStep()
        {
            tensionSum = 0.0;
            tensionMax = 0.0;
        }

        // 서브스텝 끝: 이번 서브스텝의 길이 제약 장력 = -lambda / dt², 여기에 늘어진 줄의 당김을 더해 내보냄
        internal void AccumulateTension(double deltaTime)
        {
            double value = -lambda / (deltaTime * deltaTime);
            if (double.IsNaN(value) || double.IsInfinity(value) || value < 0.0)
                value = 0.0;

            lastTension = value;

            double sag = sagTension > 0.0 && double.IsInfinity(sagTension) == false ? sagTension : 0.0;
            tensionSum += value + sag;
            tensionMax = math.max(tensionMax, value + sag);
        }

        internal void EndStep(int subStepCount)
        {
            tension = (float)(tensionSum / math.max(1, subStepCount));
            tensionPeak = (float)tensionMax;
        }

        // 스텝 끝 (바깥에 보이는 구간): 줄 점이 있으면 조각 값을 모음
        internal void EndOuterStep()
        {
            if (pieces.Count > 0)
                GatherPieces();
        }

        internal RigSpan Clone(RigNode upper, RigNode lower)
        {
            var clone = new RigSpan(upper, lower, restLength, stiffness, damping);
            clone.lineDiameter = lineDiameter;
            clone.lineDensity = lineDensity;
            clone.tension = tension;
            clone.tensionPeak = tensionPeak;
            clone.lambda = lambda;
            clone.lastTension = lastTension;
            clone.isSlid = isSlid;
            clone.wetRatio = wetRatio;
            clone.sagTension = sagTension;
            clone.load = load;
            clone.hasLoad = hasLoad;
            clone.tensionLimit = tensionLimit;
            clone.isLimited = isLimited;
            clone.tensionSum = tensionSum;
            clone.tensionMax = tensionMax;
            return clone;
        }
    }
}
