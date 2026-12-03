using ClimbGames.UI;
using UnityEngine;
using R3;

namespace ClimbGames.ProjectF
{
    public class FishingSpot : MonoBehaviour
    {
        [SerializeField] private Transform model;
        [SerializeField] private Transform spawnPoint;
        [SerializeField] private FishingWaterArea[] waterAreas;

        private UIFishingSpot uiSpot;

        public Transform SpawnPoint => spawnPoint;
        public FishingWaterArea[] WaterAreas => waterAreas;
        public FishingWaterArea WaterArea => waterAreas[0];

        void Awake()
        {
            uiSpot = UIManager.Instance.CreateUI<UIFishingSpot>("UIFisingSpot", UILayer.World);
            uiSpot.Setup(this);

            WorldManager.Instance.CurrentMode.Subscribe(_ => uiSpot.gameObject.SetActive(_ == WorldMode.Map)).AddTo(this);
        }

        void OnDestroy()
        {
            if (uiSpot != null)
                UIManager.HideSafely(uiSpot);
        }

        public WaterSegmentInfo GetCastingArea(Transform target)
        {
            WaterSegmentInfo targetInfo = WaterSegmentInfo.Default;
            Vector3 targetPos = target.transform.position;

            float highestScore = 0f;
            for (int i = 0; i < waterAreas.Length; ++i)
            {
                var areaInfo = waterAreas[i].GetInnerSegmentInfo(target);
                targetPos.y = waterAreas[i].Center.y;

                // 범위가 길고, 가까운 영역 선택을 위한 스코어 계산
                float score = areaInfo.length / Vector3.Distance(targetPos, waterAreas[i].Center);
                if (highestScore < score)
                {
                    targetInfo = areaInfo;
                    highestScore = score;
                }
            }

            return targetInfo;
        }

        // 수역 = waterAreas 원들의 합집합 (+ 헤엄칠 만큼 깊은 곳)

        private const float CastHeight = 2f;
        private const float FreeDistanceStep = 0.25f;
        private const int MaxFreeDistanceSteps = 64;
        private const float SteerAngleStep = 15f;
        private const int MaxSteerTries = 12;
        private const float MinFlatSqr = 0.0001f;  // 수평 방향을 구할 최소 길이²

        // 어느 한 원 안이라도 들어 있는지 (수평)
        public bool IsInsideAreas(Vector3 position, float margin = 0f)
        {
            for (int i = 0; i < waterAreas.Length; ++i)
            {
                if (waterAreas[i].Contains(position, margin))
                    return true;
            }
            return false;
        }

        // 원 밖이면 가장 가까운 원의 가장자리로 (수평, 높이는 그대로)
        public Vector3 ClampInAreas(Vector3 position)
        {
            if (IsInsideAreas(position))
                return position;

            Vector3 closest = position;
            float shortestSqr = float.MaxValue;
            for (int i = 0; i < waterAreas.Length; ++i)
            {
                Vector3 point = waterAreas[i].ClosestPoint(position);
                float sqr = (point - position).sqrMagnitude;
                if (sqr < shortestSqr)
                {
                    closest = point;
                    shortestSqr = sqr;
                }
            }
            return closest;
        }

        // 깊은 물 쪽 수평 방향: 가장 가까운(원 가장자리 거리 기준) 영역의 중심 쪽 (중심 위면 fallback)
        public Vector3 GetDeepWaterDirection(Vector3 position, Vector3 fallback)
        {
            FishingWaterArea nearest = null;
            float shortestDist = float.MaxValue;
            for (int i = 0; i < waterAreas.Length; ++i)
            {
                float dist = (waterAreas[i].Center - position).Flatten().magnitude - waterAreas[i].Radius;
                if (dist < shortestDist)
                {
                    nearest = waterAreas[i];
                    shortestDist = dist;
                }
            }

            if (nearest != null && (nearest.Center - position).TryFlatNormalize(out Vector3 direction, MinFlatSqr))
                return direction;
            return fallback;
        }

        // 물고기가 있을 수 있는 높이 범위: topY (수면 아래) ~ floorY (바닥 위 / 최대 깊이)
        // 수면 높이는 줄 점이 잰 waterHeight 하나만 씀 (HookedFish.SurfaceHeight)
        public void GetDepthRange(Vector3 position, float surfaceY, in FishDepthSetting depth, out float topY, out float floorY)
        {
            topY = surfaceY - depth.surfaceMargin;
            floorY = surfaceY - depth.maxDepth;

            Vector3 origin = new Vector3(position.x, surfaceY + CastHeight, position.z);
            float castDistance = CastHeight + depth.maxDepth + 1f;
            if (Physics.Raycast(origin, Vector3.down, out RaycastHit hit, castDistance, 1 << FishingLayer.Ground, QueryTriggerInteraction.Ignore))
                floorY = Mathf.Max(floorY, hit.point.y + depth.bottomMargin);
        }

        // 원 안이고, 헤엄칠 만큼 깊은지 (surfaceY: 물고기 위치의 수면, 같은 물이라 앞쪽도 수면이 평평하다고 봄, 없으면 false)
        public bool IsInWater(Vector3 position, float surfaceY, in FishDepthSetting depth)
        {
            if (float.IsFinite(surfaceY) == false || IsInsideAreas(position) == false)
                return false;

            GetDepthRange(position, surfaceY, depth, out float topY, out float floorY);
            return topY - floorY >= depth.minSwimDepth;
        }

        // dir(수평) 으로 나아갈 때 수역을 벗어나기까지 거리 (떨어진 원으로는 건너뛰지 않음)
        public float GetFreeDistance(Vector3 position, Vector3 direction, float maxDistance, float surfaceY, in FishDepthSetting depth)
        {
            if (maxDistance <= 0f || direction.TryFlatNormalize(out direction, MinFlatSqr) == false)
                return 0f;

            int steps = Mathf.Min(MaxFreeDistanceSteps, Mathf.CeilToInt(maxDistance / FreeDistanceStep));
            for (int i = 1; i <= steps; ++i)
            {
                float distance = Mathf.Min(maxDistance, i * FreeDistanceStep);
                if (IsInWater(position + direction * distance, surfaceY, depth) == false)
                    return (i - 1) * FreeDistanceStep;
            }
            return maxDistance;
        }

        // 앞(lookAhead)이 수역 밖이면, awayDir(플레이어 반대) 쪽부터 번갈아 돌려 들어갈 수 있는 방향을 찾음
        public Vector3 SteerInWater(Vector3 position, Vector3 heading, float lookAhead, Vector3 awayDir, float surfaceY, in FishDepthSetting depth)
        {
            awayDir = awayDir.Flatten();
            if (heading.TryFlatNormalize(out heading, MinFlatSqr) == false)
                heading = awayDir.TryFlatNormalize(out Vector3 away, MinFlatSqr) ? away : Vector3.forward;

            if (IsInWater(position + heading * lookAhead, surfaceY, depth))
                return heading;

            // 플레이어에게서 먼 쪽 회전 방향 우선
            Vector3 plus = Quaternion.AngleAxis(SteerAngleStep, Vector3.up) * heading;
            Vector3 minus = Quaternion.AngleAxis(-SteerAngleStep, Vector3.up) * heading;
            float firstSign = Vector3.Dot(plus, awayDir) >= Vector3.Dot(minus, awayDir) ? 1f : -1f;

            for (int i = 1; i <= MaxSteerTries; ++i)
            {
                float sign = (i % 2 == 1) ? firstSign : -firstSign;
                float angle = SteerAngleStep * ((i + 1) / 2) * sign;
                Vector3 candidate = Quaternion.AngleAxis(angle, Vector3.up) * heading;
                if (IsInWater(position + candidate * lookAhead, surfaceY, depth))
                    return candidate;
            }

            // 못 찾으면: 원 밖이면 원 쪽으로, 안이면 플레이어 쪽(줄 방향)으로
            Vector3 fallback = IsInsideAreas(position) ? -awayDir : ClampInAreas(position) - position;
            return fallback.TryFlatNormalize(out Vector3 back, MinFlatSqr) ? back : heading;
        }
    }
}