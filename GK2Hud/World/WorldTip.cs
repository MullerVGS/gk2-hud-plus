using System;
using System.Collections.Generic;
using GK2Hud.Tooltips;
using LazyBearTechnology;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GK2Hud.World
{
    /// <summary>
    /// O tooltip de um objeto do mundo, um só para todo lugar que mostra o mundo: o hover no jogo
    /// (<see cref="WorldHoverFeature"/>) e a vista do mapa. Desenha no UITooltip nativo, ancorado num RectTransform proxy
    /// invisível que acompanha o retângulo de tela do objeto; o conteúdo vem do <see cref="WorldContent"/>. O botão de
    /// fixar do <see cref="TooltipFeature"/> acha aqui o conteúdo vivo e o objeto que a bolha segue.
    /// </summary>
    internal sealed class WorldTip : IDisposable
    {
        private static readonly List<WorldTip> All = new List<WorldTip>();

        private readonly string name;
        private readonly WorldContent content;
        private RectTransform proxy;
        private WorldTarget target;
        private string shownSig;
        private string[] shownKeys;   // chaves por item do que está à mostra (redesenho no lugar)

        public WorldTip(string name, WorldContent content)
        {
            this.name = name;
            this.content = content;
            All.Add(this);
        }

        /// <summary>O tooltip foi mostrado por aqui e ninguém o tomou desde então.</summary>
        public bool Showing { get; private set; }

        /// <summary>Outro tooltip tomou o singleton, ou ele foi fixado (fixar esconde o nativo).</summary>
        public bool Taken => Showing && !UITooltip.IsTooltipShowingAtTarget(proxy);

        public void Dispose()
        {
            Hide();
            All.Remove(this);
            target = null;
            if (proxy != null) Object.Destroy(proxy.gameObject);
            proxy = null;
        }

        /// <summary>Põe o proxy sobre o retângulo (px de tela). Falso enquanto o tooltip do jogo não existe.</summary>
        public bool Place(Rect r)
        {
            if (proxy == null)
            {
                UITooltip native = Native.Instance;
                if (native == null || native.transform.parent == null) return false;
                var go = new GameObject(name, typeof(RectTransform));
                proxy = (RectTransform)go.transform;
                proxy.SetParent(native.transform.parent, false);
                proxy.anchorMin = proxy.anchorMax = proxy.pivot = new Vector2(0.5f, 0.5f);
            }
            // Canvas overlay: posição de mundo = px de tela.
            Vector3 scale = proxy.lossyScale;
            proxy.sizeDelta = new Vector2(r.width / Mathf.Max(0.0001f, scale.x), r.height / Mathf.Max(0.0001f, scale.y));
            proxy.position = new Vector3(r.center.x, r.center.y, proxy.position.z);
            return true;
        }

        /// <summary>Objeto novo sob o ponteiro: o tooltip do anterior sai, e a bolha fixada dele não segura o próximo.</summary>
        public void Release()
        {
            Hide();
            TooltipFeature.Current?.ReleaseSuppress(proxy);
            target = null;
        }

        /// <summary>Mostra ou atualiza o tooltip do objeto; <paramref name="detail"/> traz o que a bolha fixada traria.</summary>
        public void Show(WorldTarget t, bool detail, bool first)
        {
            target = t;
            Draw(content.Build(t, detail), first);
        }

        /// <summary>Uma lista já pronta (porta da vista do mapa) pelo mesmo caminho.</summary>
        public void Draw(List<LazyWidgetDataBase> list, bool first)
        {
            if (list == null || list.Count == 0 || proxy == null)
            {
                Hide();
                return;
            }
            string sig = WorldContent.Signature(list);
            if (!first && sig == shownSig) return;
            UITooltip native = Native.Instance;
            // Só textos mudaram (contagem, quanto falta): redesenha no lugar, sem refazer o tooltip nativo.
            if (!first && shownSig != null && UITooltip.IsTooltipShowingAtTarget(proxy) && TipPatch.TryPatch(native, list, shownKeys, out string[] keys))
            {
                shownSig = sig;
                shownKeys = keys;
                return;
            }
            Native.ShowAt.Invoke(native, new object[] { list, proxy, UIBasicBubble.ForceCornerPosition.Auto, true, Vector2.zero, TooltipPlacementPriority.TopRight });
            // O fade nativo (duração 0) zera o alfa por um frame: na atualização ele já estava visível.
            if (!first) { CanvasGroup g = Native.GroupOf(native); if (g != null) g.alpha = 1f; }
            Showing = UITooltip.IsTooltipShowingAtTarget(proxy);
            shownSig = sig;
            shownKeys = TipPatch.Keys(list);
        }

        public void Hide()
        {
            if (Showing && proxy != null && UITooltip.IsTooltipShowingAtTarget(proxy)) UITooltip.Hide();
            Showing = false;
            shownSig = null;
        }

        /// <summary>Fixa o tooltip à mostra, como a tecla de fixar. Falso sem a funcionalidade de tooltips.</summary>
        public bool Pin() => Showing && TooltipFeature.Current != null && TooltipFeature.Current.PinShown(proxy);

        private static WorldTip Of(RectTransform tooltipTarget)
        {
            if (tooltipTarget == null) return null;
            foreach (WorldTip tip in All) if (tip.proxy == tooltipTarget) return tip;
            return null;
        }

        /// <summary>Conteúdo vivo para a bolha fixada a partir de um tooltip de mundo (null se o alvo não é um proxy).</summary>
        public static Func<List<LazyWidgetDataBase>> LiveFor(RectTransform tooltipTarget)
        {
            WorldTip tip = Of(tooltipTarget);
            WorldTarget t = tip?.target;
            return t == null ? (Func<List<LazyWidgetDataBase>>)null : () => tip.content.BuildLive(t);
        }

        /// <summary>Ponto de tela do objeto, para a bolha fixada andar com ele (null fora de alcance).</summary>
        public static Func<Vector2?> AnchorFor(RectTransform tooltipTarget)
        {
            WorldTarget t = Of(tooltipTarget)?.target;
            return t == null ? (Func<Vector2?>)null : () => t.Alive ? (Vector2?)WorldTargets.Project(t.Pivot) : null;
        }

        /// <summary>O alvo de um tooltip é um objeto do mundo?</summary>
        public static bool IsProxy(RectTransform tooltipTarget) => Of(tooltipTarget) != null;

        /// <summary>Resumo do estado para os cenários.</summary>
        public string Describe() => " proxy=" + (proxy != null ? proxy.position.ToString("0") + " " + proxy.sizeDelta.ToString("0") : "-")
            + " nativeAtProxy=" + (proxy != null && UITooltip.IsTooltipShowingAtTarget(proxy));
    }
}
