using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using LazyBearTechnology;
using Newtonsoft.Json.Linq;

namespace GK2Shared
{
    /// <summary>
    /// Textos próprios dos mods, no idioma atual do jogo (<c>LLBase.CurrentLang</c>). Um <c>lang/&lt;idioma&gt;.json</c> por
    /// idioma, embutido na DLL, com o mesmo id que o jogo usa (<c>pt-br</c>, <c>zh_cn</c>...). Chave ou idioma que falta
    /// cai no inglês. Um valor é um texto ou, quando depende de um número, um objeto com as formas de plural do CLDR
    /// (<c>one</c>, <c>few</c>, <c>many</c>, <c>other</c>). O que o jogo já diz vem de <c>LLBase.L</c>, não daqui.
    /// </summary>
    internal static class Lang
    {
        private const string Source = "en";

        private static readonly Dictionary<string, JToken> English = Load(Source) ?? new Dictionary<string, JToken>();
        private static Dictionary<string, JToken> table = English;
        private static string tableId = Source;

        public static string T(string key) => TOrNull(key) ?? key;

        public static string T(string key, params object[] args) => Format(key, null, args);

        /// <summary>Texto com a forma de plural de <paramref name="n"/>; <c>{0}</c>, <c>{1}</c>... vêm de <paramref name="args"/>
        /// (sem args, <c>{0}</c> é o próprio número).</summary>
        public static string N(string key, int n, params object[] args) => Format(key, n, args.Length == 0 ? new object[] { n } : args);

        public static string TOrNull(string key)
        {
            JToken v = Find(key, out string lang);
            return v == null ? null : Form(v, lang, null);
        }

        /// <summary>Texto em inglês, qualquer que seja o idioma do jogo (descrições do .cfg).</summary>
        public static string InEnglish(string key) => English.TryGetValue(key, out JToken v) ? Form(v, Source, null) : key;

        private static JToken Find(string key, out string lang)
        {
            string current = LLBase.CurrentLang ?? Source;
            if (current != tableId)
            {
                table = current == Source ? English : Load(current) ?? English;
                tableId = current;
            }
            if (table.TryGetValue(key, out JToken v))
            {
                lang = table == English ? Source : tableId;
                return v;
            }
            lang = Source;
            return English.TryGetValue(key, out v) ? v : null;
        }

        private static string Format(string key, int? n, object[] args)
        {
            JToken v = Find(key, out string lang);
            if (v == null) return key;
            try { return string.Format(Form(v, lang, n), args); }
            catch (FormatException) { return English.TryGetValue(key, out v) ? string.Format(Form(v, Source, n), args) : key; }
        }

        private static string Form(JToken v, string lang, int? n)
        {
            if (!(v is JObject forms)) return (string)v;
            return (string)(n.HasValue ? forms[Plural(lang, Math.Abs(n.Value))] : null) ?? (string)forms["other"] ?? (string)forms["many"];
        }

        /// <summary>Categoria de plural do CLDR para um inteiro, nos idiomas do jogo.</summary>
        private static string Plural(string lang, int n)
        {
            int d = n % 10, h = n % 100;
            switch (lang)
            {
                case "ja":
                case "ko":
                case "zh_cn":
                    return "other";
                case "fr":
                    return n < 2 ? "one" : "other";
                case "ru":
                    if (d == 1 && h != 11) return "one";
                    return d >= 2 && d <= 4 && (h < 12 || h > 14) ? "few" : "many";
                case "pl":
                    if (n == 1) return "one";
                    return d >= 2 && d <= 4 && (h < 12 || h > 14) ? "few" : "many";
                default:
                    return n == 1 ? "one" : "other";
            }
        }

        /// <summary>
        /// Chinês e japonês não têm espaço entre palavras; nos textos do jogo cada palavra vem em <c>&lt;nobr&gt;</c>, com um
        /// espaço de largura zero entre elas, para a linha só quebrar ali. Em lang/ a divisão é um <c>|</c>.
        /// </summary>
        private static string Segment(string s)
        {
            string[] lines = s.Split('\n');
            for (int i = 0; i < lines.Length; i++)
            {
                string[] words = lines[i].Split('|');
                for (int w = 0; w < words.Length; w++)
                    if (words[w].Length > 1) words[w] = "<nobr>" + words[w] + "</nobr>";
                lines[i] = string.Join("\u200b", words);
            }
            return string.Join("\n", lines);
        }

        private static Dictionary<string, JToken> Load(string lang)
        {
            using (Stream s = Assembly.GetExecutingAssembly().GetManifestResourceStream("lang." + lang + ".json"))
            {
                if (s == null) return null;
                using (var r = new StreamReader(s))
                {
                    var map = new Dictionary<string, JToken>();
                    bool segmented = lang == "zh_cn" || lang == "ja";
                    foreach (JProperty p in JObject.Parse(r.ReadToEnd()).Properties())
                    {
                        if (segmented)
                            foreach (JToken v in p.Value is JObject forms ? new List<JToken>(forms.PropertyValues()) : new List<JToken> { p.Value })
                                ((JValue)v).Value = Segment((string)v);
                        map[p.Name] = p.Value;
                    }
                    return map;
                }
            }
        }
    }

    /// <summary>Uma família de chaves (<c>calendar.*</c>): o código usa só o fim da chave, sem montar texto a cada chamada.</summary>
    internal sealed class LangGroup
    {
        private readonly string prefix;
        private readonly Dictionary<string, string> keys = new Dictionary<string, string>();

        public LangGroup(string prefix) { this.prefix = prefix + "."; }

        private string Key(string key)
        {
            if (!keys.TryGetValue(key, out string full)) keys[key] = full = prefix + key;
            return full;
        }

        public string T(string key) => Lang.TOrNull(Key(key)) ?? key;
        public string T(string key, params object[] args) => Lang.T(Key(key), args);
        public string N(string key, int n, params object[] args) => Lang.N(Key(key), n, args);
        public string TOrNull(string key) => key == null ? null : Lang.TOrNull(Key(key));
    }
}
