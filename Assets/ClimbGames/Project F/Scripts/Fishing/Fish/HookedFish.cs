using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 바늘을 문 물고기
    // - 줄에 걸린 동안(Bind) 물고기는 채비 물리의 줄 끝 노드: 노드 질량 · 모양 · 재질을 물고기 것으로 바꾸고(FishingRig.AttachFish),
    //   추진력·물 저항은 힘 모듈(FishThrustForce)이 넣음 → 줄 장력은 목표값이 아니라 물리의 결과
    //   (붙잡으면 장력 = 추진력, 감으면 추진력 + 끌어오는 물 저항 + 가속, 급전환·박동은 충격·떨림으로)
    // - 이 컴포넌트는 스텝마다 노드 상태(잠긴 비율, 수면·땅 높이)를 읽어 질량, 헤엄 범위, 땅에 올라옴을 갱신하고 헤엄 의도를 힘 모듈에 넘김
    //   (채비 물리 스텝 뒤에 돌므로 읽는 값은 방금 끝난 스텝, 넘기는 값은 다음 스텝에 쓰임)
    // - 헤엄 범위는 위치를 막지 않고 추진력만 막음: 수면 위·바닥 아래로 미는 성분을 줄여 스스로는 몸 전체가 물 밖으로 못 나가고,
    //   줄은 제한 없이 물가·땅·공중으로 끌어 올림 (수면 높이는 노드가 잰 값 하나만 씀)
    // - 땅·얕은 물에 올라오면 IsStranded (히스테리시스): 패턴 Landed 가 끼어들어 퍼덕이고(Flop), 몸은 옆으로 누움
    // - 회수(BeginPullOut) 중에도 줄 끝 노드 그대로: 물 밖에서는 몸무게가 그대로 줄에 걸림
    // - transform 은 줄 끝의 화면 위치를 따라가고, 몸 방향은 추진 방향 (회수 중에는 줄 쪽으로 매달림, 땅에서는 누움)
    [DefaultExecutionOrder(200)]
    public class HookedFish : MonoBehaviour
    {
        private const float DefaultBodyLength = 0.4f;   // 모델 렌더러가 없을 때 원래 몸길이 (m)
        private const float DefaultBodyTop = 0.08f;     // 모델 렌더러가 없을 때 입 기준 등 높이 (m)
        private const float MaxPitch = 35f;             // 몸 최대 기울기 (deg, 보이는 회전만)
        private const float PulledOutDamping = 0.5f;    // 회수 중 속도 감쇠 (1/s): 물 밖에서는 물 저항이 없어 매달린 채 계속 흔들리지 않게
        private const float DefaultGroundFriction = 0.5f;   // 땅 마찰 계수 기본값 (장비와 같은 값, Landed 클립이 바꿈)
        private const float WaterDensity = 1000f;       // kg/m³

        [SerializeField] private Transform modelRoot;
        [SerializeField, Min(0f)] private float rotationSpeed = 6.0f;      // 보이는 몸 회전이 추진 방향을 따라가는 빠르기 (1/s)
        [SerializeField, Min(0f)] private float depthGain = 2f;            // 목표 깊이로 붙는 정도 (깊이 차 1m 당 위아래 기울기, 1 = 45°)

        private FishModel model;
        private FishingSpot spot;
        private FishDepthSetting depth;
        private FishIntentInfo intent;

        // 묶인 채비 (null 이면 줄에서 풀림)
        private FishingRig rig;
        private bool isPulledOut;                   // 회수 중: 수면 위로 들어 올려짐
        private Vector3 facing = Vector3.forward;   // 추진 방향 (단위벡터)
        private float currentThrust;                // 지난 스텝의 마지막 추진력 (N)
        private Vector3 velocity;                   // 지난 스텝의 속도 (m/s)
        private float depthError;                   // 목표 깊이 − 지금 높이 (m, + 면 목표가 위)

        // 스텝마다 한 번 구하는 헤엄 범위 (입 높이 기준 수면 상한, 바닥): 위치를 막지 않고 그 너머로 미는 추진력만 막음
        private float surfaceLimitY;
        private float floorY;

        // 땅·얕은 물에 올라옴 (히스테리시스)
        private bool isStranded;
        private float strandTimer;                  // 진입(또는 탈출) 조건이 이어진 시간 (초)
        private float groundFriction = -1f;         // 땅 마찰 계수 (RigMaterial.GroundFriction), 음수면 기본값
        private float lieSign = 1f;                 // 눕는 방향 (±1, 올라올 때 한 번 정함)
        private float flopKick;                     // 퍼덕임 굴림 연출 가중치 (1 → 0)

        // 모델 크기: 원래 크기(스케일 1)는 한 번만 재고, 몸길이 데이터(lengthCm)에 맞춰 스케일
        private bool hasBaseSize;
        private float baseLength;           // 원래 몸길이 (m, modelRoot 로컬)
        private float baseTop;              // 원래 입(원점) 기준 등 높이 (m)
        private float bodyLength = DefaultBodyLength;
        private float bodyTop = DefaultBodyTop;

#if UNITY_EDITOR
        private float debugTopY;
#endif

        public Transform ModelRoot => modelRoot;
        public FishModel Model => model;
        public FishIntentInfo Intent => intent;
        public bool IsStranded => isStranded;
        public float BodyLength => bodyLength;
        public FishDepthSetting Depth => depth;
        public bool IsOnLine => Node != null;
        public bool IsPulledOut => isPulledOut;
        public float CurrentThrust => currentThrust;

        // 물고기를 로드 쪽으로 당기는 줄 힘 (N, 지난 스텝 안 최대값): 팁 장력과 달리 줄의 물 저항·로드 흔듦이 덜 섞임
        public float LineTension => Node != null ? rig.EndTension : 0f;
        public Vector3 Velocity => velocity;
        public float DepthError => depthError;

        // 수면 높이: 줄 끝 노드가 잰 값 하나만 씀 (줄이 없거나 아래에 물이 없으면 NaN)
        public float SurfaceHeight
        {
            get
            {
                RigNode node = Node;
                return node != null && node.HasWater ? node.WaterHeight : float.NaN;
            }
        }

        // 줄 끝 노드 (묶이지 않았거나 채비가 다시 만들어졌으면 null)
        RigNode Node => rig != null && rig.HasFish ? rig.EndNode : null;
        float BodyHeight => Mathf.Max(0.01f, bodyTop * 2f);

        public void Initialize(FishModel model)
        {
            this.model = model;
            modelRoot.SetLocalPositionAndRotation(Vector3.zero, Quaternion.identity);
            ApplyBodyLength(model != null && model.Spec != null ? model.Spec.lengthCm : 0f);
            intent = default;
            Unbind();
            isPulledOut = false;
            currentThrust = 0f;
            velocity = Vector3.zero;
            ResetStranded();
            groundFriction = -1f;
            facing = transform.forward.FlatNormalized(Vector3.forward);
        }

        // 몸길이(cm)에 맞춰 모델을 균등 스케일, 수면 판정용 몸길이·등 높이 갱신 (0 이하면 원래 크기)
        void ApplyBodyLength(float lengthCm)
        {
            MeasureBaseSize();

            float targetLength = MathUtility.IsPositive(lengthCm) ? Mathf.Min(lengthCm, 1000f) * 0.01f : baseLength;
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

            if (hasBounds && bounds.size.IsFinite())
            {
                float length = Mathf.Max(bounds.size.x, bounds.size.y, bounds.size.z);
                if (length > 0.0001f)
                {
                    baseLength = length;
                    baseTop = Mathf.Max(0f, bounds.max.y);
                }
            }
        }

        // 헤엄칠 수역과 깊이 (최대 수심은 어종 데이터, 바닥 여유·최소 수심은 몸 크기에서)
        // 최소 수심은 몸이 들어갈 물리적 하한이므로, 최대 수심이 그보다 얕으면 최대 수심을 올림 (아니면 어디서도 헤엄칠 수 없음)
        public void SetWater(FishingSpot spot, float maxDepthM)
        {
            this.spot = spot;

            float minSwimDepth = BodyHeight * FishingPhysics.FishMinSwimBodyRatio;
            float maxDepth = MathUtility.IsPositive(maxDepthM) ? Mathf.Max(0.1f, maxDepthM) : 0.1f;  // 표 값은 인스펙터 범위를 거치지 않으므로 여기서 막음
            if (maxDepth < minSwimDepth)
            {
                int fishId = model != null && model.Spec != null ? model.Spec.id : -1;
                Debug.LogWarning($"[HookedFish] 물고기 {fishId} 의 maxDepthM({maxDepth:0.##}m)이 몸 높이 기준 최소 수심({minSwimDepth:0.##}m)보다 얕아 최소 수심으로 올립니다. 어종 데이터의 maxDepthM 을 늘려 주세요.");
                maxDepth = minSwimDepth;
            }

            depth = new FishDepthSetting()
            {
                maxDepth = maxDepth,
                bottomMargin = bodyTop + FishingPhysics.FishBottomClearance,
                minSwimDepth = minSwimDepth,
            };
        }

        public void SetIntent(in FishIntentInfo intent)
        {
            this.intent = intent;
        }

        // 땅 마찰 계수 (채비 물리의 지면 마찰: 지면이 받치는 힘 × 계수까지 미끄러짐을 막음). 음수·유한하지 않은 값이면 기본값.
        public void SetGroundFriction(float friction)
        {
            groundFriction = float.IsFinite(friction) ? Mathf.Clamp01(friction) : -1f;
        }

        // 퍼덕임: 몸을 deltaVelocity 만큼 튕김 (땅에서는 추진력이 없으므로 이것으로 움직임, 줄이 팽팽하면 줄이 잡아 둠)
        // 순간 속도 변화가 아니라 짧은 시간의 힘으로 줌 (FishThrustForce.AddImpulse): 줄 장력이 튀지 않게
        public void Flop(Vector3 deltaVelocity)
        {
            RigNode node = Node;
            if (node == null || deltaVelocity.IsFinite() == false)
                return;

            rig.FishThrust.AddImpulse(deltaVelocity * node.TotalMass);
            flopKick = 1f;
        }

        void ResetStranded()
        {
            isStranded = false;
            strandTimer = 0f;
            flopKick = 0f;
            if (modelRoot != null)
                modelRoot.localRotation = Quaternion.identity;
        }

        // 채비의 줄 끝 노드에 묶음: 노드를 물고기 위치로 옮기고(속도 0) 질량·몸체를 물고기 것으로 바꾼 뒤 추진을 켬
        // 채비가 없으면 false
        public bool Bind(FishingRig target)
        {
            Unbind();
            if (target == null || model == null)
                return false;

            isPulledOut = false;
            velocity = Vector3.zero;
            currentThrust = 0f;
            ResetStranded();

            if (target.AttachFish(model.MassKg, GetShape(model.MassKg), GetMaterial(), transform.position) == false)
                return false;

            rig = target;
            rig.FishThrust.Activate(facing, Random.value);
            return true;
        }

        // 줄에서 풂: 줄 끝 노드는 다시 바늘
        public void Unbind()
        {
            if (rig != null && rig.HasFish)
                rig.DetachFish();
            rig = null;
        }

        // 회수 시작: 추진을 멈춤 (줄이 들어 올리면 물 밖으로 나옴, 땅에 올라옴 판정은 지금 값으로 고정)
        public void BeginPullOut()
        {
            isPulledOut = true;
            currentThrust = 0f;
            flopKick = 0f;
            if (rig != null && rig.FishThrust != null)
                rig.FishThrust.ClearImpulse();
            modelRoot.localRotation = Quaternion.identity;
            intent = new FishIntentInfo()
            {
                state = intent.state,
                heading = facing,
            };
        }

        // 줄 끝 노드의 모양: 물과 같은 밀도(물속에서 중력과 부력이 비기고 물 밖에서는 몸무게가 그대로 걸림), 노드(입)가 몸 높이의 가운데
        // 물 저항은 힘 모듈이 넣으므로 지름은 0
        RigShape GetShape(float mass)
        {
            return RigShape.Point(0f, mass / WaterDensity, BodyHeight);
        }

        // 줄 끝 노드의 재질: 땅 마찰 (Landed 클립이 바꿈, 정하지 않았으면 기본값)
        RigMaterial GetMaterial()
        {
            return new RigMaterial(groundFriction >= 0f ? groundFriction : DefaultGroundFriction);
        }

        // 땅·얕은 물에 올라옴 (히스테리시스): 수심(수면 − 땅)이 몸 높이보다 얕거나 몸이 거의 물 밖이면 진입, 충분히 깊고 잠기면 탈출
        void UpdateStranded(RigNode node, float submerged, float deltaTime)
        {
            float bodyHeight = BodyHeight;
            float waterDepth = GetWaterDepth(node);

            bool condition = isStranded
                ? waterDepth > FishLanding.UnstrandDepthRatio * bodyHeight && submerged >= FishLanding.UnstrandSubmerged
                : waterDepth < FishLanding.StrandDepthRatio * bodyHeight || submerged < FishLanding.StrandSubmerged;

            strandTimer = condition ? strandTimer + deltaTime : 0f;
            float holdTime = isStranded ? FishLanding.UnstrandExitTime : FishLanding.StrandEnterTime;
            if (strandTimer < holdTime)
                return;

            strandTimer = 0f;
            isStranded = !isStranded;
            if (isStranded)
            {
                // 눕는 방향: 지금 몸이 기운 쪽으로 이어서, 거의 똑바르면 무작위
                float tilt = Vector3.Dot(transform.right, Vector3.up);
                lieSign = Mathf.Abs(tilt) > 0.05f ? -Mathf.Sign(tilt) : (Random.value < 0.5f ? -1f : 1f);
            }
            else
            {
                rig.FishThrust.ClearImpulse();
            }
        }

        // 이 노드 아래 수심 (m): 물이 없으면 0, 땅이 감지 범위 밖이면 무한대
        static float GetWaterDepth(RigNode node)
        {
            if (node.HasWater == false)
                return 0f;
            if (node.HasGround == false)
                return float.PositiveInfinity;

            return Mathf.Max(0f, node.WaterHeight - node.GroundHeight);
        }

        // 물리 스텝마다 (채비 물리 스텝 뒤): 방금 끝난 스텝의 노드 상태로 질량·헤엄 범위·땅에 올라옴을 갱신하고, 다음 스텝의 헤엄 값을 힘 모듈에 넘김
        // - 질량 = 몸무게 + 잠긴 만큼 함께 끌리는 물
        // - 수역(원) 제한은 없음: 줄이 물가·땅으로 끌어 올릴 수 있고, 스스로는 땅에서 추진력이 없어 나가지 못함
        void FixedUpdate()
        {
            RigNode node = Node;
            if (node == null || model == null)
                return;

            FishThrustForce thrust = rig.FishThrust;
            float submerged = Mathf.Clamp01(node.Submersion);
            float mass = model.MassKg * (1f + FishingPhysics.FishAddedMassRatio * submerged);
            rig.SetFish(mass, GetShape(mass), GetMaterial());

            Vector3 position = node.Position;
            UpdateWaterRange(position, node.HasWater, node.WaterHeight);

            // 회수 중에는 판정을 고정 (매달린 물고기가 패턴을 바꾸지 않게)
            if (isPulledOut == false)
                UpdateStranded(node, submerged, Time.fixedDeltaTime);

            velocity = node.Velocity;
            currentThrust = thrust.Thrust;
            if (thrust.Facing.IsFinite())
                facing = thrust.Facing;

            thrust.SetInput(new FishThrustInput()
            {
                direction = GetDesiredDirection(position),
                speed = MathUtility.NonNegative(intent.desiredSpeed),
                maxThrust = isPulledOut ? 0f : MathUtility.NonNegative(intent.maxThrust),
                turnSpeed = model.TurnDegreePerSec,
                dragCoefficient = model.DragCoefficient,
                responseTime = FishingPhysics.FishThrustResponse,
                tailBeatRatio = intent.tailBeatThrustRatio,
                tailBeatFrequency = model.Spec != null ? Mathf.Max(0f, model.Spec.tailBeatsPerSec) : 0f,
                surfaceLimit = surfaceLimitY,
                floor = floorY,
                bodyHeight = BodyHeight,
                damping = isPulledOut ? PulledOutDamping : 0f,
            });
        }

        // 수면 상한·바닥 (입 높이 기준: 등 높이만큼 내리고 surfaceBreach 만큼 드러냄, 바닥이 우선)
        // 수면 정보가 없으면(물 밖) 범위 없음: 잠긴 비율이 0 이라 추진력도 없음
        void UpdateWaterRange(Vector3 position, bool hasWater, float surfaceY)
        {
            if (spot == null || hasWater == false || float.IsFinite(surfaceY) == false)
            {
                surfaceLimitY = float.PositiveInfinity;
                floorY = float.NegativeInfinity;
                return;
            }

            spot.GetDepthRange(position, surfaceY, depth, out float topY, out float bottomY);
            float breach = Mathf.Clamp01(MathUtility.OrDefault(intent.surfaceBreach)) * BodyHeight;
            floorY = Mathf.Min(bottomY, topY);
            surfaceLimitY = Mathf.Max(topY - bodyTop + breach, floorY);
#if UNITY_EDITOR
            debugTopY = topY;
#endif
        }

        // 원하는 추진 방향: 수평 heading 을 pitchAngle(+ 아래)만큼 기울이고, 목표 깊이 쪽으로 보정
        Vector3 GetDesiredDirection(Vector3 position)
        {
            Vector3 heading = intent.heading.FlatNormalized(facing.FlatNormalized(transform.forward));

            float targetY = float.IsFinite(surfaceLimitY) && float.IsFinite(floorY)
                ? Mathf.Lerp(surfaceLimitY, floorY, Mathf.Clamp01(intent.depthRatio))
                : position.y;
            depthError = targetY - position.y;
            float correction = Mathf.Clamp(depthError * depthGain, -1f, 1f);
            float pitch = Mathf.Clamp(MathUtility.OrDefault(intent.pitchAngle), -60f, 60f) * Mathf.Deg2Rad;

            Vector3 direction = heading * Mathf.Cos(pitch) + Vector3.down * Mathf.Sin(pitch) + Vector3.up * correction;
            return direction.sqrMagnitude > 1e-6f ? direction.normalized : heading;
        }

        // 화면: 줄 끝의 보간한 위치를 따라가고 몸을 돌림 (채비의 LateUpdate 뒤, 줄에서 풀리면 그 자리에 둠)
        void LateUpdate()
        {
            float dt = Time.deltaTime;
            RigNode node = Node;
            if (node != null)
            {
                Vector3 position = rig.EndPosition;
                if (position.IsFinite())
                    transform.position = position;
            }

            // 회수 중: 입(원점)에서 위쪽 줄 방향으로 머리가 향하게 매달림 (몸은 아래로)
            if (isPulledOut && node != null)
            {
                Vector3 hang = rig.EndUpperDirection;
                if (hang.IsFinite() && hang.sqrMagnitude > 1e-6f)
                {
                    hang.Normalize();

                    // up = 지금 몸 up (가장 적게 돌아 줄을 봄: 머리를 드는 회전, 매달린 뒤 흔들림도 연속)
                    // hang 과 거의 평행하면 퇴화하므로 머리를 든 자세의 등 방향(−forward 수평)
                    Vector3 upHint = transform.up;
                    if (Mathf.Abs(Vector3.Dot(hang, upHint)) > 0.99f)
                        upHint = (-transform.forward).FlatNormalized(-facing);

                    transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(hang, upHint), dt * rotationSpeed);
                }
                return;
            }

            // 땅·얕은 물: 머리는 지금 수평 방향, 등은 옆으로 천천히 눕힘, 퍼덕일 때 모델만 잠깐 덜 누움
            if (isStranded)
            {
                Vector3 flat = transform.forward.FlatNormalized(facing.FlatNormalized(Vector3.forward));
                Vector3 lieUp = Quaternion.AngleAxis(lieSign * FishLanding.LieRollAngle, flat) * Vector3.up;
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(flat, lieUp), dt * FishLanding.LieDownSpeed);

                flopKick = Mathf.Max(0f, flopKick - dt * FishLanding.LieDownSpeed);
                modelRoot.localRotation = Quaternion.AngleAxis(-lieSign * FishLanding.FlopRollKick * flopKick, Vector3.forward);
                return;
            }

            // 물로 돌아오면 퍼덕임 연출을 되돌리고, 몸은 아래 추진 방향 회전으로 서서히 바로 섬
            modelRoot.localRotation = Quaternion.Slerp(modelRoot.localRotation, Quaternion.identity, dt * rotationSpeed);

            // 보이는 몸 방향: 추진 방향 (위아래는 MaxPitch 까지)
            Vector3 look = facing;
            float maxY = Mathf.Sin(MaxPitch * Mathf.Deg2Rad);
            look.y = Mathf.Clamp(look.y, -maxY, maxY);
            if (look.sqrMagnitude > 1e-6f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(look.normalized, Vector3.up), dt * rotationSpeed);
        }

        void OnDestroy()
        {
            Unbind();
        }

#if UNITY_EDITOR
        void OnDrawGizmos()
        {
            if (spot == null)
                return;

            Vector3 position = transform.position;

            // 추진 방향 (길이 = 추진력 N / 10)
            Gizmos.color = Color.yellow;
            Gizmos.DrawLine(position, position + facing * Mathf.Max(0.3f, currentThrust * 0.1f));

            // 속도
            Gizmos.color = Color.green;
            Gizmos.DrawLine(position, position + velocity);

            // 수면 ~ 바닥 범위
            Gizmos.color = Color.blue;
            Gizmos.DrawLine(new Vector3(position.x, debugTopY, position.z), new Vector3(position.x, floorY, position.z));

            // 입 높이 상한 (몸 전체가 물속에 있는 한계)
            Gizmos.color = Color.cyan;
            Gizmos.DrawLine(new Vector3(position.x - 0.2f, surfaceLimitY, position.z), new Vector3(position.x + 0.2f, surfaceLimitY, position.z));

            // 상태, 스태미나, 추진력
            Vector3 labelPosition = position + Vector3.up * 0.3f;
            UnityEditor.Handles.Label(labelPosition, model != null
                ? $"{intent.state}{(isStranded ? " (stranded)" : "")}  {model.Stamina:P0}  {currentThrust / FishingPhysics.KgToNewton:0.00}kg"
                : intent.state.ToString());
        }
#endif
    }
}
