using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 로드: 파워 · 적정 채비 무게로 휨 표를 만들고(FishingRodBender), 본을 휘어 보임
    // 휨 표는 지금 크기(스케일)로 만들어지므로 손에 붙인 뒤 채비에 달아야 함
    public class FishingRod : FishingSlotEquipment<RodData>
    {
        [SerializeField] private GameObject model;
        [SerializeField] private Transform poleTip;
        [SerializeField] private FishingRodBender bender;

        protected GameObject Model => model;
        public Transform PoleTip => poleTip;
        public FishingRodBender Bender => bender;
    }
}
