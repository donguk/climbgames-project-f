using System;
using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 로드 액션: 로드가 휘는 형태
    public enum FishingRodAction
    {
        Fast,       // 끝만 휨
        Regular,
        Slow,       // 깊게 휨
    }

    // 줄 재질: 밀도(물에 뜨고 가라앉음, 무게)를 정함
    public enum FishingLineMaterial
    {
        Mono,       // 나일론
        Fluoro,     // 플로로카본: 무거워 가라앉음
        Braid,      // 합사(PE): 가벼워 뜸
    }

    // 줄 한 종의 기본 데이터 (엑셀 한 행 모양)
    // 사람이 읽는 값(재질, 늘어남 %, 굵기 mm)만 적고, 물리 값(강성, 밀도)은 FishingGear 가 계산
    [Serializable]
    public class FishingLineSpec
    {
        public int id;
        public string name;
        public FishingLineMaterial material = FishingLineMaterial.Mono;
        [Min(0.1f)] public float breakKg = 4f;              // 줄 강도 (kg)
        [Min(1f)] public float stretchPercent = 25f;        // 끊어질 때 늘어난 비율 (%, 모노 25 / 플로로 20 / 합사 4)
        [Min(0.01f)] public float diameterMm = 0.28f;       // 굵기 (mm)
        [Min(0.1f)] public float breakTime = 1.5f;          // 끊김 한계를 넘은 채 버티는 시간 (초)

        // 재질 밀도 (kg/m³)
        public float MaterialDensity => material switch
        {
            FishingLineMaterial.Fluoro => 1780f,
            FishingLineMaterial.Braid => 980f,
            _ => 1140f,
        };

        public FishingLineSpec(int lineId)
        {
            SetupTempSpec(lineId);
        }

        void SetupTempSpec(int lineId)
        {
            // 1 번은 목줄로 쓰는 가는 플로로카본 (임시)
            if (lineId == 1)
            {
                id = 1;
                name = "플로로 2kg";
                material = FishingLineMaterial.Fluoro;
                breakKg = 2f;
                stretchPercent = 20f;
                diameterMm = 0.2f;
                breakTime = 1.5f;
                return;
            }

            id = 0;
            name = "나일론 4kg";
            material = FishingLineMaterial.Mono;
            breakKg = 4f;
            stretchPercent = 25f;
            diameterMm = 0.28f;
            breakTime = 1.5f;
        }
    }

    // 찌 한 종의 기본 데이터: 줄에 묶지 않고 같은 거리의 연결구(RigItemKind.Connector)에 꼬리로 매달림
    // 길이 · 몸통 · 지름 · 무게중심(mm)은 찌 모델에 모양 컴포넌트(RigModelShape)가 없을 때 쓰는 값 (있으면 채비를 만들 때 모델 값으로 덮음)
    [Serializable]
    public class FishingBobberSpec
    {
        public int id;
        public string name;
        [Min(0.1f)] public float massG = 8f;            // 질량 (g)
        [Min(0f)] public float buoyancyG = 12f;         // 부력 (g): 찌가 띄울 수 있는 채비 무게
        [Min(1f)] public float lengthMm = 238f;         // 전체 길이 (mm): 꼬리 끝 ~ 안테나 끝 (지면 · 회전 관성)
        [Min(0f)] public float bodyStartMm = 116f;      // 꼬리 끝에서 몸통 아래 끝까지 (mm)
        [Min(1f)] public float diameterMm = 38f;        // 몸통 지름 (mm)
        [Min(1f)] public float heightMm = 59f;          // 몸통 높이 (mm): 부력은 몸통만 가짐, 이 높이만큼 잠기면 다 잠김
        [Min(0f)] public float centerOfMassMm = 145f;   // 꼬리 끝에서 무게중심까지 (mm): 물 위에서 서려면 (부력 × 부력 중심) > (무게 × 이 값)
        [Min(0f)] public float surfaceDamping = 0f;     // 수면 감쇠 (1/s): 수면에서 위아래 흔들림이 줄어드는 빠르기

        public FishingBobberSpec(int bobberId)
        {
            id = 0;
            name = "부력 12g 찌";
        }
    }

    // 봉돌 한 종의 기본 데이터
    [Serializable]
    public class FishingSinkerSpec
    {
        public int id;
        public string name;
        [Min(0.01f)] public float massG = 2f;           // 질량 (g)
        [Min(1f)] public float density = 11340f;        // 재질 밀도 (kg/m³, 납)

        public FishingSinkerSpec(int sinkerId)
        {
            id = 0;
            name = "납 봉돌 2g";
        }
    }

    // 바늘 한 종의 기본 데이터
    [Serializable]
    public class FishingHookSpec
    {
        public int id;
        public string name;
        [Min(0.001f)] public float massG = 0.05f;       // 질량 (g)
        [Min(0.1f)] public float diameterMm = 5f;       // 크기 (mm): 저항을 계산하는 구의 지름
        [Min(1f)] public float density = 7850f;         // 재질 밀도 (kg/m³, 강철)

        public FishingHookSpec(int hookId)
        {
            id = 0;
            name = "바늘";
        }
    }

    // 도래 한 종의 기본 데이터: 원줄과 목줄을 잇는 고리. 도래 아래 구간은 목줄 스펙을 씀.
    [Serializable]
    public class FishingSwivelSpec
    {
        public int id;
        public string name;
        [Min(0.001f)] public float massG = 0.3f;        // 질량 (g)
        [Min(0.1f)] public float diameterMm = 3f;       // 크기 (mm): 저항을 계산하는 구의 지름
        [Min(1f)] public float density = 8500f;         // 재질 밀도 (kg/m³, 황동)

        public FishingSwivelSpec(int swivelId)
        {
            id = 0;
            name = "소형 도래";
        }
    }

    // 찌 연결구 한 종의 기본 데이터: 줄 위에 달려 찌를 매다는 부품 (찌고무, 스냅 도래)
    // 굽힘 강성은 찌를 줄 방향으로 되돌리는 회전 스프링: 고무에 꽂는 꼬리찌는 있고, 고리로 거는 고리찌는 0 (자유 진자)
    // 굽힘 감쇠는 찌와 줄 사이 회전을 줄이는 내부 마찰: 고무는 크고, 고리는 축 마찰 정도로 작음
    [Serializable]
    public class FishingConnectorSpec
    {
        public int id;
        public string name;
        [Min(0.001f)] public float massG = 0.1f;        // 질량 (g)
        [Min(0.1f)] public float diameterMm = 2f;       // 크기 (mm): 저항을 계산하는 구의 지름
        [Min(1f)] public float density = 1200f;         // 재질 밀도 (kg/m³)
        [Min(0f)] public float bendStiffness = 0.2f;    // 굽힘 강성 (N·mm/rad)
        [Min(0f)] public float bendDamping = 1f;        // 굽힘 감쇠 (N·mm·s/rad)

        public FishingConnectorSpec(int connectorId)
        {
            if (connectorId == 1)
            {
                id = 1;
                name = "스냅 도래";
                massG = 0.15f;
                diameterMm = 3f;
                density = 7850f;
                bendStiffness = 0f;
                bendDamping = 0.2f;     // 기본 찌 공중 흔들림 감쇠비 약 0.06
                return;
            }

            id = 0;
            name = "찌고무";
            massG = 0.1f;
            diameterMm = 2f;
            density = 1200f;
            bendStiffness = 0.2f;   // 기본 찌(8g, 무게중심 145mm)의 m·g·r 약 11 보다 훨씬 약해 공중에서 찌가 줄 밑으로 늘어짐
            bendDamping = 1f;       // 기본 찌 공중 흔들림 감쇠비 약 0.3 (2–3번 안에 잦아듦)
        }
    }

    public enum RigItemKind
    {
        Hook,
        Sinker,
        Swivel,
        Bobber,
        Connector,  // 찌 연결구: 같은 거리의 찌가 매달림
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
    // 시뮬레이션을 모르는 데이터. 물리 값으로 바꾸는 것은 FishingGear.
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

    // 줄 위 장비 하나(노드 하나)를 물리 값으로 바꾼 것 (FishingGear.GetItemInfos)
    // 연결구는 같은 거리의 찌를 경첩 몸체로 가짐 (HingedKind = Bobber)
    public readonly struct RigItemInfo
    {
        public readonly RigItemKind Kind;
        public readonly string Name;
        public readonly float Distance;     // 바늘에서의 줄 길이 (m)
        public readonly float Mass;         // 질량 (kg)
        public readonly RigShape Shape;     // 노드 모양 (저항·부력·지면 접촉)
        public readonly RigMaterial Material;   // 지면 마찰 · 수면 감쇠
        public readonly RigItemKind HingedKind;     // 경첩 몸체 장비 종류 (HasHinged 일 때만)
        public readonly string HingedName;
        private readonly RigHingedBodySettings hinged;
        private readonly bool hasHinged;

        public bool HasHinged => hasHinged;
        // 경첩 몸체 값 (HasHinged 일 때만). 채비를 만들 때 모델 모양으로 덮은 뒤 Create 로 만듦
        public RigHingedBodySettings HingedSettings => hinged;

        public RigItemInfo(RigItemKind kind, string name, float distance, float mass, RigShape shape, RigMaterial material)
        {
            Kind = kind;
            Name = name;
            Distance = distance;
            Mass = mass;
            Shape = shape;
            Material = material;
            HingedKind = kind;
            HingedName = null;
            hinged = default;
            hasHinged = false;
        }

        RigItemInfo(RigItemInfo item, RigItemKind hingedKind, string hingedName, RigHingedBodySettings settings)
        {
            this = item;
            HingedKind = hingedKind;
            HingedName = hingedName;
            hinged = settings;
            hasHinged = true;
        }

        // 경첩 몸체 장비를 붙인 복사본
        public RigItemInfo WithHinged(RigItemKind hingedKind, string hingedName, RigHingedBodySettings settings)
        {
            return new RigItemInfo(this, hingedKind, hingedName, settings);
        }

        // 이 항목 또는 경첩 몸체 장비가 kind 인지
        public bool Has(RigItemKind kind)
        {
            return Kind == kind || (hasHinged && HingedKind == kind);
        }
    }

    // 경첩 몸체 값 (RigHingedBody 를 만들 때 씀)
    public readonly struct RigHingedBodySettings
    {
        public readonly float Mass;             // kg
        public readonly float CenterOfMass;     // 꼬리에서 무게중심 (m)
        public readonly RigShape Shape;         // 막대 모양 (RigShape.Stick)
        public readonly RigMaterial Material;   // 머리 지면 마찰 · 수면 감쇠
        public readonly float BendStiffness;    // 연결 굽힘 강성 (N·m/rad)
        public readonly float BendDamping;      // 연결 굽힘 감쇠 (N·m·s/rad)

        public RigHingedBodySettings(float mass, float centerOfMass, RigShape shape, RigMaterial material, float bendStiffness, float bendDamping)
        {
            Mass = mass;
            CenterOfMass = centerOfMass;
            Shape = shape;
            Material = material;
            BendStiffness = bendStiffness;
            BendDamping = bendDamping;
        }

        // 모델에서 읽은 기하(m)로 모양 · 무게중심만 바꾼 복사본. 부피(부력)는 데이터 값 그대로
        public RigHingedBodySettings WithModelShape(float length, float bodyStart, float bodyLength, float diameter, float centerOfMass)
        {
            var shape = RigShape.Stick(length, diameter, Shape.Volume, bodyStart, bodyLength);
            return new RigHingedBodySettings(Mass, centerOfMass, shape, Material, BendStiffness, BendDamping);
        }

        // 노드마다 따로 가져야 하므로 부를 때마다 새것
        public RigHingedBody Create(string name)
        {
            return new RigHingedBody(name, Mass, CenterOfMass, Shape, Material, BendStiffness, BendDamping);
        }
    }

    // 릴 한 종의 기본 데이터
    [Serializable]
    public class FishingReelSpec
    {
        public int id;
        public string name;
        [Min(0.1f)] public float maxDragKg = 5f;        // 최대 드랙 (kg)
        [Min(0.1f)] public float retrieveSpeed = 1f;    // 감기 속도 (m/s)

        public FishingReelSpec(int reelId)
        {
            SetupTempSpec(reelId);
        }

        void SetupTempSpec(int reelId)
        {
            id = 0;
            name = "중형 릴";
            maxDragKg = 5f;
            retrieveSpeed = 1f;
        }
    }

    // 낚싯대 한 종의 기본 데이터
    [Serializable]
    public class FishingRodSpec
    {
        public int id;
        public string name;
        public FishingRodAction action = FishingRodAction.Regular;
        [Min(0.1f)] public float powerKg = 5f;          // 파워: 이 하중(kg)에서 로드가 RodPowerBendAngle 만큼 휨
        [Min(0.1f)] public float lureG = 20f;           // 적정 채비 무게: 이 무게(g)에서 팁 처짐이 로드 길이 × RodLightDeflectionRatio (가벼운 하중에서의 무르기)

        public FishingRodSpec(int rodId)
        {
            SetupTempSpec(rodId);
        }

        void SetupTempSpec(int rodId)
        {
            id = 0;
            name = "미디엄 2.1m";
            action = FishingRodAction.Regular;
            powerKg = 5f;
            lureG = 20f;
        }
    }

    // 지금 쓰는 장비 묶음과 그 조합으로 정해지는 값
    // 표 값은 인스펙터 범위를 거치지 않으므로 계산할 때 막음
    public class FishingGear
    {
        private const float WaterDensity = 1000f;       // kg/m³
        private const float ItemGroundFriction = 0.5f;  // 장비의 땅 마찰 계수: 납 · 흙 · 풀 약 0.5 ~ 0.6, 줄 점과 같은 값 (땅 재질 데이터가 생기면 옮김)
        private const float MaxItemDistance = 100f;     // 바늘에서 장비까지 거리 상한 (m)

        private FishingLineSpec line;
        private FishingReelSpec reel;
        private FishingRodSpec rod;

        public FishingLineSpec Line => line;
        public FishingReelSpec Reel => reel;
        public FishingRodSpec Rod => rod;

        // 줄 (FishingLine)
        public float BreakKg => MathUtility.ClampFinite(line.breakKg, 0.1f, 100f, 4f);
        public float BreakForce => BreakKg * FishingPhysics.KgToNewton;
        public float BreakTime => MathUtility.ClampFinite(line.breakTime, 0.1f, 10f, 1.5f);
        // 줄 강성 (N, 줄을 1 배 늘리는 힘): 줄 강도에서 stretchPercent 만큼 늘어나게
        public float LineStiffness => BreakForce / (MathUtility.ClampFinite(line.stretchPercent, 1f, 100f, 25f) * 0.01f);
        public float LineDiameter => MathUtility.ClampFinite(line.diameterMm, 0.01f, 5f, 0.3f) * 0.001f;
        // 줄 1m 의 질량 (kg/m) = 재질 밀도 × 단면적
        public float LineDensity => line.MaterialDensity * Mathf.PI * LineDiameter * LineDiameter * 0.25f;

        // 릴 (FishingReel)
        // 드랙 노브 상한 (kg)
        public float MaxDragKg => MathUtility.ClampFinite(reel.maxDragKg, 0.1f, 100f, 5f);
        // 장비를 바꿀 때 드랙 노브 기본값 (kg): 줄 강도 × DefaultDragRatio 와 릴 최대 드랙 중 낮은 값
        public float DefaultDragKg => Mathf.Min(MaxDragKg, BreakKg * FishingPhysics.DefaultDragRatio);
        public float RetrieveSpeed => Mathf.Clamp(reel.retrieveSpeed, 0.1f, 10f);

        // 로드 (FishingRod)
        // 로드 휨 기준 하중 (N)
        public float RodReferenceForce => MathUtility.ClampFinite(rod.powerKg, 0.1f, 100f, 5f) * FishingPhysics.KgToNewton;
        // 적정 채비 무게의 힘 (N): 이 힘에서 팁 처짐이 로드 길이 × FishingPhysics.RodLightDeflectionRatio
        public float RodLightForce => MathUtility.ClampFinite(rod.lureG, 0.1f, 1000f, 20f) * 0.001f * FishingPhysics.KgToNewton;

        // 줄 재질 밀도 (kg/m³)
        public float LineMaterialDensity => line.MaterialDensity;

        public FishingGear(int lineId, int reelId, int rodId)
        {
            line = new FishingLineSpec(lineId);
            reel = new FishingReelSpec(reelId);
            rod = new FishingRodSpec(rodId);
        }

        // 목줄: 채비가 목줄을 쓰면 그 줄 스펙으로 만든 장비 묶음 (릴·로드는 같음), 아니면 null
        // 줄 강성·굵기·밀도를 원줄과 같은 식으로 구하려고 FishingGear 로 줌
        public FishingGear CreateLeaderGear(RigSetup setup)
        {
            if (setup == null || setup.useLeader == false)
                return null;

            return new FishingGear(setup.leaderLineId, reel.id, rod.id);
        }

        // 채비를 줄 위 장비(노드 하나씩) 목록으로: 찌는 같은 거리의 연결구에 경첩 몸체로 붙임
        // 찌에 맞는 연결구가 없으면 기본 연결구(찌고무)를 만들고 경고, 연결구 하나에 찌가 둘이면 뒤 것을 버리고 경고
        // 결과는 거리순이 아님 (기본 연결구는 끝에 붙음): 호출부가 정렬함
        public void GetItemInfos(RigSetup setup, List<RigItemInfo> result)
        {
            result.Clear();
            if (setup == null || setup.items == null)
                return;

            var bobbers = new List<RigItem>();
            for (int i = 0; i < setup.items.Count; i++)
            {
                RigItem item = setup.items[i];
                if (item == null)
                    continue;
                if (item.kind == RigItemKind.Bobber)
                    bobbers.Add(item);
                else
                    result.Add(GetItemInfo(item));
            }

            for (int i = 0; i < bobbers.Count; i++)
            {
                RigItem bobber = bobbers[i];
                float distance = MathUtility.ClampFinite(bobber.distance, 0f, MaxItemDistance, 0f);
                int index = FindConnector(result, distance);
                if (index < 0)
                {
                    Debug.LogWarning($"[FishingGear] 찌({distance:F2}m)를 매달 연결구가 없어 기본 연결구를 씀");
                    result.Add(GetItemInfo(new RigItem(RigItemKind.Connector, distance)));
                    index = result.Count - 1;
                }
                else if (result[index].HasHinged)
                {
                    Debug.LogWarning($"[FishingGear] 연결구({distance:F2}m)에 찌가 이미 있어 찌 하나를 버림");
                    continue;
                }

                var connector = new FishingConnectorSpec(FindConnectorSpecId(setup, distance));
                var spec = new FishingBobberSpec(bobber.specId);
                result[index] = result[index].WithHinged(RigItemKind.Bobber, spec.name, GetBobberSettings(spec, connector));
            }
        }

        // 같은 거리(1mm 안)의 연결구 항목 번호: 찌가 아직 없는 것을 먼저 (없으면 찌가 있는 것, 그것도 없으면 −1)
        static int FindConnector(List<RigItemInfo> items, float distance)
        {
            int occupied = -1;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Kind != RigItemKind.Connector || Mathf.Abs(items[i].Distance - distance) >= 0.001f)
                    continue;
                if (items[i].HasHinged == false)
                    return i;
                if (occupied < 0)
                    occupied = i;
            }
            return occupied;
        }

        static int FindConnectorSpecId(RigSetup setup, float distance)
        {
            for (int i = 0; i < setup.items.Count; i++)
            {
                RigItem item = setup.items[i];
                if (item != null && item.kind == RigItemKind.Connector && Mathf.Abs(MathUtility.ClampFinite(item.distance, 0f, MaxItemDistance, 0f) - distance) < 0.001f)
                    return item.specId;
            }
            return 0;
        }

        // 찌: 꼬리가 연결구에 붙은 막대. 다 잠기면 찌 질량 + 부력만큼의 물을 밀어냄
        // 연결구 값: 굽힘 강성 N·mm/rad → N·m/rad, 굽힘 감쇠 N·mm·s/rad → N·m·s/rad
        static RigHingedBodySettings GetBobberSettings(FishingBobberSpec spec, FishingConnectorSpec connector)
        {
            float mass = MathUtility.ClampFinite(spec.massG, 0.1f, 500f, 8f) * 0.001f;
            float buoyancy = MathUtility.ClampFinite(spec.buoyancyG, 0f, 500f, 12f) * 0.001f;
            float length = MathUtility.ClampFinite(spec.lengthMm, 1f, 1000f, 238f) * 0.001f;
            float diameter = MathUtility.ClampFinite(spec.diameterMm, 1f, 200f, 38f) * 0.001f;
            float height = Mathf.Min(MathUtility.ClampFinite(spec.heightMm, 1f, 1000f, 59f) * 0.001f, length);
            float bodyStart = Mathf.Min(MathUtility.ClampFinite(spec.bodyStartMm, 0f, 1000f, 116f) * 0.001f, length - height);
            float center = Mathf.Min(MathUtility.ClampFinite(spec.centerOfMassMm, 0f, 1000f, 145f) * 0.001f, length);
            float damping = MathUtility.ClampFinite(spec.surfaceDamping, 0f, 100f, 0f) * mass;
            float bendStiffness = MathUtility.ClampFinite(connector.bendStiffness, 0f, 1000f, 0.2f) * 0.001f;
            float bendDamping = MathUtility.ClampFinite(connector.bendDamping, 0f, 1000f, 1f) * 0.001f;
            var shape = RigShape.Stick(length, diameter, (mass + buoyancy) / WaterDensity, bodyStart, height);
            return new RigHingedBodySettings(mass, center, shape, new RigMaterial(ItemGroundFriction, damping), bendStiffness, bendDamping);
        }

        // 채비의 줄 위 장비 하나를 물리 값(질량 kg, 몸체 크기)으로. 찌는 GetItemInfos 가 연결구에 매닮
        // 저항은 모든 장비를 지름으로 구한 구 기준으로 계산 (배율 1)
        public RigItemInfo GetItemInfo(RigItem item)
        {
            float distance = MathUtility.ClampFinite(item.distance, 0f, MaxItemDistance, 0f);
            switch (item.kind)
            {
                case RigItemKind.Connector:
                {
                    var spec = new FishingConnectorSpec(item.specId);
                    float mass = MathUtility.ClampFinite(spec.massG, 0.001f, 100f, 0.1f) * 0.001f;
                    float diameter = MathUtility.ClampFinite(spec.diameterMm, 0.1f, 100f, 2f) * 0.001f;
                    float density = MathUtility.ClampFinite(spec.density, 1f, 30000f, 1200f);
                    return new RigItemInfo(item.kind, spec.name, distance, mass, RigShape.Point(diameter, mass / density, diameter), new RigMaterial(ItemGroundFriction));
                }
                case RigItemKind.Bobber:
                {
                    // 찌만 따로 받으면 기본 연결구(찌고무)에 매단 항목으로
                    var spec = new FishingBobberSpec(item.specId);
                    var connector = new FishingConnectorSpec(0);
                    return GetItemInfo(new RigItem(RigItemKind.Connector, distance)).WithHinged(RigItemKind.Bobber, spec.name, GetBobberSettings(spec, connector));
                }
                case RigItemKind.Sinker:
                {
                    var spec = new FishingSinkerSpec(item.specId);
                    float mass = MathUtility.ClampFinite(spec.massG, 0.01f, 1000f, 2f) * 0.001f;
                    float density = MathUtility.ClampFinite(spec.density, 1f, 30000f, 11340f);
                    return new RigItemInfo(item.kind, spec.name, distance, mass, RigShape.Sphere(mass, density), new RigMaterial(ItemGroundFriction));
                }
                case RigItemKind.Swivel:
                {
                    var spec = new FishingSwivelSpec(item.specId);
                    float mass = MathUtility.ClampFinite(spec.massG, 0.001f, 100f, 0.3f) * 0.001f;
                    float diameter = MathUtility.ClampFinite(spec.diameterMm, 0.1f, 100f, 3f) * 0.001f;
                    float density = MathUtility.ClampFinite(spec.density, 1f, 30000f, 8500f);
                    return new RigItemInfo(item.kind, spec.name, distance, mass, RigShape.Point(diameter, mass / density, diameter), new RigMaterial(ItemGroundFriction));
                }
                default:
                {
                    var spec = new FishingHookSpec(item.specId);
                    float mass = MathUtility.ClampFinite(spec.massG, 0.001f, 100f, 0.05f) * 0.001f;
                    float diameter = MathUtility.ClampFinite(spec.diameterMm, 0.1f, 100f, 5f) * 0.001f;
                    float density = MathUtility.ClampFinite(spec.density, 1f, 30000f, 7850f);
                    return new RigItemInfo(RigItemKind.Hook, spec.name, distance, mass, RigShape.Point(diameter, mass / density, diameter), new RigMaterial(ItemGroundFriction));
                }
            }
        }
    }
}
