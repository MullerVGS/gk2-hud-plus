using GK2Shared;

namespace GK2Saves
{
    /// <summary>Textos próprios do mod, <c>saves.*</c> em lang/ (os botões usam os textos nativos <c>ui_save</c> e <c>ui_load_save_btn</c>).</summary>
    internal static class L10n
    {
        private static readonly LangGroup Group = new LangGroup("saves");

        public static string T(string key) => Group.T(key);
        public static string T(string key, params object[] args) => Group.T(key, args);
    }
}
