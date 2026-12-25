using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ClimbGames.ProjectF
{
    // 누르면 한 번, 계속 누르고 있으면 빠르게 반복해서 알리는 버튼 (+ · −)
    public class UIHoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler
    {
        private const float RepeatDelay = 0.4f;     // 반복을 시작할 때까지 (초)
        private const float RepeatInterval = 0.05f; // 반복 간격 (초)

        private bool isHeld;
        private float timer;

        public event Action<bool> Pressed;  // isFirst: 누른 첫 번째

        void OnDisable()
        {
            isHeld = false;
        }

        void Update()
        {
            if (isHeld == false)
                return;

            timer -= Time.unscaledDeltaTime;
            if (timer > 0f)
                return;

            timer = RepeatInterval;
            Pressed?.Invoke(false);
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
                return;

            isHeld = true;
            timer = RepeatDelay;
            Pressed?.Invoke(true);
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            isHeld = false;
        }
    }
}
