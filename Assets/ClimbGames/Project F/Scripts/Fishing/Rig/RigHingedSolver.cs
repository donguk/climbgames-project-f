using Unity.Mathematics;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 경첩 몸체(RigHingedBody)를 줄과 같은 XPBD 반복 안에서 강체로 풂 (RigSimulation.Step 이 부름)
    // - 예측 (Integrate): HingedBodyForce 가 쌓은 힘 · 토크로 속도 · 각속도를 구하고 위치 · 축을 옮김
    //   저항 · 수면 스프링 · 수면 감쇠 · 굽힘 감쇠 · 굽힘 강성 · 줄 정렬 강성은 암시적 (질량 · 관성 분모에 더함)
    // - 줄 풀이 앞뒤 (BeginLineSolve, EndLineSolve): 줄을 푸는 동안 연결구의 풀이 역질량을 "연결구 + 몸체" 값으로 바꿔 둠
    //   줄이 연결구 무게(0.1g)만 보고 풀면, 뒤이은 이음 풀이가 80배 무거운 찌(8g) 쪽으로 연결구를 되돌려 줄이 어긋나고, 그 어긋남이 속도가 되어 줄 점이 떨렸음
    //   줄이 몸통을 지나면 위 줄은 머리(위 구멍)를 당김: 연결구와 몸체를 한 덩어리로 보고 위 구멍의 역질량과 두 구멍이 서로 옮기는 양까지 구해 둠 (RigNode.holeInverse, holeCross)
    // - 반복마다 (Solve): 꼬리 ↔ 연결구 점 이음, 머리 ↔ 땅 접촉 · 마찰을 InnerIterations 번 번갈아 풂
    //   몸체 한 점을 n 방향으로 옮길 때의 일반화 역질량 1/m + |a × n|² / I (a: 무게중심 → 그 점)
    //   I 는 예측이 쓴 회전 관성(굽힘 감쇠 · 강성 포함, turnInertia): 감쇠를 뺀 관성을 쓰면 이음이 힘보다 몸체를 더 돌려, 줄에 당겨 기운 찌의 정지 각도가 감쇠만큼 어긋났음 (24° 가 19°)
    //   연결구는 노드의 풀이 역질량(저항 · 빠른 노드 감쇠 포함, 고정 노드는 0)으로 움직임
    //   머리 접촉: 땅 아래로 간 깊이만큼 법선으로 밀고(노드 지면 접촉과 같음), 서브스텝 시작 뒤 미끄러진 거리가 민 깊이 × 마찰 계수 안이면 다 되돌림 (정지 마찰, 위치)
    //   한도를 넘으면 되돌리지 않고, 반복 뒤 미끄러지는 머리의 접선 속도를 마찰 계수 × 법선 충격만큼 줄임 (동적 마찰, 속도)
    // - 반복 뒤 (UpdateVelocity): 위치 · 축 변화로 속도 · 각속도를 구함
    internal static class RigHingedSolver
    {
        private const double MaxTurnPerStep = 0.5;  // 예측에서 한 서브스텝에 도는 각도 상한 (rad): 기본 서브스텝 2.5ms 에서 200 rad/s (힘 토크가 명시적이라 아주 빠른 회전은 자름)
        private const int InnerIterations = 2;      // 반복 한 번에 이음 · 머리 접촉을 번갈아 푸는 횟수
        private const double MinWeight = 1e-12;     // 일반화 역질량 하한 (이보다 작으면 풀지 않음)

        // 스텝 시작: 머리 자리의 수면 · 지면 · 바람 · 물살을 조회
        public static void Sample(RigHingedBody body, IFishingEnvironment environment)
        {
            body.hasWater = false;
            body.hasGround = false;
            body.wind = double3.zero;
            body.current = double3.zero;
            if (environment == null)
                return;

            double3 head = body.HeadPoint;
            if (RigMath.IsFinite(head) == false)
                return;

            EnvironmentSample sample = environment.Sample(RigMath.ToVector(head));
            if (sample.HasWater && float.IsFinite(sample.WaterHeight))
            {
                body.hasWater = true;
                body.waterHeight = sample.WaterHeight;
            }

            if (sample.HasGround && float.IsFinite(sample.GroundHeight))
            {
                Vector3 normal = sample.GroundNormal;
                bool isValid = normal.IsFinite() && normal.sqrMagnitude > 1e-12f && normal.y > 0f;
                body.hasGround = true;
                body.groundPoint = new double3(head.x, sample.GroundHeight, head.z);
                body.groundNormal = isValid ? math.normalize(RigMath.ToDouble(normal)) : new double3(0.0, 1.0, 0.0);
            }

            if (sample.Wind.IsFinite())
                body.wind = RigMath.ToDouble(sample.Wind);
            if (sample.Current.IsFinite())
                body.current = RigMath.ToDouble(sample.Current);
        }

        // 스텝 시작 (줄 점을 넣고 빼기 전): 줄이 몸통을 지나면 연결구에 위 구멍(머리)을 둠
        public static void PrepareLineHole(RigHingedBody body)
        {
            RigNode node = body.node;
            node.hasLineHole = body.IsLinePassing;
            node.holeStart = body.HeadPoint;
            UpdateLineHole(body);
        }

        // 서브스텝 시작: 쌓인 힘 · 계수와 접촉 기록을 비움 (힘 모듈보다 먼저)
        public static void Prepare(RigHingedBody body)
        {
            body.force = double3.zero;
            body.torque = double3.zero;
            body.drag = 0.0;
            body.fluid = double3.zero;
            body.surfaceStiffness = 0.0;
            body.surfaceDamping = 0.0;
            body.lineStiffness = 0.0;
            body.turnInertia = body.Inertia;
            body.contactPush = 0.0;
            body.contactImpulse = 0.0;
            body.isHeadOnGround = false;
            body.isHeadHeld = false;
        }

        // 예측: 속도 · 각속도를 구하고 위치 · 축을 옮김 (힘 모듈 뒤, 노드 예측과 같은 자리)
        public static void Integrate(RigHingedBody body, double deltaTime)
        {
            LiftHead(body);
            if (body.node.hasLineHole)
            {
                double3 lineForce = body.node.holeForce;
                body.force += lineForce;
                body.torque += math.cross(body.HeadPoint - body.position, lineForce);
                body.node.holeStart = body.HeadPoint;
            }
            body.stepPosition = body.position;
            body.stepDirection = body.direction;
            body.headStart = body.HeadPoint;

            // 병진: (m + dt·저항 [+ dt·수면 감쇠 + dt²·수면 스프링]) v' = m v + dt (힘 + 저항 × 유체 속도 [+ 수면 감쇠 × 물살])
            double mass = body.Mass;
            double drag = body.drag;
            double3 momentum = body.velocity * mass + (body.force + body.fluid * drag) * deltaTime;
            double denominator = mass + deltaTime * drag;
            double vertical = denominator + deltaTime * body.surfaceDamping + deltaTime * deltaTime * body.surfaceStiffness;
            momentum.y += deltaTime * body.surfaceDamping * body.current.y;
            double3 velocity = new double3(momentum.x / denominator, momentum.y / vertical, momentum.z / denominator);
            if (RigMath.IsFinite(velocity) == false)
                velocity = double3.zero;

            // 회전 (무게중심 둘레): (I + dt·c + dt²·k) ω' = I ω + dt τ, 축 방향 성분은 버림
            double inertia = body.Inertia;
            double3 axis = body.direction;
            double3 omega = body.angularVelocity;
            double turnDenominator = inertia + deltaTime * body.BendDamping + deltaTime * deltaTime * (body.BendStiffness + body.lineStiffness);
            body.turnInertia = turnDenominator;
            omega = (omega * inertia + body.torque * deltaTime) / turnDenominator;
            omega -= axis * math.dot(omega, axis);
            if (RigMath.IsFinite(omega) == false)
                omega = double3.zero;
            double speed = math.length(omega);
            double maxSpeed = MaxTurnPerStep / deltaTime;
            if (speed > maxSpeed)
                omega *= maxSpeed / speed;

            // 위치: 꼬리가 곧게 움직이고 무게중심은 꼬리 둘레로 돈 자리 (무게중심을 곧게 옮기면 이음 풀이가 구심 방향 어긋남을 되돌리며
            // 진자에서 에너지를 뺐음: 감쇠 없는 찌에서 감쇠비 약 0.025)
            double3 nextAxis = RigMath.Rotate(axis, omega * deltaTime);
            double3 swing = (nextAxis - axis - math.cross(omega, axis) * deltaTime) * body.CenterOfMass;
            body.velocity = velocity;
            body.angularVelocity = omega;
            body.position = body.stepPosition + velocity * deltaTime + swing;
            body.direction = nextAxis;
        }

        // 줄 풀이 앞: 꼬리와 연결구를 맞추고, 연결구의 풀이 역질량을 몸체까지 합친 값으로 바꿈 (고정 연결구는 그대로)
        // 합친 값을 구할 수 없으면 바꾸지 않음 (줄이 연결구만 보고 풂)
        public static void BeginLineSolve(RigHingedBody body)
        {
            RigNode node = body.node;
            body.isInLineSolve = false;
            node.hasLineHole = body.IsLinePassing;
            if (node.IsKinematic && node.hasLineHole == false)
                return;

            // 이음의 역질량. 고정 연결구는 풀이 역질량이 0 이라 합친 값도 0 (꼬리는 그대로, 위 구멍만 움직임)
            double3x3 tailInverse = GetTailInverse(body);
            double3x3 joint = math.inverse(node.solveInverse + tailInverse);
            double3x3 combined = node.IsKinematic ? default : math.inverse(math.inverse(node.solveInverse) + math.inverse(tailInverse));
            double3 impulse = math.mul(joint, node.position - body.TailPoint);
            if (RigMath.IsFinite(combined) == false || RigMath.IsFinite(impulse) == false)
            {
                node.hasLineHole = false;       // 이번 반복은 위 줄도 연결구 한 점으로 풂
                return;
            }

            node.position -= math.mul(node.solveInverse, impulse);
            ApplyImpulse(body, -body.direction * body.CenterOfMass, impulse);

            body.nodeInverse = node.solveInverse;
            node.solveInverse = combined;
            body.isInLineSolve = true;
            if (node.hasLineHole)
                BeginLineHole(body, joint);
        }

        // 위 구멍을 당길 때의 역질량: 몸체가 자유로울 때의 값에서 이음이 연결구를 끌고 가는 몫을 뺌
        static void BeginLineHole(RigHingedBody body, double3x3 joint)
        {
            RigNode node = body.node;
            double3 arm = body.HeadPoint - body.position;
            double3x3 cross = GetCrossInverse(body, -body.direction * body.CenterOfMass, arm);
            node.holeImpulse = double3.zero;
            node.holeCross = math.mul(math.mul(body.nodeInverse, joint), cross);
            node.holeInverse = GetPointInverse(body, arm) - math.mul(math.mul(math.transpose(cross), joint), cross);
            if (RigMath.IsFinite(node.holeCross) == false || RigMath.IsFinite(node.holeInverse) == false)
                node.hasLineHole = false;
            UpdateLineHole(body);
        }

        // 줄 풀이 뒤: 연결구의 풀이 역질량을 되돌리고, 줄이 연결구를 옮긴 만큼 꼬리를 따라 옮김
        // (줄은 합친 무게로 풀었으므로 연결구는 그 자리에 두고 몸체만 움직임)
        public static void EndLineSolve(RigHingedBody body)
        {
            if (body.isInLineSolve == false)
                return;

            RigNode node = body.node;
            node.solveInverse = body.nodeInverse;
            body.isInLineSolve = false;

            if (node.hasLineHole && RigMath.IsFinite(node.holeImpulse))
                ApplyImpulse(body, body.HeadPoint - body.position, node.holeImpulse);

            double3 impulse = math.mul(math.inverse(GetTailInverse(body)), node.position - body.TailPoint);
            if (RigMath.IsFinite(impulse))
                ApplyImpulse(body, -body.direction * body.CenterOfMass, impulse);
            UpdateLineHole(body);
        }

        // 반복마다 (줄 · 노드 접촉 뒤): 이음과 머리 접촉을 번갈아 풂
        public static void Solve(RigHingedBody body)
        {
            for (int i = 0; i < InnerIterations; i++)
            {
                SolveJoint(body);
                SolveHead(body);
            }
            UpdateLineHole(body);
        }

        // 반복 뒤: 위치 · 축 변화로 속도 · 각속도, 받침 힘
        // 값이 망가져 서브스텝 시작 상태로 되돌렸으면 false (RigSimulation 이 되돌림 횟수에 셈)
        public static bool UpdateVelocity(RigHingedBody body, double deltaTime)
        {
            bool isValid = RigMath.IsFinite(body.position) && RigMath.IsFinite(body.direction)
                && math.abs(math.lengthsq(body.direction) - 1.0) < 1e-6;
            double3 velocity = (body.position - body.stepPosition) / deltaTime;
            double3 turn = math.cross(body.stepDirection, body.direction);
            double size = math.length(turn);
            double angle = math.atan2(size, math.dot(body.stepDirection, body.direction));
            double3 omega = size > 1e-12 ? turn / size * (angle / deltaTime) : double3.zero;

            if (isValid == false || RigMath.IsFinite(velocity) == false || RigMath.IsFinite(omega) == false)
            {
                // 보호: 값이 망가지면 서브스텝 시작 상태로 되돌리고 멈춤
                body.position = RigMath.IsFinite(body.stepPosition) ? body.stepPosition : double3.zero;
                body.direction = math.lengthsq(body.stepDirection) > 0.5 && RigMath.IsFinite(body.stepDirection) ? body.stepDirection : new double3(0.0, 1.0, 0.0);
                body.velocity = double3.zero;
                body.angularVelocity = double3.zero;
                body.groundSupport = 0.0;
                UpdateLineHole(body);
                return false;
            }

            // 저장하는 각속도도 예측과 같은 상한으로 자름: 이음이 크게 돌린 서브스텝(연결구가 몸체 길이만큼 튐)의 값이
            // 머리 미끄럼 속도를 부풀려 마찰이 과하게 깎지 않게 (위치는 이미 반영됨)
            double speed = math.length(omega);
            double maxSpeed = MaxTurnPerStep / deltaTime;
            if (speed > maxSpeed)
                omega *= maxSpeed / speed;

            body.velocity = velocity;
            body.angularVelocity = omega;
            double support = body.contactImpulse / (deltaTime * deltaTime);
            body.groundSupport = math.isfinite(support) ? support : 0.0;
            ApplySlideFriction(body, deltaTime);
            UpdateLineHole(body);
            return true;
        }

        // 연결구의 위 구멍 자리 · 속도를 몸체 머리에 맞춤
        static void UpdateLineHole(RigHingedBody body)
        {
            if (body.node.hasLineHole == false)
                return;

            double3 arm = body.HeadPoint - body.position;
            body.node.holeOffset = body.position + arm - body.node.position;
            body.node.holeVelocity = body.velocity + math.cross(body.angularVelocity, arm);
        }

        // 동적 마찰 (속도): 미끄러지는 머리(정지 마찰 한도를 넘음)의 접선 속도를 마찰 계수 × 법선 충격만큼 줄임 (멈추는 데까지만)
        static void ApplySlideFriction(RigHingedBody body, double deltaTime)
        {
            if (body.isHeadOnGround == false || body.isHeadHeld || body.hasGround == false)
                return;

            double3 normal = RigMath.SafeNormalize(body.groundNormal);
            if (math.lengthsq(normal) < 0.5)
                return;

            double3 arm = body.direction * (body.Shape.Length - (double)body.CenterOfMass);
            double3 head = body.velocity + math.cross(body.angularVelocity, arm);
            double3 slide = head - normal * math.dot(head, normal);
            double speed = math.length(slide);
            if ((speed > 1e-12) == false || double.IsInfinity(speed))
                return;

            double3 tangent = slide / speed;
            double weight = GetWeight(body, arm, tangent);
            if ((weight > MinWeight) == false || double.IsInfinity(weight))
                return;

            double impulse = math.min(body.Material.GroundFriction * body.contactImpulse / deltaTime, speed / weight);
            if ((impulse > 0.0) == false || double.IsInfinity(impulse))
                return;

            body.velocity -= tangent * (impulse / body.Mass);
            body.angularVelocity -= GetTurn(body, arm, tangent * impulse);
        }

        // 꼬리 ↔ 연결구: 거리 0 (꼬리를 연결구에, 연결구를 꼬리에)
        static void SolveJoint(RigHingedBody body)
        {
            RigNode node = body.node;
            double3 arm = -body.direction * body.CenterOfMass;
            double3 error = body.position + arm - node.position;
            double distance = math.length(error);
            if ((distance > 1e-12) == false || double.IsInfinity(distance))
                return;

            double3 normal = error / distance;
            double3 nodeMove = math.mul(node.solveInverse, normal);  // 고정 노드는 0
            double weight = math.dot(normal, nodeMove) + GetWeight(body, arm, normal);
            if ((weight > MinWeight) == false || double.IsInfinity(weight))
                return;

            double impulse = distance / weight;
            node.position += nodeMove * impulse;
            ApplyImpulse(body, arm, -normal * impulse);
        }

        // 머리 ↔ 땅: 지면 평면 아래로 간 머리(지름의 구)를 법선으로 밀고, 민 깊이 × 마찰 계수 안에서 미끄럼을 되돌림
        static void SolveHead(RigHingedBody body)
        {
            if (body.hasGround == false)
                return;

            double3 normal = RigMath.SafeNormalize(body.groundNormal);
            if (math.lengthsq(normal) < 0.5)
                return;

            double radius = 0.5 * body.Shape.Diameter;
            double3 arm = body.direction * (body.Shape.Length - (double)body.CenterOfMass);
            double height = math.dot(body.position + arm - body.groundPoint, normal) - radius;
            if (math.isfinite(height) == false)
                return;

            if (height < 0.0)
            {
                double depth = -height;
                double weight = GetWeight(body, arm, normal);
                if ((weight > MinWeight) == false || double.IsInfinity(weight))
                    return;

                double impulse = depth / weight;
                ApplyImpulse(body, arm, normal * impulse);

                body.contactPush += depth;
                body.contactImpulse += impulse;
                body.isHeadOnGround = true;
            }

            if (body.isHeadOnGround == false)
                return;

            // 정지 마찰 (위치): 서브스텝 시작 뒤 미끄러진 거리가 민 깊이 × 마찰 계수 안이면 다 되돌려 머리를 그 자리에 둠
            // 넘으면 되돌리지 않고 미끄러짐 (UpdateVelocity 가 동적 마찰로 속도를 줄임)
            // 되돌린 거리를 합해 한도에서 빼면, 이음 풀이가 머리를 옮길 때마다 한도를 써서 정지 마찰 안에서도 머리가 기어갔음 (경사 10°, 팁 내림)
            double limit = body.Material.GroundFriction * body.contactPush;

            arm = body.direction * (body.Shape.Length - (double)body.CenterOfMass);
            double3 move = body.position + arm - body.headStart;
            double3 slide = move - normal * math.dot(move, normal);
            double length = math.length(slide);
            if ((length > 1e-12) == false || double.IsInfinity(length))
            {
                body.isHeadHeld = true;
                return;
            }

            body.isHeadHeld = length <= limit;
            if (body.isHeadHeld == false)
                return;

            // 미끄러진 만큼만 정확히 되돌리고 머리 높이는 그대로 둠 (3×3): 접선 방향 충격 하나로 되돌리면 찌가 돌며 머리가 땅에 조금 묻히고,
            // 다음 서브스텝의 LiftHead 가 꼬리 둘레로 돌려 올리며 머리를 내리막으로 밀어, 멈춘 찌가 기어갔음 (경사 25° 에서 30초에 3 ~ 5mm)
            double3 hold = math.mul(math.inverse(GetPointInverse(body, arm)), -slide);
            if (RigMath.IsFinite(hold) == false)
                return;

            ApplyImpulse(body, arm, hold);
            body.contactImpulse = math.max(0.0, body.contactImpulse + math.dot(hold, normal));
        }

        // 서브스텝을 시작할 때 이미 땅 아래인 머리(땅 높이가 바뀜, 땅 아래로 옮김, 머리 자리를 새로 조회함)를 꼬리를 중심으로 돌려 올림
        // 속도로 바꾸지 않고 연결구도 움직이지 않음: 접촉 풀이로 밀어내면 이음이 가벼운 연결구를 그만큼 끌어 속도가 튐 (11cm 묻힌 머리에서 연결구 12.9 m/s)
        static void LiftHead(RigHingedBody body)
        {
            if (body.hasGround == false)
                return;

            double3 normal = RigMath.SafeNormalize(body.groundNormal);
            if (math.lengthsq(normal) < 0.5)
                return;

            double length = body.Shape.Length;
            double radius = 0.5 * body.Shape.Diameter;
            double3 tail = body.TailPoint;
            double tailHeight = math.dot(tail - body.groundPoint, normal);
            double rise = math.dot(body.direction, normal);
            double wanted = math.clamp((radius - tailHeight) / length, -1.0, 1.0);
            if ((rise < wanted) == false)
                return;

            double3 tangent = RigMath.SafeNormalize(body.direction - normal * rise);
            if (math.lengthsq(tangent) < 0.5)
                return;

            double3 axis = RigMath.SafeNormalize(tangent * math.sqrt(math.max(0.0, 1.0 - wanted * wanted)) + normal * wanted);
            if (math.lengthsq(axis) < 0.5)
                return;

            body.direction = axis;
            body.position = tail + axis * body.CenterOfMass;
        }

        // 무게중심에서 arm 만큼 떨어진 점을 direction 으로 옮길 때의 일반화 역질량
        static double GetWeight(RigHingedBody body, double3 arm, double3 direction)
        {
            double3 lever = math.cross(arm, direction);
            lever -= body.direction * math.dot(lever, body.direction);     // 축을 도는 회전은 없음
            return 1.0 / body.Mass + math.lengthsq(lever) / body.turnInertia;
        }

        // 꼬리를 아무 방향으로나 옮길 때의 일반화 역질량 (3×3)
        static double3x3 GetTailInverse(RigHingedBody body) => GetPointInverse(body, -body.direction * body.CenterOfMass);

        // 축 위의 점(무게중심에서 arm)을 아무 방향으로나 옮길 때의 일반화 역질량 (3×3): 1/m·E + (|a|²·E − a·aᵀ) / I (축 방향 팔이라 축을 도는 회전은 없음)
        static double3x3 GetPointInverse(RigHingedBody body, double3 arm)
        {
            double3x3 outer = new double3x3(arm * arm.x, arm * arm.y, arm * arm.z);
            return double3x3.identity * (1.0 / body.Mass) + (double3x3.identity * math.lengthsq(arm) - outer) / body.turnInertia;
        }

        // 축 위의 점 b 에 준 충격이 축 위의 점 a 를 옮기는 양 (3×3): 1/m·E + ((a·b)·E − b·aᵀ) / I
        static double3x3 GetCrossInverse(RigHingedBody body, double3 a, double3 b)
        {
            double3x3 outer = new double3x3(b * a.x, b * a.y, b * a.z);
            return double3x3.identity * (1.0 / body.Mass) + (double3x3.identity * math.dot(a, b) - outer) / body.turnInertia;
        }

        // 무게중심에서 arm 만큼 떨어진 점에 위치 충격(impulse, kg·m)을 줌: 무게중심이 옮겨지고 축이 돎
        static void ApplyImpulse(RigHingedBody body, double3 arm, double3 impulse)
        {
            body.position += impulse / body.Mass;
            body.direction = RigMath.Rotate(body.direction, GetTurn(body, arm, impulse));
        }

        static double3 GetTurn(RigHingedBody body, double3 arm, double3 impulse)
        {
            double3 turn = math.cross(arm, impulse) / body.turnInertia;
            return turn - body.direction * math.dot(turn, body.direction);
        }
    }
}
