using GK2Shared;

namespace GK2Hud.Hud
{
    /// <summary>
    /// Nomes dos dias da semana (<c>day.*</c> em lang/): o jogo só tem os ids <c>day_*</c> e os ícones, sem texto. Cada
    /// idioma segue a tradução oficial dos pecados nos itens do jogo (<c>sin_orbe_*</c>).
    /// </summary>
    internal static class HudL10n
    {
        private static readonly LangGroup Group = new LangGroup("day");

        public static string Day(string dayId) => Group.TOrNull(dayId) ?? string.Empty;
    }
}
