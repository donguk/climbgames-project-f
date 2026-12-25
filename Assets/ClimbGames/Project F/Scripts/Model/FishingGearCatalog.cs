using System.Collections.Generic;

namespace ClimbGames.ProjectF
{
    // 채비 씬의 장비 카테고리
    public enum TackleCategory
    {
        Rod,
        Reel,
        Line,
        Leader,
        Bobber,
        Sinker,
        Hook,
        Etc,        // 채비(기타): 도래 · 수중찌 · 찌멈춤
    }

    // 가진 장비 하나: 스펙 번호와 목록에 보일 글자
    public class OwnedGear
    {
        public readonly TackleCategory category;
        public readonly RigItemKind kind;       // 줄에 다는 장비의 종류 (로드 · 릴 · 줄은 쓰지 않음)
        public readonly int specId;
        public readonly string name;
        public readonly string detail;

        public OwnedGear(TackleCategory category, RigItemKind kind, int specId, string name, string detail)
        {
            this.category = category;
            this.kind = kind;
            this.specId = specId;
            this.name = name;
            this.detail = detail;
        }
    }

    // 가진 장비 목록. 얻는 방법과 표가 생길 때까지는 만들어 둔 장비를 모두 가진 것으로 봄
    public static class FishingGearCatalog
    {
        private static readonly int[] Rods = { 0, 1, 2 };
        private static readonly int[] Reels = { 0, 1, 2 };
        private static readonly int[] Lines = { 0, 2, 3 };
        private static readonly int[] Leaders = { 1, 4, 5 };
        private static readonly int[] Bobbers = { 0, 1, 2 };
        private static readonly int[] Sinkers = { 0, 1, 2 };
        private static readonly int[] Hooks = { 0, 1 };
        private static readonly int[] Swivels = { 0, 1 };

        private static Dictionary<TackleCategory, List<OwnedGear>> gears;

        public static IReadOnlyList<OwnedGear> GetOwned(TackleCategory category)
        {
            gears ??= Create();
            return gears[category];
        }

        // 줄에 다는 장비의 이름
        public static string GetName(RigItemKind kind, int specId)
        {
            return kind == RigItemKind.Bobber ? new FishingBobberSpec(specId).data.name : new FishingItemSpec(kind, specId).data.name;
        }

        static Dictionary<TackleCategory, List<OwnedGear>> Create()
        {
            var result = new Dictionary<TackleCategory, List<OwnedGear>>();
            foreach (TackleCategory category in System.Enum.GetValues(typeof(TackleCategory)))
                result[category] = new List<OwnedGear>();

            foreach (int id in Rods)
            {
                RodData rod = new FishingRodSpec(id).data;
                Add(result, TackleCategory.Rod, default, id, rod.name, $"{GetActionName(rod.action)} · 파워 {rod.powerKg:0.#}kg");
            }
            foreach (int id in Reels)
            {
                ReelData reel = new FishingReelSpec(id).data;
                Add(result, TackleCategory.Reel, default, id, reel.name, $"드랙 {reel.maxDragKg:0.#}kg");
            }
            foreach (int id in Lines)
                AddLine(result, TackleCategory.Line, id);
            foreach (int id in Leaders)
                AddLine(result, TackleCategory.Leader, id);
            foreach (int id in Bobbers)
            {
                var bobber = new FishingBobberSpec(id);
                Add(result, TackleCategory.Bobber, RigItemKind.Bobber, id, bobber.data.name, $"{new FishingConnectorSpec(bobber.connectorId).data.name}로 연결");
            }
            foreach (int id in Sinkers)
                AddItem(result, TackleCategory.Sinker, RigItemKind.Sinker, id, "줄에 고정");
            foreach (int id in Hooks)
                AddItem(result, TackleCategory.Hook, RigItemKind.Hook, id, null);
            foreach (int id in Swivels)
                AddItem(result, TackleCategory.Etc, RigItemKind.Swivel, id, "원줄과 목줄을 이음");
            AddItem(result, TackleCategory.Etc, RigItemKind.UnderwaterFloat, 0, "줄을 타고 가라앉음");
            AddItem(result, TackleCategory.Etc, RigItemKind.Stopper, 0, "찌가 멈추는 수심");
            return result;
        }

        static void AddLine(Dictionary<TackleCategory, List<OwnedGear>> result, TackleCategory category, int id)
        {
            LineData line = new FishingLineSpec(id).data;
            Add(result, category, default, id, line.name, $"굵기 {line.diameterMm:0.##}mm");
        }

        static void AddItem(Dictionary<TackleCategory, List<OwnedGear>> result, TackleCategory category, RigItemKind kind, int id, string detail)
        {
            RigItemData item = new FishingItemSpec(kind, id).data;
            Add(result, category, kind, id, item.name, detail ?? $"{item.massG:0.##}g");
        }

        static void Add(Dictionary<TackleCategory, List<OwnedGear>> result, TackleCategory category, RigItemKind kind, int id, string name, string detail)
        {
            result[category].Add(new OwnedGear(category, kind, id, name, detail));
        }

        static string GetActionName(FishingRodAction action)
        {
            return action switch
            {
                FishingRodAction.Fast => "끝만 휨",
                FishingRodAction.Slow => "깊게 휨",
                _ => "표준 휨",
            };
        }
    }
}
