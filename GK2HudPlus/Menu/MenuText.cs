using GK2Shared;
using LazyBearTechnology;

namespace GK2HudPlus.Menu
{
    /// <summary>Textos próprios do menu, <c>menu.*</c> em lang/ (o resto vem do jogo: On/Off, OK, X).</summary>
    internal static class MenuText
    {
        public const string Title = "GK2 HUD+";
        public static string Live => Lang.T("menu.live");
        public static string GameplayHint => Lang.T("menu.gameplay_hint");
        public static string Failed => Lang.T("menu.failed");

        /// <summary>Descrição da funcionalidade; no controle, a versão <c>.desc_pad</c> com o ícone do botão no lugar do mouse.</summary>
        public static string Describe(FeatureInfo f)
        {
            string key = "feature." + f.Id + ".desc_pad";
            if (!Pad.Active || Lang.TOrNull(key) == null) return f.Description;
            string icon;
            switch (f.Id)
            {
                case "Tooltips": icon = Pad.PushRight(); break;
                case "World": case "Wheel": case "WheelPopup": icon = Pad.Icon(GameKey.RightStick); break;
                case "MapZoom": icon = Pad.Icon(GameKey.PrevSubTab) + Pad.Icon(GameKey.NextSubTab); break;
                case "Refund": icon = Pad.Icon(GameKey.ItemMove); break;
                default: icon = Pad.Icon(GameKey.Select); break;
            }
            return Lang.T(key, icon);
        }

        public static string Category(string id) => Lang.T("menu.category." + id);
    }
}
