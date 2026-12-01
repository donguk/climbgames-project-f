using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 바늘을 문 물고기: 자기 위치(transform) 하나로 움직임
    // 이동 = 헤엄(의도, 수역 안으로 제한) + 줄 복원(줄 물리의 실제 장력만큼 줄 방향으로)
    public class HookedFish : MonoBehaviour
    {
        private const float MaxPitch = 35f;             // 물속 최대 기울기 (deg)
        private const float SurfacePitch = 10f;         // 수면에서 몸길이 이내일 때 최대 기울기 (deg): 수평으로 있어야 꼬리·머리가 안 나옴
        private const float DefaultBodyLength = 0.4f;   // 모델 렌더러가 없을 때 원래 몸길이 (m)
        private const float DefaultBodyTop = 0.08f;     // 모델 렌더러가 없을 때 입 기준 등 높이 (m)
        private const float MinNoisyPullRatio = 0.1f;   // 노이즈로 흔든 목표 당김의 하한 (원래 당김 대비)

        [SerializeField] private Transform modelRoot;
        [SerializeField, Min(0f)] private float rotationSpeed = 6.0f;
        [SerializeField, Range(0f, 180f)] private float steerAngleThreshold = 180f;
        [SerializeField, Min(0f)] private float depthGain = 2f;            // 목표 깊이로 붙는 정도 (1/s)
        [SerializeField, Min(0.1f)] private float maxRestoreSpeed = 10f;   // 줄에 끌려오는 최대 속도 (m/s)

        private FishModel model;
        private FishingSpot spot;
        private FishDepthSetting depth;
        private float verticalSpeed = 1f;
        private FishIntentInfo intent;

        // 줄 끝(바늘) 구간의 실제 장력: 위쪽 줄 방향, 힘(N), 그 힘으로 줄이 늘어난 양(m, 한 스텝 최대 이동 제한용)
        private Vector3 lineDirection;
        private float lineForce;
        private float lineStretch;

        // 모델 크기: 원래 크기(스케일 1)는 한 번만 재고, 몸길이 데이터(lengthCm)에 맞춰 스케일
        private bool hasBaseSize;
        private float baseLength;           // 원래 몸길이 (m, modelRoot 로컬)
        private float baseTop;              // 원래 입(원점) 기준 등 높이 (m)
        private float bodyLength = DefaultBodyLength;
        private float bodyTop = DefaultBodyTop;
        private bool isAtShore;             // 이번 스텝에 물가(헤엄할 수 없는 곳)에 막힘

        private Rigidbody body;

#if UNITY_EDITOR
        private float debugTopY;
        private float debugFloorY;
        private float debugSurfaceLimitY;
#endif

        public Transform ModelRoot => modelRoot;
        public FishIntentInfo Intent => intent;
        public bool IsAtShore => isAtShore;
        public Rigidbody Body
        {
            get
            {
                if (body == null)
                    body = gameObject.GetOrAddComponent<Rigidbody>();
                return body;
            }
        }

        public void Initialize(FishModel model)
        {
            this.model = model;
            modelRoot.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            ApplyBodyLength(model != null && model.Spec != null ? model.Spec.lengthCm : 0f);
            intent = default;
            isAtShore = false;
            ClearLineForce();
        }

        // 몸길이(cm)에 맞춰 모델을 균등 스케일, 수면 판정용 몸길이·등 높이 갱신 (0 이하면 원래 크기)
        void ApplyBodyLength(float lengthCm)
        {
            MeasureBaseSize();

            float targetLength = float.IsFinite(lengthCm) && lengthCm > 0f ? Mathf.Min(lengthCm, 1000f) * 0.01f : baseLength;
            float scale = baseLength > 0.0001f ? targetLength / baseLength : 1f;
            modelRoot.localScale = Vector3.one * scale;

            bodyLength = baseLength * scale;
            bodyTop = baseTop * scale;
        }

        // 모델 원래 크기: modelRoot 아래 렌더러 bounds 를 modelRoot 로컬(자기 스케일 제외)로 합침 (한 번만)
        // 앞뒤 축은 로컬 Z, 가장 긴 축이 Z 가 아니면 그 축을 몸길이로 봄
        void MeasureBaseSize()
        {
            if (hasBaseSize)
                return;
            hasBaseSize = true;

            baseLength = DefaultBodyLength;
            baseTop = DefaultBodyTop;

            var renderers = modelRoot.GetComponentsInChildren<Renderer>(true);
            bool hasBounds = false;
            Bounds bounds = default;
            Vector3 rootScale = modelRoot.localScale;
            modelRoot.localScale = Vector3.one;     // 지금 스케일과 무관하게 원래 크기로 잼

            foreach (var renderer in renderers)
            {
                // 메시만 (파티클·트레일은 크기 0 bounds 가 원점에 잡혀 크기를 틀어지게 함)
                // 메시 bounds 는 렌더러 transform 기준 (스킨드 메시는 바인드 포즈)
                Mesh mesh = renderer switch
                {
                    SkinnedMeshRenderer skinned => skinned.sharedMesh,
                    MeshRenderer => renderer.TryGetComponent(out MeshFilter filter) ? filter.sharedMesh : null,
                    _ => null,
                };
                if (mesh == null || mesh.bounds.size.sqrMagnitude < 1e-8f)
                    continue;

                Bounds local = mesh.bounds;
                Vector3 min = local.min, max = local.max;
                for (int i = 0; i < 8; ++i)
                {
                    Vector3 corner = new Vector3((i & 1) == 0 ? min.x : max.x, (i & 2) == 0 ? min.y : max.y, (i & 4) == 0 ? min.z : max.z);
                    Vector3 point = modelRoot.InverseTransformPoint(renderer.transform.TransformPoint(corner));
                    if (hasBounds == false)
                    {
                        bounds = new Bounds(point, Vector3.zero);
                        hasBounds = true;
                    }
                    else
                    {
                        bounds.Encapsulate(point);
                    }
                }
            }

            modelRoot.localScale = rootScale;

            if (hasBounds && float.IsFinite(bounds.size.x) && float.IsFinite(bounds.size.y) && float.IsFinite(bounds.size.z))
            {
                float length = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                if (length > 0.0001f)
                {
                    baseLength = length;
                    baseTop = Mathf.Max(0f, bounds.max.y);
                }
            }
        }

        // 헤엄칠 수역과 깊이 설정
        public void SetWater(FishingSpot spot, in FishDepthSetting depth, float verticalSpeed)
        {
            this.spot = spot;
            this.depth = depth;
            this.verticalSpeed = Mathf.Max(0.01f, verticalSpeed);
        }

        public void SetIntent(in FishIntentInfo intent)
        {
            this.intent = intent;
        }

        // 줄 물리가 물고기를 당기는 힘: direction = 바늘 점에서 위쪽 줄 점 방향, force = 그 구간 장력 (N)
        // stretch = 그 힘으로 줄이 늘어난 양 (m): 한 스텝에 이보다 많이 끌려오면 느슨해졌다 다시 당겨지며 떨림
        public void SetLineForce(Vector3 direction, float force, float stretch)
        {
            lineDirection = direction.sqrMagnitude > 1e-8f ? direction.normalized : Vector3.zero;
            lineForce = float.IsFinite(force) ? Mathf.Max(0f, force) : 0f;
            lineStretch = float.IsFinite(stretch) ? Mathf.Max(0f, stretch) : 0f;
        }

        public void ClearLineForce()
        {
            lineDirection = Vector3.zero;
            lineForce = 0f;
            lineStretch = 0f;
        }

        // 줄 복원 gain 에 물고기 장력 노이즈를 넣음
        // 줄 힘 × gain = 바깥 헤엄 속도가 되는 곳에서 장력이 목표 당김(intent.pullForce)으로 맞춰지므로,
        // 목표 당김을 노이즈만큼 흔들면 (gain = restoreGain · pull / (pull + noise)) 줄 물리의 실제 장력이 흔들림
        // → 로드 휨·드랙·끊김 판정·게이지가 모두 같은 힘을 봄
        float GetNoisyRestoreGain()
        {
            float gain = float.IsFinite(intent.restoreGain) ? Mathf.Max(0f, intent.restoreGain) : 0f;
            float pull = intent.pullForce;
            if (model == null || gain <= 0f || float.IsFinite(pull) == false || pull <= 0f)
                return gain;

            float jitter = float.IsFinite(intent.jitter) ? Mathf.Max(0f, intent.jitter) : 0f;
            float noise = model.GetTensionNoise(Time.fixedTime) * jitter;
            if (float.IsFinite(noise) == false)
                return gain;

            // 흔든 당김이 0 근처면 gain 이 튀므로 원래 당김의 MinNoisyPullRatio 배 아래로는 내리지 않음 (gain 최대 1 / 그 비율 배)
            float noisyPull = Mathf.Max(pull * MinNoisyPullRatio, pull + noise);
            return gain * pull / noisyPull;
        }

        void FixedUpdate()
        {
            // 줄에 조인트로 매달린 뒤(회수)에는 물리가 움직임
            if (body != null && body.isKinematic == false)
                return;

            if (spot == null)
                return;

            float dt = Time.fixedDeltaTime;
            Vector3 position = transform.position;

            // 높이 범위: 입(transform) 높이 상한은 수면 여유에 등 높이까지 빼서 몸 전체가 물속에 있게
            // (몸높이보다 얕은 곳은 바닥이 상한보다 높아 상한에 붙음: 등이 조금 나오는 건 허용)
            spot.GetDepthRange(position, depth, out float topY, out float floorY);
            floorY = Mathf.Min(floorY, topY);
            float surfaceLimitY = Mathf.Max(topY - bodyTop, floorY);   // 바닥 우선: 지형 속으로는 안 들어감
#if UNITY_EDITOR
            debugTopY = topY;
            debugFloorY = floorY;
            debugSurfaceLimitY = surfaceLimitY;
#endif

            // 1. 목표 깊이로 상하 속도
            float targetY = Mathf.Lerp(surfaceLimitY, floorY, intent.depthRatio);
            float verticalVelocity = Mathf.Clamp((targetY - position.y) * depthGain, -verticalSpeed, verticalSpeed);

            // 2. 회전: heading(+상하) 쪽으로 부드럽게
            //    기울기는 물속 MaxPitch, 수면에서 몸길이 이내면 SurfacePitch 까지 (기울면 꼬리·머리가 수면 위로 나옴)
            Vector3 heading = intent.heading;
            heading.y = 0f;
            if (heading.sqrMagnitude > 0.0001f)
            {
                heading.Normalize();
                float horizontalSpeed = Mathf.Max(intent.swimSpeed, 0.5f);
                float maxPitch = position.y >= surfaceLimitY - bodyLength ? SurfacePitch : MaxPitch;
                float maxVertical = horizontalSpeed * Mathf.Tan(maxPitch * Mathf.Deg2Rad);
                Vector3 lookDirection = heading * horizontalSpeed + Vector3.up * Mathf.Clamp(verticalVelocity, -maxVertical, maxVertical);
                Quaternion targetRotation = Quaternion.LookRotation(lookDirection.normalized, Vector3.up);

                float angle = Quaternion.Angle(transform.rotation, targetRotation);
                transform.rotation = angle <= steerAngleThreshold
                    ? Quaternion.Slerp(transform.rotation, targetRotation, dt * rotationSpeed)
                    : targetRotation;
            }

            // 3. 헤엄: 지금 바라보는 수평 방향으로 (자기 헤엄으로는 수역 밖, 수면 위, 바닥 아래로 못 감)
            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.0001f ? forward.normalized : Vector3.zero;

            Vector3 swimVelocity = forward * intent.swimSpeed + Vector3.up * verticalVelocity;
            Vector3 next = position + swimVelocity * dt;
            if (spot.IsInsideAreas(position))
                next = spot.ClampInAreas(next);
            next.y = Mathf.Clamp(next.y, floorY, surfaceLimitY);

            // 4. 줄 복원: 줄의 실제 장력만큼 위쪽 줄 방향으로
            //    한 스텝 이동은 늘어난 양의 절반까지 (지나쳐서 느슨해졌다 다시 당겨지는 떨림 방지)
            //    수면 상한을 넘는 수직 성분은 버림: 줄이 비스듬하면 수평 성분으로 물속에서 앞으로 끌려오고, 수직이면 제자리
            //    (넘친 만큼을 수평으로 더 옮기면 줄 위쪽 점 바로 아래를 지나쳐 프레임마다 좌우로 떨림)
            if (lineForce > 0f && lineDirection != Vector3.zero)
            {
                float restoreSpeed = Mathf.Min(maxRestoreSpeed, lineForce * GetNoisyRestoreGain());
                next += lineDirection * Mathf.Min(restoreSpeed * dt, lineStretch * 0.5f);
                next.y = Mathf.Min(next.y, surfaceLimitY);
            }

            // 헤엄할 수 없는 곳(수역 밖, 너무 얕은 물가)으로는 줄이 끌어도 안 감: 물가에서 멈춤
            // (복원 뒤에도 막지 않으면 다음 프레임 헤엄 클램프와 번갈아 땅속을 들락날락함)
            isAtShore = false;
            if (spot.IsInWater(next, depth) == false)
            {
                if (spot.IsInWater(position, depth))
                {
                    next.x = position.x;
                    next.z = position.z;
                }
                else
                {
                    next = spot.ClampInAreas(next);     // 이미 물 밖이면 가장 가까운 수역으로
                }
                isAtShore = true;
            }

            // 바닥은 뚫지 않음
            next.y = Mathf.Max(next.y, floorY);
            transform.position = next;
        }

        // 줄 점에 조인트로 매달림 (위치는 그대로, 회전만 점에 맞춤)
        public void AttachToLine(FishingLinePoint point)
        {
            Body.isKinematic = false;

            var joint = GetComponent<ConfigurableJoint>();
            if (joint == null)
            {
                joint = gameObject.AddComponent<ConfigurableJoint>();
                joint.autoConfigureConnectedAnchor = false;
                joint.xMotion = ConfigurableJointMotion.Locked;
                joint.yMotion = ConfigurableJointMotion.Locked;
                joint.zMotion = ConfigurableJointMotion.Locked;
            }
            else
            {
                joint.connectedBody = null;
            }

            // 초기 회전 리셋
            transform.rotation = point.transform.rotation;
            joint.connectedBody = point.Body;

            joint.angularXDrive = new JointDrive() { positionDamper = 0.1f, maximumForce = float.MaxValue };
            joint.angularYZDrive = new JointDrive() { positionDamper = 0.1f, maximumForce = float.MaxValue };

            joint.projectionMode = JointProjectionMode.PositionAndRotation;
            joint.projectionDistance = 0.1f;
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            if (spot == null)
                return;

            Vector3 position = transform.position;

            // 헤엄 방향
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(position, position + intent.heading * Mathf.Max(0.5f, intent.swimSpeed));

            // 수면 ~ 바닥 범위
            Gizmos.color = Color.blue;
            Gizmos.DrawLine(new Vector3(position.x, debugTopY, position.z), new Vector3(position.x, debugFloorY, position.z));

            // 입 높이 상한 (몸 전체가 물속에 있는 한계)
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(new Vector3(position.x - 0.2f, debugSurfaceLimitY, position.z), new Vector3(position.x + 0.2f, debugSurfaceLimitY, position.z));
            UnityEditor.Handles.color = Color.blue;
            UnityEditor.Handles.DrawWireDisc(new Vector3(position.x, debugFloorY, position.z), Vector3.up, 0.15f);

            // 상태와 스태미나 비율
            Vector3 labelPosition = position + Vector3.up * 0.3f;
            UnityEditor.Handles.Label(labelPosition, model != null ? $"{intent.state}  {model.Stamina:P0}" : intent.state.ToString());
        }
#endif
    }
}
