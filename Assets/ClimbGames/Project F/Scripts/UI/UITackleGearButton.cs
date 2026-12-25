using TMPro;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace ClimbGames.ProjectF
{
    // 채비 씬 장비 목록의 한 칸: 눌러서 고르거나(로드 · 릴 · 줄 · 바늘), 3D 영역으로 끌어다 닮(찌 · 봉돌 · 채비)
    public class UITackleGearButton : MonoBehaviour, IPointerClickHandler, IBeginDragHandler, IDragHandler, IEndDragHandler
    {
        [SerializeField] private Image img_background;
        [SerializeField] private GameObject obj_drag_mark;      // 끌어다 다는 장비 표시
        [SerializeField] private TMP_Text txt_name;
        [SerializeField] private TMP_Text txt_detail;
        [SerializeField] private Color normalColor = new Color(0.2f, 0.27f, 0.31f, 1f);
        [SerializeField] private Color equippedColor = new Color(0.23f, 0.42f, 0.2f, 1f);

        private UIPanelTackle panel;
        private OwnedGear gear;
        private bool canDrag;
        private bool isDragging;

        public void Setup(UIPanelTackle panel, OwnedGear gear, bool canDrag, bool isEquipped)
        {
            this.panel = panel;
            this.gear = gear;
            this.canDrag = canDrag;
            txt_name.text = gear.name;
            txt_detail.text = isEquipped ? $"{gear.detail} · 장착 중" : gear.detail;
            obj_drag_mark.SetActive(canDrag);
            img_background.color = isEquipped ? equippedColor : normalColor;
        }

        void OnDisable()
        {
            if (isDragging)
                panel.EndGearDrag(true);
            isDragging = false;
        }

        public void OnPointerClick(PointerEventData eventData)
        {
            if (canDrag == false && eventData.button == PointerEventData.InputButton.Left)
                panel.ChooseGear(gear);
        }

        public void OnBeginDrag(PointerEventData eventData)
        {
            isDragging = canDrag && eventData.button == PointerEventData.InputButton.Left && panel.BeginGearDrag(gear);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (isDragging)
                panel.DragGear(eventData.position);
        }

        public void OnEndDrag(PointerEventData eventData)
        {
            if (isDragging == false)
                return;

            isDragging = false;
            panel.EndGearDrag(false);
        }
    }
}
