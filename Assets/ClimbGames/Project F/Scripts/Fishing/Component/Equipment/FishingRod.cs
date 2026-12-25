using System.Collections.Generic;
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
        [Tooltip("릴 발 윗면이 닿는 점. 릴 모델이 이 위치 · 회전을 따라감 (FishingReel)")]
        [SerializeField] private Transform reelSeat;
        [Tooltip("줄이 지나는 가이드 (손잡이 → 끝 순서, 끝 가이드 포함). 로드 휨 뼈의 자식이라 휘면 같이 움직임 (화면 줄만)")]
        [SerializeField] private Transform[] lineGuides = new Transform[0];

        protected GameObject Model => model;
        public Transform PoleTip => poleTip;
        public FishingRodBender Bender => bender;
        public Transform ReelSeat => reelSeat;
        public IReadOnlyList<Transform> LineGuides => lineGuides;
        // 줄이 로드에서 나오는 점 (화면): 끝 가이드 링. 가이드가 없으면 로드 막대 끝
        public Transform LineTip
        {
            get
            {
                for (int i = lineGuides.Length - 1; i >= 0; i--)
                {
                    if (lineGuides[i] != null)
                        return lineGuides[i];
                }
                return poleTip;
            }
        }
    }
}
