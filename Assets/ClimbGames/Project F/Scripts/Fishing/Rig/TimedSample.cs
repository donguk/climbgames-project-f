using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 프레임마다 바뀌는 위치를 시각과 함께 최근 두 개 기록해, 다른 시각(고정 스텝)의 값을 추정
    // 두 기록 사이는 보간하고, 마지막 기록 뒤로는 기록 간격의 MaxAhead 배까지만 내다봄
    // (프레임마다 움직이는 대상을 고정 스텝에서 그대로 읽으면, 스텝 사이 프레임 수(1 또는 2)에 따라 스텝당 이동량이 두 배로 튐)
    public struct TimedSample
    {
        public const float MaxAhead = 1f;   // 마지막 기록 뒤로 내다보는 최대 길이 (기록 간격 배)

        private Vector3 previous;
        private Vector3 last;
        private float previousTime;
        private float lastTime;
        private int count;                  // 기록 수 (0 ~ 2)
        private float jumpLimit;            // 두 기록 사이 이동이 이보다 크면(m) 순간 이동으로 보고 내다보지 않음 (0 이하면 제한 없음)

        public bool HasValue => count > 0;
        // 마지막 기록 값 (기록이 없으면 zero)
        public Vector3 Last => last;
        // 최근 두 기록 사이 이동이 순간 이동 한계를 넘음 (이때 Evaluate 는 마지막 값)
        public bool IsJumping => count == 2 && jumpLimit > 0f && (last - previous).sqrMagnitude > jumpLimit * jumpLimit;

        public TimedSample(float jumpLimit)
        {
            this = default;
            this.jumpLimit = float.IsFinite(jumpLimit) ? jumpLimit : 0f;
        }

        // 값과 시각(초)을 기록. 유한하지 않으면 무시, 마지막 기록보다 늦지 않은 시각이면 마지막 값만 바꿈
        public void Record(Vector3 value, float time)
        {
            if (value.IsFinite() == false || float.IsFinite(time) == false)
                return;

            if (count > 0 && time <= lastTime)
            {
                last = value;
                return;
            }

            previous = last;
            previousTime = lastTime;
            last = value;
            lastTime = time;
            count = Mathf.Min(count + 1, 2);
        }

        // time(초)의 추정 값. 기록이 하나뿐이거나 추정할 수 없으면 마지막 값
        public Vector3 Evaluate(float time)
        {
            if (count < 2 || float.IsFinite(time) == false)
                return last;

            float interval = lastTime - previousTime;
            if (interval <= 0f || float.IsFinite(interval) == false)
                return last;
            if (IsJumping)
                return last;

            float ratio = Mathf.Clamp((time - previousTime) / interval, 0f, 1f + MaxAhead);
            Vector3 value = Vector3.LerpUnclamped(previous, last, ratio);
            return value.IsFinite() ? value : last;
        }

        public void Reset()
        {
            count = 0;
            previous = Vector3.zero;
            last = Vector3.zero;
        }
    }

    // TimedSample 의 회전판: 두 기록 사이는 구면 보간, 마지막 기록 뒤로는 기록 간격의 MaxAhead 배까지만 내다봄
    public struct TimedRotation
    {
        public const float MaxAhead = TimedSample.MaxAhead;

        private Quaternion previous;
        private Quaternion last;
        private float previousTime;
        private float lastTime;
        private int count;
        private float jumpAngle;            // 두 기록 사이 회전이 이보다 크면(도) 순간 이동으로 보고 내다보지 않음 (0 이하면 제한 없음)

        public bool HasValue => count > 0;
        // 마지막 기록 값 (기록이 없으면 identity)
        public Quaternion Last => count > 0 ? last : Quaternion.identity;
        // 최근 두 기록 사이 회전이 순간 이동 한계를 넘음 (이때 Evaluate 는 마지막 값)
        public bool IsJumping => count == 2 && jumpAngle > 0f && Quaternion.Angle(previous, last) > jumpAngle;

        public TimedRotation(float jumpAngle)
        {
            this = default;
            this.jumpAngle = float.IsFinite(jumpAngle) ? jumpAngle : 0f;
        }

        public void Record(Quaternion value, float time)
        {
            if (IsValid(value) == false || float.IsFinite(time) == false)
                return;

            value = Quaternion.Normalize(value);
            if (count > 0 && time <= lastTime)
            {
                last = value;
                return;
            }

            previous = last;
            previousTime = lastTime;
            last = value;
            lastTime = time;
            count = Mathf.Min(count + 1, 2);
        }

        public Quaternion Evaluate(float time)
        {
            if (count < 2 || float.IsFinite(time) == false)
                return Last;

            float interval = lastTime - previousTime;
            if (interval <= 0f || float.IsFinite(interval) == false)
                return last;
            if (IsJumping)
                return last;

            float ratio = Mathf.Clamp((time - previousTime) / interval, 0f, 1f + MaxAhead);
            Quaternion value = Quaternion.SlerpUnclamped(previous, last, ratio);
            return IsValid(value) ? Quaternion.Normalize(value) : last;
        }

        public void Reset()
        {
            count = 0;
            previous = Quaternion.identity;
            last = Quaternion.identity;
        }

        // 유한하고 길이가 0 이 아닌 쿼터니언
        static bool IsValid(Quaternion value)
        {
            float size = value.x * value.x + value.y * value.y + value.z * value.z + value.w * value.w;
            return float.IsFinite(size) && size > 1e-12f;
        }
    }
}
