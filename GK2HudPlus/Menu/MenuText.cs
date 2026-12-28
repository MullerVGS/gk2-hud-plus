using GK2Shared;

namespace GK2HudPlus.Menu
{
    /// <summary>Textos próprios do menu, <c>menu.*</c> em lang/ (o resto vem do jogo: On/Off, OK, X).</summary>
    internal static class MenuText
    {
        public const string Title = "GK2 HUD+";
        public static string Live => Lang.T("menu.live");
        public static string GameplayHint => Lang.T("menu.gameplay_hint");
        public static string Failed => Lang.T("menu.failed");

        public static string Category(string id) => Lang.T("menu.category." + id);
    }
}
