using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 장비 모델(찌·연결구·봉돌·도래·바늘)을 채비 물리에 맞춰 놓음. FishingRig 가 LateUpdate 에 부름.
    // - 줄 위 장비 (Apply): 위치는 보간한 노드 위치 (모델의 nodePoint 가 노드에 오게),
    //   회전은 모델의 lineAxis 가 줄 방향(위쪽 줄 방향과 아래쪽 줄 반대 방향의 평균)을 따라감. 회전 속도에 상한을 둠 (줄 방향이 갑자기 바뀌어도 모델이 튀지 않게)
    // - 경첩 몸체 장비 (ApplyDirection, 찌): nodePoint(꼬리)가 연결구 노드에, lineAxis 가 물리가 푼 축(꼬리 → 머리)에 맞음. 물리 축이 이미 매끄러워 상한을 두지 않음
    // - 같은 오브젝트에 모델 모양(RigModelShape)이 있고 값이 맞으면 nodePoint · lineAxis 대신 그 꼬리 · 꼬리 → 머리 축을 씀 (물리 모양과 같은 축)
    // Rigidbody·조인트를 쓰지 않음
    public class RigNodeView : MonoBehaviour
    {
        [Tooltip("모델 로컬에서 노드가 오는 점 (찌는 꼬리 끝)")]
        [SerializeField] private Vector3 nodePoint = Vector3.zero;
        [Tooltip("모델 로컬에서 위쪽 줄(로드 쪽)을 향하는 축. 찌는 꼬리 → 머리 축")]
        [SerializeField] private Vector3 lineAxis = Vector3.up;
        [Tooltip("회전 속도 상한 (deg/s, 줄 위 장비만)")]
        [SerializeField, Range(30f, 3600f)] private float maxTurnSpeed = 720f;

        private bool hasPose;
        private RigModelShape modelShape;   // 같은 오브젝트의 모델 모양 (없으면 null)

        // 다음 Apply 에서 회전 속도 상한 없이 바로 맞춤 (처음 놓을 때, 순간 이동)
        public void Snap()
        {
            hasPose = false;
        }

        // 줄 위 장비: position 노드 위치, toUpper 위쪽 노드 방향, toLower 아래쪽 노드 방향 (없으면 zero)
        public void Apply(Vector3 position, Vector3 toUpper, Vector3 toLower, float deltaTime)
        {
            if (position.IsFinite() == false)
                return;

            Vector3 upper = SafeNormalize(toUpper);
            Vector3 target = SafeNormalize(upper - SafeNormalize(toLower));
            if (target.sqrMagnitude < 1e-8f)
                target = upper;

            Quaternion rotation = transform.rotation;
            if (target.sqrMagnitude > 1e-8f)
            {
                // 지금 축에서 목표 방향으로 가는 가장 짧은 회전 (축 둘레로는 돌리지 않음)
                Quaternion goal = Quaternion.FromToRotation(rotation * GetAxis(), target) * rotation;
                float step = hasPose && deltaTime > 0f ? maxTurnSpeed * deltaTime : 360f;
                rotation = Quaternion.RotateTowards(rotation, goal, step);
            }

            Place(position, rotation);
        }

        // 경첩 몸체 장비: position 연결구 노드 위치, direction 물리 축 (꼬리 → 머리, zero 면 회전 그대로)
        public void ApplyDirection(Vector3 position, Vector3 direction)
        {
            if (position.IsFinite() == false)
                return;

            Quaternion rotation = transform.rotation;
            Vector3 target = SafeNormalize(direction);
            if (target.sqrMagnitude > 1e-8f)
                rotation = Quaternion.FromToRotation(rotation * GetAxis(), target) * rotation;

            Place(position, rotation);
        }

        void Awake()
        {
            TryGetComponent(out modelShape);
        }

        // 모델 모양이 있고 값이 맞을 때만 그 꼬리 · 축을 씀 (물리 FishingRig.AttachHinged 와 같은 판정)
        bool UsesModelShape()
        {
            return modelShape != null && modelShape.IsValid;
        }

        Vector3 GetAxis()
        {
            Vector3 axis = UsesModelShape() ? modelShape.Axis : lineAxis;
            return axis.sqrMagnitude > 1e-8f ? axis.normalized : Vector3.up;
        }

        Vector3 GetNodePoint()
        {
            return UsesModelShape() ? modelShape.Tail : nodePoint;
        }

        void Place(Vector3 position, Quaternion rotation)
        {
            transform.SetPositionAndRotation(position - rotation * Vector3.Scale(GetNodePoint(), transform.lossyScale), rotation);
            hasPose = true;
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
