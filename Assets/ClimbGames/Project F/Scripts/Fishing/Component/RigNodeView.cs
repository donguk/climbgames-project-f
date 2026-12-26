using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 채비 물리의 노드를 따라가는 장비: 모델을 보간한 노드 위치 · 줄 방향에 맞춤. FishingRig 가 LateUpdate 에 부름
    // - 프리팹 원점이 줄에 달리는 자리, 위쪽(+Y)이 로드 쪽 줄. 원점이 다른 모델은 프리팹 안의 자식으로 넣고 자식 위치를 옮김
    // - 화면 줄이 묶이는 점이 노드와 다르면(도래의 위 · 아래 고리) upperTie · lowerTie 로 둠. 물리 노드는 그대로
    // - 회전은 위쪽 줄 방향과 아래쪽 줄 반대 방향의 평균을 따라감. 회전 속도에 상한을 둠 (줄 방향이 갑자기 바뀌어도 모델이 튀지 않게)
    // Rigidbody·조인트를 쓰지 않음
    public abstract class RigNodeView : FishingEquipment
    {
        private const float MaxTurnSpeed = 3600f;   // 회전 속도 상한 (deg/s): 손에 매달린 짧은 줄 끝 바늘이 크게 흔들릴 때 1400 까지 돎

        [Header("Line Ties")]
        [Tooltip("로드 쪽 줄이 묶이는 점 (화면 줄만). 비우면 노드 위치")]
        [SerializeField] private Transform upperTie;
        [Tooltip("바늘 쪽 줄이 묶이는 점 (화면 줄만). 비우면 노드 위치. 로드 쪽 점과 다르면 화면 줄이 이 장비에서 끊겨 두 가닥으로 그려짐 (도래)")]
        [SerializeField] private Transform lowerTie;

        private bool hasPose;

        public Transform UpperTie => upperTie;
        public Transform LowerTie => lowerTie;
        // 로드 쪽 줄과 바늘 쪽 줄이 다른 점에 묶여, 화면 줄을 이 장비에서 끊음
        public bool SplitsLine => upperTie != null && lowerTie != null && upperTie != lowerTie;

        // 다음 Follow 에서 회전 속도 상한 없이 바로 맞춤 (처음 놓을 때, 순간 이동)
        internal void Snap()
        {
            hasPose = false;
        }

        // position 노드 위치, toUpper 위쪽 노드 방향, toLower 아래쪽 노드 방향 (없으면 zero), bodyAxis 노드에 붙은 경첩 몸체의 축 (꼬리 → 머리, 없으면 zero)
        internal virtual void Follow(Vector3 position, Vector3 toUpper, Vector3 toLower, Vector3 bodyAxis, float deltaTime)
        {
            Vector3 direction = GetLineDirection(toUpper, toLower);
            float maxAngle = hasPose && deltaTime > 0f ? MaxTurnSpeed * deltaTime : 360f;
            Place(position, direction, Vector3.zero, Vector3.up, maxAngle);
        }

        // 노드에서 줄 방향 (로드 쪽): 위쪽 줄 방향과 아래쪽 줄 반대 방향의 평균. 정할 수 없으면 zero
        protected static Vector3 GetLineDirection(Vector3 toUpper, Vector3 toLower)
        {
            Vector3 upper = SafeNormalize(toUpper);
            Vector3 direction = SafeNormalize(upper - SafeNormalize(toLower));
            return direction != Vector3.zero ? direction : upper;
        }

        // 모델 로컬의 점 nodePoint 가 position 에, 축 axis 가 direction 을 향하게 놓음 (direction 이 zero 면 회전은 그대로)
        // maxAngle 이번에 돌 수 있는 각 (deg)
        protected void Place(Vector3 position, Vector3 direction, Vector3 nodePoint, Vector3 axis, float maxAngle)
        {
            if (Align(transform, position, direction, nodePoint, axis, maxAngle))
                hasPose = true;
        }

        // target 로컬의 점 point 가 position 에, 축 axis 가 direction 을 향하게 놓음. position 이 유한하지 않으면 그대로 두고 false
        protected static bool Align(Transform target, Vector3 position, Vector3 direction, Vector3 point, Vector3 axis, float maxAngle)
        {
            if (position.IsFinite() == false)
                return false;

            Quaternion rotation = target.rotation;
            Vector3 goalAxis = SafeNormalize(direction);
            if (goalAxis != Vector3.zero)
            {
                // 지금 축에서 목표 방향으로 가는 가장 짧은 회전 (축 둘레로는 돌리지 않음)
                Quaternion goal = Quaternion.FromToRotation(rotation * axis, goalAxis) * rotation;
                rotation = Quaternion.RotateTowards(rotation, goal, maxAngle);
            }

            target.SetPositionAndRotation(position - rotation * Vector3.Scale(point, target.lossyScale), rotation);
            return true;
        }

        protected static Vector3 SafeNormalize(Vector3 value)
        {
            if (value.IsFinite() == false)
                return Vector3.zero;

            float length = value.magnitude;
            return length > 1e-6f ? value / length : Vector3.zero;
        }
    }
}
