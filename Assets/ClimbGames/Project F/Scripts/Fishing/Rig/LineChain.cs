using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 화면 체인 한 구간의 입력 (프레임마다)
    public struct LineChainInput
    {
        public Vector3 upper;           // 위쪽 끝 (물리 노드의 화면 위치)
        public Vector3 lower;           // 아래쪽 끝
        public float restLength;        // 구간 줄 길이 (m)
        public Vector3 load;            // 구간 하중 (N/m): 계산 곡선이 처지는 방향. 없으면 중력 방향
        public Vector3 gravity;         // 중력 가속도 (m/s²)
        public bool hasWater;
        public float upperWater;        // 양 끝의 수면 높이 (m): 점 위치 비율로 보간
        public float lowerWater;
        public bool hasGround;
        public float upperGround;       // 양 끝의 지면 높이 (m)
        public float lowerGround;
        public Vector3 wind;            // 바람 속도 (m/s)
        public Vector3 current;         // 물살 속도 (m/s)
    }

    // 화면용 줄 한 구간: 물리 구간(두 노드 + 줄 길이)의 줄 모양을 보기 전용으로 만듦. 물리 노드를 당기지 않음.
    // 두 모양을 섞음
    // - 체인: 고정 개수의 점을 같은 간격(줄 길이 / (점 수 − 1))으로 묶고 양 끝을 입력 위치에 고정. 중력·부력·저항·수면·지면을 받음.
    // - 계산 곡선: 두 끝 사이 포물선. 처진 깊이 = 거리 × √(3ε/8), ε = 줄 길이 / 거리 − 1 (LineLoadForce 가 쓰는 식), 처지는 방향 = 하중의 수직 성분
    // 팽팽함(거리 / 줄 길이)이 BlendStart 아래면 체인만, BlendEnd 위면 곡선만, 사이는 부드럽게 섞음
    // (체인은 반복 횟수가 한정돼 팽팽할 때 덜 펴져 보이므로, 팽팽한 줄은 곡선으로 그림)
    public class LineChain
    {
        public const int MinPointCount = 3;
        public const int MaxPointCount = 128;

        private const float BlendStart = 0.97f;         // 이 팽팽함부터 곡선을 섞기 시작
        private const float BlendEnd = 0.995f;          // 이 팽팽함부터 곡선만
        private const int Iterations = 4;               // 간격 제약 풀이를 되풀이하는 수 (연립 풀이, 방향이 바뀌는 만큼만 되풀이)
        private const float MaxStepTime = 0.01f;        // 조각 하나의 시간 상한 (초)
        private const int MaxStepCount = 3;             // 한 프레임을 나누는 조각 수 상한
        private const float MaxDeltaTime = 0.05f;       // 프레임 시간 상한 (초): 넘으면 이 값으로 풂
        private const float TeleportSpeed = 100f;       // 끝이 이보다 빨리 옮겨지면(m/s) 순간 이동으로 보고 다시 놓음
        private const float MinDistance = 1e-6f;
        private const int ActivePassCount = 8;          // 당기는 간격 집합을 고쳐 다시 푸는 횟수 상한
        private const float PushTolerance = 1e-6f;      // 이보다 크게 미는(m) 간격은 빼고, 이보다 크게 늘어날(m) 간격은 넣음
        private const float Compliance = 1e-5f;         // 연립의 대각에 더하는 값: 곧게 펴진 체인에서 연립이 풀리지 않는 것을 막음 (늘어남 약 0.001mm)

        private Vector3[] points;       // 체인 점 (0 과 마지막은 양 끝)
        private Vector3[] velocities;
        private Vector3[] starts;       // 조각 시작 위치 (조각 끝에 속도를 구할 때 씀)
        // 간격 제약 풀이용 (간격 순서, 점 수 − 1 개)
        private Vector3[] normals;
        private float[] stretches;
        private float[] lambdas;
        private float[] diagonals;
        private float[] lowers;
        private float[] uppers;
        private bool[] isActive;        // 당기고 있는 간격 (조각 사이에 이어 씀)
        private Vector3[] curve;        // 계산 곡선 위의 같은 수의 점
        private Vector3[] output;       // 섞은 결과
        private int pointCount;
        private float diameter;
        private float density;
        private bool isPlaced;          // 체인이 놓여 있는지 (false 면 다음 Step 에 곡선 위에 다시 놓음)
        private Vector3 lastUpper;
        private Vector3 lastLower;
        private float blend;
        private float length;
        private float deviation;

        public int PointCount => pointCount;
        // 섞은 결과 (PointCount 개, 0 은 위쪽 끝)
        public Vector3[] Positions => output;
        // 곡선의 비율 (0 체인만 ~ 1 곡선만)
        public float Blend => blend;
        // 화면 줄 길이 (m): 결과 점 사이 거리의 합
        public float Length => length;
        // 체인과 계산 곡선의 가장 큰 거리 (m)
        public float Deviation => deviation;
        // 위쪽 끝에서 줄이 나가는 방향, 아래쪽 끝에서 줄이 나가는 방향 (단위 벡터, 알 수 없으면 zero)
        public Vector3 UpperTangent => GetTangent(0, 1);
        public Vector3 LowerTangent => GetTangent(pointCount - 1, pointCount - 2);

        // 점 개수와 줄 값 (굵기 m, 밀도 kg/m³). 점 개수가 바뀌면 다시 놓음.
        public void Configure(int pointCount, float diameter, float density)
        {
            pointCount = Mathf.Clamp(pointCount, MinPointCount, MaxPointCount);
            if (points == null || this.pointCount != pointCount)
            {
                this.pointCount = pointCount;
                points = new Vector3[pointCount];
                velocities = new Vector3[pointCount];
                starts = new Vector3[pointCount];
                normals = new Vector3[pointCount - 1];
                stretches = new float[pointCount - 1];
                lambdas = new float[pointCount - 1];
                diagonals = new float[pointCount - 1];
                lowers = new float[pointCount - 1];
                uppers = new float[pointCount - 1];
                isActive = new bool[pointCount - 1];
                curve = new Vector3[pointCount];
                output = new Vector3[pointCount];
                isPlaced = false;
            }

            this.diameter = MathUtility.NonNegative(diameter);
            this.density = MathUtility.NonNegative(density);
        }

        // 다음 Step 에 체인을 계산 곡선 위에 다시 놓음 (채비를 다시 만들거나 순간 이동했을 때)
        public void Reset()
        {
            isPlaced = false;
        }

        // 한 프레임: 양 끝을 입력 위치로 옮기고 체인을 풀어 결과를 만듦. 입력이 유한하지 않으면 지난 결과를 그대로 둠.
        public void Step(in LineChainInput input, float deltaTime)
        {
            if (points == null)
                return;
            if (input.upper.IsFinite() == false || input.lower.IsFinite() == false || float.IsFinite(input.restLength) == false)
            {
                isPlaced = false;
                return;
            }

            float restLength = Mathf.Max(input.restLength, 0f);
            float distance = Vector3.Distance(input.upper, input.lower);
            BuildCurve(input, restLength, distance);

            float tautness = restLength > MinDistance ? distance / restLength : 1f;
            blend = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(BlendStart, BlendEnd, tautness));

            deltaTime = float.IsFinite(deltaTime) ? Mathf.Clamp(deltaTime, 0f, MaxDeltaTime) : 0f;
            if (isPlaced && deltaTime > 0f)
            {
                float jump = Mathf.Max(Vector3.Distance(input.upper, lastUpper), Vector3.Distance(input.lower, lastLower));
                if (jump > TeleportSpeed * deltaTime)
                    isPlaced = false;
            }

            if (isPlaced == false)
            {
                Place();
            }
            else if (blend >= 1f)
            {
                // 곡선만 쓰는 동안: 체인을 곡선 위에 올려 둠 (다시 늘어질 때 그 자리, 그 속도에서 시작)
                for (int i = 0; i < pointCount; i++)
                {
                    velocities[i] = deltaTime > 0f ? (curve[i] - points[i]) / deltaTime : Vector3.zero;
                    points[i] = curve[i];
                }
            }
            else if (deltaTime > 0f)
            {
                Simulate(input, restLength, deltaTime);
            }

            if (IsFinite() == false)
                Place();

            lastUpper = input.upper;
            lastLower = input.lower;
            WriteOutput(input);
        }

        // 계산 곡선: 두 끝 사이 포물선
        void BuildCurve(in LineChainInput input, float restLength, float distance)
        {
            Vector3 sag = Vector3.zero;
            if (distance > MinDistance && restLength > distance)
            {
                Vector3 axis = (input.lower - input.upper) / distance;
                Vector3 direction = input.load.IsFinite() && input.load.sqrMagnitude > 0f ? input.load : input.gravity;
                direction -= axis * Vector3.Dot(direction, axis);
                float size = direction.magnitude;
                if (size > MinDistance && float.IsFinite(size))
                    sag = direction / size * (distance * Mathf.Sqrt(3f * (restLength / distance - 1f) / 8f));
            }

            for (int i = 0; i < pointCount; i++)
            {
                float t = (float)i / (pointCount - 1);
                curve[i] = Vector3.LerpUnclamped(input.upper, input.lower, t) + sag * (4f * t * (1f - t));
            }
        }

        void Place()
        {
            for (int i = 0; i < pointCount; i++)
            {
                points[i] = curve[i];
                velocities[i] = Vector3.zero;
            }
            for (int k = 0; k < pointCount - 1; k++)
                isActive[k] = false;
            isPlaced = true;
        }

        bool IsFinite()
        {
            for (int i = 0; i < pointCount; i++)
            {
                if (points[i].IsFinite() == false || velocities[i].IsFinite() == false)
                    return false;
            }
            return true;
        }

        // 체인 풀이: 프레임 시간을 조각으로 나눠, 조각마다 힘 → 위치 → 간격 제약 → 수면·지면 → 속도
        void Simulate(in LineChainInput input, float restLength, float deltaTime)
        {
            int stepCount = Mathf.Clamp(Mathf.CeilToInt(deltaTime / MaxStepTime), 1, MaxStepCount);
            float stepTime = deltaTime / stepCount;
            float spacing = restLength / (pointCount - 1);
            int last = pointCount - 1;

            // 물속에서 줄 1 이 받는 알짜 가속: 중력 × (1 − 물 밀도 / 줄 밀도). 물보다 가벼운 줄은 위로 뜸.
            float wetScale = density > 0f ? 1f - RigFluid.WaterDensity / density : 1f;
            bool floats = wetScale < 0f;
            float linearDensity = density * Mathf.PI * 0.25f * diameter * diameter;     // kg/m

            for (int step = 1; step <= stepCount; step++)
            {
                float ratio = (float)step / stepCount;
                Vector3 upper = Vector3.LerpUnclamped(lastUpper, input.upper, ratio);
                Vector3 lower = Vector3.LerpUnclamped(lastLower, input.lower, ratio);

                Vector3 startUpper = points[0];
                Vector3 startLower = points[last];
                points[0] = upper;
                points[last] = lower;
                velocities[0] = (upper - startUpper) / stepTime;
                velocities[last] = (lower - startLower) / stepTime;

                for (int i = 1; i < last; i++)
                {
                    float t = (float)i / last;
                    Vector3 position = points[i];
                    bool isWet = input.hasWater && position.y < Mathf.LerpUnclamped(input.upperWater, input.lowerWater, t);

                    Vector3 velocity = velocities[i] + input.gravity * ((isWet ? wetScale : 1f) * stepTime);

                    // 저항: 유체 기준 상대 속도를 암시적으로 줄임 (감쇠율 = 줄 1m 의 저항 계수 / 줄 1m 의 질량)
                    if (linearDensity > 0f)
                    {
                        Vector3 fluid = isWet ? input.current : input.wind;
                        float speed = (velocity - fluid).magnitude;
                        double drag = isWet
                            ? RigFluid.GetLineNormalDrag(RigFluid.WaterDensity, RigFluid.WaterViscosity, diameter, speed)
                            : RigFluid.GetLineNormalDrag(RigFluid.AirDensity, RigFluid.AirViscosity, diameter, speed);
                        float rate = (float)(drag / linearDensity) * stepTime;
                        if (rate > 0f && float.IsFinite(rate))
                            velocity = (velocity + fluid * rate) / (1f + rate);
                    }

                    starts[i] = position;
                    points[i] = position + velocity * stepTime;
                }

                SolveSpacing(spacing);

                for (int i = 1; i < last; i++)
                {
                    float t = (float)i / last;
                    Vector3 start = starts[i];
                    Vector3 position = points[i];

                    // 수면 지지: 물보다 가벼운 줄이 물속에서 떠올라 수면을 넘으면 수면에 둠
                    if (floats && input.hasWater)
                    {
                        float water = Mathf.LerpUnclamped(input.upperWater, input.lowerWater, t);
                        if (start.y <= water && position.y > water)
                            position.y = water;
                    }

                    if (input.hasGround)
                    {
                        float ground = Mathf.LerpUnclamped(input.upperGround, input.lowerGround, t);
                        if (position.y < ground)
                            position.y = ground;
                    }

                    points[i] = position;
                    velocities[i] = (position - start) / stepTime;
                }
            }
        }

        // 이웃 점 간격을 spacing 이하로 (줄은 밀지 못하므로 당기기만 함). 양 끝은 고정.
        // 간격마다 따로 고치면(반복 8회) 체인이 1 ~ 2% 늘어난 채 남아 처짐이 깊게 나오므로, 당기는 간격들을 연립해서 풂:
        //   간격 k 의 당김 λ 를 미지수로 두면 이웃 간격끼리만 엮여 삼중대각 연립이 됨 (한 번에 풀림). 방향이 바뀌므로 몇 번 되풀이.
        //   당기는 간격 집합: 지난번에 당기던 간격 + 지금 늘어난 간격에서 시작해, 풀어 보고
        //   미는 쪽(λ > 0)으로 나온 간격은 빼고, 빠져 있는데 이웃이 당겨서 늘어날 간격은 넣고 다시 풂.
        //   (모든 간격을 넣고 시작하면 안 됨: 수직으로 늘어져 한 줄에 눌린 체인은 연립이 풀리지 않아 값이 튐.
        //    지금 늘어난 간격만 넣어도 안 됨: 거의 맞는 간격이 계산 오차로 빠져 체인이 멈추지 않고 떨림)
        void SolveSpacing(float spacing)
        {
            int last = pointCount - 1;
            for (int iteration = 0; iteration < Iterations; iteration++)
            {
                for (int k = 0; k < last; k++)
                {
                    Vector3 offset = points[k + 1] - points[k];
                    float distance = offset.magnitude;
                    bool hasDirection = distance > MinDistance;
                    normals[k] = hasDirection ? offset / distance : Vector3.zero;
                    stretches[k] = distance - spacing;
                    isActive[k] = hasDirection && (isActive[k] || stretches[k] > 0f);
                }

                for (int pass = 0; pass < ActivePassCount; pass++)
                {
                    SolveLambdas();

                    bool hasChange = false;
                    for (int k = 0; k < last; k++)
                    {
                        if (isActive[k])
                        {
                            if (lambdas[k] > PushTolerance)
                            {
                                isActive[k] = false;
                                hasChange = true;
                            }
                        }
                        else if (normals[k] != Vector3.zero && GetStretchAfter(k) > PushTolerance)
                        {
                            isActive[k] = true;
                            hasChange = true;
                        }
                    }
                    if (hasChange == false)
                        break;
                }

                // 간격 k 의 당김은 점 k 를 앞으로, 점 k + 1 을 뒤로 옮김 (양 끝은 그대로). 미는 쪽으로 남은 간격은 건너뜀.
                for (int k = 0; k < last; k++)
                {
                    if (isActive[k] == false || lambdas[k] > PushTolerance)
                        continue;

                    Vector3 correction = normals[k] * lambdas[k];
                    if (k > 0)
                        points[k] -= correction;
                    if (k + 1 < last)
                        points[k + 1] += correction;
                }
            }
        }

        // 빠져 있는 간격 k 가 이웃 간격의 당김을 적용한 뒤 늘어나 있을 길이 (m, 양수면 spacing 보다 김). 미는 쪽 이웃은 세지 않음.
        float GetStretchAfter(int k)
        {
            int count = pointCount - 1;
            float stretch = stretches[k];
            if (k > 0 && lambdas[k - 1] < 0f)
                stretch -= Vector3.Dot(normals[k - 1], normals[k]) * lambdas[k - 1];
            if (k + 1 < count && lambdas[k + 1] < 0f)
                stretch -= Vector3.Dot(normals[k], normals[k + 1]) * lambdas[k + 1];
            return stretch;
        }

        // 삼중대각 연립 A·λ = −늘어난 길이 를 풂 (Thomas 알고리즘). 빠진 간격은 λ = 0 이고 이웃과 엮이지 않음.
        // A 의 대각 = 두 끝 점의 역질량 합 (고정 끝 0, 나머지 1), 이웃 항 = −함께 쓰는 점의 역질량 × 두 간격 방향의 내적
        void SolveLambdas()
        {
            int count = pointCount - 1;
            for (int k = 0; k < count; k++)
            {
                if (isActive[k] == false)
                {
                    diagonals[k] = 1f;
                    lowers[k] = 0f;
                    uppers[k] = 0f;
                    lambdas[k] = 0f;
                    continue;
                }

                diagonals[k] = (k > 0 ? 1f : 0f) + (k + 1 < count ? 1f : 0f) + Compliance;
                lowers[k] = k > 0 && isActive[k - 1] ? -Vector3.Dot(normals[k - 1], normals[k]) : 0f;
                uppers[k] = k + 1 < count && isActive[k + 1] ? -Vector3.Dot(normals[k], normals[k + 1]) : 0f;
                lambdas[k] = -stretches[k];
            }

            // 앞으로 소거
            for (int k = 1; k < count; k++)
            {
                float pivot = diagonals[k - 1];
                if (Mathf.Abs(pivot) < MinDistance)
                    continue;

                float factor = lowers[k] / pivot;
                diagonals[k] -= factor * uppers[k - 1];
                lambdas[k] -= factor * lambdas[k - 1];
            }

            // 뒤로 대입
            for (int k = count - 1; k >= 0; k--)
            {
                float value = lambdas[k];
                if (k + 1 < count)
                    value -= uppers[k] * lambdas[k + 1];
                lambdas[k] = Mathf.Abs(diagonals[k]) > MinDistance ? value / diagonals[k] : 0f;
            }
        }

        void WriteOutput(in LineChainInput input)
        {
            int last = pointCount - 1;
            deviation = 0f;
            length = 0f;
            for (int i = 0; i < pointCount; i++)
            {
                deviation = Mathf.Max(deviation, Vector3.Distance(points[i], curve[i]));
                output[i] = Vector3.LerpUnclamped(points[i], curve[i], blend);

                // 계산 곡선과 처음 놓은 체인은 지면을 모르므로 결과에서 한 번 더 막음
                if (input.hasGround)
                    output[i].y = Mathf.Max(output[i].y, Mathf.LerpUnclamped(input.upperGround, input.lowerGround, (float)i / last));
            }

            // 양 끝은 늘 입력 위치
            output[0] = input.upper;
            output[last] = input.lower;
            for (int i = 0; i < last; i++)
                length += Vector3.Distance(output[i], output[i + 1]);
        }

        Vector3 GetTangent(int from, int to)
        {
            if (output == null || pointCount < 2)
                return Vector3.zero;

            // 끝 점과 겹친 점은 건너뜀
            int step = to > from ? 1 : -1;
            for (int i = to; i >= 0 && i < pointCount; i += step)
            {
                Vector3 offset = output[i] - output[from];
                float distance = offset.magnitude;
                if (distance > MinDistance)
                    return offset / distance;
            }
            return Vector3.zero;
        }
    }
}
