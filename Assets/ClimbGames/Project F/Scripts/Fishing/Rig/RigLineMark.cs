namespace ClimbGames.ProjectF
{
    // 줄 위 표시 (찌멈춤: 면사매듭 + 반달구슬): 노드가 아니라 바늘에서의 줄 길이 한 점
    // - 미끄러지는 노드(RigSlider)는 바로 위 표시를 넘어 바늘에서 멀어지지 못함 (찌가 매듭에 걸려 수심이 정해짐). 노드 아래 표시는 넘어 내려가지 못함
    // - 질량 · 모양이 없고 풀이에 들어가지 않음: 팁을 지나 로드 안 · 스풀 위로 감겨 들어갈 수 있음 (풀린 줄보다 멀면 그 안에 있는 것)
    public class RigLineMark
    {
        private float distance;                 // 바늘에서의 줄 길이 (m)

        public float Distance => distance;

        internal RigLineMark(float distance)
        {
            SetDistance(distance);
        }

        // 바늘에서의 줄 길이 (m): 0 이상, 유한하지 않으면 지금 값 유지
        public void SetDistance(float value)
        {
            if (float.IsFinite(value))
                distance = MathUtility.NonNegative(value);
        }

        internal RigLineMark Clone()
        {
            return new RigLineMark(distance);
        }
    }
}
