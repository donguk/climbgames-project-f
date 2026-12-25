using System.Collections.Generic;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 채비 설치 화면의 자리 계산: 바늘에서의 실제 거리(m) ↔ 줄여 그린 줄 위 자리(m, 바늘 = 0, 로드 쪽 +)
    // - 자리는 실제 거리에 비례 (줄 옆 눈금과 같음)
    // - 줄 길이(Length)는 늘 같고, 로드 끝에서 TopGap 아래가 최대 설치 거리. 자리는 실제 거리만으로 정함 (다른 장비를 달고 떼도 그대로)
    // - 최대 설치 거리를 넘는 거리(찌멈춤의 깊은 수심)는 맨 위 자리에 둠. 끌 때는 맨 위보다 더 끈 만큼(OverRange 까지)이 그 위의 거리
    // - 겹칠 만큼 가까우면 나중에 놓은 장비(order)가 먼저 놓은 장비 앞에서 멈춤: 끄는 장비가 다가와도 다른 장비는 그대로
    // - 지난번에 비켜 그린 장비는 튀지 않고, 막던 장비가 멀어지는 만큼만 제자리로 따라감 (lastPosition). 다시 밀려나지는 않음
    // - 두 장비 사이에 들어갈 틈이 없을 때만 위쪽 장비가 밀림
    public class TackleLayout
    {
        public const float Length = 0.5f;           // 바늘에서 로드 끝까지 화면 줄 길이 (m)
        public const float MinGap = 0.005f;         // 두 장비 사이 화면 줄의 최소 길이 (m)
        public const float TopGap = 0.04f;          // 최대 설치 거리 자리와 로드 끝 사이 (m)
        public const float OverRange = 0.1f;        // 맨 위 자리에서 이만큼(m) 더 끌면 거리 상한
        private const float TipMargin = 0.005f;     // 장비가 밀려 올라가도 로드 끝에서 남기는 길이 (m)

        private struct Item
        {
            public float distance;
            public float below;         // 자리에서 바늘 쪽 · 로드 쪽 모델 끝까지 (m)
            public float above;
            public int order;           // 놓은 순서 (클수록 나중)
            public float lastPosition;  // 지난번에 그린 자리 (m, 없으면 NaN)
            public float wanted;        // 이번에 놓고 싶은 자리 (m)
            public float position;
            public bool isPlaced;       // 자리를 정하는 중에 이미 놓였는지
        }

        private readonly List<Item> items = new List<Item>();
        private readonly List<int> sequence = new List<int>();      // 놓는 순서대로 장비 번호
        private readonly float maxDistance;     // 맨 위 자리의 거리 (m)
        private readonly float limitDistance;   // 거리 상한 (m)
        private bool isArranged;

        public int Count => items.Count;
        // 최대 설치 거리의 자리 (m)
        public static float TopPosition => Length - TopGap;

        public TackleLayout(float maxDistance, float limitDistance)
        {
            this.maxDistance = MathUtility.PositiveOr(maxDistance, 1f);
            this.limitDistance = Mathf.Max(this.maxDistance, MathUtility.OrDefault(limitDistance, this.maxDistance));
        }

        public void Clear()
        {
            items.Clear();
            isArranged = false;
        }

        // 바늘부터 로드 쪽 순서로 넣음. 앞 장비보다 가까운 거리는 앞 장비 거리로 봄. order 놓은 순서 (클수록 나중에 놓아 다른 장비를 피함)
        // lastPosition 지난번에 그린 자리 (m, 처음이면 NaN). 가장 나중에 놓은 장비는 쓰지 않음
        public void Add(float distance, float below, float above, int order = 0, float lastPosition = float.NaN)
        {
            float last = Count > 0 ? items[Count - 1].distance : 0f;
            items.Add(new Item
            {
                distance = MathUtility.ClampFinite(distance, last, limitDistance, last),
                below = MathUtility.ClampFinite(below, 0f, Length, 0f),
                above = MathUtility.ClampFinite(above, 0f, Length, 0f),
                order = order,
                lastPosition = lastPosition,
            });
            isArranged = false;
        }

        // index 장비가 놓이는 자리 (m)
        public float GetPosition(int index)
        {
            Arrange();
            return items[index].position;
        }

        // 실제 거리 (m) → 줄 위 자리 (m). 최대 설치 거리를 넘으면 맨 위 자리
        public float ToPosition(float distance)
        {
            return TopPosition * MathUtility.ClampFinite(distance, 0f, maxDistance, 0f) / maxDistance;
        }

        // 실제 거리 (m) → 끄는 자리 (m). 최대 설치 거리를 넘는 만큼 맨 위보다 위
        public float ToDragPosition(float distance)
        {
            distance = MathUtility.ClampFinite(distance, 0f, limitDistance, 0f);
            if (distance <= maxDistance)
                return ToPosition(distance);
            return TopPosition + OverRange * (distance - maxDistance) / (limitDistance - maxDistance);
        }

        // 끄는 자리 (m) → 실제 거리 (m)
        public float ToDistance(float position)
        {
            if (float.IsNaN(position) || position <= 0f)
                return 0f;
            if (position > TopPosition)
                return Mathf.Lerp(maxDistance, limitDistance, (position - TopPosition) / OverRange);
            return maxDistance * position / TopPosition;
        }

        // 먼저 놓은 장비부터 하나씩 끼워 넣음. 순서가 같으면 바늘 쪽부터
        void Arrange()
        {
            if (isArranged)
                return;

            isArranged = true;
            sequence.Clear();
            for (int i = 0; i < Count; i++)
            {
                Item item = items[i];
                item.isPlaced = false;
                items[i] = item;

                int slot = sequence.Count;
                while (slot > 0 && IsPlacedBefore(i, sequence[slot - 1]))
                    slot--;
                sequence.Insert(slot, i);
            }

            SetWanted();
            for (int i = 0; i < sequence.Count; i++)
                Insert(sequence[i]);
        }

        // 놓고 싶은 자리: 가장 나중에 놓은 장비(옮기는 장비)와 처음 그리는 장비는 실제 거리의 자리
        // 나머지는 지난번에 그린 자리에서 실제 거리의 자리 쪽으로만, 이웃에 닿을 때까지 감
        void SetWanted()
        {
            for (int i = 0; i < Count; i++)
            {
                Item item = items[i];
                bool isFree = i == 0 || i == sequence[Count - 1] || float.IsFinite(item.lastPosition) == false;
                item.wanted = isFree ? ToPosition(item.distance) : item.lastPosition;
                items[i] = item;
            }

            // 로드 쪽으로 돌아갈 장비는 위에서부터, 바늘 쪽으로 돌아갈 장비는 아래에서부터 (이웃이 비켜 준 만큼 이어서 감)
            for (int i = Count - 1; i > 0; i--)
            {
                Item item = items[i];
                float limit = (i < Count - 1 ? items[i + 1].wanted - items[i + 1].below - MinGap : Length - TipMargin) - item.above;
                item.wanted = Mathf.Max(item.wanted, Mathf.Min(ToPosition(item.distance), limit));
                items[i] = item;
            }
            for (int i = 1; i < Count; i++)
            {
                Item item = items[i];
                float limit = items[i - 1].wanted + items[i - 1].above + MinGap + item.below;
                item.wanted = Mathf.Min(item.wanted, Mathf.Max(ToPosition(item.distance), limit));
                items[i] = item;
            }
        }

        // a 를 b 보다 먼저 놓는지 (a 가 b 보다 로드 쪽). 맨 아래 장비(바늘)는 늘 처음
        bool IsPlacedBefore(int a, int b)
        {
            if (b == 0)
                return false;
            return items[a].order < items[b].order;
        }

        // 놓인 장비 사이에 index 장비를 넣음: 위아래 장비에 닿으면 그 앞에서 멈춤
        // 들어갈 틈이 없을 때만 다른 장비를 옮기고, 옮기는 만큼은 이 장비의 거리와 상관없음 (같은 두 장비 사이에서는 그대로)
        void Insert(int index)
        {
            Item item = items[index];
            int lower = FindPlaced(index, -1);
            int upper = FindPlaced(index, 1);
            float low = lower >= 0 ? items[lower].position + items[lower].above + MinGap + item.below : 0f;
            float high = (upper >= 0 ? items[upper].position - items[upper].below - MinGap : Length - TipMargin) - item.above;
            if (index == 0)
                low = 0f;
            SetPosition(index, Mathf.Max(low, Mathf.Min(high, item.wanted)));
            if (low <= high)
                return;

            // 위로: 모자란 만큼만 밂
            for (int below = index, i = upper; i >= 0; below = i, i = FindPlaced(i, 1))
                SetPosition(i, Mathf.Max(items[i].position, items[below].position + items[below].above + MinGap + items[i].below));

            // 아래로: 로드 끝을 넘은 만큼 내림
            float edge = Length - TipMargin;
            for (int i = FindPlaced(Count, -1); i > 0; i = FindPlaced(i, -1))
            {
                SetPosition(i, Mathf.Min(items[i].position, edge - items[i].above));
                edge = items[i].position - items[i].below - MinGap;
            }
        }

        // index 에서 direction 쪽으로 처음 만나는, 이미 놓인 장비 (없으면 −1)
        int FindPlaced(int index, int direction)
        {
            for (int i = index + direction; i >= 0 && i < Count; i += direction)
            {
                if (items[i].isPlaced)
                    return i;
            }
            return -1;
        }

        void SetPosition(int index, float position)
        {
            Item item = items[index];
            item.position = Mathf.Max(0f, position);
            item.isPlaced = true;
            items[index] = item;
        }
    }
}
