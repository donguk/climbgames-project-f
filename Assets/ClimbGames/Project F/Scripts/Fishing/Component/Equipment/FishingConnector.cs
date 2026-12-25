using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 찌 연결구 (찌고무 · 구멍 · 찌홀더): 찌(FishingBobber)가 매달림
    // 찌홀더는 줄이 지나는 관(+Y 가 로드 쪽)이 줄을 따라가고, 다리(+Z)가 찌 쪽으로 돌고, 다리 끝 고리에 걸린 스냅이 찌와 일직선으로 놓임
    public class FishingConnector : FishingLineItem<ConnectorData>
    {
        private const float LegTurnSpeed = 720f;    // 다리가 찌 쪽으로 도는 속도 상한 (deg/s)

        [Tooltip("찌홀더의 스냅 (원점이 다리 끝 고리의 가운데, 여기서 꺾임). 찌홀더가 아니면 비움")]
        [SerializeField] private Transform snap;
        [Tooltip("스냅 끝에 찌 고리가 걸리는 자리 (스냅의 자식). +Y 가 찌 쪽, +Z 가 찌 고리 구멍 방향")]
        [SerializeField] private Transform floatEye;

        private Quaternion snapRestRotation;        // 관에서 본 스냅의 기본 회전 (다리와 일직선)
        private Vector3 snapRestAxis;               // 관에서 본 스냅의 기본 방향

        // 찌 고리가 걸리는 자리. 찌홀더가 아니면 null (찌를 노드에 바로 놓음)
        internal Transform FloatEye => snap != null ? floatEye : null;

        // 줄에 직접 달리는 모델: 줄이 몸통을 지나면 찌, 아니면 연결구 (찌는 옆에 매달림). 채비의 거리는 이 모델의 가운데까지
        public FishingLineItem GetLineModel(FishingBobber bobber)
        {
            return Data.IsLinePassing && bobber != null ? bobber : this;
        }

        private void Awake()
        {
            if (FloatEye == null)
                return;

            Quaternion toLocal = Quaternion.Inverse(transform.rotation);
            snapRestRotation = toLocal * snap.rotation;
            snapRestAxis = toLocal * floatEye.up;
        }

        internal override void Follow(Vector3 position, Vector3 toUpper, Vector3 toLower, Vector3 bodyAxis, float deltaTime)
        {
            base.Follow(position, toUpper, toLower, bodyAxis, deltaTime);
            if (FloatEye == null || position.IsFinite() == false || bodyAxis.IsFinite() == false)
                return;

            // 찌가 없으면 스냅이 아래로 늘어짐
            Vector3 axis = bodyAxis != Vector3.zero ? bodyAxis : Vector3.down;
            TurnLeg(axis, deltaTime);
            // 매번 기본 방향에서 돌려 스냅이 비틀리지 않음
            Quaternion holder = transform.rotation;
            snap.rotation = Quaternion.FromToRotation(holder * snapRestAxis, axis) * holder * snapRestRotation;
        }

        // 관 둘레로 돌려 다리가 찌 쪽을 보게 함. 찌가 줄과 나란해질수록 천천히 돌아 방향이 흔들리지 않음
        void TurnLeg(Vector3 direction, float deltaTime)
        {
            Vector3 axis = transform.up;
            Vector3 across = Vector3.ProjectOnPlane(direction, axis);
            float size = across.magnitude;
            if (size < 0.01f)
                return;

            float maxAngle = LegTurnSpeed * Mathf.Min(size, 1f) * deltaTime;
            float angle = Mathf.Clamp(Vector3.SignedAngle(transform.forward, across, axis), -maxAngle, maxAngle);
            transform.rotation = Quaternion.AngleAxis(angle, axis) * transform.rotation;
        }
    }
}
