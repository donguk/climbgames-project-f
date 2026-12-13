namespace ClimbGames.ProjectF
{
    // 채비에 달려 있는 장비 하나: 값(데이터 복사본)과 달린 자리. RigTackle 이 만들고 바꿈
    // - 줄 위 장비(봉돌 · 도래 · 연결구)는 줄 위 노드 하나, 바늘은 줄 끝 노드
    // - 다른 장비에 매달릴 수 있음 (Parent · Child): 매달린 장비는 노드 없이 Parent 의 노드에 경첩 몸체로 붙음. 지금은 연결구에 매단 찌만
    // - 로드나 줄이 없어 물리가 없는 동안에도 남아 있음 (Node 만 null)
    public class RigAttachment
    {
        private readonly RigItemKind kind;

        internal RigGearData data;
        internal float distance;                // 바늘에서의 목표 거리 (m). 바늘은 0, 매달린 장비는 쓰지 않음 (parent 를 따라감)
        internal RigNode node;
        internal RigHingedBody body;            // 매달린 장비의 경첩 몸체
        internal RigAttachment parent;
        internal RigAttachment child;
        internal bool isAttached;

        public RigItemKind Kind => kind;
        public string Name => data.name;
        // 채비에 달려 있는지 (떼면 false. 장비를 떼면 거기 매달린 장비도 false)
        public bool IsAttached => isAttached;
        // 이 장비의 줄 위 노드 (매달린 장비는 Parent 의 노드). 물리가 없으면 null
        public RigNode Node => parent != null ? parent.node : node;
        public RigHingedBody HingedBody => body;
        // 이 장비가 매달린 장비 (줄에 직접 달렸으면 null)
        public RigAttachment Parent => parent;
        // 이 장비에 매달린 장비 (없으면 null)
        public RigAttachment Child => child;
        // 바늘에서의 목표 거리 (m)
        public float Distance => parent != null ? parent.distance : distance;

        internal RigAttachment(RigItemKind kind, RigGearData data)
        {
            this.kind = kind;
            this.data = data;
        }
    }
}
