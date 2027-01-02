using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using GK2Shared;
using LazyBearTechnology;

namespace GK2Hud
{
    /// <summary>
    /// Nomes mostráveis. <c>LLBase.L</c> devolve a própria chave quando falta o texto e, num alias sem texto, o id do alvo;
    /// tudo que sai daqui passou por <see cref="IsDevId"/>, e null quer dizer "o jogo não tem nome para isso" (o chamador
    /// omite a linha em vez de mostrar o id).
    /// </summary>
    internal static class Names
    {
        private static readonly Regex DevLike = new Regex(@"^[a-z0-9_:.\-]+$");
        private static readonly Regex Noise = new Regex(@"^(clr\d+|xxs|xs|s|m|l|xl|v\d+|[ab]\d+|\d+|onetime|empty|autospawn|dev)$");

        /// <summary>Texto que é um id de dev: só minúsculas/dígitos/_/:, com _ ou :, sem espaço. Sem letra não é id (um relógio "8:56").</summary>
        public static bool IsDevId(string s) => !string.IsNullOrEmpty(s) && DevLike.IsMatch(s) && (s.IndexOf('_') >= 0 || s.IndexOf(':') >= 0) && s.Any(char.IsLetter);

        /// <summary>Ícone que a tradução do jogo deixou por converter: o chinês traz "（*day_gluttony*）" com parênteses largos.</summary>
        private static readonly Regex RawIcon = new Regex(@"[(（]\*([a-z0-9_\-]+)\*[)）]");

        /// <summary>Texto do jogo para a chave, ou null quando não existe (chave devolvida, alias quebrado, vazio).</summary>
        public static string Text(string key)
        {
            if (string.IsNullOrEmpty(key)) return null;
            string t = LLBase.L(key);
            if (t != null && t.IndexOf('*') >= 0) t = RawIcon.Replace(t, "<sprite name=\"$1\">");
            return string.IsNullOrEmpty(t) || t == key || IsDevId(t) ? null : t;
        }

        private static readonly Regex Tags = new Regex("<[^>]+>");

        /// <summary>
        /// Rede de segurança do tooltip montado: tira widgets de texto que são só um id (mesmo que venham do jogo) e
        /// separadores sobrando (dois seguidos, no começo ou no fim).
        /// </summary>
        public static void Scrub(List<LazyWidgetDataBase> list)
        {
            if (list == null) return;
            list.RemoveAll(d => d is UITooltipTextWidgetData t && IsDevId(Tags.Replace(t.Text ?? "", "").Trim()));
            for (int i = list.Count - 1; i > 0; i--)
                if (list[i] is UITooltipSeparatorWidgetData && list[i - 1] is UITooltipSeparatorWidgetData) list.RemoveAt(i);
            while (list.Count > 0 && list[0] is UITooltipSeparatorWidgetData) list.RemoveAt(0);
            while (list.Count > 0 && list[list.Count - 1] is UITooltipSeparatorWidgetData) list.RemoveAt(list.Count - 1);
        }

        /// <summary>Texto visível (sem tags) é um id: serve para filtrar itens de lista já embrulhados em link.</summary>
        public static bool IsDevText(string s) => IsDevId(Tags.Replace(s ?? "", "").Trim());

        /// <summary>
        /// <c>LLBase.L</c> cru, só para reproduzir um texto nativo exatamente como o jogo o monta (ex.: casar o "Crafted at"
        /// nativo antes de trocá-lo); nunca para mostrar. É o único caminho para LLBase.L com chave variável fora daqui.
        /// </summary>
        public static string NativeAsIs(string key) => LLBase.L(key);

        /// <summary>Junta nomes sem nulos nem repetidos.</summary>
        public static string Join(IEnumerable<string> names, string sep = ", ") =>
            string.Join(sep, names.Where(n => !string.IsNullOrEmpty(n)).Distinct());

        /// <summary>
        /// Nome de um objeto do mundo (WGODef.id). Ordem: texto próprio (sem sufixo numérico, sem "_empty"); nome da
        /// construção que o põe no mundo; glossário do mod por espécie (árvores, tocos, pedras: o jogo não tem nome para
        /// eles porque nunca os mostra); primeiro pedaço do id que é um item ("bush_blueberry_..." → Blueberry); tipo
        /// genérico do glossário; null.
        /// </summary>
        public static string Wgo(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            if (wgoLang != LLBase.CurrentLang) { wgoNames.Clear(); wgoLang = LLBase.CurrentLang; }
            if (!wgoNames.TryGetValue(id, out string name)) wgoNames[id] = name = FindWgo(id);
            return name;
        }

        /// <summary>
        /// Nomes já achados, por idioma. Cada <c>LLBase.L</c> percorre a lista inteira de apelidos, e um objeto sem nome
        /// passa por várias chaves: alguns milissegundos por id.
        /// </summary>
        private static readonly Dictionary<string, string> wgoNames = new Dictionary<string, string>();
        private static string wgoLang;

        private static string FindWgo(string id)
        {
            string n = Text(id) ?? Text(Regex.Replace(id, "_\\d+$", "")) ?? (id.EndsWith("_empty") ? Text(id.Substring(0, id.Length - 6)) : null);
            if (n != null) return n;
            n = BuildingName(id);
            if (n != null) return n;
            List<string> tokens = id.Split('_').Where(t => t.Length > 0 && !Noise.IsMatch(t)).ToList();
            for (int len = tokens.Count; len >= 2; len--)
                if (Glossary(string.Join("_", tokens.Take(len)), out n)) return n;
            foreach (string token in tokens)
            {
                if (token.Length < 3) continue;
                string h = GameBalance.Me.GetDataOrNull<ItemDef>(token)?.GetHeader();
                if (!string.IsNullOrEmpty(h) && h != token && !IsDevId(h)) return h;
            }
            if (tokens.Count > 0 && Glossary(tokens[0], out n)) return n;
            return null;
        }

        private static Dictionary<string, string> buildingByWgo;

        /// <summary>Nome da construção cujo objeto no mundo é este (melhorias como bed_upgrade só têm texto na construção).</summary>
        private static string BuildingName(string wgoId)
        {
            GameBalance gb = GameBalance.Me;
            if (buildingByWgo == null)
            {
                var map = new Dictionary<string, string>();
                foreach (BuildingDef bd in gb.buildingDefs)
                {
                    if (bd == null || Text(bd.id) == null) continue;
                    foreach (string w in new[] { bd.customWgoPlacePreview, bd.wgoId })
                        if (!string.IsNullOrEmpty(w) && !map.ContainsKey(w)) map[w] = bd.id;
                }
                buildingByWgo = map;
            }
            return buildingByWgo.TryGetValue(wgoId, out string b) ? Text(b) : null;
        }

        private static readonly LangGroup Species = new LangGroup("names");

        /// <summary>Glossário do mod (<c>names.*</c> em lang/).</summary>
        private static bool Glossary(string key, out string text) => (text = Species.TOrNull(key)) != null;
    }
}
