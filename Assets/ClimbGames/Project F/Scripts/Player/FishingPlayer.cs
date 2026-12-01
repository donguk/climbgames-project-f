using UnityEngine;
using Cysharp.Threading.Tasks;

namespace ClimbGames.ProjectF
{
    public class FishingPlayer
    {
        private FishingPlayerModel model;
        private FishModel fishModel;

        private FishingSpot spot;
        private FishingActor actor;
        private HookedFish hookedFish;

        private FishingStateMachine fishFsm;
        private FishLifeStateMachine fishLifeFsm;
        private MessageBroker messageBroker;
        private FishingInputHandler handler;

        public FishingPlayerModel Model => model;

        public FishingSpot Spot => spot;
        public FishingActor Actor => actor;
        public Transform CameraTarget => actor.Character.CameraTarget;
        public HookedFish Fish => hookedFish;
        public FishLifeStateMachine FishLifeFsm => fishLifeFsm;
        public MessageBroker MessageBroker => messageBroker;

        public FishingPlayer(int id)
        {
            fishModel = new FishModel();
            // 장비는 표가 생기면 플레이어 데이터에서 id 를 받아 옴 (지금은 임시 장비)
            model = new FishingPlayerModel(id, fishModel, new FishingGear(0, 0, 0));
            messageBroker = FishingEvent.GetBroker(id);

            fishFsm = new FishingStateMachine();
            fishLifeFsm = new FishLifeStateMachine();

            fishFsm.onChange += (_) => model.ChangeActorState(_);
        }

        public virtual async UniTask Initialize(FishingSpot spot)
        {
            this.spot = spot;

            if (actor == null)
                actor = AssetManager.Instantiate<FishingActor>("FishingActor");

            if (handler == null)
                handler = AssetManager.Instantiate<FishingInputHandler>("FishingInputHandler");

            actor.gameObject.SetActive(true);
            await actor.Initialize(this, spot);

            fishFsm.InitializeAndStart(this);
            fishLifeFsm.InitializeAndStart(this);

            await UniTask.NextFrame();
        }

        public void Hide()
        {
            if (actor != null)
                actor.gameObject.SetActive(false);

            fishLifeFsm.Pause();
            fishLifeFsm.Pattern.Pause();
            fishFsm.Pause();
        }

        public void StartCasting(float value)
        {
            messageBroker.Publish(new FishingEvent.OnCastingStarted() { intensity = value });
        }

        // 획득
        public void TakeHookedFish()
        {
            fishFsm.ChangeState(FishingState.Idle);
            fishLifeFsm.ChangeState(FishLifeState.Free);
        }

        // 물고기 결정: 기본 데이터(FishModel) → 클립 asset 로드(FishPattern). 클립이 하나도 없으면 false
        public bool PrepareFish(int fishId)
        {
            // 이전에 준비한 물고기가 남아 있으면 먼저 해제 (Load 도 시작할 때 해제함)
            fishModel.End();

            fishModel.Initialize(fishId);
            if (fishLifeFsm.Pattern.Load(fishModel.Spec) == false)
            {
                Debug.LogError($"[FishingPlayer] 물고기 {fishId} 의 클립을 하나도 불러오지 못했습니다.");
                return false;
            }

            return true;
        }

        public HookedFish CreateHookedFish(FishingHook hook)
        {
            fishModel.Begin();

            if (hookedFish == null)
                hookedFish = AssetManager.Instantiate<HookedFish>("HookedFish");

            hookedFish.transform.position = hook.transform.position;
            hookedFish.Initialize(fishModel);

            return hookedFish;
        }

        public void DeleteHookedFish()
        {
            if (hookedFish != null)
                GameObject.Destroy(hookedFish.gameObject);

            fishModel.End();
            fishLifeFsm.Pattern.Dispose();

            hookedFish = null;
        }
    }
}