using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 찌: 연결구에 꼬리로 매달림 (자리는 연결구를 따라감). 연결구의 줄이 지나는 곳이 몸통 통과(ConnectorData.IsLinePassing)면 구멍찌: 줄이 몸통을 지남
    // - 화면: 모델 모양(RigModelShape)의 꼬리가 연결구 노드에, 꼬리 → 머리 축이 물리가 푼 축에 맞음
    // - 찌홀더에 걸리면 찌 고리는 스냅 끝(FishingConnector.FloatEye). 고무 막대찌는 꼬리 튜브(BobberTail)가 줄 방향에서 찌 축으로 휨
    // - 물리: 모델 모양 값이 맞으면 길이 · 몸통 · 지름 · 무게중심은 모델 값으로 채움 (질량 · 부력은 그대로)
    [RequireComponent(typeof(RigModelShape))]
    public class FishingBobber : FishingLineItem<BobberData>
    {
        [Tooltip("구멍찌의 위 구멍: 줄이 몸통을 지나는 연결구(구멍)에 매달리면 로드 쪽 화면 줄이 여기서 몸통으로 들어감 (아래 구멍은 꼬리). 비우면 꼬리")]
        [SerializeField] private Transform lineHole;

        [Tooltip("고무 막대찌의 휘는 꼬리 튜브. 없으면 비움")]
        [SerializeField] private BobberTail bendTail;

        private RigModelShape shape;
        private FishingConnector connector;     // 매달린 연결구 (떼어 있으면 null)

        // 구멍찌의 위 구멍 (없으면 null)
        public Transform LineHole => lineHole;
        // 줄이 몸통을 지나는 구멍찌로 그림: 위 구멍이 있고 줄이 몸통을 지나는 연결구에 매달림
        public bool IsLinePassing => lineHole != null && Attachment != null && Attachment.IsLinePassing;
        protected override Vector3 NodePoint => Shape.Tail;
        private RigModelShape Shape => shape != null ? shape : shape = GetComponent<RigModelShape>();

        internal void SetConnector(FishingConnector value)
        {
            connector = value;
        }

        internal override void OnDetached()
        {
            base.OnDetached();
            connector = null;
        }

        // 모델 모양을 값에 옮김: 채비에 달 때, 플레이 중 모델 모양을 고쳤을 때
        internal void ReadModelShape()
        {
            if (Shape.GetShape(out float length, out float bodyStart, out float bodyLength, out float diameter, out float centerOfMass) == false)
            {
                Debug.LogWarning($"[FishingBobber] {name} 의 모델 모양(RigModelShape) 값이 범위 밖이라 장비 데이터 모양을 씀");
                return;
            }

            Data.SetModelShape(length, bodyStart, bodyLength, diameter, centerOfMass);
            MarkChanged();
        }

        // 물리 축이 이미 매끄러워 회전 속도 상한을 두지 않음. 연결구를 먼저 놓은 뒤에 부름 (채비에 단 순서)
        internal override void Follow(Vector3 position, Vector3 toUpper, Vector3 toLower, Vector3 bodyAxis, float deltaTime)
        {
            Vector3 axis = SafeNormalize(bodyAxis);
            Vector3 tail = position + axis * (Attachment != null ? Attachment.LinkLength : 0f);
            Transform eye = connector != null ? connector.FloatEye : null;
            if (eye != null && axis != Vector3.zero && eye.position.IsFinite())
            {
                PlaceOnEye(eye, axis);
                return;
            }

            Vector3 line = GetLineDirection(toUpper, toLower);
            if (bendTail == null || axis == Vector3.zero || line == Vector3.zero)
            {
                Place(tail, axis, Shape.Tail, Shape.Axis, 360f);
                return;
            }

            Place(tail + bendTail.Bend(line, axis, deltaTime), axis, Shape.Tail, Shape.Axis, 360f);
            bendTail.Apply(tail);
        }

        // 찌 고리를 스냅 끝에 걺: 찌 축 둘레로도 돌려 고리가 스냅에 직각으로 걸림
        void PlaceOnEye(Transform eye, Vector3 axis)
        {
            Place(eye.position, axis, Shape.Tail, Shape.Axis, 360f);
            float turn = Vector3.SignedAngle(Vector3.ProjectOnPlane(transform.forward, axis), eye.forward, axis);
            transform.RotateAround(eye.position, axis, turn);
        }
    }
}
