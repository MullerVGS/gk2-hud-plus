using System.Collections.Generic;
using LazyBearTechnology;
using UnityEngine;

namespace GK2Hud
{
    /// <summary>
    /// Alguns estilos nativos (<c>effects_timer</c>, <c>item_quantity</c>) são "sempre fonte fixa": o jogo só os usa em números,
    /// e a fonte fixa não tem chinês, japonês nem coreano. Para usá-los em palavras, esta cópia segue a fonte do idioma; nos
    /// demais idiomas o desenho é o mesmo.
    /// </summary>
    internal static class TextStyles
    {
        private static readonly Dictionary<TextStyle, TextStyle> Copies = new Dictionary<TextStyle, TextStyle>();

        public static TextStyle ForWords(TextStyle style)
        {
            if (style == null || style.data == null || !style.data.isAlwaysStaticFont) return style;
            if (Copies.TryGetValue(style, out TextStyle copy) && copy != null) return copy;
            copy = Object.Instantiate(style);
            copy.name = style.name + "-words";
            copy.hideFlags = HideFlags.HideAndDontSave;
            copy.data.isAlwaysStaticFont = false;
            return Copies[style] = copy;
        }

        public static void Dispose()
        {
            foreach (TextStyle copy in Copies.Values)
                if (copy != null) Object.Destroy(copy);
            Copies.Clear();
        }
    }
}
