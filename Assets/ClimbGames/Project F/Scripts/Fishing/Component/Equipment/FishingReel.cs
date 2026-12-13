using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 릴: 최대 드랙(노브 범위)과 최대 감기 속도
    // 지금 드랙은 플레이어가 노브로 정함 (PlayerModel.DragKg → FishingRig.SetDrag): 여기서는 보기만
    // 드랙은 채비 물리의 릴(ReelModel)에서 동작. 장력이 드랙 힘을 넘으면 넘은 만큼 줄이 풀림 (풀림 속도 · 감기 효율은 물리 결과)
    public class FishingReel : FishingSlotEquipment<ReelData>
    {
        [Tooltip("지금 드랙 (kg): 줄 장력이 이 값을 넘으면 줄이 풀림")]
        [SerializeField, ReadOnly] private float dragKg;

        internal void ShowDrag(float kg)
        {
            dragKg = kg;
        }
    }
}
