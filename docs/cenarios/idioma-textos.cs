using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Text;
using System.Text.RegularExpressions;
using BepInEx.Bootstrap;
using HarmonyLib;
using LazyBearTechnology;
using Newtonsoft.Json.Linq;
using TMPro;

// Textos do GK2 HUD+ no idioma LANG (só leitura; troca o idioma em memória e volta): caracteres que a fonte nativa não tem e
// textos bem mais largos que o maior entre en e pt-br, medidos com o estilo pequeno do tooltip. LANG = "todos" percorre todos.
public static class Snippet
{
    const string LANG = "todos";
    const float MARGEM = 1.25f;

    public static object Run()
    {
        Assembly asm = Chainloader.PluginInfos["mullervgs.gk2.hudplus"].Instance.GetType().Assembly;
        string before = LLBase.CurrentLang;
        var sb = new StringBuilder();
        var go = new UnityEngine.GameObject("gk2-idioma-textos");
        try
        {
            var tmp = go.AddComponent<TextMeshProUGUI>();
            tmp.textWrappingMode = TextWrappingModes.NoWrap;
            FieldInfo small = AccessTools.Field(typeof(UITooltip), "smallDescriptionTextStyle");
            var style = (TextStyle)small.GetValue(AccessTools.Field(typeof(UITooltip), "instance").GetValue(null));
            var limit = new Dictionary<string, float>();
            foreach (string l in new[] { "en", "pt-br" })
                foreach (var kv in Load(asm, l)) { Use(l, style, tmp); float w = Width(tmp, kv.Value); if (!limit.TryGetValue(kv.Key, out float m) || w > m) limit[kv.Key] = w; }
            var langs = LANG == "todos"
                ? asm.GetManifestResourceNames().Where(n => n.StartsWith("lang.") && n != "lang.en.json").Select(n => n.Substring(5, n.Length - 10)).ToArray()
                : new[] { LANG };
            foreach (string l in langs)
            {
                Use(l, style, tmp);
                int wide = 0, missing = 0;
                foreach (var kv in Load(asm, l))
                {
                    string plain = Regex.Replace(kv.Value, @"\{\d\}|[\n|]", "");
                    string lost = new string(plain.Where(c => !tmp.font.HasCharacter(c, true, false)).Distinct().ToArray());
                    if (lost.Length > 0) { missing++; sb.AppendLine("  " + l + " sem glifo «" + lost + "»: " + kv.Key); }
                    float w = Width(tmp, kv.Value);
                    if (l != "pt-br" && w > limit[kv.Key] * MARGEM) { wide++; sb.AppendLine("  " + l + " largo " + w.ToString("0") + "/" + limit[kv.Key].ToString("0") + ": " + kv.Key + " = " + kv.Value); }
                }
                sb.AppendLine(l + ": fonte " + tmp.font.name + ", " + missing + " sem glifo, " + wide + " largos");
            }
        }
        finally
        {
            UnityEngine.Object.Destroy(go);
            LLBase.LoadLanguageResource(before);
        }
        return sb.ToString();
    }

    static void Use(string lang, TextStyle style, TextMeshProUGUI tmp)
    {
        if (LLBase.CurrentLang != lang) { LLBase.LoadLanguageResource(lang); style.ApplyStyle(tmp); }
        else if (tmp.fontSharedMaterial == null || tmp.font == null) style.ApplyStyle(tmp);
    }

    static float Width(TextMeshProUGUI tmp, string s) => s.Split('\n').Max(x => tmp.GetPreferredValues(x.Replace("|", "").Replace("{0}", "00").Replace("{1}", "00")).x);

    static IEnumerable<KeyValuePair<string, string>> Load(Assembly asm, string lang)
    {
        using (var r = new System.IO.StreamReader(asm.GetManifestResourceStream("lang." + lang + ".json")))
            foreach (JProperty p in JObject.Parse(r.ReadToEnd()).Properties())
                yield return new KeyValuePair<string, string>(p.Name, p.Value is JObject f ? (string)f.PropertyValues().OrderByDescending(v => ((string)v).Length).First() : (string)p.Value);
    }
}
