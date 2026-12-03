using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 파이팅 중 줄 텐션: 낚시 동작 FightingState 의 Tick 한 곳만 씀, 나머지(생애 주기·패턴·UI)는 읽기만
    // 장력은 줄 물리(물고기 = 줄 끝 질점)의 결과, 판정은 모두 실제 장력(N) 대 장비 값(N), Gauge(0~1)는 UI 표시 전용
    public class LineTensionModel
    {
        private float lineForce;        // 줄 물리의 팁 장력, 이번 Step 서브스텝 최대값 (N)
        private float gauge;            // UI 게이지: 장력 / 줄 강도를 부드럽게 따라감 (0~1, 판정에 쓰지 않음)
        private float overTime;         // 줄 강도를 넘은 시간 누적 (아래로 내려가면 OverTimeRecoverRate 로 줄어듦)
        private bool isDragging;        // 이번 스텝 드랙으로 줄이 풀림

        public float LineForce => lineForce;
        public float Gauge => gauge;
        public float OverTime => overTime;
        public bool IsDragging => isDragging;

        // 파이팅 시작
        public void Reset()
        {
            lineForce = 0f;
            gauge = 0f;
            overTime = 0f;
            isDragging = false;
        }

        // 파이팅 끝: 지난 줄 힘·드랙·끊김 누적이 다음 물고기에 남지 않게 (게이지 값은 남김)
        public void Clear()
        {
            lineForce = 0f;
            overTime = 0f;
            isDragging = false;
        }

        // 매 물리 스텝 (줄 물리를 푼 뒤)
        // tipTension: 팁 점 LowerTension (이번 Step 드랙 풀림 전 최대값, N), releasedLength: 이번 Step 드랙으로 풀린 줄 길이 (m)
        public void Tick(float deltaTime, float tipTension, float releasedLength, FishingActor actor)
        {
            float breakForce = Mathf.Max(0.1f, actor.Line.BreakForce);

            // solver 가 한 번이라도 NaN 을 내면 끊김 판정이 사라지므로 막음
            lineForce = MathUtility.NonNegative(tipTension);

            // 끊김: 줄 강도 이상인 시간이 breakTime 만큼 쌓이면 (줄 탄성으로 잠깐 버팀)
            // 장력이 줄 강도 주위에서 떨려도 바로 0 이 되지 않게, 아래로 내려가면 천천히 줄어듦
            if (lineForce >= breakForce)
                overTime += deltaTime;
            else
                overTime = Mathf.Max(0f, overTime - deltaTime * FishingPhysics.OverTimeRecoverRate);

            isDragging = MathUtility.IsPositive(releasedLength);

            // UI 게이지
            gauge = Mathf.MoveTowards(gauge, Mathf.Clamp01(lineForce / breakForce), deltaTime);
        }
    }
}
