using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using LazyBearTechnology;
using TMPro;
using UnityEngine;

// Só leitura: textos visíveis agora com caractere que a fonte daquele texto não tem (sai vazio ou quadrado) e textos do
// mod cortados. Rode com cada tela do
// mod aberta em zh_cn, ja e ko: há estilos nativos de fonte fixa, só para números (ver GK2Hud/TextStyles.cs).
public static class Snippet
{
    static readonly string[] MOD = { "GK2" };   // objetos do mod

    static string GetPath(this Transform t) => t.parent == null ? t.name : GetPath(t.parent) + "/" + t.name;

    public static object Run()
    {
        var sb = new StringBuilder();
        int n = 0, bad = 0, cut = 0, own = 0;
        foreach (TMP_Text t in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (string.IsNullOrEmpty(t.text) || t.font == null || t.color.a < 0.01f || t.text.Contains("<font")) continue;
            if (t.name == "BoostLabel" || t.name == "RecipesLabel") continue;   // da mesa de alquimia do jogo, não do mod
            n++;
            string plain = Regex.Replace(t.text, "<[^>]+>|[\\s\u200b]", "");
            string lost = new string(plain.Where(c => !t.font.HasCharacter(c, true, false)).Distinct().ToArray());
            // Cortado com "…", ou sem quebra e mais largo que o espaço que tem.
            float over = t.textWrappingMode == TextWrappingModes.NoWrap ? t.preferredWidth - t.rectTransform.rect.width : 0f;
            bool ours = MOD.Any(m => t.transform.GetPath().Contains(m));
            if (ours) own++;
            if (ours && (t.isTextTruncated || over > 2f)) { cut++; sb.Append("\n  cortado (" + over.ToString("0") + " px a mais) " + t.transform.parent?.name + "/" + t.name + ": " + plain); }
            if (lost.Length == 0) continue;
            bad++;
            sb.Append("\n  «" + lost + "» em " + t.transform.parent?.name + "/" + t.name + " (" + t.font.name + "): " + plain);
        }
        return LLBase.CurrentLang + ": " + bad + " de " + n + " textos com glifo faltando, " + own + " do mod: " + cut + " cortados" + sb;
    }
}
