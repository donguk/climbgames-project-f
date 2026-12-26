using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 찌멈춤 (면사매듭 + 반달구슬): 물리 노드가 없는 줄 위 표시 (RigLineMark). 반유동 채비에서 줄이 구멍찌를 지나 빠지다 여기서 멈춤 = 수심
    // - 화면: FishingRig 이 표시 거리(바늘에서의 줄 길이)에 해당하는 화면 줄 위 자리에 놓음. 풀린 줄보다 멀면(로드 안 · 스풀) 숨김
    // - 프리팹 원점은 매듭과 구슬을 합친 모델의 가운데, 위쪽(+Y)이 로드 쪽 (구슬의 평평한 면이 찌 쪽)
    public class FishingStopper : FishingLineItem<RigItemData>
    {
        private Renderer[] renderers;
        private bool isVisible = true;

        // 화면 줄 위에 보이는지 (풀린 줄보다 멀면 거짓)
        public bool IsVisible => isVisible;

        // 모델을 보이거나 숨김 (오브젝트는 켠 채: 채비 물리가 있는 동안 켜 두는 것은 FishingRig 이 맡음)
        internal void SetVisible(bool value)
        {
            if (isVisible == value)
                return;

            isVisible = value;
            renderers ??= GetComponentsInChildren<Renderer>(true);
            for (int i = 0; i < renderers.Length; i++)
            {
                if (renderers[i] != null)
                    renderers[i].enabled = value;
            }
        }
    }
}
