using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 줄에 다는 장비 (봉돌 · 도래 · 바늘 · 찌 · 수중찌 · 찌멈춤): 채비에 달린 상태(RigAttachment)와 바늘에서의 거리를 가짐
    // 프리팹 원점 = 줄에 달리는 자리(채비 데이터 RigItem.distance) = 물리점. 구멍찌만 물리점이 아래 구멍이라 NodeOffset 만큼 다름
    public abstract class FishingLineItem : RigNodeView
    {
        [Tooltip("바늘에서 물리점까지의 거리 (m). 이웃 장비를 넘지 않게 잘림. 바늘은 쓰지 않음")]
        [SerializeField, Range(0f, 10f)] private float distance;

        private RigAttachment attachment;

        // 물리 채비에 달린 상태 (떼어 있으면 null)
        public RigAttachment Attachment => attachment;
        public float Distance { get => distance; internal set => distance = value; }
        // 프리팹 원점에서 물리점까지 줄 방향 거리 (m, 로드 쪽 +). 구멍찌가 아니면 0
        public virtual float NodeOffset => 0f;

        internal void OnAttached(FishingRig rig, RigAttachment attachment)
        {
            this.attachment = attachment;
            OnAttached(rig);
        }

        internal override void OnDetached()
        {
            base.OnDetached();
            attachment = null;
        }
    }

    public abstract class FishingLineItem<TData> : FishingLineItem where TData : RigGearData, new()
    {
        [SerializeField] private TData data = new TData();

        public TData Data => data;
        public override RigGearData GearData => data;

        public override bool SetData(RigGearData value)
        {
            if (value == null || value.GetType() != typeof(TData))
                return false;

            data = (TData)value.Clone();
            MarkChanged();
            return true;
        }
    }
}
