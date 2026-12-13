using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 교체하는 장비 (로드 · 릴 · 줄): 채비에 자리가 하나씩 있어 떼고 다른 것을 닮
    public abstract class FishingSlotEquipment<TData> : FishingEquipment where TData : RigGearData, new()
    {
        [SerializeField] private TData data = new TData();

        public TData Data => data;
        public override RigGearData GearData => data;

        public override bool SetData(RigGearData value)
        {
            if (value == null || value.GetType() != typeof(TData))
                return false;

            data = (TData)value.Clone();
            MarkChanged();
            return true;
        }
    }
}
