using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 파이팅 중 줄 텐션: 낚시 동작 FightingState 의 Tick 한 곳만 씀, 나머지(생애 주기·패턴·UI)는 읽기만
    public class LineTensionModel
    {
        private float lineForce;        // 줄 물리의 실제 팁 장력 (N)
        private float lineTension;      // 줄 강도 대비 장력 + 노이즈 (0~1)
        private float current;          // 게이지 값: lineTension 을 따라감 (0~1)
        private float overTime;         // 끊김 한계를 넘은 시간
        private float slackTime;        // 줄이 느슨한 시간
        private bool isDragging;        // 드랙으로 줄이 풀리는 중

        public float LineForce => lineForce;
        public float LineTension => lineTension;
        public float Current => current;
        public float OverTime => overTime;
        public float SlackTime => slackTime;
        public bool IsDragging => isDragging;

        // 파이팅 시작
        public void Reset()
        {
            lineForce = 0f;
            lineTension = current = 0f;
            overTime = 0f;
            slackTime = 0f;
            isDragging = false;
        }

        // 파이팅 끝: 지난 줄 힘·드랙·끊김 누적이 다음 물고기에 남지 않게 (게이지 값은 남김)
        public void Clear()
        {
            lineForce = 0f;
            overTime = 0f;
            slackTime = 0f;
            isDragging = false;
        }

        // 매 물리 스텝 (줄 물리를 푼 뒤)
        // tipTension: 줄 물리의 팁 장력(N), noise: 물고기 장력 노이즈(N, 감는 중이면 0), reel: 릴 입력(0~1)
        public void Tick(float deltaTime, float tipTension, float noise, float reel, FishingRod rod)
        {
            // solver 가 한 번이라도 NaN 을 내면 current 에 굳어 끊김·드랙 판정이 사라지므로 막음
            lineForce = float.IsFinite(tipTension) ? Mathf.Max(0f, tipTension) : 0f;
            float breakForce = Mathf.Max(0.1f, rod.BreakForce);

            // 노이즈는 물고기 힘 기준 (N) 이라 줄 강도로 나눠 비율로 (굵은 줄일수록 게이지 흔들림이 작음)
            float tension = (lineForce + (float.IsFinite(noise) ? noise : 0f)) / breakForce;
            lineTension = Mathf.Clamp01(tension);
            current = Mathf.MoveTowards(current, lineTension, deltaTime);

            // 끊김 누적: 한계를 넘었거나, 드랙이 풀리는 중에 억지로 감을 때 (드랙은 지난 스텝 값)
            bool overPull = isDragging && reel > 0f;
            if (current >= rod.BreakThreshold || overPull)
                overTime += deltaTime;
            else
                overTime = 0f;

            // 줄이 느슨한 시간: 노이즈를 뺀 실제 장력(N)을 절대값과 비교 (줄 강도와 무관, 노이즈가 느슨함을 가리지 않게)
            if (lineForce <= rod.SlackForce)
                slackTime += deltaTime;
            else
                slackTime = 0f;

            // 드랙: 한계를 넘으면 줄이 풀림 (푸는 양은 FightingState 가 이 값으로 정함)
            isDragging = current > rod.DragThreshold;
        }
    }
}
