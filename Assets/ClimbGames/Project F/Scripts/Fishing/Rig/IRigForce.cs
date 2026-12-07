namespace ClimbGames.ProjectF
{
    // 힘 모듈: 서브스텝마다 노드에 힘을 더함 (RigNode.AddForce)
    // 위치·속도는 바꾸지 않음
    public interface IRigForce
    {
        void Apply(RigSimulation simulation, float deltaTime);

        // RigSimulation.Clone 에서 씀: 복제본이 원본과 상태를 나누지 않게
        IRigForce Clone();
    }
}
