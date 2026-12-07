using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 한 위치의 환경 조회 결과
    public struct EnvironmentSample
    {
        public bool HasWater;           // 이 위치 위·아래에 수면이 있음
        public float WaterHeight;       // 수면 높이 (m, 월드 y)
        public bool HasGround;          // 이 위치 아래에 지면(물 바닥 포함)이 있음
        public float GroundHeight;      // 이 위치(x, z)의 지면 높이 (m, 월드 y)
        public Vector3 GroundNormal;    // 지면 법선 (위쪽)
        public Vector3 Wind;            // 바람 속도 (m/s)
        public Vector3 Current;         // 물살 속도 (m/s)
    }

    // 채비 물리에 수면·지면·바람·물살을 주는 환경
    // RigSimulation 이 스텝마다 노드당 한 번 조회 (서브스텝마다 조회하지 않음)
    public interface IFishingEnvironment
    {
        EnvironmentSample Sample(Vector3 position);
    }
}
