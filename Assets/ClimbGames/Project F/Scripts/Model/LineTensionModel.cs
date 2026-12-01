using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 파이팅 중 줄 텐션: 낚시 동작 FightingState 의 Tick 한 곳만 씀, 나머지(생애 주기·패턴·UI)는 읽기만
    // 판정은 모두 실제 장력(N) 대 장비 값(N), Gauge(0~1)는 UI 표시 전용
    public class LineTensionModel
    {
        private float lineForce;        // 줄 물리의 실제 팁 장력 (N)
        private float gauge;            // UI 게이지: 장력 / 줄 강도를 부드럽게 따라감 (0~1, 판정에 쓰지 않음)
        private float overTime;         // 줄 강도를 넘은 채 이어진 시간
        private bool isDragging;        // 드랙으로 줄이 풀리는 중
        private float dragExcess;       // 드랙 힘을 넘은 정도 (0: 드랙 힘, 1: 줄 강도)

        public float LineForce => lineForce;
        public float Gauge => gauge;
        public float OverTime => overTime;
        public bool IsDragging => isDragging;
        public float DragExcess => dragExcess;

        // 파이팅 시작
        public void Reset()
        {
            lineForce = 0f;
            gauge = 0f;
            overTime = 0f;
            isDragging = false;
            dragExcess = 0f;
        }

        // 파이팅 끝: 지난 줄 힘·드랙·끊김 누적이 다음 물고기에 남지 않게 (게이지 값은 남김)
        public void Clear()
        {
            lineForce = 0f;
            overTime = 0f;
            isDragging = false;
            dragExcess = 0f;
        }

        // 매 물리 스텝 (줄 물리를 푼 뒤)
        // tipTension: 줄 물리의 팁 장력(N, 물고기 노이즈는 물고기 움직임으로 이미 들어 있음)
        public void Tick(float deltaTime, float tipTension, FishingActor actor)
        {
            float breakForce = Mathf.Max(0.1f, actor.Line.BreakForce);
            float dragForce = Mathf.Max(0f, actor.Reel.DragForce);

            // solver 가 한 번이라도 NaN 을 내면 끊김·드랙 판정이 사라지므로 막음
            lineForce = float.IsFinite(tipTension) ? Mathf.Max(0f, tipTension) : 0f;

            // 끊김: 줄 강도 이상이 breakTime 동안 이어지면 (줄 탄성으로 잠깐 버팀)
            if (lineForce >= breakForce)
            {
                overTime += deltaTime;
                Debug.Log($"[LineTension] overtime: {overTime} ");
            }
            else
                overTime = 0f;

            // 드랙: 드랙 힘을 넘으면 줄이 풀림 (드랙 힘이 줄 강도 이상이면 드랙보다 끊김이 먼저)
            isDragging = lineForce > dragForce;
            // 넘은 정도: 드랙 힘 ~ 줄 강도 구간 비율. 그 구간이 아주 좁으면(노브 ≈ 줄 강도) 0 → 1 로 튀지 않게 분모를 줄 강도의 10% 이상으로
            if (isDragging == false)
                dragExcess = 0f;
            else if (dragForce >= breakForce)
                dragExcess = 1f;
            else
                dragExcess = Mathf.Clamp01((lineForce - dragForce) / Mathf.Max(0.1f * breakForce, breakForce - dragForce));

            // UI 게이지
            gauge = Mathf.MoveTowards(gauge, Mathf.Clamp01(lineForce / breakForce), deltaTime);
        }
    }
}
