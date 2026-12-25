using ClimbGames.UI;
using Cysharp.Threading.Tasks;
using R3;
using UnityEngine;
using UnityEngine.UI;

namespace ClimbGames.ProjectF
{
    // 월드 지도 화면: 채비 씬으로 들어가는 버튼 (낚시 중에는 WorldManager 가 숨김)
    public class UIPanelWorld : UIBase
    {
        [SerializeField] private Button btn_tackle;

        void Awake()
        {
            UISystemFont.Apply(this);
            btn_tackle.OnClickAsObservable().Subscribe(_ => OpenTackle()).AddTo(this);
        }

        void OpenTackle()
        {
            if (SceneTransition.IsPlaying == false)
                SceneTransition.TransitionAsync(TackleScene.SceneName).Forget();
        }
    }
}
