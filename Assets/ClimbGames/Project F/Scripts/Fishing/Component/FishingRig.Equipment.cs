using System;
using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    public enum EquipmentChange
    {
        Attached,   // 달림
        Detached,   // 떨어짐
        Edited,     // 값이 바뀜 (인스펙터, SetData)
    }

    // FishingRig 의 장비: 하나씩 달고 떼고, 인스펙터에서 고친 값을 물리에 넣음
    // - 무엇이 어디에 달렸는지는 RigTackle 이 앎. 여기서는 컴포넌트와 짝지음 (FishingLineItem.Attachment)
    // - 로드와 줄이 모두 있어야 물리가 생김. 하나를 떼면 대기 자세 · 줄 길이 · 릴 모드를 기억했다가 다시 달 때 되살림
    // - 던지는 중, 물고기가 걸린 중, 회수 중에는 달고 뗄 수 없음 (값 고치기는 언제든 됨)
    // - 떼어 낸 오브젝트는 Detach 를 부른 쪽이 없앰
    public partial class FishingRig
    {
        private const float MinDragForce = 0.01f;       // 드랙 노브를 다 풀어도 남는 저항 (N)

        private readonly RigTackle tackle = new RigTackle();
        private readonly List<FishingEquipment> equipments = new List<FishingEquipment>();     // 달린 장비 (단 순서)
        private FishingRod rod;
        private FishingReel reel;
        private FishingLine line;
        private FishingLine leader;
        private float dragForce;                // 드랙 노브 (N)
        private bool isHoldFitNeeded;           // 장비가 바뀜: 피칭 대기의 줄 길이를 한 번 다시 맞춤

        private bool isRunning;                 // Rebuild 를 부른 뒤: 로드 · 줄이 모두 달리는 때 물리를 만듦
        private float resumeLength;             // 물리를 다시 만들 때의 줄 길이 (m)
        private Transform resumeHand;           // 다시 만든 뒤 줄을 잡을 손 (피칭 대기)
        private bool isResumeOverhead;          // 다시 만든 뒤 오버헤드 대기
        private ReelMode resumeReelMode;        // 릴을 다시 달 때의 모드

        // 장비가 달리거나 떨어지거나 값이 바뀐 뒤 (장비마다 한 번)
        public event Action<FishingEquipment, EquipmentChange> EquipmentChanged;

        public FishingRod Rod => rod;
        public FishingReel Reel => reel;
        public FishingLine Line => line;
        public FishingLine Leader => leader;
        public IReadOnlyList<FishingEquipment> Equipments => equipments;
        public bool CanChangeEquipment => isCasting == false && HasFish == false && IsReelingIn == false;
        // 가장 먼 장비의 바늘에서의 거리 (m)
        public float FarthestDistance => tackle.FarthestDistance;
        // 던질 수 있는 채비인지: 로드 · 줄 · 릴 · 바늘이 모두 있음
        public bool CanCast => IsBuilt && tackle.HasReel && tackle.Hook != null;

        // 게임 판정이 읽는 값 (장비가 없을 때의 처리를 여기 모음)
        // 줄 강도 (N, 줄이 없으면 0)
        public float BreakForce => tackle.HasLine ? tackle.Line.BreakForce : 0f;
        public float BreakKg => tackle.HasLine ? tackle.Line.BreakKg : 0f;
        // 줄 강도를 넘은 채 버티는 시간 (초)
        public float BreakTime => tackle.HasLine ? tackle.Line.BreakTime : 0f;
        // 드랙 노브 (N). 릴이 없으면 줄이 잠겨 풀리지 않으므로 줄 강도
        public float DragForce => tackle.HasReel ? dragForce : BreakForce;
        // 드랙 노브 상한과 기본값 (kg, 릴이 없으면 0)
        public float MaxDragKg => tackle.HasReel ? tackle.Reel.MaxDragKg : 0f;
        public float DefaultDragKg => tackle.HasReel ? tackle.Reel.GetDefaultDragKg(tackle.Line) : 0f;

        private FishingRodBender Bender => rod.Bender;

        // 로드를 닮 (손에 붙인 뒤에 부름). 이미 로드가 있으면 false
        public bool Attach(FishingRod equipment)
        {
            if (CanAttach(equipment) == false || rod != null || equipment.Bender == null)
                return false;

            rod = equipment;
            ApplyRod();
            FinishAttach(equipment);
            return true;
        }

        public bool Attach(FishingReel equipment)
        {
            if (CanAttach(equipment) == false || reel != null)
                return false;

            reel = equipment;
            tackle.SetReel(equipment.Data);
            ApplyDrag();
            if (IsBuilt && IsHeld == false && isOverhead == false)
                ReelModel.Mode = resumeReelMode;
            FinishAttach(equipment);
            return true;
        }

        // 줄을 닮. asLeader: 목줄 (가장 아래 도래 밑 구간)
        public bool Attach(FishingLine equipment, bool asLeader = false)
        {
            if (CanAttach(equipment) == false || (asLeader ? leader : line) != null)
                return false;

            equipment.IsLeader = asLeader;
            if (asLeader)
            {
                leader = equipment;
                tackle.SetLeader(equipment.Data);
            }
            else
            {
                line = equipment;
                tackle.SetLine(equipment.Data);
            }
            FinishAttach(equipment);
            return true;
        }

        // 봉돌 · 도래 · 바늘 · 수중찌를 바늘에서 distance(m) 자리에 닮 (바늘은 무시). 바늘은 하나만
        // 미끄러지는 장비(수중찌, 구멍 연결구)의 distance 는 처음 놓는 자리. 그 뒤 자리는 물리가 정함
        public bool Attach(FishingItem equipment, float distance)
        {
            return AttachItem(equipment, distance);
        }

        public bool Attach(FishingConnector equipment, float distance)
        {
            return AttachItem(equipment, distance);
        }

        // 찌멈춤을 바늘에서 distance(m) 줄 위에 닮 (노드 없음): 미끄러지는 찌가 바늘에서 이보다 멀어지지 못함 (반유동 수심)
        public bool Attach(FishingStopper equipment, float distance)
        {
            return AttachItem(equipment, distance);
        }

        // 찌를 연결구에 매닮. 연결구가 이 채비에 없거나 이미 찌가 있으면 false
        public bool Attach(FishingBobber equipment, FishingConnector connector)
        {
            if (CanAttach(equipment) == false || connector == null || connector.Rig != this)
                return false;

            equipment.ReadModelShape();
            RigAttachment attachment = tackle.AttachBobber(equipment.Data, connector.Attachment);
            if (attachment == null)
                return false;

            equipment.SetConnector(connector);
            FinishAttach(equipment, attachment);
            return true;
        }

        // 장비를 뗌. 연결구를 떼면 찌도 함께 떨어짐. 달린 장비가 아니거나 지금 바꿀 수 없으면 false
        public bool Detach(FishingEquipment equipment)
        {
            if (equipment == null || equipment.Rig != this || CanChangeEquipment == false)
                return false;

            return Remove(equipment);
        }

        // 장비에 매달린 장비: 연결구에 매단 찌 (없으면 null)
        public FishingLineItem FindChild(FishingEquipment equipment)
        {
            RigAttachment child = equipment is FishingLineItem parent ? parent.Attachment?.Child : null;
            for (int i = 0; i < equipments.Count && child != null; i++)
            {
                if (equipments[i] is FishingLineItem item && item.Attachment == child)
                    return item;
            }
            return null;
        }

        // 떼지 않고 없앤 장비: 하던 동작을 끝내고 뗌. 연결구를 없애면 매달린 찌도 없앰 (떼어 낸 찌를 맡을 쪽이 없음)
        internal void OnEquipmentDestroyed(FishingEquipment equipment)
        {
            if (IsBuilt)
            {
                EndCast();
                DetachFish();
                reelInTimer = 0f;
            }

            FishingLineItem child = FindChild(equipment);
            Remove(equipment);
            if (child != null)
                Destroy(child.gameObject);
        }

        bool CanAttach(FishingEquipment equipment)
        {
            return equipment != null && equipment.IsAttached == false && CanChangeEquipment;
        }

        bool AttachItem<TData>(FishingLineItem<TData> equipment, float distance) where TData : RigItemData, new()
        {
            if (CanAttach(equipment) == false)
                return false;

            SyncGather();
            RigAttachment attachment = tackle.Attach(equipment.Data, distance);
            if (attachment == null)
                return false;

            FinishAttach(equipment, attachment);
            return true;
        }

        void FinishAttach(FishingLineItem item, RigAttachment attachment)
        {
            item.OnAttached(this, attachment);
            item.Snap();
            SetItemActive(item, IsBuilt);
            AddEquipment(item);
        }

        void FinishAttach(FishingEquipment equipment)
        {
            equipment.OnAttached(this);
            AddEquipment(equipment);
        }

        void AddEquipment(FishingEquipment equipment)
        {
            equipments.Add(equipment);
            if (IsBuilt)
                OnTopologyChanged();
            else if (isRunning && tackle.HasFrame)
                Resume();
            OnEquipmentChanged(equipment, EquipmentChange.Attached);
        }

        // 물리에서 빼지 못하면 아무것도 바꾸지 않고 false
        bool Remove(FishingEquipment equipment)
        {
            FishingLineItem child = FindChild(equipment);
            if (equipment == rod)
            {
                Suspend();
                tackle.RemoveRod();
                rod = null;
            }
            else if (equipment == line)
            {
                Suspend();
                tackle.RemoveLine();
                line = null;
            }
            else if (equipment == leader)
            {
                tackle.SetLeader(null);
                leader = null;
            }
            else if (equipment == reel)
            {
                if (IsBuilt)
                    resumeReelMode = ReelModel.Mode;
                tackle.RemoveReel();
                reel = null;
            }
            else if (equipment is FishingLineItem item && tackle.Detach(item.Attachment) == false)
            {
                return false;
            }

            Release(equipment);
            if (child != null)
                Release(child);
            if (IsBuilt)
                OnTopologyChanged();

            OnEquipmentChanged(equipment, EquipmentChange.Detached);
            if (child != null)
                OnEquipmentChanged(child, EquipmentChange.Detached);
            return true;
        }

        void Release(FishingEquipment equipment)
        {
            equipments.Remove(equipment);
            equipment.OnDetached();
        }

        // 값이 바뀐 장비를 물리에 넣음 (스텝 전, 다시 만들기 전)
        void ApplyChanges()
        {
            for (int i = 0; i < equipments.Count; i++)
            {
                FishingEquipment equipment = equipments[i];
                if (equipment.IsChanged == false)
                    continue;

                equipment.ClearChanged();
                ApplyData(equipment);
                OnEquipmentChanged(equipment, EquipmentChange.Edited);
            }
        }

        void ApplyData(FishingEquipment equipment)
        {
            if (equipment == rod)
            {
                ApplyRod();
            }
            else if (equipment == reel)
            {
                tackle.SetReel(reel.Data);
                ApplyDrag();
            }
            else if (equipment == line)
            {
                tackle.SetLine(line.Data);
            }
            else if (equipment == leader)
            {
                tackle.SetLeader(leader.Data);
            }
            else if (equipment is FishingLineItem item)
            {
                // 거리는 고쳤을 때만 넣음 (달 때 상한보다 멀리 단 장비가 다른 값을 고칠 때 당겨지지 않게)
                // 매달린 장비(찌)의 거리는 보기만 하므로 넣지 않음
                RigAttachment attachment = item.Attachment;
                tackle.SetData(attachment, item.GearData);
                if (attachment.Parent == null && Mathf.Abs(item.Distance - attachment.Distance) > 1e-5f)
                    tackle.SetDistance(attachment, LimitDistance(attachment, item.Distance));
            }
        }

        void ApplyRod()
        {
            if (Bender.SetRod(rod.Data) == false)
                Debug.LogWarning("[FishingRig] 로드 값으로 휨 표를 만들지 못함: 적정 채비 무게는 로드 파워보다 가벼워야 함");
            tackle.SetRod(Bender.GetRodSettings());
        }

        // 드랙 노브를 릴에 넣음: 릴 최대 드랙까지
        void ApplyDrag()
        {
            dragForce = Mathf.Min(dragForce, tackle.HasReel ? MaxDragKg * FishingPhysics.KgToNewton : dragForce);
            if (reel != null)
                reel.ShowDrag(dragForce / FishingPhysics.KgToNewton);
            if (IsBuilt)
                ReelModel.SetDrag(Mathf.Max(MinDragForce, dragForce));
        }

        void OnEquipmentChanged(FishingEquipment equipment, EquipmentChange change)
        {
            isHoldFitNeeded = true;
            SyncDistances();
            EquipmentChanged?.Invoke(equipment, change);
        }

        // 목표 거리(RigTackle 이 이웃 사이로 자른 값)를 인스펙터에 보임. 아직 적용하지 않은 장비는 고친 값을 둠
        void SyncDistances()
        {
            for (int i = 0; i < equipments.Count; i++)
            {
                if (equipments[i] is FishingLineItem item && item.IsChanged == false)
                    item.Distance = item.Attachment.Distance;
            }
        }

        // 로드나 줄을 떼기 전: 지금 자세와 줄 길이를 기억하고 물리를 없앰
        void Suspend()
        {
            if (IsBuilt == false)
                return;

            resumeLength = LineLength;
            resumeHand = handTarget;
            isResumeOverhead = isOverhead;
            if (tackle.HasReel)
                resumeReelMode = ReelModel.Mode;
            ClearSimulation();
        }

        // 로드와 줄이 다시 모두 달림: 기억한 줄 길이 · 자세 · 릴 모드로 다시 만듦
        void Resume()
        {
            if (BuildSimulation(resumeLength) == false)
            {
                Debug.LogWarning("[FishingRig] 로드 · 줄을 다시 달았지만 채비 물리를 만들지 못함");
                return;
            }

            if (resumeHand != null)
                HoldByHand(resumeHand);
            else if (isResumeOverhead)
                ReleaseHand();
            else if (tackle.HasReel)
                ReelModel.Mode = resumeReelMode;
        }
    }
}
