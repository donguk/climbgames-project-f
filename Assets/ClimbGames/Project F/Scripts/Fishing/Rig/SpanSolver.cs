using System.Collections.Generic;
using Unity.Mathematics;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 구간 길이 풀이 (XPBD): 당기는 구간들을 한 번에 직접 풂
    // - 구간마다 따로 푸는 방식은 가벼운 노드가 뻣뻣한 구간 사이에 있으면 수렴이 느려, 구간 전체를 연립해서 풂 (구간 수가 적어 비용이 작음)
    // - 줄은 밀지 못하므로 미는 쪽으로 나온 구간은 빼고 다시 풂 (구간 수 + 1 번까지)
    // - 구간이 줄 순서로 이어진 사슬이면(구간 i 의 아래 노드 = 구간 i + 1 의 위 노드) 이웃 구간끼리만 엮이므로 3중 대각으로 풂 (구간 수에 비례, 줄 점 조각이 많아도 빠름)
    //   사슬이 아니면 밀집 행렬 Cholesky (구간 수³)
    // - 구간의 아래 끝은 RigNode.UpperLinePoint: 줄이 몸통을 지나는 찌면 위 구멍이고, 당기면 찌가 움직이고 돌아 노드(아래 구멍)까지 함께 옮겨짐
    // - 계산은 double (질량 차이가 커도 정밀도가 남게)
    internal class SpanSolver
    {
        private const int Inactive = 0;     // 늘어져 있음: 이번에 움직이지 않음
        private const int Active = 1;       // 당기는 중: 연립해서 풂
        private const int Released = 2;     // 풀다가 미는 쪽으로 나옴: 쌓인 값을 0 으로 되돌림
        private const int Limited = 3;      // 장력이 상한(RigSpan.tensionLimit, 릴 드랙)을 넘음: 쌓인 값을 상한으로 고정
        private const float MinDistance = 1e-7f;

        private int capacity;
        private int denseCapacity;
        private int[] states;
        private int[] activeIndices;
        private double3[] normals;           // 위 노드 → 아래 노드 단위 방향
        private double[] matrix;            // 구간 수 × 구간 수 (행 우선)
        private double[] rightSides;
        private double[] deltas;            // 구간별 lambda 변화
        private double[] minLambdas;        // 구간별 lambda 하한 = −장력 상한 × dt² (상한이 없으면 −무한대)
        private double[] reduced;          // 당기는 구간만 모은 행렬
        private double[] reducedRightSides;
        // 사슬 풀이용 (구간이 줄 순서로 이어져 이웃 구간끼리만 노드를 나눌 때): 행렬이 3중 대각
        private double[] diagonals;         // 구간별 대각 값
        private double[] couplings;         // 구간 i 와 i + 1 사이 값
        private double[] reducedDiagonals;
        private double[] reducedCouplings;
        private double[] factors;           // 3중 대각 풀이 중간 값
        private bool isChain;

        // 사슬 풀이를 쓸지 (테스트에서 두 풀이를 대조할 때 false 로 밀집 풀이를 씀)
        internal bool AllowChain { get; set; } = true;

        // 한 번 풂 (반복 1회). 직접 풀이가 실패하면 구간마다 따로 풂.
        public void Solve(List<RigSpan> spans, double deltaTime)
        {
            int count = spans.Count;
            if (count == 0)
                return;

            isChain = IsChain(spans);
            EnsureCapacity(count);
            for (int i = 0; i < count; i++)
                spans[i].isLimited = false;

            if (Prepare(spans, deltaTime) == false)
                return;

            if (isChain ? SolveActiveSetChain(spans, count) : SolveActiveSet(spans, count))
            {
                Apply(spans, count);
                for (int i = 0; i < count; i++)
                    spans[i].isLimited = states[i] == Limited;
            }
            else
            {
                SolveSequential(spans, deltaTime);
            }
        }

        // 장력 상한을 lambda 하한으로 (당길 때 lambda 는 음수). 상한이 없거나 값이 이상하면 −무한대.
        static double GetMinLambda(RigSpan span, double deltaTime)
        {
            double limit = span.tensionLimit;
            if (double.IsNaN(limit) || double.IsInfinity(limit))
                return double.NegativeInfinity;

            return -math.max(0.0, limit) * deltaTime * deltaTime;
        }

        // 구간 i 의 아래 노드가 구간 i + 1 의 위 노드이고, 그 밖에는 노드를 나누지 않는지 (줄 순서로 이어진 채비)
        static bool IsChain(List<RigSpan> spans)
        {
            for (int i = 0; i + 1 < spans.Count; i++)
            {
                if (spans[i].Lower != spans[i + 1].Upper || spans[i].Upper == spans[i + 1].Lower)
                    return false;
            }
            return true;
        }

        void EnsureCapacity(int count)
        {
            isChain &= AllowChain;
            if (count > capacity)
            {
                capacity = count;
                states = new int[count];
                activeIndices = new int[count];
                normals = new double3[count];
                rightSides = new double[count];
                deltas = new double[count];
                minLambdas = new double[count];
                reducedRightSides = new double[count];
                diagonals = new double[count];
                couplings = new double[count];
                reducedDiagonals = new double[count];
                reducedCouplings = new double[count];
                factors = new double[count];
            }

            // 밀집 행렬은 사슬이 아닐 때만 (구간 수² 크기)
            if (isChain == false && count > denseCapacity)
            {
                denseCapacity = count;
                matrix = new double[count * count];
                reduced = new double[count * count];
            }
        }

        // 구간별 방향·오차·행렬을 구함. 당기는 구간이 하나도 없으면 false.
        bool Prepare(List<RigSpan> spans, double deltaTime)
        {
            int count = spans.Count;
            double inverseSquare = 1.0 / (deltaTime * deltaTime);
            bool hasActive = false;

            for (int i = 0; i < count; i++)
            {
                RigSpan span = spans[i];
                states[i] = Inactive;
                deltas[i] = 0.0;
                rightSides[i] = 0.0;
                normals[i] = double3.zero;

                double3 offset = span.Lower.UpperLinePoint - span.Upper.position;
                double distance = math.length(offset);
                if (math.isfinite(distance) == false || distance < MinDistance)
                    continue;

                double error = distance - span.RestLength;
                if (error <= 0f && span.lambda >= 0f)
                    continue;   // 늘어져 있고 쌓인 당김도 없음

                double inverseMassSum = GetInverseMassSum(span, offset / distance);
                double compliance = span.Compliance * inverseSquare;
                if (inverseMassSum + compliance <= 0.0)
                    continue;   // 양 끝이 모두 고정이고 늘어나지 않는 줄

                double3 normal = offset / distance;
                // 감쇠: 이번 서브스텝에 구간이 늘어난 양에 비례 (Macklin XPBD). 미끄러진 조각(isSlid)은 거리 변화가 늘어남이 아니므로 뺌
                double gamma = span.Stiffness > 0f && span.isSlid == false ? span.Damping / (span.Stiffness * deltaTime) : 0.0;
                double rate = math.dot(normal, (span.Lower.UpperLinePoint - span.Lower.UpperLineStart) - (span.Upper.position - span.Upper.stepStart));
                double scale = 1.0 / (1.0 + gamma);

                normals[i] = normal;
                minLambdas[i] = GetMinLambda(span, deltaTime);
                states[i] = Active;
                rightSides[i] = (-error - compliance * span.lambda - gamma * rate) * scale;
                diagonals[i] = inverseMassSum + compliance * scale;
                if (isChain == false)
                    matrix[i * count + i] = diagonals[i];
                hasActive = true;
            }

            if (hasActive == false)
                return false;

            // 사슬: 이웃 구간끼리만 (위 구간의 아래 노드 = 아래 구간의 위 노드)
            if (isChain)
            {
                for (int i = 0; i + 1 < count; i++)
                {
                    couplings[i] = states[i] == Inactive || states[i + 1] == Inactive
                        ? 0.0
                        : GetCoupling(spans[i], spans[i + 1], normals[i], normals[i + 1]);
                }
                return true;
            }

            // 노드를 나눠 쓰는 구간끼리의 항
            for (int i = 0; i < count; i++)
            {
                if (states[i] == Inactive)
                    continue;

                for (int j = i + 1; j < count; j++)
                {
                    double value = states[j] == Inactive ? 0.0 : GetCoupling(spans[i], spans[j], normals[i], normals[j]);
                    matrix[i * count + j] = value;
                    matrix[j * count + i] = value;
                }
            }

            return true;
        }

        // 구간 방향으로 본 양 끝 노드의 역질량 합
        // 역질량은 3×3 (RigNode.solveInverse): 저항이 방향마다 달라 같은 충격량에도 방향에 따라 움직이는 양이 다름
        static double GetInverseMassSum(RigSpan span, double3 normal)
        {
            return math.dot(normal, math.mul(span.Upper.solveInverse, normal))
                + math.dot(normal, math.mul(span.Lower.UpperLineInverse, normal));
        }

        // 두 구간이 같은 노드를 쓸 때 그 노드를 통해 서로 주는 영향 (구간의 기울기: 위 노드 -n, 아래 노드 +n)
        static double GetCoupling(RigSpan a, RigSpan b, double3 normalA, double3 normalB)
        {
            double value = 0.0;
            if (a.Upper == b.Upper)
                value += math.dot(normalA, math.mul(a.Upper.solveInverse, normalB));
            if (a.Lower == b.Lower)
                value += math.dot(normalA, math.mul(a.Lower.UpperLineInverse, normalB));
            if (a.Upper == b.Lower)
                value -= math.dot(normalA, math.mul(a.Upper.UpperLineCross, normalB));
            if (a.Lower == b.Upper)
                value -= math.dot(normalB, math.mul(a.Lower.UpperLineCross, normalA));
            return value;
        }

        // 당기는 구간만 연립해서 풀고, 미는 쪽으로 나온 구간과 장력 상한을 넘은 구간은 값을 고정해 빼고 다시 풂. 풀이 실패면 false.
        bool SolveActiveSet(List<RigSpan> spans, int count)
        {
            int maxPass = count + 1;    // 한 번에 구간이 하나 이상 빠지므로 이 안에 끝남
            for (int pass = 0; pass < maxPass; pass++)
            {
                int activeCount = 0;
                for (int i = 0; i < count; i++)
                {
                    if (states[i] == Active)
                        activeIndices[activeCount++] = i;
                }

                if (activeCount == 0)
                    return true;

                for (int a = 0; a < activeCount; a++)
                {
                    int i = activeIndices[a];
                    double right = rightSides[i];
                    for (int j = 0; j < count; j++)
                    {
                        if (states[j] == Released || states[j] == Limited)
                            right -= matrix[i * count + j] * deltas[j];
                    }
                    reducedRightSides[a] = right;

                    for (int b = 0; b < activeCount; b++)
                        reduced[a * activeCount + b] = matrix[i * count + activeIndices[b]];
                }

                if (SolveCholesky(reduced, reducedRightSides, activeCount) == false)
                    return false;

                if (UpdateStates(spans, activeCount, out bool hasReleased) == false)
                    return false;
                if (hasReleased == false)
                    return true;
            }

            return true;
        }

        // 사슬 풀이: SolveActiveSet 과 같은 방식을 3중 대각 행렬로 (당기는 구간만 모아도 이웃끼리만 엮이므로 3중 대각 그대로)
        bool SolveActiveSetChain(List<RigSpan> spans, int count)
        {
            int maxPass = count + 1;
            for (int pass = 0; pass < maxPass; pass++)
            {
                int activeCount = 0;
                for (int i = 0; i < count; i++)
                {
                    if (states[i] == Active)
                        activeIndices[activeCount++] = i;
                }

                if (activeCount == 0)
                    return true;

                for (int a = 0; a < activeCount; a++)
                {
                    int i = activeIndices[a];
                    double right = rightSides[i];
                    if (i > 0 && (states[i - 1] == Released || states[i - 1] == Limited))
                        right -= couplings[i - 1] * deltas[i - 1];
                    if (i + 1 < count && (states[i + 1] == Released || states[i + 1] == Limited))
                        right -= couplings[i] * deltas[i + 1];

                    reducedRightSides[a] = right;
                    reducedDiagonals[a] = diagonals[i];
                    reducedCouplings[a] = a + 1 < activeCount && activeIndices[a + 1] == i + 1 ? couplings[i] : 0.0;
                }

                if (SolveTridiagonal(reducedDiagonals, reducedCouplings, reducedRightSides, factors, activeCount) == false)
                    return false;

                if (UpdateStates(spans, activeCount, out bool hasReleased) == false)
                    return false;
                if (hasReleased == false)
                    return true;
            }

            return true;
        }

        // 풀이 결과(reducedRightSides)를 구간별 변화로: 미는 쪽으로 나온 구간과 장력 상한을 넘은 구간은 값을 고정해 다음 풀이에서 뺌
        // 결과가 유한하지 않으면 false
        bool UpdateStates(List<RigSpan> spans, int activeCount, out bool hasReleased)
        {
            hasReleased = false;
            for (int a = 0; a < activeCount; a++)
            {
                int i = activeIndices[a];
                double delta = reducedRightSides[a];
                if (double.IsNaN(delta) || double.IsInfinity(delta))
                    return false;

                if (spans[i].lambda + delta > 0.0)
                {
                    // 줄은 밀지 못함: 쌓인 당김을 0 으로 되돌리는 만큼만
                    states[i] = Released;
                    deltas[i] = -spans[i].lambda;
                    hasReleased = true;
                }
                else if (spans[i].lambda + delta < minLambdas[i])
                {
                    // 장력 상한: 상한까지만 당기고, 남은 늘어남은 릴이 줄을 풀어 없앰
                    states[i] = Limited;
                    deltas[i] = minLambdas[i] - spans[i].lambda;
                    hasReleased = true;
                }
                else
                {
                    deltas[i] = delta;
                }
            }
            return true;
        }

        // 대칭 양의 정부호 3중 대각 풀이 (Thomas, 피벗은 Cholesky 와 같은 조건). 결과는 rightSide 에. 피벗이 0 이하이면 false.
        // diagonal[a] 대각, coupling[a] 는 a 와 a + 1 사이 값, factor 는 중간 값 버퍼
        static bool SolveTridiagonal(double[] diagonal, double[] coupling, double[] rightSide, double[] factor, int size)
        {
            double pivot = diagonal[0];
            if ((pivot > 0.0) == false)
                return false;

            factor[0] = size > 1 ? coupling[0] / pivot : 0.0;
            rightSide[0] /= pivot;
            for (int a = 1; a < size; a++)
            {
                pivot = diagonal[a] - coupling[a - 1] * factor[a - 1];
                if ((pivot > 0.0) == false)
                    return false;

                factor[a] = a + 1 < size ? coupling[a] / pivot : 0.0;
                rightSide[a] = (rightSide[a] - coupling[a - 1] * rightSide[a - 1]) / pivot;
            }

            for (int a = size - 2; a >= 0; a--)
                rightSide[a] -= factor[a] * rightSide[a + 1];
            return true;
        }

        // 대칭 양의 정부호 행렬 풀이 (제자리 Cholesky). 결과는 rightSide 에. 피벗이 0 이하이면 false.
        static bool SolveCholesky(double[] values, double[] rightSide, int size)
        {
            for (int row = 0; row < size; row++)
            {
                for (int column = 0; column <= row; column++)
                {
                    double sum = values[row * size + column];
                    for (int k = 0; k < column; k++)
                        sum -= values[row * size + k] * values[column * size + k];

                    if (row == column)
                    {
                        if ((sum > 0.0) == false)
                            return false;
                        values[row * size + column] = System.Math.Sqrt(sum);
                    }
                    else
                    {
                        values[row * size + column] = sum / values[column * size + column];
                    }
                }
            }

            for (int row = 0; row < size; row++)
            {
                double sum = rightSide[row];
                for (int k = 0; k < row; k++)
                    sum -= values[row * size + k] * rightSide[k];
                rightSide[row] = sum / values[row * size + row];
            }

            for (int row = size - 1; row >= 0; row--)
            {
                double sum = rightSide[row];
                for (int k = row + 1; k < size; k++)
                    sum -= values[k * size + row] * rightSide[k];
                rightSide[row] = sum / values[row * size + row];
            }

            return true;
        }

        void Apply(List<RigSpan> spans, int count)
        {
            for (int i = 0; i < count; i++)
            {
                if (states[i] == Inactive || deltas[i] == 0.0)
                    continue;

                ApplyDelta(spans[i], normals[i], deltas[i]);
            }
        }

        static void ApplyDelta(RigSpan span, double3 normal, double delta)
        {
            span.lambda += delta;
            double3 impulse = normal * delta;

            RigNode upper = span.Upper;
            double3 upperMove = math.mul(upper.solveInverse, impulse);
            upper.position -= upperMove;
            if (upper.hasLineHole)
                upper.holeOffset -= math.mul(math.transpose(upper.holeCross), impulse) - upperMove;

            RigNode lower = span.Lower;
            double3 lowerMove = math.mul(lower.UpperLineCross, impulse);
            lower.position += lowerMove;
            if (lower.hasLineHole)
            {
                lower.holeOffset += math.mul(lower.holeInverse, impulse) - lowerMove;
                lower.holeImpulse += impulse;
            }
        }

        // 구간마다 따로 풂 (직접 풀이가 실패했을 때만)
        static void SolveSequential(List<RigSpan> spans, double deltaTime)
        {
            double inverseSquare = 1.0 / (deltaTime * deltaTime);
            for (int i = 0; i < spans.Count; i++)
            {
                RigSpan span = spans[i];
                double3 offset = span.Lower.UpperLinePoint - span.Upper.position;
                double distance = math.length(offset);
                if (math.isfinite(distance) == false || distance < MinDistance)
                    continue;

                double error = distance - span.RestLength;
                if (error <= 0f && span.lambda >= 0f)
                    continue;

                double inverseMassSum = GetInverseMassSum(span, offset / distance);
                double compliance = span.Compliance * inverseSquare;
                if (inverseMassSum + compliance <= 0.0)
                    continue;

                double3 normal = offset / distance;
                double gamma = span.Stiffness > 0f && span.isSlid == false ? span.Damping / (span.Stiffness * deltaTime) : 0.0;
                double rate = math.dot(normal, (span.Lower.UpperLinePoint - span.Lower.UpperLineStart) - (span.Upper.position - span.Upper.stepStart));
                double delta = (-error - compliance * span.lambda - gamma * rate) / ((1.0 + gamma) * inverseMassSum + compliance);
                if (double.IsNaN(delta) || double.IsInfinity(delta))
                    continue;

                double minLambda = GetMinLambda(span, deltaTime);
                double target = span.lambda + delta;
                span.isLimited = target < minLambda;
                delta = math.clamp(target, minLambda, 0.0) - span.lambda;
                if (delta != 0.0)
                    ApplyDelta(span, normal, delta);
            }
        }
    }
}
