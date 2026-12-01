using UnityEngine;
using Cysharp.Threading.Tasks;

namespace ClimbGames.ProjectF
{
    // 플레이어 한 명의 낚시: 데이터·오브젝트·FSM 을 만들고 묶음 (조립·생명주기만, 게임 로직은 FSM 상태에)
    public class FishingPlayer
    {
        private PlayerModel model;
        private MessageBroker messageBroker;
        private FishingContext context;
        private FishController fish;

        private FishingActor actor;
        private FishingInputHandler handler;

        private FishingStateMachine fishingFsm;
        private FishLifeStateMachine fishLifeFsm;

        public PlayerModel Model => model;
        public MessageBroker MessageBroker => messageBroker;
        public Transform CameraTarget => actor.Character.CameraTarget;

        public FishingPlayer(int id)
        {
            var fishModel = new FishModel();
            // 장비는 표가 생기면 플레이어 데이터에서 id 를 받아 옴 (지금은 임시 장비)
            model = new PlayerModel(id, fishModel, new FishingGear(0, 0, 0));
            messageBroker = FishingEvent.GetBroker(id);

            context = new FishingContext(model, messageBroker);
            fish = new FishController(fishModel, new FishPattern(context));

            fishingFsm = new FishingStateMachine();
            fishLifeFsm = new FishLifeStateMachine(context);

            // 업데이트 순서: 낚시 동작(입력·줄 물리·텐션) → 생애 주기(판정) → 패턴(물고기 의도)
            // 자식은 부모가 업데이트한 뒤에 돌고, 부모를 Pause 하면 자식도 멈춤
            fishingFsm.AttachChild(fishLifeFsm);
            fishLifeFsm.AttachChild(fish.Pattern.Machine);

            fishingFsm.onChange += (_) => model.ChangeActorState(_);
        }

        public virtual async UniTask Initialize(FishingSpot spot)
        {
            if (actor == null)
                actor = AssetManager.Instantiate<FishingActor>("FishingActor");

            if (handler == null)
                handler = AssetManager.Instantiate<FishingInputHandler>("FishingInputHandler");

            actor.gameObject.SetActive(true);
            await actor.Initialize(model, spot);

            context.Bind(actor, spot);
            fishingFsm.InitializeAndStart(context, fish);
            fishLifeFsm.InitializeAndStart(fish);

            await UniTask.NextFrame();
        }

        public void Hide()
        {
            if (actor != null)
                actor.gameObject.SetActive(false);

            // 자식(생애 주기, 패턴)은 부모가 업데이트하므로 루트만 멈춤
            fishingFsm.Pause();
        }

        public void StartCasting(float value)
        {
            messageBroker.Publish(new FishingEvent.OnCastingStarted() { intensity = value });
        }

        // 획득
        public void TakeHookedFish()
        {
            fishingFsm.ChangeState(FishingState.Idle);
            fishLifeFsm.ChangeState(FishLifeState.Free);
        }

#if UNITY_EDITOR || DEVELOPMENT_BUILD
        // 테스트 키용 (FishingInputHandler)
        public void DebugChangeState(FishingState state) => fishingFsm.ChangeState(state);
        public void DebugChangeLifeState(FishLifeState state) => fishLifeFsm.ChangeState(state);
#endif
    }
}
