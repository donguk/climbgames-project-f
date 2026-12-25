using TMPro;
using UnityEngine;

namespace ClimbGames.ProjectF
{
    // 임시 글꼴: 프로젝트에 한글 글꼴이 없어 기기에 있는 것을 찾아 씀 (글꼴 에셋이 생기면 프리팹에 지정하고 없앰)
    public static class UISystemFont
    {
        private static readonly string[] Names = { "Malgun Gothic", "Noto Sans CJK KR", "Noto Sans KR", "Apple SD Gothic Neo" };
        private static TMP_FontAsset font;

        // root 아래 글자를 모두 시스템 글꼴로 (찾지 못하면 그대로)
        public static void Apply(Component root)
        {
            for (int i = 0; i < Names.Length && font == null; i++)
                font = TMP_FontAsset.CreateFontAsset(Names[i], "Regular", 60);
            if (font == null)
                return;

            foreach (TMP_Text text in root.GetComponentsInChildren<TMP_Text>(true))
                text.font = font;
        }
    }
}
