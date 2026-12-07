using UnityEngine;

namespace ClimbGames.ProjectF
{
    /// <summary>
    /// 낚시대 본 체인을 회전시켜 초릿대 휨을 표현한다.
    /// 팁의 움직임(관성, 떨림, 채비 무게, 입질, 피칭 당김)은 채비 물리(RigSimulation 의 RodModel)가 팁을 스프링에 묶인 노드로 같이 푼다.
    /// 이 컴포넌트는
    /// - 로드 자세를 준다 (GetRodPose): 그립, 로드 축, 정적 휨(로드 자중)만 반영한 팁 앵커 (지금 휜 각도는 쓰지 않음)
    /// - 로드 값을 준다 (GetRodSettings): 휨 스프링, 팁 진동수·감쇠, 휜 각도별 그립 ~ 팁 거리 표
    /// - 물리가 푼 팁 위치에 맞춰 본을 휜다 (FollowTip)
    /// </summary>
    public class FishingRodBender : MonoBehaviour
    {
        private const int TableSize = 128;

        [Header("Bones")]
        [SerializeField] private Transform root;
        [SerializeField] private Transform[] bones;
        [SerializeField] private Transform poleTip;
        [Tooltip("본 인덱스(0=손잡이 쪽, 1=팁 쪽)에 따른 휨 분배")]
        [SerializeField] private AnimationCurve bendCurve = new AnimationCurve(new Keyframe(0f, 0.02f), new Keyframe(0.5f, 0.25f), new Keyframe(1f, 1f));

        [Header("Static Bend")]
        [Tooltip("로드 전체가 휠 수 있는 최대 각도 (deg)")]
        [SerializeField, Range(1f, 120f)] private float maxBendAngle = 90f;
        [Tooltip("로드 자체 무게에 의한 처짐 (deg, 로드가 수평일 때). 채비 무게는 줄 물리로 들어감")]
        [SerializeField, Range(0f, 30f)] private float gravityBendAngle = 3f;

        [Header("Tip Spring (채비 물리에서 풂)")]
        [Tooltip("하중 없을 때 팁 고유 진동수 (Hz). 높을수록 빠르고 가볍게 떨림")]
        [SerializeField, Range(0.5f, 8f)] private float tipFrequency = 3.2f;
        [Tooltip("감쇠비. 낮을수록 오래 떨림")]
        [SerializeField, Range(0.02f, 1.5f)] private float dampingRatio = 0.12f;
        [Tooltip("공기 저항 (1/s). 클수록 빠르게 돌리거나 움직일 때 계속 뒤처짐")]
        [SerializeField, Range(0f, 30f)] private float airDrag = 3f;
        [Tooltip("기준 하중 (N). 0.1N ≈ 10g 이 매달린 무게. 장비 데이터가 있으면 로드 파워(kg)로 덮어씀")]
        [SerializeField, Min(0.01f)] private float referenceTension = 0.1f;
        [Tooltip("기준 하중일 때 휨 각도 (deg). 하중이 커질수록 maxBendAngle 까지 포화")]
        [SerializeField, Range(0.5f, 60f)] private float referenceBendAngle = 12f;
        [Tooltip("팁 유효 질량 상한 (kg). 0 이면 상한 없음 (진동수와 휨 세기로 정해진 값 그대로)")]
        [SerializeField, Range(0f, 2f)] private float maxTipMass = 0f;

        private Quaternion[] initialRotations;
        private float[] weights;
        private float[] boneOffsets;        // 루트 로컬 Y: 각 본 원점, 마지막은 팁
        private Vector2[] tipTable;         // 총 휨 각 θ(0 ~ maxBendAngle) → 루트 로컬 (횡, 축) 팁 위치
        private float[] polarTable;         // θ → 팁 위치각 (deg)
        private float[] radiusByPolarLocal; // 위치각 0 ~ maxPolar 균등 간격 → 그립 ~ 팁 거리 (루트 로컬)
        private float[] radiusByPolarWorld; // 위 표에 루트 스케일을 곱한 값 (채비 물리에 넘김)
        private float radiusScale = -1f;    // radiusByPolarWorld 를 만들 때의 루트 스케일
        private float maxPolar;             // 최대 휨일 때 팁 위치각 (deg)
        private bool isCached;

        // 로드 정역학으로 만든 휨 표 (없으면 null: bendCurve 로 나눈 옛 표를 씀)
        private RodProfile profile;
        private float profileScale = 1f;    // profile 을 만들 때의 루트 스케일 (profile 은 월드 단위)
        private float[] profileOffsets;     // profile 에 넘긴 마디 위치 (월드 단위)
        private float[] profileAngles;      // 마디별 휨 각 (deg), FollowTip 이 채움

        private Vector2 bend;               // 루트 로컬 (x, z) 평면의 총 휨 벡터 (deg)

        public Vector2 CurrentBend => bend;
        public float CurrentBendAngle => bend.magnitude;
        public Transform PoleTip => poleTip;
        /// <summary>휨 표 (SetRodSpec 으로 만듦, 없으면 null)</summary>
        public RodProfile Profile => profile;

        void Awake()
        {
            CacheBones();
        }

        void OnDisable()
        {
            ResetBend();
        }

        private void CacheBones()
        {
            isCached = false;
            if (root == null || bones == null || bones.Length == 0)
                return;

            initialRotations = new Quaternion[bones.Length];
            for (int i = 0; i < bones.Length; ++i)
                initialRotations[i] = bones[i] != null ? bones[i].localRotation : Quaternion.identity;

            // 쉬는 자세에서 본은 루트 로컬 Y 축 위에 일렬
            boneOffsets = new float[bones.Length + 1];
            for (int i = 0; i < bones.Length; ++i)
                boneOffsets[i] = bones[i] != null ? root.InverseTransformPoint(bones[i].position).y : 0f;

            Transform last = bones[bones.Length - 1];
            Transform tip = poleTip != null ? poleTip : (last.childCount > 0 ? last.GetChild(0) : last);
            boneOffsets[bones.Length] = root.InverseTransformPoint(tip.position).y;

            WarnIfOffAxis(tip);

            CacheWeights();
            isCached = true;
            BuildTables();
        }

        // 휨 모델은 쉬는 자세에서 본·팁이 루트 로컬 Y 축 위에 일렬이라고 보고 Y 거리만 씀
        // 옆(x·z)으로 벗어나 있으면 계산용 팁과 메시 팁(poleTip)이 그만큼 어긋남
        private void WarnIfOffAxis(Transform tip)
        {
            const float Tolerance = 0.001f;   // m
            for (int i = 0; i <= bones.Length; ++i)
            {
                Transform target = i < bones.Length ? bones[i] : tip;
                if (target == null)
                    continue;

                Vector3 local = root.InverseTransformPoint(target.position);
                float lateral = root.TransformVector(new Vector3(local.x, 0f, local.z)).magnitude;
                if (lateral > Tolerance)
                {
                    Debug.LogWarning($"[FishingRodBender] {target.name} 이 로드 축(루트 로컬 Y)에서 {lateral * 1000f:F1}mm 벗어나 있음: 휨 모델은 축 위 일렬을 가정함, 줄 시작점이 메시와 어긋나 줄이 떨릴 수 있음");
                    return;
                }
            }
        }

        // 본 정보가 준비됐는지: 아직이면 지금 준비를 시도 (Awake 전에 불리거나 에디터에서 Awake 없이 쓸 때), root·bones 가 없으면 false
        private bool EnsureCached()
        {
            if (isCached == false)
                CacheBones();
            return isCached;
        }

        private void CacheWeights()
        {
            weights = new float[bones.Length];

            float sum = 0f;
            for (int i = 0; i < bones.Length; ++i)
            {
                float t = bones.Length > 1 ? (float)i / (bones.Length - 1) : 1f;
                weights[i] = Mathf.Max(0f, bendCurve.Evaluate(t));
                sum += weights[i];
            }

            for (int i = 0; i < weights.Length; ++i)
                weights[i] = sum > 0f ? weights[i] / sum : 1f / weights.Length;
        }

        // 총 휨 각 θ 일 때 루트 로컬 (횡, 축) 팁 위치 (본 i 가 θ·w_i 만큼 같은 방향으로 꺾인 평면 체인)
        private Vector2 EvaluateTip(float bendDegrees)
        {
            float x = 0f, y = boneOffsets[0];
            float angle = 0f;
            for (int i = 0; i < bones.Length; ++i)
            {
                angle += bendDegrees * weights[i] * Mathf.Deg2Rad;
                float length = boneOffsets[i + 1] - boneOffsets[i];
                x += Mathf.Sin(angle) * length;
                y += Mathf.Cos(angle) * length;
            }
            return new Vector2(x, y);
        }

        private void BuildTables()
        {
            tipTable = new Vector2[TableSize];
            polarTable = new float[TableSize];
            for (int i = 0; i < TableSize; ++i)
            {
                float theta = maxBendAngle * i / (TableSize - 1);
                tipTable[i] = EvaluateTip(theta);
                polarTable[i] = Mathf.Atan2(tipTable[i].x, tipTable[i].y) * Mathf.Rad2Deg;
            }

            // 위치각 → 팁 반지름 (채비 물리가 팁을 휜 로드가 닿을 수 있는 궤적 위에 묶을 때 씀, FollowTip 과 같은 변환)
            maxPolar = polarTable[TableSize - 1];
            radiusByPolarLocal = new float[TableSize];
            for (int k = 0; k < TableSize; ++k)
            {
                float polar = maxPolar * k / (TableSize - 1);
                radiusByPolarLocal[k] = SampleTip(PolarToBend(polar)).magnitude;
            }
            radiusScale = -1f;
        }

        // 총 휨 각 θ → 팁 위치각 (deg), PolarToBend 의 역
        private float BendToPolar(float bendDegrees)
        {
            float f = Mathf.Clamp01(bendDegrees / maxBendAngle) * (TableSize - 1);
            int i = Mathf.Clamp((int)f, 0, TableSize - 2);
            return Mathf.Lerp(polarTable[i], polarTable[i + 1], f - i);
        }

        // 루트 스케일이 바뀔 때만 월드 반지름 표를 다시 만듦 (매 프레임 할당하지 않음)
        // 균등 스케일을 가정함 (x·z 와 y 스케일이 다르면 메시 팁과 어긋남)
        private float[] GetRadiusByPolarWorld()
        {
            if (radiusByPolarLocal == null)
                return null;

            float scale = Mathf.Abs(root.lossyScale.y);
            if (radiusByPolarWorld == null || radiusByPolarWorld.Length != radiusByPolarLocal.Length || Mathf.Abs(scale - radiusScale) > 1e-6f)
            {
                if (radiusByPolarWorld == null || radiusByPolarWorld.Length != radiusByPolarLocal.Length)
                    radiusByPolarWorld = new float[radiusByPolarLocal.Length];
                for (int k = 0; k < radiusByPolarLocal.Length; ++k)
                    radiusByPolarWorld[k] = radiusByPolarLocal[k] * scale;
                radiusScale = scale;
            }
            return radiusByPolarWorld;
        }

        private Vector2 SampleTip(float bendDegrees)
        {
            float f = Mathf.Clamp(bendDegrees / maxBendAngle, 0f, 1f) * (TableSize - 1);
            int i = Mathf.Min((int)f, TableSize - 2);
            return Vector2.Lerp(tipTable[i], tipTable[i + 1], f - i);
        }

        // 팁 위치각 → 총 휨 각 (위치각은 θ 에 대해 단조 증가)
        private float PolarToBend(float polarDegrees)
        {
            if (polarDegrees <= 0f)
                return 0f;
            if (polarDegrees >= polarTable[TableSize - 1])
                return maxBendAngle;

            int lo = 0, hi = TableSize - 1;
            while (hi - lo > 1)
            {
                int mid = (lo + hi) / 2;
                if (polarTable[mid] < polarDegrees)
                    lo = mid;
                else
                    hi = mid;
            }

            float range = polarTable[hi] - polarTable[lo];
            float t = range > 1e-6f ? (polarDegrees - polarTable[lo]) / range : 0f;
            return maxBendAngle * (lo + t) / (TableSize - 1);
        }

        /// <summary>로드 파워: referenceForce(N) 하중일 때 referenceBendAngle(deg) 만큼 휨 (장비 데이터로 덮어씀)</summary>
        public void SetPower(float referenceForce, float referenceBendAngle)
        {
            referenceTension = MathUtility.PositiveOr(referenceForce, referenceTension);
            if (float.IsFinite(referenceBendAngle))
                this.referenceBendAngle = Mathf.Clamp(referenceBendAngle, 0.5f, maxBendAngle * 0.95f);
        }

        public void ResetBend()
        {
            bend = Vector2.zero;
            ApplyBones();
        }

        // 채비 물리(RigSimulation, RodModel)용 보기 전용 경로 ---------------------
        // 팁의 움직임은 RodModel 이 풀고, 이 컴포넌트는 값을 주고 푼 팁 위치에 맞춰 본을 휨

        /// <summary>로드 값: 휨 스프링(힘 표 또는 기준 하중·처짐), 팁 진동수·감쇠, 휜 각도별 그립 ~ 팁 거리 표. 본 정보가 없으면 default (RodModel.Configure 가 false)</summary>
        public RodSettings GetRodSettings()
        {
            if (!EnsureCached())
                return default;

            // 휨 표가 있으면 힘 곡선과 거리 표를 모두 거기서 가져옴 (FollowTip 이 같은 표로 본을 휘므로 메시 팁과 맞음)
            if (profile != null)
            {
                return new RodSettings()
                {
                    referenceForce = profile.PowerForce,
                    referenceDeflection = profile.PowerDeflection,
                    maxDeflection = profile.MaxDeflection,
                    frequency = tipFrequency,
                    dampingRatio = dampingRatio,
                    airDrag = airDrag,
                    maxTipMass = maxTipMass,
                    forceByDeflection = profile.ForceByDeflection,
                    reachByAngle = profile.ReachByAngle,
                    reachAngleRange = profile.MaxAngle,
                };
            }

            // 표(tipTable)는 루트 로컬 단위라 처짐 거리에도 루트 스케일을 곱함 (거리 표 GetRadiusByPolarWorld 와 같은 단위)
            float scale = Mathf.Abs(root.lossyScale.y);
            Vector2 rest = tipTable[0];
            return new RodSettings()
            {
                referenceForce = referenceTension,
                referenceDeflection = Vector2.Distance(SampleTip(Mathf.Min(referenceBendAngle, maxBendAngle * 0.95f)), rest) * scale,
                maxDeflection = Vector2.Distance(SampleTip(maxBendAngle), rest) * scale,
                frequency = tipFrequency,
                dampingRatio = dampingRatio,
                airDrag = airDrag,
                maxTipMass = maxTipMass,
                reachByAngle = GetRadiusByPolarWorld(),
                reachAngleRange = maxPolar,
            };
        }

        /// <summary>
        /// 로드 스펙으로 휨 표를 만듦 (로드를 마디마다 강성이 다른 막대로 본 정역학, RodProfile).
        /// lightForce(N, 적정 채비 무게)에서 팁이 로드 길이 × RodLightDeflectionRatio, powerForce(N, 파워)에서 로드 길이 × RodPowerDeflectionRatio 만큼 처짐.
        /// 만들지 못하면 false (bendCurve 로 나눈 옛 표와 SetPower 값을 그대로 씀). 루트 스케일이 바뀌면 다시 불러야 함.
        /// </summary>
        public bool SetRodSpec(float lightForce, float powerForce)
        {
            profile = null;
            if (!EnsureCached())
                return false;

            float scale = Mathf.Abs(root.lossyScale.y);
            if (MathUtility.IsPositive(scale) == false)
                return false;

            if (profileOffsets == null || profileOffsets.Length != boneOffsets.Length)
                profileOffsets = new float[boneOffsets.Length];
            for (int i = 0; i < boneOffsets.Length; ++i)
                profileOffsets[i] = boneOffsets[i] * scale;
            if (profileAngles == null || profileAngles.Length != bones.Length)
                profileAngles = new float[bones.Length];

            float length = profileOffsets[profileOffsets.Length - 1];
            profile = RodProfile.Create(profileOffsets, lightForce, length * FishingPhysics.RodLightDeflectionRatio, powerForce, length * FishingPhysics.RodPowerDeflectionRatio);
            profileScale = scale;
            return profile != null;
        }

        /// <summary>로드 자세: 그립 위치, 로드 축, 휘지 않았을 때의 팁 위치(정적 휨만 반영한 앵커). 본 정보가 없으면 false</summary>
        public bool GetRodPose(out Vector3 grip, out Vector3 axis, out Vector3 anchor)
        {
            if (!EnsureCached())
            {
                grip = transform.position;
                axis = transform.up;
                anchor = poleTip != null ? poleTip.position : transform.position;
                return false;
            }

            grip = root.position;
            axis = root.up;
            anchor = profile != null ? GetProfileAnchor() : root.TransformPoint(BendToLocalTip(GetStaticBend()));
            return true;
        }

        // 휨 표를 쓸 때의 앵커: 정적 휨(로드 자중)의 팁 위치각은 옛 표에서 구하고, 그립 ~ 팁 거리는 휨 표에서 구함
        // (RodModel 의 길이 방향 스프링이 같은 표로 팁을 잡으므로, 앵커가 그 궤적 위에 있어야 두 스프링이 서로 당기지 않음)
        private Vector3 GetProfileAnchor()
        {
            Vector2 staticBend = GetStaticBend();
            float angle = staticBend.magnitude;
            float polar = BendToPolar(angle);
            float reach = profile.GetReach(polar) / profileScale;
            if (angle < 1e-4f)
                return root.TransformPoint(new Vector3(0f, reach, 0f));

            Vector2 direction = staticBend / angle;
            float across = Mathf.Sin(polar * Mathf.Deg2Rad) * reach;
            return root.TransformPoint(new Vector3(direction.x * across, Mathf.Cos(polar * Mathf.Deg2Rad) * reach, direction.y * across));
        }

        /// <summary>
        /// 물리가 푼 팁 위치에 맞춰 본을 휨. 줄 방향 한계는 쓰지 않음.
        /// 휨 표가 있으면 팁 위치각에 맞는 마디별 휨 각을 줌 (가벼운 하중은 팁 쪽만, 무거운 하중은 허리까지 휨),
        /// 없으면 메시 팁이 그 위치와 같은 방향이 되게 총 휨 각을 역산해 bendCurve 비율로 나눔.
        /// </summary>
        public void FollowTip(Vector3 tip)
        {
            if (!EnsureCached() || tip.IsFinite() == false)
                return;

            Vector3 local = root.InverseTransformPoint(tip);
            Vector2 lateral = new Vector2(local.x, local.z);
            float lateralLength = lateral.magnitude;

            if (lateralLength > 1e-6f && float.IsNaN(lateralLength) == false)
            {
                float polar = Mathf.Atan2(lateralLength, local.y) * Mathf.Rad2Deg;
                if (profile != null)
                {
                    FollowProfile(lateral / lateralLength, polar);
                    return;
                }

                bend = lateral / lateralLength * PolarToBend(polar);
            }
            else
            {
                bend = Vector2.zero;
            }

            ApplyBones();
        }

        // 휨 표에서 팁 위치각(deg)의 마디별 휨 각을 가져와 본에 적용 (direction 루트 로컬 x·z 의 휨 방향)
        private void FollowProfile(Vector2 direction, float polar)
        {
            profile.GetBendAngles(polar, profileAngles);

            float total = 0f;
            Vector3 axis = Vector3.Cross(Vector3.up, new Vector3(direction.x, 0f, direction.y));
            for (int i = 0; i < bones.Length; ++i)
            {
                total += profileAngles[i];
                if (bones[i] != null)
                    bones[i].localRotation = Quaternion.AngleAxis(profileAngles[i], axis) * initialRotations[i];
            }
            bend = direction * total;
        }

        // ----------------------------------------------------------------------

        private Vector3 BendToLocalTip(Vector2 bendDegrees)
        {
            float angle = bendDegrees.magnitude;
            Vector2 tip = SampleTip(angle);
            if (angle < 1e-4f)
                return new Vector3(0f, tip.y, 0f);

            Vector2 direction = bendDegrees / angle;
            return new Vector3(direction.x * tip.x, tip.y, direction.y * tip.x);
        }

        // 정적 휨 각도 (루트 로컬 x·z, deg): 로드 자중. 줄·관성으로 지금 휜 각도는 쓰지 않음.
        private Vector2 GetStaticBend()
        {
            return Vector2.ClampMagnitude(GetGravityBend(), maxBendAngle);
        }

        private Vector2 GetGravityBend()
        {
            Vector3 local = root.InverseTransformDirection(Vector3.down);
            return new Vector2(local.x, local.z) * gravityBendAngle;
        }

        private void ApplyBones()
        {
            if (isCached == false || initialRotations == null || initialRotations.Length != bones.Length)
                return;

            float angle = bend.magnitude;
            Vector3 axis = Vector3.right;
            if (angle > 1e-4f)
            {
                // 루트 로컬 Y(로드 축)를 휨 방향(x, z)으로 기울이는 회전축
                Vector3 direction = new Vector3(bend.x, 0f, bend.y) / angle;
                axis = Vector3.Cross(Vector3.up, direction);
            }

            for (int i = 0; i < bones.Length; ++i)
            {
                if (bones[i] == null)
                    continue;

                bones[i].localRotation = Quaternion.AngleAxis(angle * weights[i], axis) * initialRotations[i];
            }
        }

#if UNITY_EDITOR
        void OnValidate()
        {
            // 커브·최대 각 변경 시 가중치와 테이블만 다시 계산 (초기 회전은 유지)
            if (Application.isPlaying && isCached)
            {
                CacheWeights();
                BuildTables();
            }
        }
#endif
    }
}
