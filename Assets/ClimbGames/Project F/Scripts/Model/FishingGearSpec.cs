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

    // 찌 한 종의 기본 데이터
    [Serializable]
    public class FishingBobberSpec
    {
        public int id;
        public string name;
        [Min(0.1f)] public float massG = 8f;            // 질량 (g)
        [Min(0f)] public float buoyancyG = 12f;         // 부력 (g): 찌가 띄울 수 있는 채비 무게
        [Min(1f)] public float diameterMm = 20f;        // 몸통 지름 (mm)
        [Min(1f)] public float heightMm = 30f;          // 몸통 높이 (mm): 이 높이만큼 잠기면 다 잠김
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

    public enum RigItemKind
    {
        Hook,
        Sinker,
        Swivel,
        Bobber,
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

        // 찌 채비: 찌 + 봉돌 + 바늘
        public static RigSetup CreateBobberRig()
        {
            var setup = new RigSetup();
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

        // 목줄 채비: 찌 + 봉돌 + 도래 + (목줄) + 바늘
        public static RigSetup CreateLeaderRig()
        {
            var setup = new RigSetup();
            setup.items.Add(new RigItem(RigItemKind.Bobber, 1.5f));
            setup.items.Add(new RigItem(RigItemKind.Sinker, 0.6f));
            setup.items.Add(new RigItem(RigItemKind.Swivel, 0.5f));
            setup.items.Add(new RigItem(RigItemKind.Hook, 0f));
            setup.useLeader = true;
            setup.leaderLineId = 1;
            return setup;
        }
    }

    // 장비 하나를 물리 값으로 바꾼 것 (FishingGear.GetItemInfo)
    public readonly struct RigItemInfo
    {
        public readonly RigItemKind Kind;
        public readonly string Name;
        public readonly float Distance;     // 바늘에서의 줄 길이 (m)
        public readonly float Mass;         // 질량 (kg)
        public readonly RigBody Body;       // 몸체 크기 (저항·부력·지면 접촉)

        public RigItemInfo(RigItemKind kind, string name, float distance, float mass, RigBody body)
        {
            Kind = kind;
            Name = name;
            Distance = distance;
            Mass = mass;
            Body = body;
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
        private const float ItemGroundFriction = 0.2f;  // 장비의 땅 마찰 계수 (땅 재질 데이터가 생기면 옮김)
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

        // 채비의 장비 하나를 물리 값(질량 kg, 몸체 크기)으로
        // 저항은 모든 장비를 지름으로 구한 구 기준으로 계산 (배율 1)
        public RigItemInfo GetItemInfo(RigItem item)
        {
            float distance = MathUtility.ClampFinite(item.distance, 0f, MaxItemDistance, 0f);
            switch (item.kind)
            {
                case RigItemKind.Bobber:
                {
                    // 노드는 몸통 아래 끝: 다 잠기면 찌 질량 + 부력만큼의 물을 밀어냄
                    var spec = new FishingBobberSpec(item.specId);
                    float mass = MathUtility.ClampFinite(spec.massG, 0.1f, 500f, 8f) * 0.001f;
                    float buoyancy = MathUtility.ClampFinite(spec.buoyancyG, 0f, 500f, 12f) * 0.001f;
                    float diameter = MathUtility.ClampFinite(spec.diameterMm, 1f, 200f, 20f) * 0.001f;
                    float height = MathUtility.ClampFinite(spec.heightMm, 1f, 500f, 30f) * 0.001f;
                    float damping = MathUtility.ClampFinite(spec.surfaceDamping, 0f, 100f, 0f) * mass;
                    var body = new RigBody(diameter, (mass + buoyancy) / WaterDensity, height, height * 0.5f, 1f, ItemGroundFriction, damping);
                    return new RigItemInfo(item.kind, spec.name, distance, mass, body);
                }
                case RigItemKind.Sinker:
                {
                    var spec = new FishingSinkerSpec(item.specId);
                    float mass = MathUtility.ClampFinite(spec.massG, 0.01f, 1000f, 2f) * 0.001f;
                    float density = MathUtility.ClampFinite(spec.density, 1f, 30000f, 11340f);
                    return new RigItemInfo(item.kind, spec.name, distance, mass, RigBody.Sphere(mass, density, ItemGroundFriction));
                }
                case RigItemKind.Swivel:
                {
                    var spec = new FishingSwivelSpec(item.specId);
                    float mass = MathUtility.ClampFinite(spec.massG, 0.001f, 100f, 0.3f) * 0.001f;
                    float diameter = MathUtility.ClampFinite(spec.diameterMm, 0.1f, 100f, 3f) * 0.001f;
                    float density = MathUtility.ClampFinite(spec.density, 1f, 30000f, 8500f);
                    return new RigItemInfo(item.kind, spec.name, distance, mass, new RigBody(diameter, mass / density, diameter, 0f, 1f, ItemGroundFriction));
                }
                default:
                {
                    var spec = new FishingHookSpec(item.specId);
                    float mass = MathUtility.ClampFinite(spec.massG, 0.001f, 100f, 0.05f) * 0.001f;
                    float diameter = MathUtility.ClampFinite(spec.diameterMm, 0.1f, 100f, 5f) * 0.001f;
                    float density = MathUtility.ClampFinite(spec.density, 1f, 30000f, 7850f);
                    return new RigItemInfo(RigItemKind.Hook, spec.name, distance, mass, new RigBody(diameter, mass / density, diameter, 0f, 1f, ItemGroundFriction));
                }
            }
        }
    }
}
