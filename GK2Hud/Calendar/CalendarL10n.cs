using GK2Shared;

namespace GK2Hud.Calendar
{
    /// <summary>
    /// Textos do calendário (<c>calendar.*</c> em lang/). As descrições dos eventos vêm do próprio jogo sempre que ele explica
    /// a regra (tutoriais e falas: <c>tut_sermons_day</c>, <c>tut_commerce_day</c>...); aqui ficam títulos e o que o jogo não diz.
    /// </summary>
    internal static class CalendarL10n
    {
        private static readonly LangGroup Group = new LangGroup("calendar");

        public static string T(string key) => Group.T(key);
        public static string T(string key, params object[] args) => Group.T(key, args);
        public static string N(string key, int n, params object[] args) => Group.N(key, n, args);
        public static string TOrNull(string key) => Group.TOrNull(key);

        /// <summary>"3 receitas" / "1 receita".</summary>
        public static string Count(string kind, int n) => N("count_" + kind, n);

        /// <summary>"Hoje" / "Amanhã" / "Em N dias".</summary>
        public static string Relative(int deltaDays)
        {
            if (deltaDays <= 0) return T("today");
            if (deltaDays == 1) return T("tomorrow");
            return N("in_days", deltaDays);
        }
    }
}
