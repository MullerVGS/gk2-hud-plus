using System.Collections.Generic;
using HarmonyLib;
using LazyBearTechnology;
using UnityEngine;
using UnityEngine.UI;

namespace GK2Hud.Calendar
{
    /// <summary>
    /// Com uma aba a mais, a barra do TAB pode passar da moldura e entrar embaixo do X (português, russo, alemão). O jogo
    /// centraliza as abas na janela e dá 13 px de arte de folga a cada lado do texto; aqui a folga encolhe só o necessário,
    /// o conjunto fica no espaço livre antes do X e os enfeites das pontas são cortados na moldura. Onde já cabe, nada muda.
    /// </summary>
    internal sealed class TabBarFit
    {
        private const int MinPadding = 7;     // px de arte: menos que isso o texto encosta na gema do separador
        private const float Edge = 6f;        // px de arte da moldura à primeira aba: a gema da ponta
        private const float CloseEdge = 12f;  // e da última aba ao X, que tem uma garra de cada lado

        private readonly RectTransform bar;
        private readonly RectTransform frame;
        private readonly CharacterWindow window;
        private RectTransform close;
        private readonly Dictionary<LayoutGroup, Vector2Int> paddings = new Dictionary<LayoutGroup, Vector2Int>();
        private readonly Vector2 position;
        private readonly Vector3[] corners = new Vector3[4];

        public TabBarFit(CharacterWindow window, GameObject tabs)
        {
            bar = (RectTransform)tabs.transform;
            frame = bar.parent as RectTransform;
            position = bar.anchoredPosition;
            this.window = window;
        }

        /// <summary>O X da janela: o botão mais à direita na altura da barra, fora das abas.</summary>
        private RectTransform FindClose()
        {
            RectTransform best = null;
            Rect b = ScreenRect(bar);
            foreach (LazyButton x in window.GetComponentsInChildren<LazyButton>(false))
            {
                if (x.transform.IsChildOf(bar)) continue;
                var rt = (RectTransform)x.transform;
                Rect r = ScreenRect(rt);
                if (r.center.y < b.yMin || r.center.y > b.yMax || r.width > b.height * 2f) continue;
                if (best == null || r.center.x > ScreenRect(best).center.x) best = rt;
            }
            return best;
        }

        public void Apply()
        {
            if (bar == null || frame == null) return;
            float scale = Mathf.Max(0.01f, bar.lossyScale.x);
            Rect area = ScreenRect(frame);
            float left = area.xMin + Edge * scale, right = area.xMax - Edge * scale;
            // Na primeira abertura a janela ainda não tem medidas quando o jogo a desenha: só guarda o X quando o acha.
            if (close == null) close = FindClose();
            if (close != null && close.gameObject.activeInHierarchy) 
            {
                area.xMax = Mathf.Min(area.xMax, ScreenRect(close).center.x);
                right = Mathf.Min(right, ScreenRect(close).xMin - CloseEdge * scale);
            }

            var groups = new List<LayoutGroup>();
            foreach (Transform t in bar)
                if (t.gameObject.activeSelf && t.GetComponent<CharPageTabButton>() != null && t.Find("Content") is Transform c && c.GetComponent<LayoutGroup>() is LayoutGroup g) groups.Add(g);
            if (groups.Count == 0) return;
            foreach (LayoutGroup g in groups)
            {
                if (!paddings.TryGetValue(g, out Vector2Int p)) paddings[g] = p = new Vector2Int(g.padding.left, g.padding.right);
                SetPadding(g, p);
            }
            bar.anchoredPosition = position;
            Rebuild();
            Rect r = ScreenRect(bar);
            float over = (r.width - (right - left)) / scale;
            if (over > 0f)
            {
                int cut = Mathf.CeilToInt(over / (2f * groups.Count));
                foreach (LayoutGroup g in groups)
                {
                    Vector2Int p = paddings[g];
                    SetPadding(g, new Vector2Int(Mathf.Min(p.x, Mathf.Max(MinPadding, p.x - cut)), Mathf.Min(p.y, Mathf.Max(MinPadding, p.y - cut))));
                }
                Rebuild();
                r = ScreenRect(bar);
            }
            // Centralizado como no jogo enquanto couber; senão no meio do espaço livre.
            float shift = r.xMin < left || r.xMax > right ? (left + right) * 0.5f - r.center.x : 0f;
            if (shift != 0f) bar.anchoredPosition = position + new Vector2(Mathf.Round(shift / scale), 0f);
            Crop("DecorLeft", area, Image.OriginHorizontal.Right);
            Crop("DecorRight", area, Image.OriginHorizontal.Left);
        }

        /// <summary>Enfeite da ponta: só a parte dentro da moldura (e antes do X, que fica por cima).</summary>
        private void Crop(string name, Rect area, Image.OriginHorizontal origin)
        {
            Transform t = bar.Find(name);
            Image img = t != null ? t.GetComponent<Image>() : null;
            if (img == null) return;
            Rect r = ScreenRect(img.rectTransform);
            float shown = Mathf.Min(r.xMax, area.xMax) - Mathf.Max(r.xMin, area.xMin);
            float fill = Mathf.Clamp01(shown / Mathf.Max(1f, r.width));
            img.type = fill < 1f ? Image.Type.Filled : Image.Type.Simple;
            img.fillMethod = Image.FillMethod.Horizontal;
            img.fillOrigin = (int)origin;
            img.fillAmount = fill;
        }

        private void Rebuild()
        {
            foreach (Transform t in bar)
                if (t.gameObject.activeSelf && t is RectTransform rt) LayoutRebuilder.ForceRebuildLayoutImmediate(rt);
            LayoutRebuilder.ForceRebuildLayoutImmediate(bar);
        }

        private static void SetPadding(LayoutGroup g, Vector2Int p)
        {
            g.padding = new RectOffset(p.x, p.y, g.padding.top, g.padding.bottom);
        }

        private Rect ScreenRect(RectTransform rt)
        {
            rt.GetWorldCorners(corners);
            return Rect.MinMaxRect(Mathf.Min(corners[0].x, corners[2].x), corners[0].y, Mathf.Max(corners[0].x, corners[2].x), corners[2].y);
        }

        /// <summary>Devolve a barra como o jogo a montou.</summary>
        public void Restore()
        {
            foreach (KeyValuePair<LayoutGroup, Vector2Int> p in paddings) if (p.Key != null) SetPadding(p.Key, p.Value);
            paddings.Clear();
            if (bar == null) return;
            bar.anchoredPosition = position;
            foreach (string name in new[] { "DecorLeft", "DecorRight" })
                if (bar.Find(name) is Transform t && t.GetComponent<Image>() is Image img) img.type = Image.Type.Simple;
        }
    }
}
