using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;

namespace ClimbGames.ProjectF
{
    // 채비 씬 3D 영역의 손짓
    // - 빈 곳 끌기: 이동. 장비 · 이름표 끌기: 줄을 따라 옮기거나 떼기. 누르기: 고르기
    // - 마우스 오른쪽 끌기 · 두 손가락 끌기: 회전, 휠 · 두 손가락 벌리기: 확대
    public class UITackleViewArea : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler, IScrollHandler
    {
        private const float ScrollZoom = 1.12f;     // 휠 한 칸의 확대 배율

        private readonly Dictionary<int, Vector2> pointers = new Dictionary<int, Vector2>();   // 누르고 있는 왼쪽 버튼 · 손가락
        private UIPanelTackle panel;
        private RigItem pressedItem;        // 처음 누른 곳의 장비
        private bool isLabelPressed;        // 모델이 아니라 이름표를 누름
        private int itemPointer;            // 장비를 끄는 손가락
        private bool isDraggingItem;

        public void Setup(UIPanelTackle panel)
        {
            this.panel = panel;
        }

        void OnDisable()
        {
            CancelItem();
            pointers.Clear();
        }

        public void OnPointerDown(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left)
                return;

            pointers[eventData.pointerId] = eventData.position;
            if (pointers.Count == 1)
            {
                pressedItem = panel.PickItem(eventData.position, out isLabelPressed);
                return;
            }

            // 두 번째 손가락: 끌던 장비를 놓고 회전 · 확대로
            CancelItem();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left)
                pointers.Remove(eventData.pointerId);
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (eventData.button == PointerEventData.InputButton.Left && eventData.dragging == false)
                panel.SelectItem(panel.PickItem(eventData.position, out _));
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            if (eventData.button != PointerEventData.InputButton.Left || pointers.Count != 1 || pressedItem == null)
                return;

            itemPointer = eventData.pointerId;
            isDraggingItem = panel.BeginItemDrag(pressedItem, eventData.pressPosition, isLabelPressed);
        }

        public void OnDrag(PointerEventData eventData)
        {
            TackleCamera camera = panel.Bench.ViewCamera;
            if (eventData.button == PointerEventData.InputButton.Right)
            {
                camera.Rotate(eventData.delta);
                return;
            }
            if (eventData.button != PointerEventData.InputButton.Left || pointers.ContainsKey(eventData.pointerId) == false)
                return;

            if (isDraggingItem)
            {
                if (eventData.pointerId == itemPointer)
                    panel.DragGear(eventData.position);
                return;
            }

            if (pointers.Count >= 2)
            {
                DragTwoFingers(camera, eventData);
                return;
            }
            pointers[eventData.pointerId] = eventData.position;
            camera.Pan(eventData.delta);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (isDraggingItem == false || eventData.pointerId != itemPointer)
                return;

            isDraggingItem = false;
            pressedItem = null;
            panel.EndGearDrag(false);
        }

        public void OnScroll(PointerEventData eventData)
        {
            if (eventData.scrollDelta.y != 0f)
                panel.Bench.ViewCamera.Zoom(eventData.scrollDelta.y > 0f ? ScrollZoom : 1f / ScrollZoom);
        }

        // 두 손가락의 가운데가 움직인 만큼 회전, 벌어진 비율만큼 확대
        void DragTwoFingers(TackleCamera camera, PointerEventData eventData)
        {
            Vector2 other = default;
            foreach (KeyValuePair<int, Vector2> pointer in pointers)
            {
                if (pointer.Key != eventData.pointerId)
                {
                    other = pointer.Value;
                    break;
                }
            }

            Vector2 last = pointers[eventData.pointerId];
            Vector2 now = eventData.position;
            pointers[eventData.pointerId] = now;
            camera.Rotate((now - last) * 0.5f);
            float lastSpan = Vector2.Distance(last, other);
            if (lastSpan > 1f)
                camera.Zoom(Vector2.Distance(now, other) / lastSpan);
        }

        void CancelItem()
        {
            pressedItem = null;
            if (isDraggingItem == false)
                return;

            isDraggingItem = false;
            panel.EndGearDrag(true);
        }
    }
}
