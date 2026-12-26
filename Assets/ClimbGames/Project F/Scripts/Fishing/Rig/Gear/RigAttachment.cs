namespace ClimbGames.ProjectF
{
    // 채비에 달려 있는 장비 하나: 값(데이터 복사본)과 달린 자리. RigTackle 이 만들고 바꿈
    // - 줄 위 장비(봉돌 · 도래 · 찌 · 수중찌)는 줄 위 노드 하나, 바늘은 줄 끝 노드, 찌멈춤은 노드 없이 줄 위 표시
    // - 미끄러지는 장비(IsSliding)는 목표 거리가 없음: distance 는 처음 놓는 자리, 그 뒤로는 물리가 정한 지금 자리 (RigTackle.Slide 가 맞춤)
    // - 찌는 노드(줄에 다는 부분, BobberData.mount)와 거기 경첩으로 붙은 몸체(HingedBody)를 함께 가짐
    // - 로드나 줄이 없어 물리가 없는 동안에도 남아 있음 (Node 만 null)
    public class RigAttachment
    {
        private readonly RigItemKind kind;

        internal RigGearData data;
        internal float distance;                // 바늘에서의 목표 거리 (m). 바늘은 0, 미끄러지는 장비는 지금 자리
        internal RigNode node;
        internal RigLineMark mark;              // 찌멈춤의 줄 위 표시 (노드 대신)
        internal RigHingedBody body;            // 찌의 경첩 몸체
        internal bool isAttached;

        public RigItemKind Kind => kind;
        public string Name => data.name;
        // 채비에 달려 있는지 (떼면 false)
        public bool IsAttached => isAttached;
        // 이 장비의 줄 위 노드. 물리가 없으면 null
        public RigNode Node => node;
        // 찌의 경첩 몸체 (찌가 아니거나 물리가 없으면 null)
        public RigHingedBody HingedBody => body;
        // 찌멈춤의 줄 위 표시 (찌멈춤이 아니거나 물리가 없으면 null)
        public RigLineMark Mark => mark;
        // 찌멈춤: 노드 없이 줄 위 표시로 달림
        public bool IsMark => kind == RigItemKind.Stopper;
        // 줄이 이 장비를 지나 미끄러짐: 자리는 장력 · 마찰 · 찌멈춤이 정하고, Distance 는 지금 자리
        public bool IsSliding => IsMark == false && LineData.isSliding;
        // 줄이 찌 몸통을 지남 (구멍찌)
        public bool IsLinePassing => data is BobberData bobber && bobber.mount.IsLinePassing;
        // 찌: 줄(노드)에서 찌 꼬리까지 거리 (m, 찌홀더의 다리 + 스냅). 바로 물리면 0
        public float LinkLength => data is BobberData bobber ? bobber.mount.LinkLength : 0f;
        // 바늘에서의 목표 거리 (m)
        public float Distance => distance;
        // 줄 위 노드의 값: 찌는 줄에 다는 부분
        internal RigItemData LineData => data is BobberData bobber ? bobber.mount : (RigItemData)data;

        internal RigAttachment(RigItemKind kind, RigGearData data)
        {
            this.kind = kind;
            this.data = data;
        }
    }
}
