using System.Collections.Generic;
using Unity.Mathematics;

namespace ClimbGames.ProjectF
{
    // 미끄러지는 노드 (구멍찌 · 수중찌): 줄이 노드의 구멍을 지나 미끄러짐. RigSimulation.Step 이 서브스텝마다 제약 풀이 · 릴 풀림 뒤에 부름
    // - 노드 양쪽 조각의 장력 T위 · T아래 (늘어남 장력 k·(d/L − 1) + 늘어진 줄의 당김)를 봄
    // - 마찰 한도 (캡스턴 식): 센 쪽 ≤ e^{μθ} × 약한 쪽. θ 는 노드에서 줄이 꺾인 각이라 곧은 줄은 마찰이 없음
    // - 한도를 넘으면 센 쪽 = e^{μθ} × 약한 쪽 이 되도록 양쪽 줄 길이를 옮김 (ShiftLength). 옮길 양은 이분법으로 찾음
    //   노드 위치는 바꾸지 않음 (ReelModel.Release 와 같은 방식): 그 뒤 움직임은 다음 서브스텝의 힘 · 제약이 만듦
    // - 서브스텝마다 노드 전체를 SweepCount 번 맞춤: 이웃한 노드는 사이 줄을 같이 써서, 한 번만 풀면 남은 장력 차가 아래 노드를 끌어올림
    //   (1번: 찌가 내려올 때 수중찌가 9 ~ 25cm 마중 올라옴. 2번: 수중찌가 수면 바로 아래일 때 찌가 2 ~ 9cm 폭으로 계속 까딱임)
    // - 당기는 쪽 조각이 늘어나 있을 때만, 그 조각이 늘어지기 직전까지 옮김
    //   (늘어진 줄의 당김만으로는 미끄러지지 않음: 물에 누운 줄이 제 무게로 조금씩 흘러 들어가지 않게)
    // - 줄이 몸통을 지나는 찌: 위 조각은 위 구멍에서 끝나고, θ 는 두 구멍에서 꺾인 각의 합. 표시(찌멈춤)는 위 구멍에서 걸림
    // - 멈춤: 이웃 노드 (구간 하한, 찌는 수중찌 위 · 수중찌는 도래 위에 앉음), 노드 위 가장 가까운 줄 표시 (바늘에서 노드까지 줄 길이 ≤ 표시 거리),
    //   노드 아래 가장 가까운 줄 표시 (줄 길이 ≥ 표시 거리). 아래 표시는 노드와 아래 고정 노드 사이에 있는 것만 봄
    // - 표시를 노드보다 바늘 쪽으로 옮기면(수심을 얕게) 표시가 노드를 바늘 쪽으로 밂 (MaxMarkPushSpeed 까지). 아래 노드도 미끄러지면 함께 밀림
    //   매듭은 구멍을 지나지 못하므로 노드는 자기 위 · 아래에 있던 표시를 기억함 (RigNode.stopMark · lowMark). 아래 표시를 노드보다 로드 쪽으로 옮기면 같은 속도로 노드를 밀어 올림
    // - 이웃한 미끄러지는 노드가 같은 쪽으로 움직이면 묶어서 한 번 더 풂 (SlideRun): 하나씩만 옮기면 둘 사이 짧고 뻣뻣한 줄이
    //   움직인 양을 대부분 되돌려 속도가 붙지 않음 (찌가 앉은 수중찌가 팽팽한 줄에서 초당 0.7mm 로 기어감)
    // - 위치 고정 노드도 미끄러질 수 있음 (고정된 고리 = 도르래)
    // - 줄 점: 옆 조각이 하한에 닿고도 당김이 남으면 그 끝 점을 합쳐 줄이 노드를 지나감 (줄이 실제로 노드까지 끌려왔을 때만 생김). 맞출 때마다 점 하나, 서브스텝마다 SweepCount 개까지
    internal static class RigSlider
    {
        private const int SweepCount = 3;           // 서브스텝마다 노드 전체를 맞추는 횟수
        private const int SearchCount = 24;         // 이분법 반복 (범위의 약 1/1600 만까지)
        private const double MergeMargin = 1e-5;    // 옆 조각을 하한보다 이만큼(m) 더 줄여 끝 점을 합침
        private const double MinDirection = 1e-6;   // 이보다 짧은 조각은 방향이 없는 것으로 봄 (m): 꺾인 각 0
        private const double MarkTolerance = 1e-3;  // 노드가 표시보다 이만큼(m) 안쪽으로 넘어와 있어도 그 표시를 위 멈춤으로 봄
        private const double MaxMarkPushSpeed = 2.0;    // 옮겨진 표시가 노드를 미는 최대 속도 (m/s, FishingRig 의 장비 미끄러짐 속도 기본값과 같음): 한 번에 밀면 아래 줄이 크게 늘어나 튐

        // 노드 양쪽 조각 값 (옮길 양 s: 양수면 위 조각이 길어지고 아래 조각이 짧아짐 = 노드가 줄을 따라 바늘 쪽으로)
        private struct Pair
        {
            public double upperStiffness;
            public double upperDistance;
            public double upperLength;
            public double upperSag;
            public double lowerStiffness;
            public double lowerDistance;
            public double lowerLength;
            public double lowerSag;
            public double ratio;                    // 마찰 한도 e^{μθ}

            public double Upper(double shift) => Tension(upperStiffness, upperDistance, upperLength + shift) + upperSag;
            public double Lower(double shift) => Tension(lowerStiffness, lowerDistance, lowerLength - shift) + lowerSag;

            // 당기는 쪽이 한도를 넘은 정도 (> 0 이면 더 미끄러짐). down: 아래가 당김
            public double Excess(double shift, bool down) => down ? Lower(shift) - ratio * Upper(shift) : Upper(shift) - ratio * Lower(shift);
        }

        // 이번 서브스텝에 같은 쪽으로 움직인 이웃 노드 묶음
        private struct Run
        {
            public int bottom;                      // 가장 바늘 쪽 노드의 아래 구간 번호 (0 이면 묶음 없음)
            public bool isTowardHook;               // 바늘 쪽으로 움직임
            public double ratio;                    // 마찰 한도: 노드 한도의 곱
            public double room;                     // 위 멈춤까지 남은 양 (0 이하, 가장 빡빡한 노드, 멈춤이 없으면 −무한대)
            public double lowRoom;                  // 아래 표시까지 남은 양 (0 이상, 가장 빡빡한 노드, 표시가 없으면 무한대)
        }

        // 스텝 시작: 미끄러진 길이를 비움
        internal static void BeginStep(IReadOnlyList<RigNode> nodes)
        {
            for (int i = 0; i < nodes.Count; i++)
                nodes[i].slidLength = 0.0;
        }

        // 미끄러지는 노드가 있는지
        internal static bool HasSliding(IReadOnlyList<RigNode> nodes)
        {
            for (int i = 0; i < nodes.Count; i++)
            {
                if (nodes[i].IsSliding)
                    return true;
            }
            return false;
        }

        // spans 는 줄 순서로 이어진 구간 (구간 i 의 아래 노드 = 구간 i + 1 의 위 노드). 바늘 쪽 노드부터
        // 줄 풀이 뒤에 부름. 장력은 방금 풀린 속도로 한 서브스텝 내다본 위치(2·위치 − 시작 위치)에서 봄
        // - 지금 위치만 보면 정지 장력 차만큼만 줄을 내줘 노드가 속도를 얻지 못함 (뻣뻣한 줄에 붙잡혀 기어감)
        // - 힘까지 넣은 예측 위치(풀이 전)는 짧은 조각에서 중력 이동(g·dt²)만으로 장력이 크게 바뀌어, 받쳐진 노드 옆에서 정지 장력 차를 가림
        internal static void Solve(RigSimulation simulation, IReadOnlyList<RigSpan> spans, IReadOnlyList<RigLineMark> marks, double deltaTime)
        {
            for (int sweep = 0; sweep < SweepCount; sweep++)
                Sweep(simulation, spans, marks, deltaTime, sweep == 0);
        }

        // 노드 전체를 한 번 맞춤. canPush: 옮겨진 표시가 노드를 밂 (서브스텝마다 한 번만 밀어 속도 상한을 지킴)
        static void Sweep(RigSimulation simulation, IReadOnlyList<RigSpan> spans, IReadOnlyList<RigLineMark> marks, double deltaTime, bool canPush)
        {
            double lengthBelow = 0.0;   // 구간 i 의 위 노드에서 줄 끝까지 줄 길이 (m)
            double fixedBelow = 0.0;    // 바로 아래 고정 노드(없으면 줄 끝)에서 줄 끝까지 줄 길이 (m)
            Run run = default;
            for (int i = spans.Count - 1; i >= 1; i--)
            {
                RigSpan lower = spans[i];
                RigSpan upper = spans[i - 1];
                lengthBelow += lower.RestLength + lower.Lower.holeLength;    // 아래 노드가 구멍찌면 몸통 안 줄까지

                RigNode node = lower.Upper;
                if (upper.Lower != node || node.IsSliding == false)
                {
                    fixedBelow = lengthBelow;
                    run = default;
                    continue;
                }

                node.stopMark = FindMark(marks, node.stopMark, node.lowMark, lengthBelow, fixedBelow);
                node.lowMark = FindLowMark(marks, node.lowMark, node.stopMark, lengthBelow, fixedBelow);
                double mark = node.stopMark != null ? node.stopMark.Distance - node.holeLength : double.PositiveInfinity;
                if (lengthBelow > mark + MarkTolerance)
                {
                    if (canPush)
                        lengthBelow -= Push(simulation, spans, i, lengthBelow, math.min(lengthBelow - mark, MaxMarkPushSpeed * deltaTime));
                    run = default;
                    continue;
                }

                double low = LowDistance(node);
                if (lengthBelow < low - MarkTolerance)
                {
                    // 아래 표시가 노드보다 로드 쪽으로 옮겨짐: 위 멈춤까지만 밀어 올림
                    if (canPush)
                        lengthBelow -= Shift(simulation, node, upper, lower, -math.clamp(math.min(low, mark) - lengthBelow, 0.0, MaxMarkPushSpeed * deltaTime));
                    run = default;
                    continue;
                }

                double moved = Slide(simulation, node, upper, lower, lengthBelow, mark, low, out double ratio);
                lengthBelow -= moved;
                if (moved == 0.0)
                {
                    run = default;
                    continue;
                }

                // 바로 아래 노드와 같은 쪽으로 움직였으면 묶어서 한 번 더
                bool isJoined = run.bottom > 0 && run.isTowardHook == moved > 0.0;
                if (isJoined == false)
                    run = new Run { bottom = i, isTowardHook = moved > 0.0, ratio = 1.0, room = double.NegativeInfinity, lowRoom = double.PositiveInfinity };
                run.ratio *= ratio;
                run.room = math.max(run.room, math.min(0.0, lengthBelow - mark));
                run.lowRoom = math.min(run.lowRoom, math.max(0.0, lengthBelow - low));
                if (isJoined)
                {
                    double shift = SlideRun(simulation, spans, i, run);
                    lengthBelow -= shift;
                    run.room = math.min(0.0, run.room - shift);
                    run.lowRoom = math.max(0.0, run.lowRoom - shift);
                }
            }
        }

        // 구간 top 의 위 노드 ~ 구간 run.bottom 의 위 노드를 한 덩어리로 옮기고 옮긴 양을 돌려줌: 묶음 바깥 두 조각의 장력을 묶음 마찰 한도에 맞춤
        // 사이 구간 줄 길이는 그대로. 바깥 조각은 하한까지만 줄여 줄 점을 합치지 않음 (노드별 풀이가 합침)
        static double SlideRun(RigSimulation simulation, IReadOnlyList<RigSpan> spans, int top, Run run)
        {
            RigSpan upper = spans[top - 1];
            RigSpan lower = spans[run.bottom];
            if (TryGetPair(upper, lower, out Pair pair, out _, out _) == false)
                return 0.0;

            pair.ratio = run.ratio;
            double limit = run.isTowardHook
                ? math.min(math.min(pair.upperDistance - pair.upperLength, run.lowRoom), math.min(pair.lowerLength, lower.RestLength) - RigSpan.MinLength)
                : math.max(math.max(pair.lowerLength - pair.lowerDistance, run.room), RigSpan.MinLength - math.min(pair.upperLength, upper.RestLength));
            double shift = Search(pair, run.isTowardHook == false, limit, out _);

            // 나아가는 쪽 노드부터: 사이 구간이 하한이어도 뒤 노드가 갈 자리가 생김
            double moved = 0.0;
            if (run.isTowardHook)
            {
                for (int i = run.bottom; i >= top; i--)
                    moved = Shift(simulation, spans[i].Upper, spans[i - 1], spans[i], shift);
                return moved;
            }

            moved = Shift(simulation, spans[top].Upper, upper, spans[top], shift);
            for (int i = top + 1; i <= run.bottom; i++)
                Shift(simulation, spans[i].Upper, spans[i - 1], spans[i], shift);
            return moved;
        }

        // 구간 index 의 위 노드(바늘에서 lengthBelow m)를 바늘 쪽으로 amount(m, 양수) 만큼 밀고 옮긴 양을 돌려줌. 아래 표시를 넘지 않음
        // 아래 구간에 자리가 모자라고 아래 노드도 미끄러지면 모자란 만큼 그 노드부터 밂 (찌가 앉은 수중찌도 함께). 고정 장비 위에서는 구간 하한에서 멈춤
        static double Push(RigSimulation simulation, IReadOnlyList<RigSpan> spans, int index, double lengthBelow, double amount)
        {
            RigSpan lower = spans[index];
            amount = math.clamp(lengthBelow - LowDistance(lower.Upper), 0.0, amount);
            double need = amount - (lower.RestLength - RigSpan.MinLength);
            if (need > 0.0 && index + 1 < spans.Count && lower.Lower.IsSliding)
                Push(simulation, spans, index + 1, lengthBelow - lower.RestLength - lower.Lower.holeLength, need);
            return Shift(simulation, lower.Upper, spans[index - 1], lower, amount);
        }

        // 노드 하나: 장력 차가 마찰 한도를 넘은 만큼 옮기고 옮긴 양을 돌려줌 (양수면 노드가 바늘 쪽으로). mark · low 위 · 아래 멈춤의 거리 (m, 없으면 무한대 · −무한대), ratio 이 노드의 마찰 한도
        static double Slide(RigSimulation simulation, RigNode node, RigSpan upper, RigSpan lower, double lengthBelow, double mark, double low, out double ratio)
        {
            ratio = 1.0;
            if (TryGetPair(upper, lower, out Pair pair, out double3 toUpper, out double3 toLower) == false)
                return 0.0;

            ratio = math.exp(node.SlideFriction * GetBend(node, toUpper, pair.upperDistance, toLower, pair.lowerDistance));
            pair.ratio = ratio;

            double shift;
            if (pair.Excess(0.0, true) > 0.0 && pair.lowerDistance > pair.lowerLength)
            {
                // 아래가 당김: 줄이 노드를 지나 아래로 빠짐 (노드가 바늘에서 멀어짐, 음수)
                // 한계: 아래 조각이 늘어지기 직전, 위 조각 · 위 구간 하한, 위 줄 표시
                double pieceLimit = RigSpan.MinLength - pair.upperLength;
                double otherLimit = math.max(pair.lowerLength - pair.lowerDistance, RigSpan.MinLength - upper.RestLength);
                if (double.IsInfinity(mark) == false)
                    otherLimit = math.max(otherLimit, math.min(0.0, lengthBelow - mark));

                shift = Search(pair, true, math.max(pieceLimit, otherLimit), out bool isSaturated);
                if (isSaturated && upper.HasPoints && pieceLimit > otherLimit)
                    shift = math.max(pieceLimit - MergeMargin, otherLimit);
            }
            else if (pair.Excess(0.0, false) > 0.0 && pair.upperDistance > pair.upperLength)
            {
                // 위가 당김: 노드가 줄을 타고 바늘 쪽으로 (양수)
                // 한계: 위 조각이 늘어지기 직전, 아래 조각 · 아래 구간 하한, 아래 줄 표시
                double pieceLimit = pair.lowerLength - RigSpan.MinLength;
                double otherLimit = math.min(pair.upperDistance - pair.upperLength, lower.RestLength - RigSpan.MinLength);
                otherLimit = math.min(otherLimit, math.max(0.0, lengthBelow - low));

                shift = Search(pair, false, math.min(pieceLimit, otherLimit), out bool isSaturated);
                if (isSaturated && lower.HasPoints && pieceLimit < otherLimit)
                    shift = math.min(pieceLimit + MergeMargin, otherLimit);
            }
            else
            {
                return 0.0;
            }

            return Shift(simulation, node, upper, lower, shift);
        }

        // 위 구간의 바늘 쪽 끝 조각과 아래 구간의 팁 쪽 끝 조각 (줄 점이 없으면 구간)의 값. 두 구간은 노드 하나나 묶음의 바깥 양쪽
        // 늘어나지 않는 줄은 장력을 늘어남으로 알 수 없어 false. toUpper · toLower 는 노드에서 이웃 쪽 (마찰 한도는 넣지 않음)
        static bool TryGetPair(RigSpan upper, RigSpan lower, out Pair pair, out double3 toUpper, out double3 toLower)
        {
            RigSpan above = upper.HasPoints ? upper.pieces[upper.pieces.Count - 1] : upper;
            RigSpan below = lower.Head;
            toUpper = Ahead(above.Upper) - AheadUpperLine(above.Lower);
            toLower = Ahead(below.Lower) - Ahead(below.Upper);
            pair = new Pair
            {
                upperStiffness = above.Stiffness,
                upperDistance = math.length(toUpper),
                upperLength = above.RestLength,
                upperSag = Sag(above),
                lowerStiffness = below.Stiffness,
                lowerDistance = math.length(toLower),
                lowerLength = below.RestLength,
                lowerSag = Sag(below),
                ratio = 1.0,
            };
            return pair.upperStiffness > 0.0 && pair.lowerStiffness > 0.0
                && double.IsInfinity(pair.upperStiffness) == false && double.IsInfinity(pair.lowerStiffness) == false
                && math.isfinite(pair.upperDistance) && math.isfinite(pair.lowerDistance);
        }

        // 노드 양쪽 줄 길이를 shift 만큼 옮기고(양수면 노드가 바늘 쪽으로) 실제로 옮긴 양을 돌려줌
        static double Shift(RigSimulation simulation, RigNode node, RigSpan upper, RigSpan lower, double shift)
        {
            if (shift == 0.0 || math.isfinite(shift) == false)
                return 0.0;

            double moved = simulation.ShiftLength(node, (float)shift);
            node.slidLength += moved;
            if (moved == 0.0)
                return 0.0;

            // 옮긴 줄 길이는 늘어남이 아니므로 다음 줄 풀이에서 감쇠하지 않음 (점을 합쳤으면 합친 조각에)
            // 옮긴 길이만큼만 감쇠에서 빼면 줄이 늘어난 비율만큼 모자라, 장력에 비례하는 가짜 저항이 남음
            (upper.HasPoints ? upper.pieces[upper.pieces.Count - 1] : upper).isSlid = true;
            lower.Head.isSlid = true;
            return moved;
        }

        // 0 에서 한계(limit, 당기는 쪽으로)까지 당김이 한도에 맞는 옮길 양. 한계에서도 당김이 남으면 한계 (isSaturated)
        // 당김은 옮길수록 줄어듦 (당기는 쪽 조각이 길어지고 반대쪽이 짧아짐)
        static double Search(Pair pair, bool down, double limit, out bool isSaturated)
        {
            isSaturated = false;
            if (math.isfinite(limit) == false || (down ? limit >= 0.0 : limit <= 0.0))
                return 0.0;

            if (pair.Excess(limit, down) >= 0.0)
            {
                isSaturated = true;
                return limit;
            }

            double inside = 0.0;        // 당김이 남는 쪽
            double outside = limit;     // 당김이 모자란 쪽
            for (int i = 0; i < SearchCount; i++)
            {
                double middle = (inside + outside) * 0.5;
                if (pair.Excess(middle, down) > 0.0)
                    inside = middle;
                else
                    outside = middle;
            }
            return inside;
        }

        // 장력을 볼 위치: 이번 서브스텝에 움직인 만큼 한 번 더 간 위치
        static double3 Ahead(RigNode node)
        {
            double3 position = node.position * 2.0 - node.stepStart;
            return RigMath.IsFinite(position) ? position : node.position;
        }

        // 위와 같음: 위 구간의 아래 끝 (줄이 몸통을 지나면 위 구멍)
        static double3 AheadUpperLine(RigNode node)
        {
            double3 position = node.UpperLinePoint * 2.0 - node.UpperLineStart;
            return RigMath.IsFinite(position) ? position : node.UpperLinePoint;
        }

        // 늘어남 장력 k·(d/L − 1) (N): 늘어져 있으면 0
        static double Tension(double stiffness, double distance, double length)
        {
            if ((length > 0.0) == false || distance <= length)
                return 0.0;

            double tension = stiffness * (distance / length - 1.0);
            return math.isfinite(tension) ? tension : double.MaxValue;
        }

        static double Sag(RigSpan piece)
        {
            double sag = piece.sagTension;
            return sag > 0.0 && double.IsInfinity(sag) == false ? sag : 0.0;
        }

        // 노드에서 줄이 꺾인 각의 합 (rad): 줄이 몸통을 지나면 위 구멍(위 줄 ↔ 관) + 아래 구멍(관 ↔ 아래 줄)
        static double GetBend(RigNode node, double3 toUpper, double upperDistance, double3 toLower, double lowerDistance)
        {
            if (node.hasLineHole == false)
                return BendAngle(toUpper, upperDistance, toLower, lowerDistance);

            double3 tube = node.holeOffset;
            double length = math.length(tube);
            return BendAngle(toUpper, upperDistance, -tube, length) + BendAngle(tube, length, toLower, lowerDistance);
        }

        // 노드에서 줄이 꺾인 각 (rad): 곧으면 0, 되접히면 π. 한쪽 조각이 너무 짧으면 0
        static double BendAngle(double3 toUpper, double upperDistance, double3 toLower, double lowerDistance)
        {
            if (upperDistance < MinDirection || lowerDistance < MinDirection)
                return 0.0;

            double cosine = -math.dot(toUpper, toLower) / (upperDistance * lowerDistance);
            return math.isfinite(cosine) ? math.acos(math.clamp(cosine, -1.0, 1.0)) : 0.0;
        }

        // 노드의 위 멈춤: 노드 위(바늘에서 더 먼 쪽) 가장 가까운 줄 표시와 지금까지의 멈춤(current, 아직 달려 있으면) 가운데 바늘에 가까운 것 (없으면 null)
        // 지금까지의 멈춤은 노드보다 바늘 쪽으로 옮겨졌어도 봄 (아래 고정 노드(fixedBelow)까지 지나쳤으면 놓음). 아래 멈춤(low)은 보지 않음
        static RigLineMark FindMark(IReadOnlyList<RigLineMark> marks, RigLineMark current, RigLineMark low, double lengthBelow, double fixedBelow)
        {
            RigLineMark nearest = null;
            for (int i = 0; i < marks.Count; i++)
            {
                RigLineMark mark = marks[i];
                bool isAbove = mark == current ? mark.Distance > fixedBelow : mark != low && mark.Distance >= lengthBelow - MarkTolerance;
                if (isAbove && (nearest == null || mark.Distance < nearest.Distance))
                    nearest = mark;
            }
            return nearest;
        }

        // 노드의 아래 멈춤: 아래 고정 노드(fixedBelow)와 노드 사이에서 노드에 가장 가까운 줄 표시 (없으면 null)
        // 지금까지의 멈춤(current)은 노드보다 로드 쪽으로 옮겨졌어도 봄. 위 멈춤(stop)은 보지 않음
        static RigLineMark FindLowMark(IReadOnlyList<RigLineMark> marks, RigLineMark current, RigLineMark stop, double lengthBelow, double fixedBelow)
        {
            RigLineMark nearest = null;
            for (int i = 0; i < marks.Count; i++)
            {
                RigLineMark mark = marks[i];
                if (mark == stop || mark.Distance <= fixedBelow || (mark != current && mark.Distance >= lengthBelow))
                    continue;
                if (nearest == null || mark.Distance > nearest.Distance)
                    nearest = mark;
            }
            return nearest;
        }

        // 아래 멈춤의 거리 (m, 없으면 −무한대)
        static double LowDistance(RigNode node)
        {
            return node.lowMark != null ? node.lowMark.Distance : double.NegativeInfinity;
        }
    }
}
