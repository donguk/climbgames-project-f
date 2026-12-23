namespace ClimbGames.ProjectF
{
    // 채비에 달려 있는 장비 하나: 값(데이터 복사본)과 달린 자리. RigTackle 이 만들고 바꿈
    // - 줄 위 장비(봉돌 · 도래 · 연결구 · 수중찌)는 줄 위 노드 하나, 바늘은 줄 끝 노드, 찌멈춤은 노드 없이 줄 위 표시
    // - 미끄러지는 장비(IsSliding)는 목표 거리가 없음: distance 는 처음 놓는 자리, 그 뒤로는 물리가 정한 지금 자리 (RigTackle.Slide 가 맞춤)
    // - 다른 장비에 매달릴 수 있음 (Parent · Child): 매달린 장비는 노드 없이 Parent 의 노드에 경첩 몸체로 붙음. 지금은 연결구에 매단 찌만
    // - 로드나 줄이 없어 물리가 없는 동안에도 남아 있음 (Node 만 null)
    public class RigAttachment
    {
        private readonly RigItemKind kind;

        internal RigGearData data;
        internal float distance;                // 바늘에서의 목표 거리 (m). 바늘은 0, 매달린 장비는 쓰지 않음 (parent 를 따라감), 미끄러지는 장비는 지금 자리
        internal RigNode node;
        internal RigLineMark mark;              // 찌멈춤의 줄 위 표시 (노드 대신)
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
        // 찌멈춤의 줄 위 표시 (찌멈춤이 아니거나 물리가 없으면 null)
        public RigLineMark Mark => mark;
        // 찌멈춤: 노드 없이 줄 위 표시로 달림
        public bool IsMark => kind == RigItemKind.Stopper;
        // 줄이 이 장비(매달린 장비는 Parent)를 지나 미끄러짐: 자리는 장력 · 마찰 · 찌멈춤이 정하고, Distance 는 지금 자리
        public bool IsSliding => (parent ?? this).data is RigItemData item && item.isSliding && (parent ?? this).IsMark == false;
        // 줄이 찌 몸통을 지남 (찌 · 그 연결구: ConnectorData.IsLinePassing)
        public bool IsLinePassing => (parent ?? this).data is ConnectorData connector && connector.IsLinePassing;
        // 이 장비가 매달린 장비 (줄에 직접 달렸으면 null)
        // 찌: 줄(노드)에서 찌 고리까지 거리 (m, 찌홀더의 다리 + 스냅). 바로 물리면 0
        public float LinkLength => parent != null && parent.data is ConnectorData holder ? holder.LinkLength : 0f;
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
