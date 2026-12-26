using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 장비 모델 위에서 물리 모양(막대)을 정함: 찌 모델처럼 경첩 몸체로 푸는 장비에 붙임 (FishingBobber 아래의 Body)
    // - 모양은 꼬리 점 + 축(꼬리 → 머리) 위 거리로 저장함: 길이(꼬리 ~ 머리), 몸통 아래 · 위, 무게중심. 지름도 같은 모델 로컬 단위
    //   축 위 거리라서 점이 축 밖으로 나가지 않음. 미터로 바꿀 때 모델 크기(축 방향 · 수직 방향 배율)를 반영함
    // - 찌 컴포넌트(FishingBobber)가 채비에 달릴 때 GetShape 로 읽어 자기 값의 기하 · 무게중심을 덮음. 플레이 중 고치면 다시 읽음 (질량 · 부력은 데이터 그대로)
    // - 값이 범위 밖이면(IsValid false) 물리는 길이 · 몸통 · 지름 · 무게중심을 장비 데이터 값으로 씀. 화면은 꼬리 · 축만 쓰므로 그대로
    // 편집: 인스펙터 슬라이더, 씬 핸들(머리 · 몸통 · 무게중심 · 지름 · 꼬리), "모델에 맞추기" (RigModelShapeEditor)
    public class RigModelShape : MonoBehaviour
    {
        public const float MinLength = 0.001f;      // 꼬리 ~ 머리 길이 하한 (m)
        public const float MaxLength = 1f;          // 길이 상한 (m), 장비 데이터 경로와 같음
        public const float MaxDiameter = 0.2f;      // 지름 상한 (m), 장비 데이터 경로와 같음
        private const int GizmoSegments = 16;

        [Tooltip("모델 로컬에서 꼬리 끝 (찌고무 · 찌홀더에 붙는 점, 구멍찌는 아래 구멍)")]
        [SerializeField] private Vector3 tail = Vector3.zero;
        [Tooltip("모델 로컬에서 꼬리 → 머리 방향")]
        [SerializeField] private Vector3 axis = Vector3.up;
        [Tooltip("꼬리 ~ 머리 길이 (모델 로컬 단위)")]
        [SerializeField, Min(0f)] private float length = 0.238f;
        [Tooltip("꼬리에서 몸통(부력 구간) 아래 끝까지 (모델 로컬 단위)")]
        [SerializeField, Min(0f)] private float bodyStart = 0.116f;
        [Tooltip("꼬리에서 몸통(부력 구간) 위 끝까지 (모델 로컬 단위)")]
        [SerializeField, Min(0f)] private float bodyEnd = 0.175f;
        [Tooltip("꼬리에서 무게중심까지 (모델 로컬 단위)")]
        [SerializeField, Min(0f)] private float centerOfMass = 0.145f;
        [Tooltip("몸통 지름 (모델 로컬 단위)")]
        [SerializeField, Min(0f)] private float diameter = 0.038f;

        // 모델 로컬의 꼬리 점과 꼬리 → 머리 축 (단위 벡터, 축이 0 이면 zero)
        public Vector3 Tail => tail;
        public Vector3 Axis => axis.sqrMagnitude > 1e-12f ? axis.normalized : Vector3.zero;
        // GetShape 가 참인지 (물리가 이 모양을 쓰는지)
        public bool IsValid => GetShape(out _, out _, out _, out _, out _);

        // 모양을 미터로 구함 (모델 크기 반영): 꼬리 ~ 머리 길이, 꼬리에서 몸통 시작 · 몸통 길이, 지름, 꼬리에서 무게중심
        // 길이 1mm ~ 1m, 지름 0 초과 ~ 0.2m, 0 ≤ 몸통 아래 < 몸통 위 ≤ 길이, 0 ≤ 무게중심 ≤ 길이 가 아니면 false
        public bool GetShape(out float shapeLength, out float shapeBodyStart, out float shapeBodyLength, out float shapeDiameter, out float centerDistance)
        {
            GetScale(out float axisScale, out float sideScale);
            shapeLength = length * axisScale;
            shapeBodyStart = bodyStart * axisScale;
            shapeBodyLength = (bodyEnd - bodyStart) * axisScale;
            shapeDiameter = diameter * sideScale;
            centerDistance = centerOfMass * axisScale;

            return float.IsFinite(shapeLength) && float.IsFinite(shapeBodyStart) && float.IsFinite(shapeBodyLength)
                && float.IsFinite(shapeDiameter) && float.IsFinite(centerDistance)
                && shapeLength >= MinLength && shapeLength <= MaxLength
                && shapeDiameter > 0f && shapeDiameter <= MaxDiameter
                && bodyStart >= 0f && bodyEnd > bodyStart && bodyEnd <= length
                && centerOfMass >= 0f && centerOfMass <= length;
        }

        // 모델 로컬 1 이 월드에서 몇 m 인지: 축 방향, 축에 수직인 방향 (두 수직 방향 평균)
        public void GetScale(out float axisScale, out float sideScale)
        {
            Vector3 direction = Axis;
            if (direction == Vector3.zero)
            {
                axisScale = 0f;
                sideScale = 0f;
                return;
            }

            GetSideAxes(direction, out Vector3 side, out Vector3 front);
            axisScale = transform.TransformVector(direction).magnitude;
            sideScale = (transform.TransformVector(side).magnitude + transform.TransformVector(front).magnitude) * 0.5f;
        }

        // 축에 수직인 두 단위 벡터 (같은 공간)
        public static void GetSideAxes(Vector3 direction, out Vector3 side, out Vector3 front)
        {
            side = Vector3.Cross(direction, Mathf.Abs(direction.y) < 0.9f ? Vector3.up : Vector3.forward).normalized;
            front = Vector3.Cross(direction, side);
        }

        void OnValidate()
        {
            if (axis.sqrMagnitude <= 1e-12f || float.IsFinite(axis.sqrMagnitude) == false)
                axis = Vector3.up;
            length = float.IsFinite(length) ? Mathf.Max(0f, length) : 0f;
            bodyStart = float.IsFinite(bodyStart) ? Mathf.Clamp(bodyStart, 0f, length) : 0f;
            bodyEnd = float.IsFinite(bodyEnd) ? Mathf.Clamp(bodyEnd, bodyStart, length) : length;
            centerOfMass = float.IsFinite(centerOfMass) ? Mathf.Clamp(centerOfMass, 0f, length) : 0f;
            diameter = float.IsFinite(diameter) ? Mathf.Max(0f, diameter) : 0f;

            FishingBobber bobber = Application.isPlaying ? GetComponentInParent<FishingBobber>(true) : null;
            if (bobber != null && bobber.IsAttached)
                bobber.ReadModelShape();
        }

#if UNITY_EDITOR
        void OnDrawGizmosSelected()
        {
            Vector3 direction = Axis;
            if (direction == Vector3.zero)
                return;

            bool isValid = IsValid;
            Vector3 tailWorld = transform.TransformPoint(tail);
            Vector3 point(float distance) => transform.TransformPoint(tail + direction * distance);
            GetScale(out _, out float sideScale);
            float radius = diameter * sideScale * 0.5f;

            Gizmos.color = isValid ? Color.yellow : Color.red;
            Gizmos.DrawLine(tailWorld, point(length));
            Gizmos.DrawWireSphere(point(length), radius);

            // 몸통 원기둥: 아래 · 위 원과 옆선 4 개
            GetSideAxes(direction, out Vector3 sideLocal, out Vector3 frontLocal);
            Vector3 side = transform.TransformVector(sideLocal).normalized;
            Vector3 front = transform.TransformVector(frontLocal).normalized;
            Vector3 bottom = point(bodyStart);
            Vector3 top = point(bodyEnd);
            Gizmos.color = isValid ? Color.cyan : Color.red;
            for (int i = 0; i < GizmoSegments; i++)
            {
                float a = i * Mathf.PI * 2f / GizmoSegments;
                float b = (i + 1) * Mathf.PI * 2f / GizmoSegments;
                Vector3 from = (side * Mathf.Cos(a) + front * Mathf.Sin(a)) * radius;
                Vector3 to = (side * Mathf.Cos(b) + front * Mathf.Sin(b)) * radius;
                Gizmos.DrawLine(bottom + from, bottom + to);
                Gizmos.DrawLine(top + from, top + to);
                if (i % (GizmoSegments / 4) == 0)
                    Gizmos.DrawLine(bottom + from, top + from);
            }

            Gizmos.color = Color.magenta;
            Gizmos.DrawSphere(point(centerOfMass), radius * 0.3f);
            Gizmos.color = Color.white;
            Gizmos.DrawSphere(tailWorld, radius * 0.2f);
        }
#endif
    }
}
