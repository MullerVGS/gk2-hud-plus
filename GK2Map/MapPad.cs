using System;
using System.Collections.Generic;
using System.Reflection;
using GK2Shared;
using HarmonyLib;
using LazyBearTechnology;

namespace GK2Map
{
    /// <summary>
    /// Mapa no controle, nas duas janelas de mapa. O cursor é o do jogo (<c>MapVirtualCursor</c>, analógico esquerdo;
    /// <see cref="MapZoom.Mouse"/> o lê no lugar do mouse) e o analógico direito anda, como no mapa nativo. LT e RT são os
    /// passos da roda, A é o clique e B, dentro de uma vista, volta um passo. Com a vista aberta o mapa por baixo fica
    /// parado: sem isso o direcional escolheria um marco escondido e o A teleportaria até ele.
    /// </summary>
    internal static class MapPad
    {
        private static readonly List<PadAction> actions = new List<PadAction>();

        public static void Start(Harmony h)
        {
            Type w = typeof(MapPageWidget);
            h.Patch(AccessTools.Method(w, "Update"), prefix: new HarmonyMethod(typeof(MapPad), nameof(MapIdle)));
            h.Patch(AccessTools.Method(w, nameof(MapPageWidget.NavigateMilestones)), prefix: new HarmonyMethod(typeof(MapPad), nameof(NoMilestones)));
            h.Patch(AccessTools.PropertyGetter(w, nameof(MapPageWidget.HasNavigableMilestone)), prefix: new HarmonyMethod(typeof(MapPad), nameof(NoMilestones)));

            Add(GameKey.Select, () => Pad.Icon(GameKey.Select), SelectLabel, () => MapZoom.PadClick = true);
            // Uma dica só para os dois gatilhos: o LT fica sem texto.
            Add(GameKey.PrevSubTab, () => "", z => CanZoom ? "" : null, () => MapZoom.PadSteps = -1);
            Add(GameKey.NextSubTab, () => Pad.Icon(GameKey.PrevSubTab) + Pad.Icon(GameKey.NextSubTab),
                z => CanZoom ? Lang.T("feature.MapZoom.name") : null, () => MapZoom.PadSteps = 1);
            Add(GameKey.Back, () => "", z => PlaceView.Active ? "" : null, () => PlaceView.Current.StepBack());
        }

        public static void Stop()
        {
            foreach (PadAction a in actions) Pad.Unregister(a);
            actions.Clear();
        }

        private static void Add(GameKey key, Func<string> icon, Func<MapZoom, string> label, Action press)
        {
            var a = new PadAction
            {
                Key = key, Icon = icon, Press = press, OnError = e => MapModule.Fail(e, "controle"),
                Label = nav =>
                {
                    MapZoom z = MapZoom.Shown;
                    return z != null && z.isActiveAndEnabled && z.transform.IsChildOf(nav.transform) ? label(z) : null;
                },
            };
            actions.Add(a);
            Pad.Register(a);
        }

        private static bool CanZoom => PlaceView.Active || MapModule.Instance != null && MapModule.Instance.ZoomEnabled.Value;

        private static string SelectLabel(MapZoom z)
        {
            if (!PlaceView.Active) return z.Hovered != null ? LLBase.L("action_inspect") : null;   // marco: o A é do jogo
            switch (PlaceInspect.AtCursor)
            {
                case PlaceInspect.Action.Enter: return LLBase.L("ui_hint_enter");
                case PlaceInspect.Action.Leave: return LLBase.L("ui_hint_exit");
                case PlaceInspect.Action.Details: return LLBase.L("tip_unfold");
                default: return "";
            }
        }

        private static bool MapIdle() => !PlaceView.Active;

        private static bool NoMilestones(ref bool __result)
        {
            if (!PlaceView.Active) return true;
            __result = false;
            return false;
        }

        /// <summary>
        /// Solta o marco escolhido ao abrir a vista: o mapa some sem avisar o marco que o cursor saiu, e na volta ele
        /// continuaria escolhido com o cursor em outro lugar (o A teleportaria).
        /// </summary>
        public static void LeaveMilestone(MapZoom z)
        {
            UIMapMilestone m = z.Widget.CurrentSelected;
            if (m == null) return;
            z.Widget.OnExitMapMilestone(m);
            if (Pad.Active && z.Cursor != null) z.Cursor.DoAnimationTo(null);
        }

        private static readonly MethodInfo CharacterTips = AccessTools.DeclaredMethod(typeof(CharacterWindow), "PrintTips", Type.EmptyTypes);
        private static readonly MethodInfo MapTips = AccessTools.DeclaredMethod(typeof(UIMapWindow), "PrintTips", Type.EmptyTypes);

        /// <summary>O jogo refaz a barra só quando o foco muda, e o mapa não tem foco: sobravam as dicas da aba anterior.</summary>
        public static void RefreshTips(MapZoom z)
        {
            if (!Pad.Active || z == null) return;
            var tab = z.GetComponentInParent<CharacterWindow>();
            if (tab != null) { if (tab.IsShown) CharacterTips.Invoke(tab, null); return; }
            var window = z.GetComponentInParent<UIMapWindow>();
            if (window != null && window.IsShown) MapTips.Invoke(window, null);
        }
    }
}
