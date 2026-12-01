namespace ClimbGames.ProjectF
{
    // FSM 상태들이 보는 플레이어 한 명의 실행 환경: 데이터(Model), 이벤트, 씬 객체(Actor, Spot)
    // - FSM 과 생명주기 메서드는 넣지 않음: 상태가 다른 FSM 을 전환하거나 소유자를 거꾸로 부르지 못하게
    // - FishingPlayer 가 하나만 만들어 계속 씀 (Pattern 머신이 재사용되므로 포인트가 바뀌면 Bind 로 갱신)
    public sealed class FishingContext
    {
        private readonly PlayerModel model;
        private readonly MessageBroker events;
        private FishingActor actor;
        private FishingSpot spot;

        public PlayerModel Model => model;
        public MessageBroker Events => events;
        public FishingActor Actor => actor;
        public FishingSpot Spot => spot;

        public FishingContext(PlayerModel model, MessageBroker events)
        {
            this.model = model;
            this.events = events;
        }

        // 낚시 포인트에 들어갈 때마다 (FishingPlayer.Initialize)
        public void Bind(FishingActor actor, FishingSpot spot)
        {
            this.actor = actor;
            this.spot = spot;
        }
    }
}
