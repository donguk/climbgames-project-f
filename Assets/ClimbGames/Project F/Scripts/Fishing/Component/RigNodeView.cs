using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 장비 모델(찌·봉돌·도래·바늘)을 채비 물리의 노드에 맞춰 놓음. FishingRig 가 LateUpdate 에 부름.
    // - 위치: 보간한 노드 위치 (모델의 nodePoint 가 노드에 오게)
    // - 회전: 모델의 lineAxis 가 줄 방향(위쪽 줄 방향과 아래쪽 줄 반대 방향의 평균)을 따라감
    //   물에 뜨는 장비(찌)는 물에 닿아 있으면 똑바로 서고, 위쪽 줄이 당기는 만큼 그쪽으로 기움
    // - 회전 속도에 상한을 둠 (줄 방향이 갑자기 바뀌어도 모델이 튀지 않게)
    // Rigidbody·조인트를 쓰지 않음
    public class RigNodeView : MonoBehaviour
    {
        [Tooltip("모델 로컬에서 노드가 오는 점 (찌는 몸통 아래 끝)")]
        [SerializeField] private Vector3 nodePoint = Vector3.zero;
        [Tooltip("모델 로컬에서 위쪽 줄(로드 쪽)을 향하는 축")]
        [SerializeField] private Vector3 lineAxis = Vector3.up;
        [Tooltip("회전 속도 상한 (deg/s)")]
        [SerializeField, Range(30f, 3600f)] private float maxTurnSpeed = 720f;

        [Header("Float (찌)")]
        [Tooltip("물에 닿아 있으면 똑바로 섬")]
        [SerializeField] private bool standsOnWater;
        [Tooltip("위쪽 줄 장력이 이 값(N)일 때 가장 많이 기움")]
        [SerializeField, Min(0.001f)] private float tiltTension = 0.05f;
        [Tooltip("가장 많이 기울었을 때 각도 (deg)")]
        [SerializeField, Range(0f, 90f)] private float maxTilt = 40f;

        private bool hasPose;

        // 다음 Apply 에서 회전 속도 상한 없이 바로 맞춤 (처음 놓을 때, 순간 이동)
        public void Snap()
        {
            hasPose = false;
        }

        // position 노드 위치, toUpper 위쪽 노드 방향, toLower 아래쪽 노드 방향 (없으면 zero)
        // submersion 몸체가 물에 잠긴 비율 (0 ~ 1), upperTension 위쪽 구간 장력 (N)
        public void Apply(Vector3 position, Vector3 toUpper, Vector3 toLower, float submersion, float upperTension, float deltaTime)
        {
            if (position.IsFinite() == false)
                return;

            Vector3 axis = lineAxis.sqrMagnitude > 1e-8f ? lineAxis.normalized : Vector3.up;
            Vector3 target = GetTargetDirection(toUpper, toLower, submersion, upperTension);
            Quaternion rotation = transform.rotation;
            if (target.sqrMagnitude > 1e-8f)
            {
                // 지금 축에서 목표 방향으로 가는 가장 짧은 회전 (축 둘레로는 돌리지 않음)
                Quaternion goal = Quaternion.FromToRotation(rotation * axis, target) * rotation;
                float step = hasPose && deltaTime > 0f ? maxTurnSpeed * deltaTime : 360f;
                rotation = Quaternion.RotateTowards(rotation, goal, step);
            }

            transform.SetPositionAndRotation(position - rotation * Vector3.Scale(nodePoint, transform.lossyScale), rotation);
            hasPose = true;
        }

        Vector3 GetTargetDirection(Vector3 toUpper, Vector3 toLower, float submersion, float upperTension)
        {
            Vector3 upper = SafeNormalize(toUpper);
            Vector3 lower = SafeNormalize(toLower);
            Vector3 line = SafeNormalize(upper - lower);
            if (line.sqrMagnitude < 1e-8f)
                line = upper;

            if (standsOnWater == false || (submersion > 0f) == false)
                return line;

            // 물 위: 똑바로 선 자세에서 위쪽 줄 방향으로 장력만큼 기움
            float tilt = Mathf.Clamp01(MathUtility.NonNegative(upperTension) / tiltTension) * maxTilt;
            if (upper.sqrMagnitude < 1e-8f || tilt <= 0f)
                return Vector3.up;

            return Vector3.RotateTowards(Vector3.up, upper, tilt * Mathf.Deg2Rad, 0f);
        }

        static Vector3 SafeNormalize(Vector3 value)
        {
            if (value.IsFinite() == false)
                return Vector3.zero;

            float length = value.magnitude;
            return length > 1e-6f ? value / length : Vector3.zero;
        }
    }
}
