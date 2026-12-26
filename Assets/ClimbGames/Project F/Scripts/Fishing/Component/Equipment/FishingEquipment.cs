using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 채비(FishingRig)에 달고 떼는 장비: 값(RigGearData)을 인스펙터에 보임
    // - 교체하는 장비 (FishingSlotEquipment): 로드 · 릴 · 줄. 자리마다 하나
    // - 줄에 다는 장비 (FishingLineItem): 봉돌 · 도래 · 바늘 · 찌 · 수중찌 · 찌멈춤. 물리 노드를 따라가는 모델을 가짐
    // - 값은 달기 전에 장비 스펙에서 채움 (FishingEquipmentFactory). 플레이 중 인스펙터에서 고치면 다음 물리 스텝 전에 적용되고, 스펙에는 되적지 않음
    // - 달기 · 떼기 · 값 적용은 FishingRig 가 함. 여기서는 "바뀜" 표시만
    public abstract class FishingEquipment : MonoBehaviour
    {
        private FishingRig rig;
        private bool isChanged;

        public abstract RigGearData GearData { get; }
        // 달려 있는 채비 (떼어 있으면 null)
        public FishingRig Rig => rig;
        public bool IsAttached => rig != null;
        // 마지막으로 적용한 뒤 값이 바뀌었는지
        internal bool IsChanged => isChanged;

        // 값을 통째로 바꿈 (복사해서 가짐). 이 장비의 데이터 종류가 아니면 false
        public abstract bool SetData(RigGearData value);

        internal void OnAttached(FishingRig rig)
        {
            this.rig = rig;
            isChanged = false;
        }

        internal virtual void OnDetached()
        {
            rig = null;
        }

        internal void ClearChanged()
        {
            isChanged = false;
        }

        // 값이 바뀜: 달려 있으면 FishingRig 가 다음 스텝 전에 적용
        protected void MarkChanged()
        {
            isChanged = true;
        }

        // 떼지 않고 없앤 경우: 채비가 없어진 장비를 들고 있지 않게
        protected virtual void OnDestroy()
        {
            if (rig != null)
                rig.OnEquipmentDestroyed(this);
        }

#if UNITY_EDITOR
        protected virtual void OnValidate()
        {
            MarkChanged();
        }
#endif
    }
}
