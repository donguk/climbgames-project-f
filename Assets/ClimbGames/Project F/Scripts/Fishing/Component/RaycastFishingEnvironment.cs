using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 씬에서 수면·지면을 찾는 환경: 노드 위에서 아래로 레이캐스트
    // - 지면: Ground 레이어 콜라이더 (트리거 제외)의 닿은 점과 법선
    // - 수면: Water 레이어 콜라이더 (트리거 포함). 수면 높이는 물 오브젝트의 높이(transform y)
    // - 바람·물살: 씬 데이터가 아직 없어 값으로 넣음 (어디서나 같음)
    // RigSimulation 이 스텝마다 노드당 한 번 조회하므로 레이캐스트는 스텝당 노드 수 × 2
    // 화면 줄(FishingLineView)은 프레임마다 줄 점마다 지면만 조회 (TrySampleGround, 점당 1번)
    public class RaycastFishingEnvironment : IFishingEnvironment
    {
        private const float CastHeight = 50f;       // 노드 위 이 높이에서 쏨 (m)
        private const float CastDistance = 100f;    // 쏘는 거리 (m)

        private Vector3 wind;
        private Vector3 current;
        private int queryCount;

        // 바람 속도 (m/s)
        public Vector3 Wind
        {
            get => wind;
            set => wind = value.IsFinite() ? value : Vector3.zero;
        }

        // 물살 속도 (m/s)
        public Vector3 Current
        {
            get => current;
            set => current = value.IsFinite() ? value : Vector3.zero;
        }

        // 지금까지 조회한 횟수 (진단용)
        public int QueryCount => queryCount;

        public EnvironmentSample Sample(Vector3 position)
        {
            var sample = new EnvironmentSample()
            {
                GroundNormal = Vector3.up,
                Wind = wind,
                Current = current,
            };

            if (position.IsFinite() == false)
                return sample;

            queryCount++;
            Vector3 origin = position + Vector3.up * CastHeight;

            if (RaycastGround(origin, out RaycastHit groundHit))
            {
                sample.HasGround = true;
                sample.GroundHeight = groundHit.point.y;
                // 아래를 보는 면(뒤집힌 메시)에 닿으면 위쪽 법선으로
                sample.GroundNormal = groundHit.normal.y > 0f ? groundHit.normal : Vector3.up;
            }

            int waterLayer = FishingLayer.Water;
            if (waterLayer >= 0 && Physics.Raycast(origin, Vector3.down, out RaycastHit waterHit, CastDistance, 1 << waterLayer, QueryTriggerInteraction.Collide))
            {
                sample.HasWater = true;
                sample.WaterHeight = waterHit.collider.transform.position.y;
            }

            return sample;
        }

        // 지면 높이만 조회 (레이캐스트 1번, 수면은 보지 않음): 화면 줄이 점마다 쓰는 용도. 지면이 없으면 false
        public bool TrySampleGround(Vector3 position, out float height)
        {
            height = float.NegativeInfinity;
            if (position.IsFinite() == false)
                return false;

            queryCount++;
            if (RaycastGround(position + Vector3.up * CastHeight, out RaycastHit hit) == false)
                return false;

            height = hit.point.y;
            return true;
        }

        static bool RaycastGround(Vector3 origin, out RaycastHit hit)
        {
            hit = default;
            int groundLayer = FishingLayer.Ground;
            return groundLayer >= 0 && Physics.Raycast(origin, Vector3.down, out hit, CastDistance, 1 << groundLayer, QueryTriggerInteraction.Ignore);
        }
    }
}
