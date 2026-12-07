using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 지금 상대하는 물고기 한 마리: 데이터(FishModel), 행동 클립(FishPattern), 바늘을 문 몸체(HookedFish)
    // 흐름: Prepare(물고기 결정·클립 로드) → Spawn(바늘을 물었을 때) → Despawn(회수·도망)
    // 생애 주기 상태(FishLifeStateMachine)가 부르고, 낚시 동작 상태는 Body 만 읽음
    public sealed class FishController
    {
        private readonly FishModel model;
        private readonly FishPattern pattern;
        private HookedFish body;

        public FishModel Model => model;
        public FishPattern Pattern => pattern;
        public HookedFish Body => body;     // 바늘을 물기 전에는 null

        public FishController(FishModel model, FishPattern pattern)
        {
            this.model = model;
            this.pattern = pattern;
        }

        // 물고기 결정: 기본 데이터(FishModel) → 클립 asset 로드(FishPattern). 클립이 하나도 없으면 false
        public bool Prepare(int fishId)
        {
            // 이전에 준비한 물고기가 남아 있으면 먼저 해제 (Load 도 시작할 때 해제함)
            model.End();

            model.Initialize(fishId);
            if (pattern.Load(model.Spec) == false)
            {
                Debug.LogError($"[FishController] 물고기 {fishId} 의 클립을 하나도 불러오지 못했습니다.");
                return false;
            }

            return true;
        }

        public HookedFish Spawn(Vector3 position)
        {
            model.Begin();

            if (body == null)
                body = AssetManager.Instantiate<HookedFish>("HookedFish");

            body.transform.position = position;
            body.Initialize(model);

            return body;
        }

        public void Despawn()
        {
            if (body != null)
            {
                // 줄 끝 노드를 바늘로 되돌린 뒤 없앰
                body.Unbind();
                Object.Destroy(body.gameObject);
            }

            model.End();
            pattern.Dispose();

            body = null;
        }
    }
}
