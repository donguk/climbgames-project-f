using System;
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

    // 줄에 다는 장비 종류
    public enum RigItemKind
    {
        Hook,
        Sinker,
        Swivel,
        Bobber,
        Stopper,    // 찌멈춤 (면사매듭 + 반달구슬): 노드가 아니라 줄 위 표시 (RigLineMark)
        UnderwaterFloat,    // 수중찌: 줄이 지나 미끄러지는 가라앉는 찌 (반유동 · 전유동)
    }

    // 장비 하나의 데이터: 사람이 읽는 값(g, mm, kg)을 필드로, 물리 값(kg, m, N)을 프로퍼티로 가짐
    // - 값은 표나 인스펙터에서 오므로 프로퍼티가 범위를 막음 (NaN · 무한대도 막음)
    // - 실행 상태는 없음: 지금 휜 정도 · 풀린 줄은 RodModel · ReelModel, 달린 자리는 RigAttachment
    [Serializable]
    public abstract class RigGearData
    {
        protected const float GroundFriction = 0.5f;    // 장비의 땅 마찰 계수: 납 · 흙 · 풀 약 0.5 ~ 0.6, 줄 점과 같은 값 (땅 재질 데이터가 생기면 옮김)

        public string name;

        // 값이 같은 새 데이터 (필드는 값이거나 문자열이라 얕은 복사로 충분. 데이터를 안에 가진 BobberData 는 그것도 복사)
        public virtual RigGearData Clone()
        {
            return (RigGearData)MemberwiseClone();
        }
    }

    // 낚싯대
    [Serializable]
    public class RodData : RigGearData
    {
        public FishingRodAction action = FishingRodAction.Regular;
        [Tooltip("파워 (kg): 이 하중에서 팁 처짐이 로드 길이 × RodPowerDeflectionRatio")]
        [Range(0.1f, 100f)] public float powerKg = 5f;
        [Tooltip("적정 채비 무게 (g): 이 무게에서 팁 처짐이 로드 길이 × RodLightDeflectionRatio (가벼운 하중에서의 무르기)")]
        [Range(0.1f, 1000f)] public float lureG = 20f;

        // 파워 하중 (N)
        public float PowerForce => MathUtility.ClampFinite(powerKg, 0.1f, 100f, 5f) * FishingPhysics.KgToNewton;
        // 적정 채비 무게의 힘 (N)
        public float LightForce => MathUtility.ClampFinite(lureG, 0.1f, 1000f, 20f) * 0.001f * FishingPhysics.KgToNewton;

        // 마디 위치(그립에서 m, 커지는 순서, 마지막은 팁)로 휨 표를 만듦. 만들 수 없으면 null
        public RodProfile CreateProfile(float[] jointOffsets)
        {
            if (jointOffsets == null || jointOffsets.Length == 0)
                return null;

            float length = jointOffsets[jointOffsets.Length - 1];
            return RodProfile.Create(jointOffsets, LightForce, length * FishingPhysics.RodLightDeflectionRatio, PowerForce, length * FishingPhysics.RodPowerDeflectionRatio);
        }
    }

    // 릴: 지금 드랙(노브)과 감는 중인지는 실행 상태라 여기에 없음
    [Serializable]
    public class ReelData : RigGearData
    {
        [Tooltip("최대 드랙 (kg): 드랙 노브 상한")]
        [Range(0.1f, 100f)] public float maxDragKg = 5f;
        [Tooltip("감기 속도 (m/s): 감는 동안의 속도")]
        [Range(0.1f, 10f)] public float retrieveSpeed = 1f;

        public float MaxDragKg => MathUtility.ClampFinite(maxDragKg, 0.1f, 100f, 5f);
        public float RetrieveSpeed => MathUtility.ClampFinite(retrieveSpeed, 0.1f, 10f, 1f);

        // 드랙 노브 기본값 (kg): 줄 강도 × DefaultDragRatio 와 최대 드랙 중 낮은 값 (줄이 없으면 최대 드랙)
        public float GetDefaultDragKg(LineData line)
        {
            return line != null ? Mathf.Min(MaxDragKg, line.BreakKg * FishingPhysics.DefaultDragRatio) : MaxDragKg;
        }
    }

    // 줄 (원줄 · 목줄)
    [Serializable]
    public class LineData : RigGearData
    {
        public FishingLineMaterial material = FishingLineMaterial.Mono;
        [Tooltip("줄 강도 (kg)")]
        [Range(0.1f, 100f)] public float breakKg = 4f;
        [Tooltip("끊어질 때 늘어난 비율 (%): 모노 25 / 플로로 20 / 합사 4")]
        [Range(1f, 100f)] public float stretchPercent = 25f;
        [Tooltip("굵기 (mm)")]
        [Range(0.01f, 5f)] public float diameterMm = 0.28f;
        [Tooltip("끊김 한계를 넘은 채 버티는 시간 (초)")]
        [Range(0.1f, 10f)] public float breakTime = 1.5f;
        [Tooltip("화면 줄 색 (물리에 쓰지 않음)")]
        public Color color = new Color(0.95f, 0.95f, 0.95f, 1f);

        public float BreakKg => MathUtility.ClampFinite(breakKg, 0.1f, 100f, 4f);
        public float BreakForce => BreakKg * FishingPhysics.KgToNewton;
        public float BreakTime => MathUtility.ClampFinite(breakTime, 0.1f, 10f, 1.5f);
        // 줄 강성 (N, 줄을 1 배 늘리는 힘): 줄 강도에서 stretchPercent 만큼 늘어나게
        public float Stiffness => BreakForce / (MathUtility.ClampFinite(stretchPercent, 1f, 100f, 25f) * 0.01f);
        // 굵기 (m)
        public float Diameter => MathUtility.ClampFinite(diameterMm, 0.01f, 5f, 0.3f) * 0.001f;
        // 재질 밀도 (kg/m³)
        public float MaterialDensity => material switch
        {
            FishingLineMaterial.Fluoro => 1780f,
            FishingLineMaterial.Braid => 980f,
            _ => 1140f,
        };
    }

    // 줄에 묶는 장비: 봉돌 · 도래 · 바늘 (찌의 줄에 다는 부분은 BobberMountData)
    // 저항은 지름으로 구한 구 기준으로 계산 (배율 1)
    [Serializable]
    public class RigItemData : RigGearData
    {
        [ReadOnly] public RigItemKind kind = RigItemKind.Sinker;
        [Tooltip("질량 (g)")]
        [Range(0.001f, 1000f)] public float massG = 2f;
        [Tooltip("크기 (mm): 저항을 계산하는 구의 지름. 0 이면 질량과 밀도로 구한 구의 지름 (봉돌)")]
        [Range(0f, 100f)] public float diameterMm;
        [Tooltip("재질 밀도 (kg/m³): 납 11340, 황동 8500, 강철 7850, 고무 1200")]
        [Range(1f, 30000f)] public float density = 11340f;
        [Tooltip("줄이 이 장비의 구멍을 지나 미끄러짐 (구멍찌 · 찌홀더 · 수중찌 · 유동 봉돌). 거리는 처음 놓는 자리일 뿐, 그 뒤 자리는 장력 · 마찰 · 찌멈춤이 정함")]
        public bool isSliding;
        [Tooltip("줄과 구멍의 마찰 계수: 나일론 ↔ 플라스틱 약 0.2 (꺾인 줄에서만 버팀: 센 쪽 ≤ e^(μθ) × 약한 쪽)")]
        [Range(0f, 2f)] public float slideFriction = 0.2f;

        // 질량 (kg)
        public float Mass => MathUtility.ClampFinite(massG, 0.001f, 1000f, 1f) * 0.001f;
        // 줄 구멍 마찰 계수
        public float SlideFriction => MathUtility.ClampFinite(slideFriction, 0f, RigNode.MaxSlideFriction, 0.2f);
        public RigMaterial Material => new RigMaterial(GroundFriction);
        public RigShape Shape
        {
            get
            {
                float materialDensity = MathUtility.ClampFinite(density, 1f, 30000f, 7850f);
                if (MathUtility.IsPositive(diameterMm) == false)
                    return RigShape.Sphere(Mass, materialDensity);

                float diameter = Mathf.Clamp(diameterMm, 0.1f, 100f) * 0.001f;
                return RigShape.Point(diameter, Mass / materialDensity, diameter);
            }
        }

        public RigItemData()
        {
        }

        public RigItemData(RigItemKind kind, string name, float massG, float diameterMm, float density)
        {
            this.kind = kind;
            this.name = name;
            this.massG = massG;
            this.diameterMm = diameterMm;
            this.density = density;
        }

        // 줄을 따라 미끄러지게 함 (마찰 계수 friction)
        public RigItemData WithSliding(float friction)
        {
            isSliding = true;
            slideFriction = friction;
            return this;
        }
    }

    // 찌에서 줄이 지나는 곳
    public enum BobberLinePath
    {
        Tail,           // 꼬리 한 점: 찌고무 · 고리 (줄이 찌 몸통에 닿지 않음)
        ThroughBody,    // 몸통 통과: 위 구멍(머리)으로 들어와 아래 구멍(꼬리)으로 나감 (구멍찌). 줄을 타고 미끄러지는 찌에서만
    }

    // 찌에서 줄에 직접 달리는 부분 (찌고무, 찌홀더, 구멍찌의 구멍). 찌(BobberData)가 하나씩 가지고, 줄 위 노드의 값이 됨
    [Serializable]
    public class BobberMountData : RigItemData
    {
        [Tooltip("줄에서 찌 고리까지 거리 (mm): 찌홀더의 다리 + 스냅, 찌고무의 가운데 → 위 끝. 구멍찌는 0. 물리는 이만큼 찌 막대가 아래로 더 긴 것으로 봄")]
        [Range(0f, 200f)] public float linkLengthMm;

        [Tooltip("줄이 지나는 곳: 꼬리 한 점(찌고무 · 고리), 몸통 통과(구멍찌, 미끄러질 때만). 미끄러짐(isSliding)과 따로 정함")]
        public BobberLinePath linePath = BobberLinePath.Tail;

        // 줄이 찌 몸통을 지남 (미끄러지지 않으면 꼬리 한 점으로 봄)
        public bool IsLinePassing => isSliding && linePath == BobberLinePath.ThroughBody;
        // 줄에서 찌 고리까지 거리 (m). 줄이 몸통을 지나는 찌는 중간 부품이 없음
        public float LinkLength => IsLinePassing ? 0f : MathUtility.ClampFinite(linkLengthMm, 0f, 200f, 0f) * 0.001f;

        public BobberMountData()
            : this("찌고무", 0.1f, 2f, 1200f)
        {
        }

        public BobberMountData(string name, float massG, float diameterMm, float density, float linkLengthMm = 0f)
            : base(RigItemKind.Bobber, name, massG, diameterMm, density)
        {
            this.linkLengthMm = linkLengthMm;
        }

        // 줄이 찌 몸통을 지나 미끄러지게 함 (구멍찌, 마찰 계수 friction)
        public BobberMountData WithLinePassing(float friction)
        {
            WithSliding(friction);
            linePath = BobberLinePath.ThroughBody;
            return this;
        }
    }

    // 찌: 줄에 다는 부분(mount)에 꼬리로 매달리는 막대. 다 잠기면 질량 + 부력만큼의 물을 밀어냄
    [Serializable]
    public class BobberData : RigGearData
    {
        [Tooltip("줄에 직접 달리는 부분: 찌고무, 찌홀더, 구멍찌의 구멍")]
        public BobberMountData mount = new BobberMountData();

        [Tooltip("질량 (g)")]
        [Range(0.1f, 500f)] public float massG = 8f;
        [Tooltip("부력 (g): 찌가 띄울 수 있는 채비 무게")]
        [Range(0f, 500f)] public float buoyancyG = 12f;
        [Tooltip("수면 감쇠 (1/s): 수면에서 위아래 흔들림이 줄어드는 빠르기")]
        [Range(0f, 100f)] public float surfaceDamping;

        [Header("연결부 (꼬리)")]
        [Tooltip("굽힘 강성 (N·mm/rad): 찌를 줄 방향으로 되돌리는 회전 스프링. 휘는 튜브가 있는 고무용 찌만 있고, 고리찌 · 구멍찌는 0 (자유 진자)")]
        [Range(0f, 1000f)] public float bendStiffness = 0.2f;
        [Tooltip("굽힘 감쇠 (N·mm·s/rad): 찌와 줄 사이 회전을 줄이는 내부 마찰. 튜브는 크고, 고리는 축 마찰 정도로 작음")]
        [Range(0f, 1000f)] public float bendDamping = 1f;

        [Header("모양 (모델에 RigModelShape 가 있으면 그 값으로 덮음)")]
        [Tooltip("전체 길이 (mm): 꼬리 끝 ~ 안테나 끝 (지면 · 회전 관성)")]
        [Range(1f, 1000f)] public float lengthMm = 238f;
        [Tooltip("꼬리 끝에서 몸통 아래 끝까지 (mm)")]
        [Range(0f, 1000f)] public float bodyStartMm = 116f;
        [Tooltip("몸통 높이 (mm): 부력은 몸통만 가짐")]
        [Range(1f, 1000f)] public float heightMm = 59f;
        [Tooltip("몸통 지름 (mm)")]
        [Range(1f, 200f)] public float diameterMm = 38f;
        [Tooltip("꼬리 끝에서 무게중심까지 (mm): 물 위에서 서려면 (부력 × 부력 중심) > (무게 × 이 값)")]
        [Range(0f, 1000f)] public float centerOfMassMm = 145f;

        // 질량 (kg)
        public float Mass => MathUtility.ClampFinite(massG, 0.1f, 500f, 8f) * 0.001f;
        // 꼬리에서 무게중심까지 (m)
        public float CenterOfMass => Mathf.Min(MathUtility.ClampFinite(centerOfMassMm, 0f, 1000f, 145f) * 0.001f, Length);
        // 굽힘 강성 (N·m/rad), 감쇠 (N·m·s/rad)
        public float BendStiffness => MathUtility.ClampFinite(bendStiffness, 0f, 1000f, 0.2f) * 0.001f;
        public float BendDamping => MathUtility.ClampFinite(bendDamping, 0f, 1000f, 1f) * 0.001f;
        public RigMaterial Material => new RigMaterial(GroundFriction, MathUtility.ClampFinite(surfaceDamping, 0f, 100f, 0f) * Mass);
        public RigShape Shape => GetShape(0f);

        public override RigGearData Clone()
        {
            var clone = (BobberData)base.Clone();
            clone.mount = (BobberMountData)mount?.Clone();
            return clone;
        }

        float Length => MathUtility.ClampFinite(lengthMm, 1f, 1000f, 238f) * 0.001f;

        // 꼬리 아래로 linkLength(m) 만큼 부력 없는 막대가 더 이어진 모양 (찌홀더의 스냅까지 한 막대로 봄)
        public RigShape GetShape(float linkLength)
        {
            float buoyancy = MathUtility.ClampFinite(buoyancyG, 0f, 500f, 12f) * 0.001f;
            float diameter = MathUtility.ClampFinite(diameterMm, 1f, 200f, 38f) * 0.001f;
            float height = Mathf.Min(MathUtility.ClampFinite(heightMm, 1f, 1000f, 59f) * 0.001f, Length);
            float bodyStart = Mathf.Min(MathUtility.ClampFinite(bodyStartMm, 0f, 1000f, 116f) * 0.001f, Length - height);
            return RigShape.Stick(linkLength + Length, diameter, (Mass + buoyancy) / RigFluid.WaterDensity, linkLength + bodyStart, height);
        }

        // 모델에서 읽은 모양(m)을 넣음. 질량 · 부력은 그대로
        public void SetModelShape(float length, float bodyStart, float bodyLength, float diameter, float centerOfMass)
        {
            lengthMm = length * 1000f;
            bodyStartMm = bodyStart * 1000f;
            heightMm = bodyLength * 1000f;
            diameterMm = diameter * 1000f;
            centerOfMassMm = centerOfMass * 1000f;
        }
    }
}
