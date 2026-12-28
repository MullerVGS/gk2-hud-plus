using GK2Shared;

namespace GK2Hud.Quests
{
    /// <summary>Textos próprios da árvore de quests (<c>quest.*</c> em lang/).</summary>
    internal static class QuestL10n
    {
        private static readonly LangGroup Group = new LangGroup("quest");

        public static string T(string key) => Group.T(key);
        public static string T(string key, params object[] args) => Group.T(key, args);
        public static string N(string key, int n) => Group.N(key, n);
    }
}
