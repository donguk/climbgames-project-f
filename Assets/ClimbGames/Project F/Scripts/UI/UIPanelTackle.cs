using System;
using System.Collections.Generic;
using ClimbGames.UI;
using Cysharp.Threading.Tasks;
using R3;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace ClimbGames.ProjectF
{
    public struct UIPanelTackle_Data : IUIData
    {
        public TackleBench bench;
        public Action<bool> onExit;     // 나가기 (true 저장)
    }

    // 채비 씬 화면: 왼쪽 3D 영역, 가운데 장비 목록, 오른쪽 끝 카테고리
    [DefaultExecutionOrder(200)]
    public class UIPanelTackle : UIBase<UIPanelTackle_Data>
    {
        private const float LeaderStep = 0.01f;     // + · − 한 번에 바뀌는 목줄 길이 (m)
        private const float LabelOffset = 70f;      // 이름표를 줄에서 띄우는 거리
        private const float LabelSpacing = 36f;     // 이름표끼리 최소 세로 간격
        private const float ReelLabelDrop = 0.14f;  // 릴 이름표를 릴시트에서 내리는 거리 (m, 릴 아래)

        [Header("3D 영역")]
        [SerializeField] private UITackleViewArea ui_view_area;
        [SerializeField] private RectTransform tr_labels;
        [SerializeField] private UITackleScale ui_scale;        // 줄 옆 눈금
        [SerializeField] private TMP_Text txt_label;            // 이름표 원본
        [SerializeField] private TMP_Text txt_drag;             // 끄는 장비 이름 (손가락을 따라감)
        [SerializeField] private TMP_Text txt_guide;
        [SerializeField] private Button btn_undo;
        [SerializeField] private Button btn_simulation;
        [SerializeField] private TMP_Text txt_simulation;
        [SerializeField] private Button btn_done;
        [SerializeField] private Button btn_cancel;

        [Header("목록")]
        [SerializeField] private TMP_Text txt_category;
        [SerializeField] private RectTransform tr_gears;
        [SerializeField] private UITackleGearButton ui_gear;    // 목록 칸 원본

        [Header("고른 장비 · 목줄")]
        [SerializeField] private GameObject obj_detail;
        [SerializeField] private TMP_Text txt_detail_name;
        [SerializeField] private GameObject obj_distance;
        [SerializeField] private TMP_Text txt_distance;
        [SerializeField] private UIHoldButton btn_less;
        [SerializeField] private UIHoldButton btn_more;
        [SerializeField] private Button btn_detach;
        [SerializeField] private TMP_Text txt_detach;

        [Header("카테고리 (TackleCategory 순서)")]
        [SerializeField] private Button[] btn_categories = new Button[0];
        [SerializeField] private Color categoryColor = new Color(0f, 0f, 0f, 0f);
        [SerializeField] private Color selectedColor = new Color(0.75f, 0.42f, 0.05f, 1f);
        [SerializeField] private Color labelColor = new Color(0.1f, 0.14f, 0.17f, 0.75f);

        private readonly List<UITackleGearButton> gearButtons = new List<UITackleGearButton>();
        private readonly List<TMP_Text> labels = new List<TMP_Text>();
        private readonly List<Image> labelImages = new List<Image>();
        private readonly List<RigItem> labelItems = new List<RigItem>();    // 이름표의 장비 (눌러서 다루지 않는 이름표는 null)
        private readonly Vector3[] corners = new Vector3[4];
        private TackleBench bench;
        private Action<bool> onExit;
        private Canvas canvas;
        private TackleCategory category = TackleCategory.Bobber;
        private string dragName;
        private bool isLabelDrag;       // 이름표를 잡고 끄는 중
        private int labelCount;
        private Vector2Int screenSize;

        public TackleBench Bench => bench;
        private Camera CanvasCamera => canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;

        void Awake()
        {
            UISystemFont.Apply(this);
        }

        protected override UniTask OnInitialize(UIPanelTackle_Data data)
        {
            bench = data.bench;
            onExit = data.onExit;
            canvas = GetComponentInParent<Canvas>().rootCanvas;

            ui_view_area.Setup(this);
            txt_label.transform.parent.gameObject.SetActive(false);
            ui_gear.gameObject.SetActive(false);
            txt_drag.transform.parent.gameObject.SetActive(false);

            for (int i = 0; i < btn_categories.Length; i++)
            {
                var value = (TackleCategory)i;
                btn_categories[i].OnClickAsObservable().Subscribe(_ => SelectCategory(value)).AddTo(this);
            }
            btn_undo.OnClickAsObservable().Subscribe(_ => bench.Undo()).AddTo(this);
            btn_simulation.OnClickAsObservable().Subscribe(_ => ToggleSimulation()).AddTo(this);
            btn_done.OnClickAsObservable().Subscribe(_ => onExit?.Invoke(true)).AddTo(this);
            btn_cancel.OnClickAsObservable().Subscribe(_ => onExit?.Invoke(false)).AddTo(this);
            btn_detach.OnClickAsObservable().Subscribe(_ => Detach()).AddTo(this);
            btn_less.Pressed += isFirst => ChangeDistance(false, isFirst);
            btn_more.Pressed += isFirst => ChangeDistance(true, isFirst);

            bench.Changed += Refresh;
            Refresh();
            UpdateViewport();
            bench.ShowView(false, true);
            return UniTask.CompletedTask;
        }

        void OnDestroy()
        {
            if (bench != null)
                bench.Changed -= Refresh;
        }

        void LateUpdate()
        {
            if (bench == null)
                return;

            if (screenSize.x != Screen.width || screenSize.y != Screen.height)
                UpdateViewport();
            UpdateLabels();
            // 시뮬레이션은 실제 길이로 그리므로 눈금이 맞지 않음
            if (bench.IsSimulating)
                ui_scale.Hide();
            else
                ui_scale.Show(bench.View, bench.ViewCamera.Camera, CanvasCamera, RigSetup.MaxItemDistance);
        }

        // 카테고리: 누를 때마다 그 장비 쪽 기본 화면으로 (이미 고른 것이어도)
        public void SelectCategory(TackleCategory value)
        {
            category = value;
            if (bench.IsSimulating)
                bench.ToggleSimulation();
            bench.Select(null);
            Refresh();
            bench.ShowView(IsHandleSide(value));
        }

        public void ChooseGear(OwnedGear gear)
        {
            bench.Choose(gear);
        }

        // 3D 영역에서 누른 장비를 고르고 그 카테고리의 목록을 염 (보던 화면은 그대로)
        public void SelectItem(RigItem item)
        {
            if (item != null)
                category = GetCategory(item.kind);
            bench.Select(item);
            Refresh();
        }

        public bool BeginGearDrag(OwnedGear gear)
        {
            if (bench.BeginDrag(gear) == false)
                return false;

            dragName = gear.name;
            isLabelDrag = false;
            return true;
        }

        // 화면 점에 있는 장비 (없으면 null). 이름표가 모델보다 먼저. isLabel 이름표에 있는 장비
        public RigItem PickItem(Vector2 screenPoint, out bool isLabel)
        {
            for (int i = 0; i < labelCount; i++)
            {
                if (labelItems[i] == null || RectTransformUtility.RectangleContainsScreenPoint(labelImages[i].rectTransform, screenPoint, CanvasCamera) == false)
                    continue;

                isLabel = true;
                return labelItems[i];
            }
            isLabel = false;
            return bench.Pick(screenPoint);
        }

        // isLabel 모델이 아니라 이름표를 잡음
        public bool BeginItemDrag(RigItem item, Vector2 screenPoint, bool isLabel)
        {
            category = GetCategory(item.kind);
            if (bench.BeginDrag(item, screenPoint, isLabel) == false)
                return false;

            dragName = FishingGearCatalog.GetName(item.kind, item.specId);
            isLabelDrag = isLabel;
            Refresh();
            return true;
        }

        public void DragGear(Vector2 screenPoint)
        {
            bool isInside = RectTransformUtility.RectangleContainsScreenPoint((RectTransform)ui_view_area.transform, screenPoint, CanvasCamera);
            string action = bench.Drag(screenPoint, isInside) switch
            {
                TackleBench.DropResult.Detach => "떼기",
                TackleBench.DropResult.Replace => "교체",
                TackleBench.DropResult.None => null,
                _ => bench.DropItem != null ? GetDistanceText(bench.DropItem) : null,
            };

            var box = (RectTransform)txt_drag.transform.parent;
            // 이름표를 끌 때는 그 이름표에 거리가 나오므로 줄에서 뗄 때만
            box.gameObject.SetActive(isLabelDrag == false || bench.DropItem == null);
            txt_drag.text = action != null ? $"{dragName}  {action}" : dragName;
            if (RectTransformUtility.ScreenPointToLocalPointInRectangle((RectTransform)box.parent, screenPoint, CanvasCamera, out Vector2 local))
                box.localPosition = local + new Vector2(40f, 50f);      // 손가락과 줄 왼쪽 이름표를 피해 오른쪽 위
        }

        public void EndGearDrag(bool isCanceled)
        {
            txt_drag.transform.parent.gameObject.SetActive(false);
            bench.EndDrag(isCanceled);
        }

        void ToggleSimulation()
        {
            bench.ToggleSimulation();
            bench.ShowView(false);
        }

        void ChangeDistance(bool isUp, bool isFirst)
        {
            if (bench.Selected != null)
                bench.ShiftSelected(isUp, isFirst);
            else if (category == TackleCategory.Leader)
                bench.ChangeLeaderLength(isUp ? LeaderStep : -LeaderStep, isFirst);
        }

        void Detach()
        {
            if (bench.Selected != null)
                bench.DetachSelected();
            else if (category == TackleCategory.Leader)
                bench.ClearLeader();
        }

        void Refresh()
        {
            bool isSimulating = bench.IsSimulating;
            txt_category.text = isSimulating ? "시뮬레이션" : GetCategoryName(category);
            txt_simulation.text = isSimulating ? "설치로 돌아가기" : "시뮬레이션";
            btn_undo.interactable = bench.CanUndo;
            txt_guide.text = GetGuide();
            for (int i = 0; i < btn_categories.Length; i++)
                btn_categories[i].image.color = i == (int)category && isSimulating == false ? selectedColor : categoryColor;

            IReadOnlyList<OwnedGear> gears = isSimulating ? Array.Empty<OwnedGear>() : FishingGearCatalog.GetOwned(category);
            while (gearButtons.Count < gears.Count)
                gearButtons.Add(Instantiate(ui_gear, tr_gears));
            for (int i = 0; i < gearButtons.Count; i++)
            {
                bool isUsed = i < gears.Count;
                if (isUsed)
                    gearButtons[i].Setup(this, gears[i], IsDragCategory(category), bench.IsEquipped(gears[i]));
                gearButtons[i].gameObject.SetActive(isUsed);
            }
            RefreshDetail();
        }

        // 고른 장비의 거리 · 떼기. 목줄 카테고리에서는 목줄 길이 · 떼기
        void RefreshDetail()
        {
            RigItem item = bench.Selected;
            bool isLeader = item == null && category == TackleCategory.Leader && bench.Setup.useLeader;
            obj_detail.SetActive(bench.IsSimulating == false && (item != null || isLeader));
            if (obj_detail.activeSelf == false)
                return;

            if (isLeader)
            {
                txt_detail_name.text = "목줄 길이";
                txt_distance.text = $"{bench.Setup.LeaderLength:0.00}m";
                obj_distance.SetActive(true);
                btn_detach.gameObject.SetActive(true);
                txt_detach.text = "목줄 떼기";
                return;
            }

            bool isHook = item.kind == RigItemKind.Hook;
            bool isSliding = RigSetup.IsSliding(item);
            string name = FishingGearCatalog.GetName(item.kind, item.specId);
            txt_detail_name.text = isSliding ? $"{name}\n<size=80%>줄을 타고 움직입니다</size>" : name;
            txt_distance.text = $"{item.distance:0.00}m";
            obj_distance.SetActive(isHook == false);
            btn_detach.gameObject.SetActive(isHook == false);
            txt_detach.text = "떼기";
        }

        string GetGuide()
        {
            if (bench.IsSimulating)
                return "물리 결과를 보는 중입니다";
            if (category == TackleCategory.Leader && bench.Setup.useLeader == false)
                return "줄을 고르면 기본 도래가 함께 달립니다";
            return IsDragCategory(category) ? "장비를 줄로 끌어다 놓으세요" : "목록에서 눌러 바꾸세요";
        }

        // 3D 영역이 화면에서 차지하는 부분을 카메라에 알림
        void UpdateViewport()
        {
            screenSize = new Vector2Int(Screen.width, Screen.height);
            Canvas.ForceUpdateCanvases();
            ((RectTransform)ui_view_area.transform).GetWorldCorners(corners);
            Vector2 min = RectTransformUtility.WorldToScreenPoint(CanvasCamera, corners[0]);
            Vector2 max = RectTransformUtility.WorldToScreenPoint(CanvasCamera, corners[2]);
            bench.ViewCamera.SetViewport(new Rect(min.x / Screen.width, min.y / Screen.height, (max.x - min.x) / Screen.width, (max.y - min.y) / Screen.height));
        }

        // 이름표 --------------------------------------------------------------

        void UpdateLabels()
        {
            labelCount = 0;
            float lastY = float.PositiveInfinity;
            TackleRigView view = bench.View;
            if (bench.IsSimulating)
            {
                // 로드 쪽부터. 연결구는 찌와 한 짝이라 뺌
                var pieces = bench.Setup.GetPieces();
                for (int i = pieces.Count - 1; i >= 0; i--)
                {
                    FishingLineItem equipment = FindEquipment(pieces[i], pieces);
                    if (equipment != null && (equipment is FishingStopper { IsVisible: false }) == false)
                        AddLabel(FishingGearCatalog.GetName(pieces[i].kind, pieces[i].specId), equipment.transform.position, null, false, ref lastY);
                }
            }
            else
            {
                RigItem highlighted = bench.IsDragging ? bench.DropItem : bench.Selected;
                for (int i = view.Pieces.Count - 1; i >= 0; i--)
                {
                    TackleRigView.Piece piece = view.Pieces[i];
                    string name = FishingGearCatalog.GetName(piece.item.kind, piece.item.specId);
                    string text = piece.item.kind == RigItemKind.Hook ? name : $"{name}  {GetDistanceText(piece.item)}";
                    AddLabel(text, view.GetCenter(piece), piece.item, piece.item == highlighted, ref lastY);
                }
                lastY = float.PositiveInfinity;
                AddLabel(bench.Gear.Reel.data.name, view.ReelPosition + Vector3.down * ReelLabelDrop, null, false, ref lastY);
            }

            for (int i = labelCount; i < labels.Count; i++)
                labelImages[i].gameObject.SetActive(false);
        }

        // item 이름표로 고르고 끌 장비 (보기만 하는 이름표는 null)
        void AddLabel(string text, Vector3 world, RigItem item, bool isHighlighted, ref float lastY)
        {
            Camera camera = bench.ViewCamera.Camera;
            Vector3 screen = camera.WorldToScreenPoint(world);
            if (screen.z <= 0f || RectTransformUtility.ScreenPointToLocalPointInRectangle(tr_labels, screen, CanvasCamera, out Vector2 local) == false)
                return;

            if (labelCount == labels.Count)
            {
                Transform created = Instantiate(txt_label.transform.parent, tr_labels);
                labelImages.Add(created.GetComponent<Image>());
                labels.Add(created.GetComponentInChildren<TMP_Text>(true));
                labelItems.Add(null);
            }

            float y = Mathf.Min(local.y, lastY - LabelSpacing);
            lastY = y;
            if (labels[labelCount].text != text)
                labels[labelCount].text = text;
            labelItems[labelCount] = item;
            labelImages[labelCount].color = isHighlighted ? selectedColor : labelColor;
            labelImages[labelCount].gameObject.SetActive(true);
            labelImages[labelCount].transform.localPosition = new Vector3(local.x - LabelOffset, y, 0f);
            labelCount++;
        }

        // 시뮬레이션에서 달린 장비: 같은 종류 안에서 바늘 쪽부터 몇 번째인지로 찾음 (미끄러지면 거리는 달라지지만 순서는 그대로)
        FishingLineItem FindEquipment(RigItem item, List<RigItem> pieces)
        {
            int order = 0;
            for (int i = 0; i < pieces.Count && pieces[i] != item; i++)
            {
                if (pieces[i].kind == item.kind)
                    order++;
            }

            // 채비에는 로드 쪽 장비부터 달리므로 뒤에서부터 셈
            IReadOnlyList<FishingEquipment> equipments = bench.View.Rig.Equipments;
            for (int i = equipments.Count - 1; i >= 0; i--)
            {
                if (equipments[i] is FishingLineItem equipment && equipment.Attachment != null && equipment.Attachment.Kind == item.kind && order-- == 0)
                    return equipment;
            }
            return null;
        }

        static string GetDistanceText(RigItem item)
        {
            // 더 올라가지 않는 까닭이 보이게
            bool isMax = item.distance >= RigSetup.GetMaxDistance(item.kind) - 0.001f;
            return isMax ? $"{item.distance:0.00}m (최대)" : $"{item.distance:0.00}m";
        }

        // 카테고리 ------------------------------------------------------------

        static bool IsHandleSide(TackleCategory category)
        {
            return category is TackleCategory.Rod or TackleCategory.Reel;
        }

        static bool IsDragCategory(TackleCategory category)
        {
            return category is TackleCategory.Bobber or TackleCategory.Sinker or TackleCategory.Etc;
        }

        static TackleCategory GetCategory(RigItemKind kind)
        {
            return kind switch
            {
                RigItemKind.Bobber => TackleCategory.Bobber,
                RigItemKind.Sinker => TackleCategory.Sinker,
                RigItemKind.Hook => TackleCategory.Hook,
                _ => TackleCategory.Etc,
            };
        }

        static string GetCategoryName(TackleCategory category)
        {
            return category switch
            {
                TackleCategory.Rod => "로드",
                TackleCategory.Reel => "릴",
                TackleCategory.Line => "원줄",
                TackleCategory.Leader => "목줄",
                TackleCategory.Bobber => "찌",
                TackleCategory.Sinker => "봉돌",
                TackleCategory.Hook => "바늘",
                _ => "채비(기타)",
            };
        }
    }
}
