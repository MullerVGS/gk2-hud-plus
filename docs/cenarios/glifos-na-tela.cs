using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using LazyBearTechnology;
using TMPro;
using UnityEngine;

// Só leitura: textos visíveis agora com caractere que a fonte daquele texto não tem (sai vazio ou quadrado). Rode com cada tela do
// mod aberta em zh_cn, ja e ko: há estilos nativos de fonte fixa, só para números (ver GK2Hud/TextStyles.cs).
public static class Snippet
{
    public static object Run()
    {
        var sb = new StringBuilder();
        int n = 0, bad = 0;
        foreach (TMP_Text t in Object.FindObjectsByType<TMP_Text>(FindObjectsInactive.Exclude, FindObjectsSortMode.None))
        {
            if (string.IsNullOrEmpty(t.text) || t.font == null || t.color.a < 0.01f || t.text.Contains("<font")) continue;
            if (t.name == "BoostLabel" || t.name == "RecipesLabel") continue;   // da mesa de alquimia do jogo, não do mod
            n++;
            string plain = Regex.Replace(t.text, "<[^>]+>|[\\s\u200b]", "");
            string lost = new string(plain.Where(c => !t.font.HasCharacter(c, true, false)).Distinct().ToArray());
            if (lost.Length == 0) continue;
            bad++;
            sb.Append("\n  «" + lost + "» em " + t.transform.parent?.name + "/" + t.name + " (" + t.font.name + "): " + plain);
        }
        return LLBase.CurrentLang + ": " + bad + " de " + n + " textos com glifo faltando" + sb;
    }
}
