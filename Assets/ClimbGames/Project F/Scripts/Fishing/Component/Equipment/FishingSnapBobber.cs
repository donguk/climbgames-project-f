using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 스냅에 찌 고리를 건 찌 (찌홀더 + 고리 막대찌): Mount 의 관은 줄을 따라가고, 다리는 찌 쪽으로 돌고, 스냅은 찌와 일직선으로 놓임
    public class FishingSnapBobber : FishingBobber
    {
        private const float LegTurnSpeed = 720f;    // 다리가 찌 쪽으로 도는 속도 상한 (deg/s)

        [Header("Mount")]
        [Tooltip("스냅 (원점이 다리 끝 고리의 가운데, 여기서 꺾임)")]
        [SerializeField] private Transform snap;
        [Tooltip("찌 고리가 걸리는 스냅 끝 (스냅의 자식, +Y 가 찌 쪽, +Z 가 찌 고리 구멍 방향)")]
        [SerializeField] private Transform joint;

        private Quaternion snapRestRotation;        // 원점에서 본 스냅의 기본 회전 (다리와 일직선)
        private Vector3 snapRestAxis;               // 원점에서 본 스냅의 기본 방향

        protected override bool IsComplete => base.IsComplete && snap != null && joint != null;

        protected override void Awake()
        {
            base.Awake();
            if (IsComplete == false)
                return;

            Quaternion toLocal = Quaternion.Inverse(transform.rotation);
            snapRestRotation = toLocal * snap.rotation;
            snapRestAxis = toLocal * joint.up;
        }

        internal override void Follow(Vector3 position, Vector3 toUpper, Vector3 toLower, Vector3 bodyAxis, float deltaTime)
        {
            Vector3 axis = PlaceMount(position, toUpper, toLower, bodyAxis, deltaTime);
            TurnLeg(axis, deltaTime);
            // 매번 기본 방향에서 돌려 스냅이 비틀리지 않음
            Quaternion holder = transform.rotation;
            snap.rotation = Quaternion.FromToRotation(holder * snapRestAxis, axis) * holder * snapRestRotation;

            // 찌 고리를 스냅 끝에. 찌 축 둘레로도 돌려 고리가 스냅에 직각으로 걸림
            PlaceBody(joint.position, axis);
            float turn = Vector3.SignedAngle(Vector3.ProjectOnPlane(Body.forward, axis), joint.forward, axis);
            Body.RotateAround(joint.position, axis, turn);
        }

        // 관(줄 방향) 둘레로 돌려 다리(+Z)가 찌 쪽을 보게 함. 찌가 줄과 나란해질수록 천천히 돌아 방향이 흔들리지 않음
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
