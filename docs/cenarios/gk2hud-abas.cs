using System.Collections;
using System.Linq;
using System.Text;
using LazyBearTechnology;
using UnityEngine;
using UnityEngine.UI;

// Barra de abas do TAB em cada idioma (IDIOMAS = "todos" ou lista): abre a janela e mede onde começa e acaba, a folga até o X, a folga em volta dos textos e as gemas. Termina com a janela aberta no último idioma.
public static class Snippet
{
    static string IDIOMAS = "pt-br";

    static Rect R(RectTransform rt) { var c = new Vector3[4]; rt.GetWorldCorners(c); return Rect.MinMaxRect(c[0].x, c[0].y, c[2].x, c[2].y); }

    public static IEnumerator Run()
    {
        var langs = IDIOMAS == "todos" ? new[] { "de", "es", "fr", "ja", "ko", "pl", "ru", "tr", "zh_cn", "en", "pt-br" } : IDIOMAS.Split(',');
        var w = LazyUI.GetWindow<CharacterWindow>();
        var sb = new StringBuilder();
        bool ok = true;
        foreach (string lang in langs)
        {
            if (w.IsShown) { w.Close(); yield return null; }
            LLBase.LoadLanguageResource(lang);
            ((System.Delegate)HarmonyLib.AccessTools.Field(typeof(GameSettings), "OnLanguageChanged").GetValue(null))?.DynamicInvoke();
            yield return null;
            w.Open(new CharacterWindowData(MainGame.Instance.GameSave, CharacterWindowData.CharPage.Map));
            for (int i = 0; i < 12; i++) yield return null;
            var tabs = w.GetComponentsInChildren<CharPageTabButton>(false);
            var bar = (RectTransform)tabs[0].transform.parent;
            Rect b = R(bar), frame = R((RectTransform)bar.parent);
            var close = w.GetComponentsInChildren<LazyButton>(false).Where(x => !x.transform.IsChildOf(bar)).Select(x => R((RectTransform)x.transform))
                .Where(x => x.center.y > b.yMin && x.center.y < b.yMax && x.width < 120f).OrderByDescending(x => x.center.x).FirstOrDefault();
            float right = close.width > 0f ? close.xMin : frame.xMax;
            int gems = tabs.Count(t => ((GameObject)HarmonyLib.AccessTools.Field(typeof(CharPageTabButton), "rightSeparator").GetValue(t)).activeSelf);
            bool fits = b.xMin >= frame.xMin && b.xMax <= right && gems == tabs.Length - 1;
            ok &= fits;
            sb.AppendLine($"{(fits ? "ok" : "NÃO CABE")} {lang}: {tabs.Length} abas, {gems} gemas, {b.xMin:0}–{b.xMax:0} em {frame.xMin:0}–{right:0}, folga do texto {string.Join("/", tabs.Select(t => t.transform.Find("Content").GetComponent<LayoutGroup>().padding.left).Distinct())}");
        }
        yield return (ok ? "TUDO CABE\n" : "FALHOU\n") + sb;
    }
}
