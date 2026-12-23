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

    // 줄에 묶는 장비: 봉돌 · 도래 · 바늘 · 수중찌 · 찌멈춤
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
                case RigItemKind.UnderwaterFloat:
                    // 0.8호: 봉돌 호수 관례 1호 = 3.75g 으로 물속 침력 약 3.0g (출처표로 확인하지 못한 관례 값)
                    // 모델(Bobber_Underwater_Model) 지름 14mm × 길이 20mm 타원체 부피 약 2.05cm³ → 질량 5.05g, 밀도 2460 이면 침력 3.0g
                    // 줄 구멍 마찰: 나일론 ↔ 플라스틱 약 0.2 (대략값)
                    prefab = "FishingUnderwaterFloat";
                    data = new RigItemData(kind, "수중찌 0.8호", 5.05f, 14f, 2460f).WithSliding(0.2f);
                    break;
                case RigItemKind.Stopper:
                    // 노드가 없어 질량 · 크기는 물리에 쓰이지 않음 (반달구슬 약 3.5mm)
                    prefab = "FishingStopper";
                    data = new RigItemData(kind, "찌멈춤", 0.02f, 3.5f, 1200f);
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
        // 0 찌고무 (고정, 고무 막대찌를 꽂음), 2 구멍 (유동, 줄이 몸통을 지남), 3 찌홀더 (유동, 스냅에 고리 막대찌를 검). 1 은 비어 있음
        public FishingConnectorSpec(int connectorId)
        {
            if (connectorId == 3)
            {
                // 찌홀더: T 자 관이 줄을 타고 미끄러지고, 다리 끝 스냅에 찌 고리를 검 (막대찌 반유동). 줄은 찌를 줄 방향으로 돌리지 않음
                // 질량 · 밀도: 플라스틱 관 + 금속 스냅 어림값. 마찰: 나일론 ↔ 플라스틱 약 0.2 (대략값)
                id = 3;
                prefab = "FishingConnectorHolder";
                var holder = new ConnectorData("찌홀더", 0.5f, 6f, 1500f, 27f);
                holder.WithSliding(0.2f);
                data = holder;
                return;
            }

            if (connectorId == 2)
            {
                // 구멍찌의 몸통 구멍(파이프): 줄이 지나 미끄러짐 (반유동 · 전유동). 부품이 없어 질량 거의 0, 모델 없음
                // 위 구멍을 당기는 줄이 찌를 줄에 맞춤
                // 마찰: 나일론 ↔ 플라스틱 약 0.2 (대략값)
                id = 2;
                prefab = "FishingConnectorHole";
                data = new ConnectorData("구멍(파이프)", 0.01f, 1f, 1200f).WithLinePassing(0.2f);
                return;
            }

            id = 0;
            prefab = "FishingConnectorRubber";
            data = new ConnectorData("찌고무", 0.2f, 4f, 1200f);
        }
    }

    // 찌: 같은 거리의 연결구(RigItemKind.Connector)에 꼬리로 매달림
    [Serializable]
    public class FishingBobberSpec : FishingGearSpec<BobberData>
    {
        // 0 알찌 (구멍찌), 1 고리 막대찌 (찌홀더에 검), 2 고무 막대찌 (찌고무에 꽂음). 모양은 프리팹 모델(RigModelShape)이 정함
        // 굽힘 강성 · 감쇠: 고무 막대찌만 꼬리의 휘는 튜브가 줄 방향으로 되돌림. 나머지는 자유롭게 돌고 약한 감쇠만 (알찌가 뒤집혀 떨어지면 물에서 약 0.7초에 섬)
        public FishingBobberSpec(int bobberId)
        {
            if (bobberId == 1)
            {
                id = 1;
                prefab = "FishingBobberStickRing";
                data = new BobberData { name = "고리 막대찌", bendStiffness = 0f, bendDamping = 0.2f };
                return;
            }

            if (bobberId == 2)
            {
                // 강성은 찌의 m·g·r 약 8.5 보다 훨씬 약해 공중에서 찌가 줄 밑으로 늘어지고, 물에서 비스듬한 줄을 따라 거의 기울지 않음
                id = 2;
                prefab = "FishingBobberStickRubber";
                data = new BobberData { name = "고무 막대찌", bendStiffness = 0.5f, bendDamping = 0.5f };
                return;
            }

            id = 0;
            prefab = "FishingBobber";
            data = new BobberData { name = "알찌", bendStiffness = 0f, bendDamping = 0.2f };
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

        // 찌 채비: 고무 막대찌(찌고무에 꽂음) + 봉돌 + 바늘
        public static RigSetup CreateBobberRig()
        {
            var setup = new RigSetup();
            setup.items.Add(new RigItem(RigItemKind.Connector, 1.5f));
            setup.items.Add(new RigItem(RigItemKind.Bobber, 1.5f, 2));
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

        // 목줄 채비: 고무 막대찌(찌고무에 꽂음) + 봉돌 + 도래 + (목줄) + 바늘
        public static RigSetup CreateLeaderRig()
        {
            var setup = new RigSetup();
            setup.items.Add(new RigItem(RigItemKind.Connector, 1.5f));
            setup.items.Add(new RigItem(RigItemKind.Bobber, 1.5f, 2));
            setup.items.Add(new RigItem(RigItemKind.Sinker, 0.6f));
            setup.items.Add(new RigItem(RigItemKind.Swivel, 0.5f));
            setup.items.Add(new RigItem(RigItemKind.Hook, 0f));
            setup.useLeader = true;
            setup.leaderLineId = 1;
            return setup;
        }

        // 반유동 채비: 찌멈춤(수심 depth) + 구멍찌 + 수중찌 + 도래 + (목줄) + 바늘
        // 구멍찌 · 수중찌는 줄을 따라 미끄러짐: 여기 거리는 처음 놓는 자리 (도래 위에 모아 둠). 착수 뒤 수중찌가 가라앉으며 줄을 끌어내리고, 찌멈춤이 찌에 닿으면 멈춤
        public static RigSetup CreateHalfSlidingRig(float depth = 2f)
        {
            RigSetup setup = CreateFullSlidingRig();
            setup.items.Insert(0, new RigItem(RigItemKind.Stopper, depth));
            return setup;
        }

        // 막대찌 반유동 채비: 반유동에서 구멍찌 대신 고리 막대찌 (찌홀더가 줄을 탐)
        // 홀더가 수면보다 꼬리 막대 + 스냅 길이만큼 아래에 있어, 찌멈춤이 같은 자리여도 바늘은 구멍찌보다 그만큼 깊음
        public static RigSetup CreateStickHalfSlidingRig(float depth = 2f)
        {
            RigSetup setup = CreateSlidingRig(3, 1);
            setup.items.Insert(0, new RigItem(RigItemKind.Stopper, depth));
            return setup;
        }

        // 전유동 채비: 반유동에서 찌멈춤이 없음 (바닥까지 계속 가라앉음)
        public static RigSetup CreateFullSlidingRig()
        {
            return CreateSlidingRig(2, 0);
        }

        // 유동 채비의 찌멈춤 아래: 찌(연결구 connectorId 에 매달림) + 수중찌 + 도래 + (목줄) + 바늘
        static RigSetup CreateSlidingRig(int connectorId, int bobberId)
        {
            var setup = new RigSetup();
            setup.items.Add(new RigItem(RigItemKind.Connector, 0.6f, connectorId));
            setup.items.Add(new RigItem(RigItemKind.Bobber, 0.6f, bobberId));
            setup.items.Add(new RigItem(RigItemKind.UnderwaterFloat, 0.55f));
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
