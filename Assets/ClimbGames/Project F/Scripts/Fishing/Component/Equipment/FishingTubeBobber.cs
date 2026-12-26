using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 고무관에 꽂은 찌 (찌고무 + 고무 막대찌): Mount 의 고무관은 줄을 따라가고, 몸체는 관 끝에 꼬리가 꽂혀 찌 축을 향함
    public class FishingTubeBobber : FishingBobber
    {
        [Header("Mount")]
        [Tooltip("찌 꼬리가 꽂히는 자리: 고무관의 위 끝")]
        [SerializeField] private Transform joint;

        [Header("Body")]
        [Tooltip("줄 방향에서 찌 축으로 휘는 꼬리 튜브. 휘지 않는 찌면 비움")]
        [SerializeField] private BobberTail bendTail;

        protected override bool IsComplete => base.IsComplete && joint != null;

        internal override void Follow(Vector3 position, Vector3 toUpper, Vector3 toLower, Vector3 bodyAxis, float deltaTime)
        {
            Vector3 axis = PlaceMount(position, toUpper, toLower, bodyAxis, deltaTime);
            Vector3 tail = joint.position;
            // 몸체는 튜브가 휜 만큼 비켜남
            Vector3 bend = bendTail != null ? bendTail.Bend(transform.up, axis, deltaTime) : Vector3.zero;
            PlaceBody(tail + bend, axis);
            if (bendTail != null)
                bendTail.Apply(tail);
        }
    }
}
