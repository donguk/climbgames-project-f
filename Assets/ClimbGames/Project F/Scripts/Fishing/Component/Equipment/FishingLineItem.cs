using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 줄에 다는 장비 (봉돌 · 도래 · 바늘 · 연결구 · 찌): 채비에 달린 상태(RigAttachment)와 바늘에서의 거리를 가짐
    // 거리는 물리점(줄이 걸리는 점)까지. 채비 데이터(RigItem.distance)는 모델 가운데까지라 FishingEquipmentFactory 가 바꿔 넣음 (GetLineExtent)
    public abstract class FishingLineItem : RigNodeView
    {
        [Tooltip("바늘에서 물리점까지의 거리 (m). 이웃 장비를 넘지 않게 잘림. 바늘은 쓰지 않고, 찌는 연결구의 거리를 보이기만 함")]
        [SerializeField, Range(0f, 10f)] private float distance;

        private RigAttachment attachment;

        // 물리 채비에 달린 상태 (떼어 있으면 null)
        public RigAttachment Attachment => attachment;
        public float Distance { get => distance; internal set => distance = value; }
        // 모델 로컬에서 물리 노드에 놓이는 점
        protected virtual Vector3 NodePoint => Vector3.zero;

        // 모델이 줄 방향(+Y, 로드 쪽)으로 차지하는 범위 (m, 물리점에서). 모델이 없으면 false
        // 움직이는 부분(찌홀더의 스냅)이 기본 자세일 때 = 막 만들었을 때 잼
        public bool GetLineExtent(out float bottom, out float top)
        {
            bottom = float.PositiveInfinity;
            top = float.NegativeInfinity;
            Vector3 node = transform.TransformPoint(NodePoint);
            Vector3 up = transform.up;
            foreach (Renderer renderer in GetComponentsInChildren<Renderer>(true))
            {
                Bounds bounds = renderer.localBounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f);
                    float height = Vector3.Dot(renderer.transform.TransformPoint(bounds.center + Vector3.Scale(bounds.extents, corner)) - node, up);
                    bottom = Mathf.Min(bottom, height);
                    top = Mathf.Max(top, height);
                }
            }

            if (float.IsFinite(bottom) && float.IsFinite(top))
                return true;

            bottom = 0f;
            top = 0f;
            return false;
        }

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
