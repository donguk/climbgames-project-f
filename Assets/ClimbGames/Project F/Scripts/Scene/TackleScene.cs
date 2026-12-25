using ClimbGames.UI;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 채비 씬: 플레이어의 장비 · 채비를 작업대(TackleBench)에서 고치고, 완료하면 플레이어 데이터에 저장한 뒤 월드로 돌아감
    public class TackleScene : MonoScene
    {
        public const string SceneName = "03_Tackle";
        private const string WorldSceneName = "02_World";

        [SerializeField] private TackleBench bench;

        private bool isInitialized;

        void Start()
        {
            // 에디터에서 이 씬을 바로 켰을 때
            if (SceneTransition.IsPlaying == false)
                InitializeAsync().Forget();
        }

        public override async UniTask InitializeAsync()
        {
            if (isInitialized)
                return;

            isInitialized = true;
            PlayerModel model = FishingPlayerManager.Instance.LocalPlayer.Model;
            bench.Open(model.Gear, model.Rig);
            await UIManager.Instance.ShowUI<UIPanelTackle>("UIPanelTackle", UILayer.View, new UIPanelTackle_Data { bench = bench, onExit = Exit });
        }

        public override void Deactivate()
        {
            UIManager.Instance.Hide<UIPanelTackle>();
        }

        void Exit(bool isSaved)
        {
            if (SceneTransition.IsPlaying)
                return;

            if (isSaved)
                FishingPlayerManager.Instance.LocalPlayer.Model.SetTackle(bench.Gear, bench.Setup);
            SceneTransition.TransitionAsync(WorldSceneName).Forget();
        }
    }
}
