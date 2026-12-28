using GK2Shared;

namespace GK2Hud.Tooltips
{
    /// <summary>
    /// Textos próprios dos tooltips (<c>tooltip.*</c> em lang/). Rótulos que o jogo já tem vêm de LLBase.L (ui_crafted_at,
    /// energy, insanity, ui_mastery...).
    /// </summary>
    internal static class L10n
    {
        private static readonly LangGroup Group = new LangGroup("tooltip");

        public static string T(string key) => Group.T(key);
        public static string T(string key, params object[] args) => Group.T(key, args);
        public static string N(string key, int n, params object[] args) => Group.N(key, n, args);
    }
}
