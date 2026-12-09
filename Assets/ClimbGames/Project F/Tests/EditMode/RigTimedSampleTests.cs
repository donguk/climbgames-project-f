using NUnit.Framework;
using UnityEngine;

namespace ClimbGames.ProjectF.Tests
{
    // 프레임 기록 → 고정 스텝 시각 추정(TimedSample, TimedRotation) 검증
    public class RigTimedSampleTests
    {
        private const float FrameTime = 1f / 60f;
        private const float StepTime = 1f / 50f;
        private const float Speed = 1.5f;           // 등속 이동 속도 (m/s)
        private const float TurnSpeed = 90f;        // 등속 회전 속도 (도/s)
        private const float Duration = 2f;

        // Unity 순서 재현: 프레임 k 의 고정 스텝들(fixedTime ≤ time_k)이 먼저 돌고, 그 뒤 LateUpdate 에서 time_k 를 기록
        // 스텝마다 추정 위치의 이동량을 모아 돌려줌. live 가 true 면 추정 대신 마지막 기록(지금 값)을 그대로 읽음
        static float[] StepMoves(bool live)
        {
            var sample = new TimedSample(1f);
            var moves = new System.Collections.Generic.List<float>();
            int frames = Mathf.RoundToInt(Duration / FrameTime);
            int step = 1;
            bool hasPrevious = false;
            float previous = 0f;

            for (int k = 0; k <= frames; k++)
            {
                float time = k * FrameTime;
                for (; step * StepTime <= time; step++)
                {
                    if (sample.HasValue == false)
                        continue;

                    float x = live ? sample.Last.x : sample.Evaluate(step * StepTime).x;
                    if (hasPrevious)
                        moves.Add(x - previous);
                    previous = x;
                    hasPrevious = true;
                }

                sample.Record(new Vector3(Speed * time, 0f, 0f), time);
            }

            return moves.ToArray();
        }

        [Test]
        public void Evaluate_FrameRecordsGiveEvenStepMoves()
        {
            float expected = Speed * StepTime;
            float[] moves = StepMoves(false);
            Assert.Greater(moves.Length, 50);
            foreach (float move in moves)
                Assert.AreEqual(expected, move, expected * 0.01f, "스텝당 이동량이 고르지 않음");
        }

        [Test]
        public void LiveRead_FrameRecordsGiveUnevenStepMoves()
        {
            // 지금 문제의 재현: 지금 값을 그대로 읽으면 스텝당 1 또는 2 프레임치 이동(또는 0)
            float frameMove = Speed * FrameTime;
            float[] moves = StepMoves(true);
            float max = 0f;
            foreach (float move in moves)
                max = Mathf.Max(max, move);
            Assert.AreEqual(frameMove * 2f, max, frameMove * 0.01f);
        }

        [Test]
        public void Evaluate_InterpolatesAndCapsLookAhead()
        {
            var sample = new TimedSample(0f);
            sample.Record(Vector3.zero, 0f);
            sample.Record(new Vector3(1f, 2f, 0f), 1f);

            AssertVector(new Vector3(0.5f, 1f, 0f), sample.Evaluate(0.5f));
            AssertVector(new Vector3(1.5f, 3f, 0f), sample.Evaluate(1.5f));
            AssertVector(new Vector3(2f, 4f, 0f), sample.Evaluate(5f));      // 한 간격 넘게는 내다보지 않음
            AssertVector(Vector3.zero, sample.Evaluate(-3f));               // 앞 기록보다 이르면 앞 기록
        }

        [Test]
        public void Evaluate_FallsBackToLast()
        {
            var sample = new TimedSample(0.5f);
            Assert.IsFalse(sample.HasValue);

            // 기록 하나
            sample.Record(new Vector3(1f, 0f, 0f), 0f);
            Assert.IsTrue(sample.HasValue);
            AssertVector(new Vector3(1f, 0f, 0f), sample.Evaluate(1f));

            // 같은 시각 다시 기록: 마지막 값만 바뀌고 기록 수는 그대로
            sample.Record(new Vector3(0.9f, 0f, 0f), 0f);
            AssertVector(new Vector3(0.9f, 0f, 0f), sample.Evaluate(1f));

            // 유한하지 않은 값·시각은 무시
            sample.Record(new Vector3(float.NaN, 0f, 0f), 1f);
            sample.Record(Vector3.one, float.PositiveInfinity);
            AssertVector(new Vector3(0.9f, 0f, 0f), sample.Evaluate(1f));

            // 두 기록: 유한하지 않은 시각은 마지막 값
            sample.Record(new Vector3(1f, 0f, 0f), 1f);
            AssertVector(new Vector3(1.1f, 0f, 0f), sample.Evaluate(2f));
            AssertVector(new Vector3(1f, 0f, 0f), sample.Evaluate(float.NaN));

            // 순간 이동(한계 0.5m 초과): 내다보지 않음
            Assert.IsFalse(sample.IsJumping);
            sample.Record(new Vector3(5f, 0f, 0f), 2f);
            Assert.IsTrue(sample.IsJumping);
            AssertVector(new Vector3(5f, 0f, 0f), sample.Evaluate(3f));
            AssertVector(new Vector3(5f, 0f, 0f), sample.Evaluate(1.5f));

            // 초기화 뒤에는 기록 하나부터 다시 시작
            sample.Reset();
            Assert.IsFalse(sample.HasValue);
            sample.Record(Vector3.one, 4f);
            AssertVector(Vector3.one, sample.Evaluate(5f));
        }

        [Test]
        public void Rotation_FrameRecordsGiveEvenStepTurns()
        {
            var sample = new TimedRotation(45f);
            int frames = Mathf.RoundToInt(Duration / FrameTime);
            int step = 1;
            bool hasPrevious = false;
            Quaternion previous = Quaternion.identity;
            float expected = TurnSpeed * StepTime;
            int count = 0;

            for (int k = 0; k <= frames; k++)
            {
                float time = k * FrameTime;
                for (; step * StepTime <= time; step++)
                {
                    if (sample.HasValue == false)
                        continue;

                    Quaternion value = sample.Evaluate(step * StepTime);
                    if (hasPrevious)
                    {
                        Assert.AreEqual(expected, Quaternion.Angle(previous, value), expected * 0.02f, "스텝당 회전량이 고르지 않음");
                        count++;
                    }
                    previous = value;
                    hasPrevious = true;
                }

                sample.Record(Quaternion.Euler(0f, TurnSpeed * time, 0f), time);
            }

            Assert.Greater(count, 50);
        }

        [Test]
        public void Rotation_InterpolatesCapsAndFallsBack()
        {
            var sample = new TimedRotation(45f);
            Assert.IsFalse(sample.HasValue);
            AssertAngle(0f, sample.Last);

            sample.Record(Quaternion.identity, 0f);
            sample.Record(Quaternion.Euler(0f, 10f, 0f), 1f);
            AssertAngle(5f, sample.Evaluate(0.5f));
            // Unity 의 SlerpUnclamped 는 1 을 넘으면 근사라 10° 를 두 배 내다보면 0.08° 모자람 (프레임당 1 ~ 2° 에서는 0.001° 미만)
            AssertAngle(15f, sample.Evaluate(1.5f), 0.1f);
            AssertAngle(20f, sample.Evaluate(9f), 0.1f);     // 한 간격 넘게는 내다보지 않음
            AssertAngle(10f, sample.Evaluate(float.NaN));

            // 길이 0·NaN 쿼터니언은 무시
            sample.Record(new Quaternion(0f, 0f, 0f, 0f), 2f);
            sample.Record(new Quaternion(float.NaN, 0f, 0f, 1f), 2f);
            AssertAngle(15f, sample.Evaluate(1.5f), 0.1f);

            // 순간 회전(한계 45° 초과): 내다보지 않음
            Assert.IsFalse(sample.IsJumping);
            sample.Record(Quaternion.Euler(0f, 80f, 0f), 2f);
            Assert.IsTrue(sample.IsJumping);
            AssertAngle(80f, sample.Evaluate(3f));

            // 길이가 1 이 아닌 값은 정규화해 기록
            sample.Reset();
            sample.Record(new Quaternion(0f, 0f, 0f, 2f), 0f);
            Assert.AreEqual(1f, Mathf.Sqrt(Quaternion.Dot(sample.Last, sample.Last)), 1e-5f);
        }

        static void AssertVector(Vector3 expected, Vector3 actual)
        {
            Assert.Less(Vector3.Distance(expected, actual), 1e-4f, $"expected {expected} actual {actual}");
        }

        // y 축 회전 각(도)
        static void AssertAngle(float expected, Quaternion actual, float tolerance = 0.05f)
        {
            Assert.AreEqual(expected, Quaternion.Angle(Quaternion.identity, actual), tolerance);
            Assert.Less(Quaternion.Angle(Quaternion.Euler(0f, expected, 0f), actual), tolerance);
        }
    }
}
