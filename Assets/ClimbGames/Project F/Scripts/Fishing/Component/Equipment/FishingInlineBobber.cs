using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 줄이 몸통을 지나는 찌 (구멍찌): Mount 없이 통째로 찌 축을 따라감
    // - 원점은 몸통 가운데, 물리점은 꼬리(아래 구멍). 로드 쪽 화면 줄은 위 구멍으로 들어감
    public class FishingInlineBobber : FishingBobber
    {
        [Header("Body")]
        [Tooltip("위 구멍: 로드 쪽 화면 줄이 여기서 몸통으로 들어감 (아래 구멍은 모델 모양의 꼬리)")]
        [SerializeField] private Transform lineHole;

        public Transform LineHole => lineHole;
        // 화면 줄을 위 구멍 · 꼬리에서 끊음: 달린 데이터가 몸통 통과
        public bool IsLinePassing => Attachment != null && Attachment.IsLinePassing;
        public override float NodeOffset => Vector3.Dot(TailPoint, BodyAxis) * transform.lossyScale.y;
        protected override bool IsComplete => base.IsComplete && lineHole != null;
        // 원점에서 본 꼬리 점과 꼬리 → 머리 축
        private Vector3 TailPoint => transform.InverseTransformPoint(Body.TransformPoint(Shape.Tail));
        private Vector3 BodyAxis => transform.InverseTransformDirection(Body.TransformDirection(Shape.Axis));

        internal override void Follow(Vector3 position, Vector3 toUpper, Vector3 toLower, Vector3 bodyAxis, float deltaTime)
        {
            Place(position, bodyAxis, TailPoint, BodyAxis, 360f);
        }
    }
}
