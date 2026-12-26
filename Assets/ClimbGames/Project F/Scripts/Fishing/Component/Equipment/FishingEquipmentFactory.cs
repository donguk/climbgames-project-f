using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 장비 스펙 → 프리팹 인스턴스 (값을 채워서). 채비 조합(RigSetup) 한 벌을 만들어 FishingRig 에 다는 것까지
    // - 채비의 거리는 프리팹 원점까지, FishingRig 의 거리는 물리점까지. 둘은 같고 구멍찌만 다름 (FishingLineItem.NodeOffset)
    public static class FishingEquipmentFactory
    {
        // 스펙의 프리팹을 만들고 값을 채움. 프리팹이 없거나 T 컴포넌트가 없거나 T 가 값을 받지 않으면 null
        // (AssetManager.Instantiate<T> 는 T 가 없을 때 만든 오브젝트를 씬에 남기므로 GameObject 로 받아 확인)
        public static T Create<T, TData>(FishingGearSpec<TData> spec, Transform parent) where T : FishingEquipment where TData : RigGearData, new()
        {
            GameObject instance = AssetManager.Instantiate(spec.prefab, parent);
            if (instance == null)
                return null;

            if (instance.TryGetComponent(out T equipment) == false)
            {
                Debug.LogError($"[FishingEquipmentFactory] 프리팹 {spec.prefab} 에 {typeof(T).Name} 이 없음");
                Object.Destroy(instance);
                return null;
            }

            if (equipment.SetData(spec.data) == false)
            {
                Debug.LogError($"[FishingEquipmentFactory] 프리팹 {spec.prefab} 의 {typeof(T).Name} 이 {typeof(TData).Name} 값을 받지 않음");
                Object.Destroy(instance);
                return null;
            }
            return equipment;
        }

        // 로드 · 릴 · 줄과 채비 장비를 모두 만들어 닮. rodParent 로드를 붙일 곳 (손)
        // 하나라도 만들거나 달지 못하면 false (나머지는 달림)
        public static bool AttachAll(FishingRig rig, FishingGear gear, RigSetup setup, Transform rodParent)
        {
            if (rig == null || gear == null || setup == null || setup.items == null)
                return false;

            Transform parent = rig.transform;
            var rod = Create<FishingRod, RodData>(gear.Rod, rodParent);
            if (rod != null)
                rod.transform.localPosition = Vector3.zero;
            bool isComplete = Keep(rod, rod != null && rig.Attach(rod));

            var line = Create<FishingLine, LineData>(gear.Line, parent);
            isComplete &= Keep(line, line != null && rig.Attach(line));

            var reel = Create<FishingReel, ReelData>(gear.Reel, parent);
            isComplete &= Keep(reel, reel != null && rig.Attach(reel));

            if (setup.useLeader)
            {
                var leader = Create<FishingLine, LineData>(new FishingLineSpec(setup.leaderLineId), parent);
                isComplete &= Keep(leader, leader != null && rig.Attach(leader, true));
            }

            return AttachItems(rig, setup, parent) && isComplete;
        }

        // 달린 장비를 모두 떼어 없앰. 채비 물리도 지움
        public static void RemoveAll(FishingRig rig)
        {
            rig.Clear();
            var equipments = new List<FishingEquipment>(rig.Equipments);
            for (int i = 0; i < equipments.Count; i++)
            {
                rig.Detach(equipments[i]);
                Object.Destroy(equipments[i].gameObject);
            }
        }

        // 줄에 다는 장비를 채비 목록 순서대로 닮
        static bool AttachItems(FishingRig rig, RigSetup setup, Transform parent)
        {
            bool isComplete = true;
            for (int i = 0; i < setup.items.Count; i++)
            {
                RigItem item = setup.items[i];
                if (item == null)
                    continue;

                FishingLineItem equipment = CreateItem(item, parent);
                isComplete &= Keep(equipment, equipment != null && rig.Attach(equipment, Mathf.Max(0f, item.distance + equipment.NodeOffset)));
            }
            return isComplete;
        }

        // 채비의 장비 하나 → 종류에 맞는 프리팹 인스턴스 (만들지 못하면 null)
        public static FishingLineItem CreateItem(RigItem item, Transform parent)
        {
            return item.kind switch
            {
                RigItemKind.Bobber => Create<FishingBobber, BobberData>(new FishingBobberSpec(item.specId), parent),
                RigItemKind.Stopper => Create<FishingStopper, RigItemData>(new FishingItemSpec(item.kind, item.specId), parent),
                _ => Create<FishingItem, RigItemData>(new FishingItemSpec(item.kind, item.specId), parent),
            };
        }

        // 달지 못한 인스턴스는 없앰
        static bool Keep(FishingEquipment equipment, bool isAttached)
        {
            if (equipment != null && isAttached == false)
            {
                Debug.LogWarning($"[FishingEquipmentFactory] {equipment.name} 을 채비에 달지 못함");
                Object.Destroy(equipment.gameObject);
            }
            return isAttached;
        }
    }
}
