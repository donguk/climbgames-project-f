using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 장비 스펙 → 프리팹 인스턴스 (값을 채워서). 채비 조합(RigSetup) 한 벌을 만들어 FishingRig 에 다는 것까지
    // - 채비의 거리는 모델 가운데까지, FishingRig 의 거리는 물리점까지: 달 때 GetNodeDistance 로 바꿈
    public static class FishingEquipmentFactory
    {
        private const float ConnectorTolerance = 0.001f;    // 찌와 연결구를 같은 자리로 보는 거리 차 (m)

        // 스펙의 프리팹을 만들고 값을 채움. 프리팹이 없거나 T 컴포넌트가 없거나 T 의 데이터 종류가 아니면 null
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
                Debug.LogError($"[FishingEquipmentFactory] 프리팹 {spec.prefab} 의 {typeof(T).Name} 은 {typeof(TData).Name} 을 쓰지 않음");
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
                rig.Detach(equipments[i]);      // 찌는 연결구와 함께 이미 떨어졌을 수 있음
                Object.Destroy(equipments[i].gameObject);
            }
        }

        // 채비의 거리(바늘에서 model 가운데까지의 줄 길이) → 물리점까지의 거리 (m). 바늘은 재기 시작하는 곳이라 그대로
        static float GetNodeDistance(RigItem item, FishingLineItem model)
        {
            if (item.kind == RigItemKind.Hook || model == null || model.GetLineExtent(out float bottom, out float top) == false)
                return item.distance;
            return Mathf.Max(0f, item.distance - (bottom + top) * 0.5f);
        }

        // 줄에 묶는 장비를 먼저, 찌를 나중에 매닮 (연결구가 있어야 매닮). 구멍 연결구는 찌로 자리를 재므로 찌는 먼저 만들어 둠
        static bool AttachItems(FishingRig rig, RigSetup setup, Transform parent)
        {
            bool isComplete = true;
            var connectors = new List<(FishingConnector equipment, float distance)>();
            var bobbers = new List<(FishingBobber equipment, RigItem item)>();
            for (int i = 0; i < setup.items.Count; i++)
            {
                RigItem item = setup.items[i];
                if (item == null || item.kind != RigItemKind.Bobber)
                    continue;

                var bobber = Create<FishingBobber, BobberData>(new FishingBobberSpec(item.specId), parent);
                if (bobber != null)
                    bobbers.Add((bobber, item));
                else
                    isComplete = false;
            }

            for (int i = 0; i < setup.items.Count; i++)
            {
                RigItem item = setup.items[i];
                if (item == null || item.kind == RigItemKind.Bobber)
                    continue;

                if (item.kind == RigItemKind.Connector)
                {
                    isComplete &= AttachConnector(rig, item, parent, bobbers, connectors) != null;
                    continue;
                }

                if (item.kind == RigItemKind.Stopper)
                {
                    var stopper = Create<FishingStopper, RigItemData>(new FishingItemSpec(item.kind, item.specId), parent);
                    isComplete &= Keep(stopper, stopper != null && rig.Attach(stopper, GetNodeDistance(item, stopper)));
                    continue;
                }

                var equipment = Create<FishingItem, RigItemData>(new FishingItemSpec(item.kind, item.specId), parent);
                isComplete &= Keep(equipment, equipment != null && rig.Attach(equipment, GetNodeDistance(item, equipment)));
            }

            for (int i = 0; i < bobbers.Count; i++)
                isComplete &= AttachBobber(rig, bobbers[i].equipment, bobbers[i].item, parent, bobbers, connectors);
            return isComplete;
        }

        static FishingConnector AttachConnector(FishingRig rig, RigItem item, Transform parent, List<(FishingBobber equipment, RigItem item)> bobbers,
            List<(FishingConnector equipment, float distance)> connectors)
        {
            FishingBobber bobber = null;
            for (int i = 0; i < bobbers.Count && bobber == null; i++)
            {
                if (Mathf.Abs(bobbers[i].item.distance - item.distance) < ConnectorTolerance)
                    bobber = bobbers[i].equipment;
            }

            var connector = Create<FishingConnector, ConnectorData>(new FishingConnectorSpec(item.specId), parent);
            if (Keep(connector, connector != null && rig.Attach(connector, GetNodeDistance(item, connector.GetLineModel(bobber)))) == false)
                return null;

            connectors.Add((connector, item.distance));
            return connector;
        }

        // 찌: 같은 거리의 빈 연결구에 매닮. 연결구가 없으면 기본 연결구(찌고무)를 만들고 경고, 모두 차 있으면 찌를 버리고 경고
        static bool AttachBobber(FishingRig rig, FishingBobber bobber, RigItem item, Transform parent, List<(FishingBobber equipment, RigItem item)> bobbers,
            List<(FishingConnector equipment, float distance)> connectors)
        {
            FishingConnector connector = null;
            bool hasOccupied = false;
            for (int i = 0; i < connectors.Count && connector == null; i++)
            {
                if (Mathf.Abs(connectors[i].distance - item.distance) >= ConnectorTolerance)
                    continue;
                if (connectors[i].equipment.Attachment.Child == null)
                    connector = connectors[i].equipment;
                else
                    hasOccupied = true;
            }

            if (connector == null && hasOccupied)
            {
                Debug.LogWarning($"[FishingEquipmentFactory] 연결구({item.distance:F2}m)에 찌가 이미 있어 찌 하나를 버림");
                return Keep(bobber, false);
            }
            if (connector == null)
            {
                Debug.LogWarning($"[FishingEquipmentFactory] 찌({item.distance:F2}m)를 매달 연결구가 없어 기본 연결구를 씀");
                connector = AttachConnector(rig, new RigItem(RigItemKind.Connector, item.distance), parent, bobbers, connectors);
                if (connector == null)
                    return Keep(bobber, false);
            }

            return Keep(bobber, rig.Attach(bobber, connector));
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
