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
        // 원줄로 쓰는 것 0 · 2 · 3, 목줄로 쓰는 것 1 · 4 · 5 (임시). 굵기 · 강도는 어림값
        // 화면 색: 원줄은 찌낚시에 흔한 형광색, 투명한 플로로는 옅은 회청색
        public FishingLineSpec(int lineId)
        {
            id = lineId;
            prefab = "FishingLine";
            switch (lineId)
            {
                case 1:
                    data = Create("플로로 2kg", FishingLineMaterial.Fluoro, 2f, 20f, 0.2f, new Color(0.78f, 0.85f, 0.9f, 1f));
                    break;
                case 2:
                    data = Create("나일론 6kg", FishingLineMaterial.Mono, 6f, 25f, 0.34f, new Color(1f, 0.55f, 0.2f, 1f));
                    break;
                case 3:
                    data = Create("나일론 3kg", FishingLineMaterial.Mono, 3f, 25f, 0.24f, new Color(0.65f, 1f, 0.35f, 1f));
                    break;
                case 4:
                    data = Create("플로로 3kg", FishingLineMaterial.Fluoro, 3f, 20f, 0.25f, new Color(0.78f, 0.85f, 0.9f, 1f));
                    break;
                case 5:
                    data = Create("플로로 1.5kg", FishingLineMaterial.Fluoro, 1.5f, 20f, 0.17f, new Color(0.78f, 0.85f, 0.9f, 1f));
                    break;
                default:
                    id = 0;
                    data = Create("나일론 4kg", FishingLineMaterial.Mono, 4f, 25f, 0.28f, new Color(1f, 0.85f, 0.15f, 1f));
                    break;
            }
        }

        static LineData Create(string name, FishingLineMaterial material, float breakKg, float stretchPercent, float diameterMm, Color color)
        {
            return new LineData { name = name, material = material, breakKg = breakKg, stretchPercent = stretchPercent, diameterMm = diameterMm, breakTime = 1.5f, color = color };
        }
    }

    // 릴 (모델은 모두 같음, 값은 어림값)
    [Serializable]
    public class FishingReelSpec : FishingGearSpec<ReelData>
    {
        public FishingReelSpec(int reelId)
        {
            id = reelId;
            prefab = "FishingReel";
            switch (reelId)
            {
                case 1:
                    data = new ReelData { name = "소형 릴", maxDragKg = 3f, retrieveSpeed = 0.8f };
                    break;
                case 2:
                    data = new ReelData { name = "대형 릴", maxDragKg = 8f, retrieveSpeed = 1.1f };
                    break;
                default:
                    id = 0;
                    data = new ReelData { name = "중형 릴", maxDragKg = 5f, retrieveSpeed = 1f };
                    break;
            }
        }
    }

    // 낚싯대 (모델은 모두 5.3m 갯바위 로드, 값은 어림값)
    [Serializable]
    public class FishingRodSpec : FishingGearSpec<RodData>
    {
        public FishingRodSpec(int rodId)
        {
            id = rodId;
            prefab = "FishingRod";
            switch (rodId)
            {
                case 1:
                    data = new RodData { name = "단단한 로드 5.3m", action = FishingRodAction.Fast, powerKg = 8f, lureG = 35f };
                    break;
                case 2:
                    data = new RodData { name = "부드러운 로드 5.3m", action = FishingRodAction.Slow, powerKg = 3.5f, lureG = 12f };
                    break;
                default:
                    id = 0;
                    data = new RodData { name = "기본 로드 5.3m", action = FishingRodAction.Regular, powerKg = 5f, lureG = 20f };
                    break;
            }
        }
    }

    // 줄에 묶는 장비: 봉돌 · 도래 · 바늘 · 수중찌 · 찌멈춤 (같은 종류는 모델이 같고 값만 다름)
    [Serializable]
    public class FishingItemSpec : FishingGearSpec<RigItemData>
    {
        public FishingItemSpec(RigItemKind kind, int itemId)
        {
            id = itemId;
            switch (kind)
            {
                case RigItemKind.Sinker:
                    // 2B 약 0.75g, 1호 약 3.75g (봉돌 호수 관례 값)
                    prefab = "FishingSinker";
                    data = itemId switch
                    {
                        1 => new RigItemData(kind, "좁쌀봉돌 0.75g", 0.75f, 0f, 11340f),
                        2 => new RigItemData(kind, "납 봉돌 3.75g", 3.75f, 0f, 11340f),
                        _ => new RigItemData(kind, "납 봉돌 2g", 2f, 0f, 11340f),
                    };
                    break;
                case RigItemKind.Swivel:
                    prefab = "FishingSwivel";
                    data = itemId == 1
                        ? new RigItemData(kind, "중형 도래", 0.6f, 4f, 8500f)
                        : new RigItemData(kind, "소형 도래", 0.3f, 3f, 8500f);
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
                    data = itemId == 1
                        ? new RigItemData(RigItemKind.Hook, "큰 바늘", 0.12f, 8f, 7850f)
                        : new RigItemData(RigItemKind.Hook, "바늘", 0.05f, 5f, 7850f);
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
        public int connectorId;     // 맞는 연결구 스펙 (채비 씬에서 찌와 함께 닮)

        // 0 알찌 (구멍찌), 1 고리 막대찌 (찌홀더에 검), 2 고무 막대찌 (찌고무에 꽂음). 모양은 프리팹 모델(RigModelShape)이 정함
        // 굽힘 강성 · 감쇠: 고무 막대찌만 꼬리의 휘는 튜브가 줄 방향으로 되돌림. 나머지는 자유롭게 돌고 약한 감쇠만 (알찌가 뒤집혀 떨어지면 물에서 약 0.7초에 섬)
        public FishingBobberSpec(int bobberId)
        {
            if (bobberId == 1)
            {
                id = 1;
                connectorId = 3;
                prefab = "FishingBobberStickRing";
                data = new BobberData { name = "고리 막대찌", bendStiffness = 0f, bendDamping = 0.2f };
                return;
            }

            if (bobberId == 2)
            {
                // 강성은 찌의 m·g·r 약 8.5 보다 훨씬 약해 공중에서 찌가 줄 밑으로 늘어지고, 물에서 비스듬한 줄을 따라 거의 기울지 않음
                id = 2;
                connectorId = 0;
                prefab = "FishingBobberStickRubber";
                data = new BobberData { name = "고무 막대찌", bendStiffness = 0.5f, bendDamping = 0.5f };
                return;
            }

            id = 0;
            connectorId = 2;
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
        [Min(0f)] public float distance;    // 바늘에서, 줄에 직접 달리는 모델(막대찌는 연결구)의 가운데까지의 줄 길이 (m). 바늘은 0 (줄이 묶이는 점)
        [NonSerialized] public int placedOrder;     // 채비 씬에서 놓은 순서 (클수록 나중, 장비마다 다름, 설치 화면에서만 씀)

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
    public partial class RigSetup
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
