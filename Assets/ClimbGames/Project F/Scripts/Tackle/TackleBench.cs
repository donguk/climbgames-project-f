using System;
using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 채비 씬의 작업대: 장비와 채비 조합(FishingGear + RigSetup)을 고치고 화면(TackleRigView)에 다시 놓음
    // - 원본은 데이터. 되돌리기는 고치기 전 복사본을 쌓아 둠
    // - 시뮬레이션: 설치 화면을 비우고 같은 데이터로 장비를 채비(FishingRig)에 모두 달아 물리를 켬
    public class TackleBench : MonoBehaviour
    {
        // 끌고 있는 장비를 지금 자리에 놓으면 되는 일
        public enum DropResult
        {
            None,       // 달리지 않음 (목록으로 돌아감)
            Attach,
            Replace,
            Move,
            Detach,
        }

        private struct Snapshot
        {
            public FishingGear gear;
            public RigSetup setup;
        }

        private const int MaxUndo = 50;
        private const float SwingAngle = 2.5f;      // 시뮬레이션을 켤 때 로드를 흔드는 각 (deg)
        private const float SwingTime = 1f;
        private const float RodSag = 0.2f;          // 시뮬레이션에서 로드가 휘어 채비가 내려가는 만큼 더 보이는 길이 (m)
        private const float HookMargin = 0.15f;     // 채비 쪽 기본 화면에서 바늘 아래로 남길 높이 (화면 높이 비율, 하단 버튼에 가리지 않게)

        [SerializeField] private TackleRigView view;
        [SerializeField] private TackleCamera viewCamera;
        [Tooltip("단 장비를 줄에서 이만큼(화면 높이 비율) 넘게 끌어내면 떼어짐")]
        [SerializeField, Range(0.02f, 0.5f)] private float detachRatio = 0.12f;
        [Tooltip("장비를 고를 때 봐 주는 거리 (화면 높이 비율)")]
        [SerializeField, Range(0.01f, 0.2f)] private float pickRatio = 0.04f;
        [Tooltip("같은 종류 장비 위로 볼 여유 (m): 이 안에 놓으면 교체")]
        [SerializeField, Range(0f, 0.05f)] private float replaceMargin = 0.006f;
        [Tooltip("시뮬레이션에서 로드 끝과 가장 먼 장비 사이 줄 길이 (m)")]
        [SerializeField, Range(0.1f, 1f)] private float simulationTipLength = 0.3f;

        private readonly List<Snapshot> undos = new List<Snapshot>();
        private FishingGear gear;
        private RigSetup setup;
        private RigItem selected;
        private bool isSimulating;
        private float swingTimer;
        private Quaternion pivotRotation;

        // 끄는 중
        private RigItem dragged;        // 끄는 장비의 종류 · 스펙
        private RigItem dragItem;       // 이미 달린 장비를 옮기는 중이면 그 장비, 목록에서 온 것이면 null
        private RigSetup dragBase;      // 끄는 장비를 뺀 채비 (놓일 자리 계산의 기준). 끄는 중이 아니면 null
        private RigSetup dropSetup;     // 지금 놓으면 되는 채비
        private RigItem dropItem;
        private DropResult dropResult;
        private float dragOffset;       // 처음 잡은 점에서 장비 자리까지 (m): 잡는 순간 장비가 튀지 않게
        private float dragSide;         // 이름표를 잡았으면 처음 잡은 점의 줄 옆 거리 (픽셀, 부호는 쪽): 줄까지 이 사이는 떼기로 보지 않음

        public event Action Changed;    // 장비 · 채비 · 고른 장비 · 시뮬레이션이 바뀜

        public FishingGear Gear => gear;
        public RigSetup Setup => setup;
        public RigItem Selected => selected;
        public TackleRigView View => view;
        public TackleCamera ViewCamera => viewCamera;
        public bool IsSimulating => isSimulating;
        public bool IsDragging => dragBase != null;
        public bool CanUndo => undos.Count > 0 && isSimulating == false;
        // 끄는 중에 지금 자리에 놓일 장비 (놓이지 않으면 null)
        public RigItem DropItem => dropItem;

        void Update()
        {
            if (swingTimer <= 0f)
                return;

            // 켤 때 한 번 까딱: 채비가 흔들려 물리 움직임이 보임
            swingTimer = Mathf.Max(0f, swingTimer - Time.deltaTime);
            float phase = 1f - swingTimer / SwingTime;
            view.RodPivot.localRotation = pivotRotation * Quaternion.Euler(-SwingAngle * Mathf.Sin(phase * Mathf.PI * 2f) * (1f - phase), 0f, 0f);
        }

        // 고칠 장비 · 채비로 시작 (복사해서 고침)
        public void Open(FishingGear startGear, RigSetup startSetup)
        {
            pivotRotation = view.RodPivot.localRotation;
            view.SetCamera(viewCamera.Camera);
            gear = startGear;
            setup = startSetup.Clone();
            if (setup.Find(RigItemKind.Hook) == null)
                setup.Add(RigItemKind.Hook, 0, 0f);
            setup.ResetPlacedOrder();
            view.ForgetPositions();
            undos.Clear();
            Refresh();
        }

        // 눌러서 고르는 장비 (로드 · 릴 · 원줄 · 목줄 · 바늘)
        public void Choose(OwnedGear owned)
        {
            if (isSimulating || IsEquipped(owned))
                return;

            Record();
            int id = owned.specId;
            switch (owned.category)
            {
                case TackleCategory.Rod:
                    gear = new FishingGear(gear.Line.id, gear.Reel.id, id);
                    break;
                case TackleCategory.Reel:
                    gear = new FishingGear(gear.Line.id, id, gear.Rod.id);
                    break;
                case TackleCategory.Line:
                    gear = new FishingGear(id, gear.Reel.id, gear.Rod.id);
                    break;
                case TackleCategory.Leader:
                    setup.SetLeader(id);
                    break;
                case TackleCategory.Hook:
                    setup.Add(RigItemKind.Hook, id, 0f);
                    break;
            }
            Refresh();
        }

        // 눌러서 고르는 장비가 지금 달려 있는지
        public bool IsEquipped(OwnedGear owned)
        {
            return owned.category switch
            {
                TackleCategory.Rod => gear.Rod.id == owned.specId,
                TackleCategory.Reel => gear.Reel.id == owned.specId,
                TackleCategory.Line => gear.Line.id == owned.specId,
                TackleCategory.Leader => setup.useLeader && setup.leaderLineId == owned.specId,
                TackleCategory.Hook => setup.Find(RigItemKind.Hook)?.specId == owned.specId,
                _ => false,
            };
        }

        public void Select(RigItem item)
        {
            if (selected == item)
                return;

            selected = item;
            Changed?.Invoke();
        }

        // 화면 점에 있는 장비 (없으면 null)
        public RigItem Pick(Vector2 screenPoint)
        {
            return isSimulating ? null : view.Pick(screenPoint, Screen.height * pickRatio)?.item;
        }

        // 고른 장비를 줄을 따라 한 단위 옮김. isUp 로드 쪽으로, record 되돌리기에 남김 (누르고 있는 동안은 처음 한 번만)
        public void ShiftSelected(bool isUp, bool record = true)
        {
            if (isSimulating || selected == null)
                return;

            if (record)
                Record();
            float step = RigSetup.GetStep(selected, isUp);
            setup.Shift(selected, selected.distance + (isUp ? step : -step));
            Refresh();
        }

        public void DetachSelected()
        {
            if (isSimulating || selected == null || selected.kind == RigItemKind.Hook)
                return;

            Record();
            setup.Remove(selected);
            selected = null;
            Refresh();
        }

        public void ChangeLeaderLength(float delta, bool record = true)
        {
            if (isSimulating || setup.useLeader == false)
                return;

            if (record)
                Record();
            setup.SetLeaderLength(setup.LeaderLength + delta);
            Refresh();
        }

        public void ClearLeader()
        {
            if (isSimulating || setup.useLeader == false)
                return;

            Record();
            setup.ClearLeader();
            Refresh();
        }

        public void Undo()
        {
            if (CanUndo == false)
                return;

            Snapshot last = undos[undos.Count - 1];
            undos.RemoveAt(undos.Count - 1);
            gear = last.gear;
            setup = last.setup;
            selected = null;
            view.ForgetPositions();
            Refresh();
        }

        // 끌기 ----------------------------------------------------------------

        // 목록의 장비를 끌기 시작
        public bool BeginDrag(OwnedGear owned)
        {
            if (isSimulating || IsDragging)
                return false;

            dragged = new RigItem(owned.kind, 0f, owned.specId);
            dragItem = null;
            dragBase = setup.Clone();
            view.SetDragBase(dragBase.GetPieces());
            dragOffset = 0f;
            dragSide = 0f;
            return true;
        }

        // 달린 장비를 끌기 시작 (바늘은 옮기지 않음). screenPoint 처음 누른 점, isLabel 줄 옆 이름표를 잡음
        public bool BeginDrag(RigItem item, Vector2 screenPoint, bool isLabel = false)
        {
            if (isSimulating || IsDragging || item == null || item.kind == RigItemKind.Hook)
                return false;

            int index = setup.items.IndexOf(item);
            if (index < 0)
                return false;

            selected = item;
            dragged = item;
            dragItem = item;
            dragBase = setup.Clone();
            dragBase.Remove(dragBase.items[index]);
            view.SetDragBase(setup.GetOthers(item));
            dragOffset = view.GetDragStart(item) - view.GetDragPosition(screenPoint, out float side);
            dragSide = isLabel && float.IsFinite(side) ? side : 0f;
            return true;
        }

        // screenPoint 에 놓으면 될 모습을 미리 보임. isInside 3D 영역 안
        public DropResult Drag(Vector2 screenPoint, bool isInside)
        {
            if (IsDragging == false)
                return DropResult.None;

            float position = view.GetDragPosition(screenPoint, out float offset) + dragOffset;
            float outside = Mathf.Max(0f, Mathf.Max(Mathf.Min(0f, dragSide) - offset, offset - Mathf.Max(0f, dragSide)));
            bool isOnLine = isInside && (dragItem == null || outside <= Screen.height * detachRatio);

            RigItem replaced = dragItem == null && isOnLine ? view.FindDragBase(position, dragged.kind, replaceMargin) : null;

            dropItem = null;
            if (isOnLine == false)
            {
                dropResult = dragItem != null ? DropResult.Detach : DropResult.None;
                dropSetup = dragBase;
            }
            else if (replaced != null)
            {
                int index = dragBase.items.IndexOf(replaced);
                dropResult = DropResult.Replace;
                dropSetup = dragBase.Clone();
                dropItem = dropSetup.items[index];
                dropSetup.Replace(dropItem, dragged.specId);
            }
            else
            {
                float distance = view.GetDragDistance(position);
                dropResult = dragItem != null ? DropResult.Move : DropResult.Attach;
                if (dragItem != null)
                {
                    // 도래를 옮길 때 목줄이 빠지지 않게, 뺀 채비가 아니라 원래 채비에서 옮김
                    dropSetup = setup.Clone();
                    dropItem = dropSetup.items[setup.items.IndexOf(dragItem)];
                    dropSetup.Move(dropItem, distance);
                }
                else
                {
                    dropSetup = dragBase.Clone();
                    dropItem = dropSetup.Add(dragged.kind, dragged.specId, distance);
                }
            }

            view.Show(dropSetup);
            return dropResult;
        }

        // 마지막으로 Drag 한 자리에 놓음. isCanceled 원래대로 되돌림
        public DropResult EndDrag(bool isCanceled = false)
        {
            if (IsDragging == false)
                return DropResult.None;

            DropResult result = isCanceled ? DropResult.None : dropResult;
            if (result != DropResult.None && dropSetup != null)
            {
                Record();
                setup = dropSetup;
                selected = dropItem;
            }
            else
            {
                view.RestorePositions();
            }
            dragBase = null;
            dropSetup = null;
            dropItem = null;
            dragged = null;
            dropResult = DropResult.None;
            Refresh();
            return result;
        }

        // 시뮬레이션 ----------------------------------------------------------

        public void ToggleSimulation()
        {
            if (IsDragging)
                EndDrag(true);

            isSimulating = isSimulating == false;
            selected = null;
            view.RodPivot.localRotation = pivotRotation;
            view.Clear();
            if (isSimulating)
            {
                FishingRig rig = view.Rig;
                if (FishingEquipmentFactory.AttachAll(rig, gear, setup, view.RodPivot) == false)
                    Debug.LogWarning("[TackleBench] 달지 못한 장비가 있음 (장비 프리팹 주소 확인)");
                if (rig.Rebuild(GetFarthestDistance() + simulationTipLength) == false)
                    Debug.LogWarning("[TackleBench] 채비 물리를 만들지 못함");
                // 긴 채비는 멀리서 보므로 줄을 흐리게 하지 않음
                if (rig.Line != null)
                    rig.Line.SetFading(false);
                if (rig.Leader != null)
                    rig.Leader.SetFading(false);
                swingTimer = SwingTime;
            }
            else
            {
                swingTimer = 0f;
            }
            Refresh();
        }

        // 카메라 --------------------------------------------------------------

        // 기본 화면으로: 손잡이 쪽 또는 채비 쪽. 시뮬레이션 중 채비 쪽은 실제 길이가 다 들어오게
        public void ShowView(bool isHandle, bool isInstant = false)
        {
            if (isHandle)
            {
                viewCamera.MoveTo(view.ReelPosition, viewCamera.DefaultHeight, isInstant);
                return;
            }

            float length = isSimulating ? GetFarthestDistance() + simulationTipLength + RodSag : view.Length;
            float height = isSimulating ? length * 1.5f : viewCamera.DefaultHeight;
            // 가운데에 두되, 길면 로드 끝 쪽을 화면 밖으로 보내고 바늘이 보이게
            float down = Mathf.Max(length * 0.5f, length - height * (0.5f - HookMargin));
            viewCamera.MoveTo(view.TipPosition + Vector3.down * down, height, isInstant);
        }

        // 가장 먼 장비의 거리 (m). 찌멈춤은 줄 위 표시라 로드 끝을 지나 있어도 됨
        float GetFarthestDistance()
        {
            float farthest = 0f;
            for (int i = 0; i < setup.items.Count; i++)
            {
                if (setup.items[i].kind != RigItemKind.Stopper)
                    farthest = Mathf.Max(farthest, setup.items[i].distance);
            }
            return farthest;
        }

        void Record()
        {
            if (undos.Count == MaxUndo)
                undos.RemoveAt(0);

            // 지금 것을 쌓아 두고 복사본을 고침. 고른 장비는 복사본의 같은 장비로
            int index = setup.items.IndexOf(selected);
            undos.Add(new Snapshot { gear = gear, setup = setup });
            setup = setup.Clone();
            if (index >= 0)
                selected = setup.items[index];
        }

        void Refresh()
        {
            if (isSimulating == false)
            {
                view.SetGear(gear);
                view.Show(setup);
            }

            // 볼 수 있는 범위: 손잡이 끝에서 로드 끝, 바늘 아래까지
            Vector3 handle = view.RodPivot.position;
            Vector3 tip = view.TipPosition;
            var bounds = new Bounds(handle, Vector3.zero);
            bounds.Encapsulate(tip);
            bounds.Encapsulate(tip + Vector3.down * (isSimulating ? GetFarthestDistance() + simulationTipLength : view.Length));
            bounds.Expand(0.4f);
            viewCamera.SetBounds(bounds);
            Changed?.Invoke();
        }
    }
}
