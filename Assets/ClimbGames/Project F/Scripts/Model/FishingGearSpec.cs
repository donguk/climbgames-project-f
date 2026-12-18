using System;
using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 장비 한 종: id, 프리팹 주소, 값. 표가 생기면 없어질 임시 껍데기라 계산을 두지 않음
    // 물리 값 계산은 장비 데이터(RigGearData), 만들어 다는 것은 FishingEquipmentFactory
    [Serializable]
    public abstract class FishingGearSpec<TData> where TData : RigGearData
    {
        public int id;
        public string prefab;       // Addressables 주소
        public TData data;
    }

    // 줄 (원줄 · 목줄)
    [Serializable]
    public class FishingLineSpec : FishingGearSpec<LineData>
    {
        public FishingLineSpec(int lineId)
        {
            prefab = "FishingLine";

            // 1 번은 목줄로 쓰는 가는 플로로카본 (임시). 화면 색: 투명한 플로로를 옅은 회청색으로
            if (lineId == 1)
            {
                id = 1;
                data = new LineData { name = "플로로 2kg", material = FishingLineMaterial.Fluoro, breakKg = 2f, stretchPercent = 20f, diameterMm = 0.2f, breakTime = 1.5f, color = new Color(0.78f, 0.85f, 0.9f, 1f) };
                return;
            }

            // 0 번 원줄: 화면 색은 찌낚시 원줄에 흔한 형광 노랑
            id = 0;
            data = new LineData { name = "나일론 4kg", material = FishingLineMaterial.Mono, breakKg = 4f, stretchPercent = 25f, diameterMm = 0.28f, breakTime = 1.5f, color = new Color(1f, 0.85f, 0.15f, 1f) };
        }
    }

    // 릴
    [Serializable]
    public class FishingReelSpec : FishingGearSpec<ReelData>
    {
        public FishingReelSpec(int reelId)
        {
            id = 0;
            prefab = "FishingReel";
            data = new ReelData { name = "중형 릴", maxDragKg = 5f, retrieveSpeed = 1f };
        }
    }

    // 낚싯대
    [Serializable]
    public class FishingRodSpec : FishingGearSpec<RodData>
    {
        public FishingRodSpec(int rodId)
        {
            id = 0;
            prefab = "FishingRod";
            data = new RodData { name = "미디엄 2.1m", action = FishingRodAction.Regular, powerKg = 5f, lureG = 20f };
        }
    }

    // 줄에 묶는 장비: 봉돌 · 도래 · 바늘
    [Serializable]
    public class FishingItemSpec : FishingGearSpec<RigItemData>
    {
        public FishingItemSpec(RigItemKind kind, int itemId)
        {
            id = 0;
            switch (kind)
            {
                case RigItemKind.Sinker:
                    prefab = "FishingSinker";
                    data = new RigItemData(kind, "납 봉돌 2g", 2f, 0f, 11340f);
                    break;
                case RigItemKind.Swivel:
                    prefab = "FishingSwivel";
                    data = new RigItemData(kind, "소형 도래", 0.3f, 3f, 8500f);
                    break;
                default:
                    prefab = "FishingHook";
                    data = new RigItemData(RigItemKind.Hook, "바늘", 0.05f, 5f, 7850f);
                    break;
            }
        }
    }

    // 찌 연결구
    [Serializable]
    public class FishingConnectorSpec : FishingGearSpec<ConnectorData>
    {
        public FishingConnectorSpec(int connectorId)
        {
            prefab = "FishingConnector";
            if (connectorId == 1)
            {
                id = 1;
                data = new ConnectorData("스냅 도래", 0.15f, 3f, 7850f, 0f, 0.2f);      // 기본 찌 공중 흔들림 감쇠비 약 0.06
                return;
            }

            // 강성은 기본 찌(8g, 무게중심 145mm)의 m·g·r 약 11 보다 훨씬 약해 공중에서 찌가 줄 밑으로 늘어짐
            // 감쇠는 기본 찌 공중 흔들림 감쇠비 약 0.3 (2–3번 안에 잦아듦)
            id = 0;
            data = new ConnectorData("찌고무", 0.1f, 2f, 1200f, 0.2f, 1f);
        }
    }

    // 찌: 같은 거리의 연결구(RigItemKind.Connector)에 꼬리로 매달림
    [Serializable]
    public class FishingBobberSpec : FishingGearSpec<BobberData>
    {
        public FishingBobberSpec(int bobberId)
        {
            id = 0;
            prefab = "FishingBobber";
            data = new BobberData { name = "부력 12g 찌" };
        }
    }

    // 줄에 단 장비 하나: 종류, 스펙, 바늘에서의 거리
    [Serializable]
    public class RigItem
    {
        public RigItemKind kind;
        public int specId;
        [Min(0f)] public float distance;    // 바늘에서 이 장비까지의 줄 길이 (m). 바늘은 0.

        public RigItem(RigItemKind kind, float distance, int specId = 0)
        {
            this.kind = kind;
            this.distance = distance;
            this.specId = specId;
        }
    }

    // 유저의 장비 조합 (채비): 줄에 단 장비 목록과 목줄
    // 저장하는 데이터. 지금 달려 있는 장비는 FishingRig (RigTackle)
    [Serializable]
    public class RigSetup
    {
        public List<RigItem> items = new List<RigItem>();
        public bool useLeader;      // 도래 아래 구간에 목줄을 씀 (도래가 없으면 전부 원줄)
        public int leaderLineId;    // 목줄의 줄 스펙

        // 찌 채비: 찌(찌고무에 매달림) + 봉돌 + 바늘
        public static RigSetup CreateBobberRig()
        {
            var setup = new RigSetup();
            setup.items.Add(new RigItem(RigItemKind.Connector, 1.5f));
            setup.items.Add(new RigItem(RigItemKind.Bobber, 1.5f));
            setup.items.Add(new RigItem(RigItemKind.Sinker, 0.3f));
            setup.items.Add(new RigItem(RigItemKind.Hook, 0f));
            return setup;
        }

        // 봉돌 채비: 봉돌 + 바늘
        public static RigSetup CreateSinkerRig()
        {
            var setup = new RigSetup();
            setup.items.Add(new RigItem(RigItemKind.Sinker, 0.3f));
            setup.items.Add(new RigItem(RigItemKind.Hook, 0f));
            return setup;
        }

        // 목줄 채비: 찌(찌고무에 매달림) + 봉돌 + 도래 + (목줄) + 바늘
        public static RigSetup CreateLeaderRig()
        {
            var setup = new RigSetup();
            setup.items.Add(new RigItem(RigItemKind.Connector, 1.5f));
            setup.items.Add(new RigItem(RigItemKind.Bobber, 1.5f));
            setup.items.Add(new RigItem(RigItemKind.Sinker, 0.6f));
            setup.items.Add(new RigItem(RigItemKind.Swivel, 0.5f));
            setup.items.Add(new RigItem(RigItemKind.Hook, 0f));
            setup.useLeader = true;
            setup.leaderLineId = 1;
            return setup;
        }
    }

    // 지금 쓰는 줄 · 릴 · 로드 스펙 묶음
    public class FishingGear
    {
        private readonly FishingLineSpec line;
        private readonly FishingReelSpec reel;
        private readonly FishingRodSpec rod;

        public FishingLineSpec Line => line;
        public FishingReelSpec Reel => reel;
        public FishingRodSpec Rod => rod;

        public FishingGear(int lineId, int reelId, int rodId)
        {
            line = new FishingLineSpec(lineId);
            reel = new FishingReelSpec(reelId);
            rod = new FishingRodSpec(rodId);
        }
    }
}
