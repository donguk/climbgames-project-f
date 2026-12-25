using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 채비 조합 고치기 (채비 씬): 달기 · 떼기 · 옮기기 · 바꾸기 · 목줄
    // - 찌와 연결구는 한 짝으로 다룸: 찌를 달면 맞는 연결구가 같은 거리에 달리고, 떼면 함께 떨어짐
    // - 고른 장비만 옮기고 다른 장비의 거리는 바꾸지 않음. 놓을 자리에 다른 장비가 있으면 다음 빈자리로 넘어감 (FindFree)
    // - 줄을 타는 장비(구멍찌 · 찌홀더 · 수중찌)도 놓은 거리 그대로. 아래 장비까지 내려가는 것은 물리가 함. 게임은 다 내려간 자리에서 시작 (CreateSettled)
    public partial class RigSetup
    {
        public const float MaxItemDistance = 4f;        // 최대 설치 거리 (m): 줄에 다는 장비의 바늘에서의 거리 상한
        public const float MaxStopperDistance = 10f;    // 찌멈춤 거리(수심) 상한 (m)
        private const float DistanceStep = 0.01f;       // 거리를 맞추는 단위 (m)
        private const float DeepStep = 0.1f;            // 최대 설치 거리를 넘는 찌멈춤의 단위 (m)
        public const float MinLeaderLength = 0.1f;      // 목줄 길이 하한 (m)
        private const float DefaultLeaderLength = 0.5f; // 도래가 없을 때 목줄 길이 (m)
        private const float MinItemDistance = 0.05f;    // 바늘에서의 거리 하한 (m): 이보다 가까우면 피칭에서 손이 바늘 위 줄을 잡지 못함
        private const float MinSpacing = 0.02f;         // 이웃 장비 사이 최소 거리 (m)
        private const float SlideSpacing = 0.05f;       // 줄을 타는 장비와 이웃 장비 사이 최소 거리 (m)

        // 목줄 길이 (m): 가장 아래 도래의 거리. 도래가 없으면 0
        public float LeaderLength => FindLowestSwivel()?.distance ?? 0f;

        public RigSetup Clone()
        {
            var clone = new RigSetup { useLeader = useLeader, leaderLineId = leaderLineId };
            for (int i = 0; i < items.Count; i++)
                clone.items.Add(new RigItem(items[i].kind, items[i].distance, items[i].specId) { placedOrder = items[i].placedOrder });
            return clone;
        }

        // 줄을 타는 장비가 아래 장비(찌멈춤 포함, 없으면 바늘) 바로 위까지 내려간 복사본: 게임에서 채비를 만들 때 처음 자리
        public RigSetup CreateSettled()
        {
            RigSetup settled = Clone();
            List<RigItem> pieces = settled.GetPieces();
            float below = 0f;
            for (int i = 0; i < pieces.Count; i++)
            {
                if (IsSliding(pieces[i]))
                    pieces[i].distance = Mathf.Min(pieces[i].distance, below + SlideSpacing);
                below = pieces[i].distance;
            }
            settled.SetPieces(pieces);
            return settled;
        }

        // 연결구를 뺀 장비 (연결구는 찌에 딸림). 바늘부터 로드 쪽 순서
        public List<RigItem> GetPieces()
        {
            var pieces = new List<RigItem>();
            for (int i = items.Count - 1; i >= 0; i--)
            {
                if (items[i] == null || items[i].kind == RigItemKind.Connector)
                    continue;

                // 같은 거리면 목록 순서를 지킴 (목록은 로드 쪽부터)
                int index = pieces.Count;
                while (index > 0 && pieces[index - 1].distance > items[i].distance)
                    index--;
                pieces.Insert(index, items[i]);
            }
            return pieces;
        }

        // 줄을 타고 미끄러지는 장비 (자리는 물리가 정함)
        public static bool IsSliding(RigItem item)
        {
            if (item.kind == RigItemKind.Bobber)
                return new FishingConnectorSpec(new FishingBobberSpec(item.specId).connectorId).data.isSliding;
            return item.kind == RigItemKind.UnderwaterFloat;
        }

        // 바늘에서의 거리 상한 (m)
        public static float GetMaxDistance(RigItemKind kind)
        {
            return kind == RigItemKind.Stopper ? MaxStopperDistance : MaxItemDistance;
        }

        // 한 번에 바꾸는 거리 (m). isUp 로드 쪽으로
        public static float GetStep(RigItem item, bool isUp)
        {
            float distance = item.distance + (isUp ? 1f : -1f) * DistanceStep * 0.5f;
            return item.kind == RigItemKind.Stopper && distance > MaxItemDistance ? DeepStep : DistanceStep;
        }

        // item 을 뺀 장비. 바늘부터 로드 쪽 순서
        public List<RigItem> GetOthers(RigItem item)
        {
            List<RigItem> pieces = GetPieces();
            pieces.Remove(item);
            return pieces;
        }

        public RigItem Find(RigItemKind kind)
        {
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].kind == kind)
                    return items[i];
            }
            return null;
        }

        // 장비를 distance(m) 에서 가장 가까운 빈자리에 닮. 바늘은 하나뿐이라 있으면 바꿈
        public RigItem Add(RigItemKind kind, int specId, float distance)
        {
            if (kind == RigItemKind.Hook)
            {
                RigItem hook = Find(RigItemKind.Hook);
                if (hook != null)
                {
                    hook.specId = specId;
                    return hook;
                }
            }

            var item = new RigItem(kind, 0f, specId);
            MarkPlaced(item);
            List<RigItem> pieces = GetPieces();
            if (kind != RigItemKind.Hook && TryFindFree(pieces, item, distance, 0, out item.distance) == false)
                item.distance = ClampDistance(kind, distance);
            pieces.Add(item);
            SetPieces(pieces);
            return item;
        }

        // 장비를 뗌 (바늘은 떼지 않음). 목줄이 묶인 가장 아래 도래를 떼면 목줄도 빠짐
        public bool Remove(RigItem item)
        {
            if (item == null || item.kind == RigItemKind.Hook)
                return false;

            if (item == FindLowestSwivel())
                useLeader = false;
            List<RigItem> pieces = GetPieces();
            if (pieces.Remove(item) == false)
                return false;

            SetPieces(pieces);
            return true;
        }

        // distance(m) 에서 가장 가까운 빈자리로 옮김 (끌기). 빈자리가 없으면 그대로
        public void Move(RigItem item, float distance)
        {
            MarkPlaced(item);
            Place(item, distance, 0);
        }

        // distance(m) 로 옮김 (− / + 버튼). 다른 장비가 있으면 옮기는 쪽의 다음 빈자리로 넘어가고, 더 갈 자리가 없으면 그대로
        public void Shift(RigItem item, float distance)
        {
            if (item == null || distance == item.distance)
                return;

            MarkPlaced(item);
            Place(item, distance, distance > item.distance ? 1 : -1);
        }

        // 같은 종류의 다른 장비로 바꿈 (자리는 그대로, 이웃과 너무 가까워지면 가장 가까운 빈자리)
        public void Replace(RigItem item, int specId)
        {
            if (items.Contains(item) == false)
                return;

            item.specId = specId;
            if (item.kind == RigItemKind.Hook)
                return;

            Place(item, item.distance, 0);
            SetPieces(GetPieces());     // 찌마다 맞는 연결구로
        }

        // 목줄의 줄을 정함. 도래가 없으면 기본 도래를 함께 닮
        public void SetLeader(int lineId)
        {
            leaderLineId = lineId;
            useLeader = true;
            if (FindLowestSwivel() == null)
                Add(RigItemKind.Swivel, 0, DefaultLeaderLength);
        }

        // 목줄을 뗌 (도래는 남아 아래도 원줄)
        public void ClearLeader()
        {
            useLeader = false;
        }

        // 목줄 길이 (m): 가장 아래 도래를 옮김
        public void SetLeaderLength(float length)
        {
            RigItem swivel = FindLowestSwivel();
            if (swivel != null)
                Shift(swivel, Mathf.Max(MinLeaderLength, length));
        }

        RigItem FindLowestSwivel()
        {
            RigItem lowest = null;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].kind == RigItemKind.Swivel && (lowest == null || items[i].distance <= lowest.distance))
                    lowest = items[i];
            }
            return lowest;
        }

        // 놓은 순서를 장비마다 다르게 매김 (채비 씬을 열 때): 바늘 쪽부터, 봉돌 · 찌멈춤은 다른 장비를 피하게 나중에
        public void ResetPlacedOrder()
        {
            List<RigItem> pieces = GetPieces();
            int order = 0;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < pieces.Count; i++)
                {
                    bool isLate = pieces[i].kind is RigItemKind.Sinker or RigItemKind.Stopper;
                    if (isLate == (pass == 1))
                        pieces[i].placedOrder = order++;
                }
            }
        }

        // 가장 나중에 놓은 장비로 함 (설치 화면에서 다른 장비가 이 장비 때문에 밀리지 않음)
        void MarkPlaced(RigItem item)
        {
            int last = 0;
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i] != item)
                    last = Mathf.Max(last, items[i].placedOrder);
            }
            if (item != null)
                item.placedOrder = Mathf.Max(item.placedOrder, last + 1);
        }

        // item 을 빈자리로 옮김. direction 다른 장비가 있을 때 찾을 쪽 (1 로드 쪽, −1 바늘 쪽, 0 가까운 쪽)
        void Place(RigItem item, float distance, int direction)
        {
            if (item == null || item.kind == RigItemKind.Hook || items.Contains(item) == false)
                return;
            if (TryFindFree(GetOthers(item), item, distance, direction, out float free) == false || (free - item.distance) * direction < 0f)
                return;

            List<RigItem> pieces = GetPieces();
            item.distance = free;
            SetPieces(pieces);
        }

        // distance(m) 에서 direction 쪽으로 처음 만나는, 다른 장비와 최소 간격이 나는 자리. 범위 안에 없으면 false
        static bool TryFindFree(List<RigItem> others, RigItem item, float distance, int direction, out float free)
        {
            free = ClampDistance(item.kind, distance);
            if (direction == 0)
            {
                bool hasUpper = TryFindFree(others, item, distance, 1, out float upper);
                bool hasLower = TryFindFree(others, item, distance, -1, out float lower);
                bool isUpper = hasUpper && (hasLower == false || upper - free <= free - lower);
                free = isUpper ? upper : lower;
                return hasUpper || hasLower;
            }

            // 한쪽으로만 가므로 장비마다 한 번씩만 막음
            float tolerance = DistanceStep * 0.1f;
            bool isSliding = IsSliding(item);
            for (int pass = 0; pass <= others.Count; pass++)
            {
                RigItem blocking = null;
                float spacing = 0f;
                for (int i = 0; i < others.Count && blocking == null; i++)
                {
                    if (others[i].kind == RigItemKind.Hook)
                        continue;

                    spacing = isSliding || IsSliding(others[i]) ? SlideSpacing : MinSpacing;
                    if (Mathf.Abs(free - others[i].distance) < spacing - tolerance)
                        blocking = others[i];
                }
                if (blocking == null)
                    return true;

                free = Mathf.Round((blocking.distance + spacing * direction) * 100f) * 0.01f;
                if (free < MinItemDistance - tolerance || free > GetMaxDistance(item.kind) + tolerance)
                    return false;
            }
            return false;
        }

        // 범위 안으로 자르고 단위(1cm, 최대 설치 거리를 넘으면 10cm)에 맞춤
        static float ClampDistance(RigItemKind kind, float distance)
        {
            distance = MathUtility.ClampFinite(distance, MinItemDistance, GetMaxDistance(kind), MinItemDistance);
            return distance > MaxItemDistance ? Mathf.Round(distance * 10f) * 0.1f : Mathf.Round(distance * 100f) * 0.01f;
        }

        // 거리 순으로 세우고, 찌마다 연결구를 붙여 목록(로드 쪽부터)을 다시 만듦. 거리는 바꾸지 않음
        void SetPieces(List<RigItem> pieces)
        {
            for (int i = 1; i < pieces.Count; i++)
            {
                RigItem piece = pieces[i];
                int index = i;
                for (; index > 0 && (piece.kind == RigItemKind.Hook || pieces[index - 1].distance > piece.distance); index--)
                    pieces[index] = pieces[index - 1];
                pieces[index] = piece;
            }

            items.Clear();
            for (int i = pieces.Count - 1; i >= 0; i--)
            {
                RigItem piece = pieces[i];
                if (piece.kind == RigItemKind.Bobber)
                    items.Add(new RigItem(RigItemKind.Connector, piece.distance, new FishingBobberSpec(piece.specId).connectorId));
                items.Add(piece);
            }
        }
    }
}
