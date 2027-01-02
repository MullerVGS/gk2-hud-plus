using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using LazyBearTechnology;
using TMPro;
using UnityEngine;

namespace GK2Shared
{
    /// <summary>
    /// Uma ação do controle numa janela do jogo. Enquanto <see cref="Label"/> devolve texto, a barra de dicas nativa da
    /// janela mostra ícone e texto, e o botão chama <see cref="Press"/> antes da janela (que não o recebe).
    /// </summary>
    internal sealed class PadAction
    {
        /// <summary>Botão que dispara a ação; nulo = só a dica (quem lê a entrada é a própria tela).</summary>
        public GameKey Key;
        /// <summary>Ícone do botão (<see cref="Pad.Icon"/>).</summary>
        public Func<string> Icon;
        /// <summary>Texto da dica para a janela de cima, ou nulo quando a ação não existe agora; vazio = o botão vale, sem dica
        /// na barra. Chamado a cada frame.</summary>
        public Func<GamepadNavigationController, string> Label;
        public Action Press;
        public Action<Exception> OnError;
    }

    /// <summary>
    /// Controle nas janelas do jogo. Os ícones são os do jogo para o controle em uso (<see cref="ControllerIconLibrary"/>),
    /// então Xbox, PlayStation e Switch saem certos e trocam na hora. Duas ligações, com Harmony próprio, vivas enquanto
    /// alguma funcionalidade tem ação registrada: a leitura de botões da janela ativa
    /// (<c>LazyWindowInputController.UpdatePressed</c>, antes dos botões dela) e o texto da barra
    /// (<c>LazyButtonTipsStr.ApplyCachedTips</c>, com as dicas do mod antes do "Back").
    /// </summary>
    internal static class Pad
    {
        private static readonly FieldInfo NavField = AccessTools.Field(typeof(LazyWindowInputController), "gamepadNavigationController");
        private static readonly FieldInfo LabelField = AccessTools.Field(typeof(LazyButtonTipsStr), "label");
        private static readonly MethodInfo RefreshM = AccessTools.Method(typeof(LazyButtonTipsStr), "RefreshFromCache");

        private const string Separator = "  ";   // o mesmo da barra nativa

        private static readonly List<PadAction> actions = new List<PadAction>();
        private static readonly Dictionary<string, string> icons = new Dictionary<string, string>();
        private static readonly List<KeyValuePair<string, string>> shown = new List<KeyValuePair<string, string>>();
        private static readonly List<KeyValuePair<string, string>> now = new List<KeyValuePair<string, string>>();
        private static readonly Dictionary<GamepadNavigationController, LazyButtonTipsStr> bars = new Dictionary<GamepadNavigationController, LazyButtonTipsStr>();
        private static Harmony harmony;
        private static GamepadNavigationController top;
        private static LazyButtonTipsStr borrowed;   // barra de outra janela mostrando as dicas da de cima

        public static bool Active => LazyInput.IsGamepadActive;

        public static void Register(PadAction a)
        {
            if (harmony == null)
            {
                harmony = new Harmony("gk2.pad." + typeof(Pad).Assembly.GetName().Name);
                harmony.Patch(AccessTools.Method(typeof(LazyWindowInputController), "UpdatePressed"), prefix: new HarmonyMethod(typeof(Pad), nameof(PreUpdatePressed)));
                harmony.Patch(AccessTools.Method(typeof(LazyButtonTipsStr), "ApplyCachedTips"), postfix: new HarmonyMethod(typeof(Pad), nameof(PostApplyTips)));
            }
            actions.Add(a);
        }

        public static void Unregister(PadAction a)
        {
            if (!actions.Remove(a) || actions.Count > 0 || harmony == null) return;
            harmony.UnpatchSelf();
            harmony = null;
            shown.Clear();
            RefreshBar(top);   // a barra volta ao texto nativo
            bars.Clear();
            icons.Clear();
            top = null;
        }

        // ---------------- ícones ----------------

        /// <summary>
        /// Ícone do jogo para <paramref name="key"/> no controle em uso. <paramref name="variant"/> pede uma variante do
        /// mesmo desenho que o jogo tem e não liga a nenhuma tecla (<c>_push</c> = apertar o analógico, <c>-LR</c> =
        /// direcional para os lados); se ela não existe, fica o desenho comum.
        /// </summary>
        public static string Icon(GameKey key, string variant = "")
        {
            string tag = ControllerIconLibrary.GetIconId(key, null, trailingSpace: false);
            if (variant.Length == 0 || !tag.EndsWith("\">", StringComparison.Ordinal)) return tag;
            string id = tag + variant;
            if (icons.TryGetValue(id, out string found)) return found;
            string name = tag.Substring(tag.IndexOf('"') + 1).TrimEnd('"', '>') + variant;
            return icons[id] = HasSprite(name) ? "<sprite name=\"" + name + "\">" : tag;
        }

        /// <summary>Apertar o analógico direito: o botão dos detalhes.</summary>
        public static string PushRight() => Icon(GameKey.RightStick, "_push");

        private static bool HasSprite(string name)
        {
            TMP_SpriteAsset main = TMP_Settings.defaultSpriteAsset;
            return main != null && TMP_SpriteAsset.SearchForSpriteByHashCode(main, TMP_TextUtilities.GetHashCode(name), true, out int i) != null && i >= 0;
        }

        // ---------------- botões ----------------

        private static void PreUpdatePressed(LazyWindowInputController __instance)
        {
            if (!Active) return;
            var nav = NavField.GetValue(__instance) as GamepadNavigationController;
            if (nav == null) return;
            now.Clear();
            for (int i = 0; i < actions.Count; i++)
            {
                PadAction a = actions[i];
                try
                {
                    string label = a.Label(nav);
                    if (label == null) continue;
                    if (a.Key is object && a.Press != null && LazyInput.GetKeyDown(a.Key))
                    {
                        // A ação consome o botão inteiro: outras teclas do jogo no mesmo botão não disparam junto.
                        ClearButton(a.Key);
                        a.Press();
                        label = a.Label(nav);
                        if (label == null) continue;
                    }
                    if (label.Length > 0) now.Add(new KeyValuePair<string, string>(a.Icon(), label));
                }
                catch (Exception e) { a.OnError?.Invoke(e); }
            }
            bool changed = nav != top || now.Count != shown.Count;
            for (int i = 0; i < now.Count && !changed; i++) changed = now[i].Key != shown[i].Key || now[i].Value != shown[i].Value;
            if (!changed) return;
            shown.Clear();
            shown.AddRange(now);
            top = nav;
            RefreshBar(nav);
        }

        /// <summary>Tira do frame todas as teclas do jogo ligadas ao mesmo botão de <paramref name="key"/>.</summary>
        public static void ClearButton(GameKey key)
        {
            LazyInput.ClearKeyDown(key);
            List<GamepadBinding> all = LazyInput.GameBindings.gamepadBindings;
            GamepadBinding mine = null;
            for (int i = 0; i < all.Count && mine == null; i++) if (all[i].gameKey == key) mine = all[i];
            if (mine == null) return;
            for (int i = 0; i < all.Count; i++) if (all[i].gamepadButton == mine.gamepadButton) LazyInput.ClearKeyDown(all[i].gameKey);
        }

        // ---------------- barra ----------------

        private static void RefreshBar(GamepadNavigationController nav)
        {
            LazyButtonTipsStr back = borrowed;
            borrowed = null;
            if (back != null) RefreshM.Invoke(back, null);
            if (nav == null) return;
            if (!bars.TryGetValue(nav, out LazyButtonTipsStr bar) || bar == null) return;
            RefreshM.Invoke(bar, null);
        }

        private static void PostApplyTips(LazyButtonTipsStr __instance)
        {
            if (!Active) return;
            var nav = __instance.GetComponentInParent<GamepadNavigationController>(true);
            if (nav == null) return;
            bars[nav] = __instance;
            TextMeshProUGUI label = LabelOf(__instance);
            if (label == null || top == null || !top.gameObject.activeInHierarchy || shown.Count == 0) return;
            if (__instance == borrowed && nav != top)
            {
                // A janela de baixo reescreveu a barra emprestada: as dicas da de cima voltam.
                if (bars.TryGetValue(top, out LazyButtonTipsStr own) && own != null) label.text = LabelOf(own).text;
                return;
            }
            if (nav != top) return;
            string extra = "";
            foreach (KeyValuePair<string, string> t in shown) extra += (extra.Length > 0 ? Separator : "") + t.Key + t.Value;
            string text = label.text ?? "", back = LazyGameKeyTip.Back().ToString();
            int at = back.Length > 0 ? text.LastIndexOf(back, StringComparison.Ordinal) : -1;
            label.text = at >= 0 ? text.Substring(0, at) + extra + Separator + text.Substring(at) : text.Length > 0 ? text + Separator + extra : extra;
            if (OnScreen(__instance)) return;
            if (borrowed == null) borrowed = VisibleBar(nav);
            if (borrowed != null) LabelOf(borrowed).text = label.text;
        }

        private static TextMeshProUGUI LabelOf(LazyButtonTipsStr bar) => LabelField.GetValue(bar) as TextMeshProUGUI;

        /// <summary>
        /// Algumas janelas abertas por cima de outra (a escolha de item dos baús) têm a barra fora da tela, e a da janela de
        /// baixo continua à vista com as dicas dela: é nela que as da janela de cima aparecem, até ela fechar.
        /// </summary>
        private static LazyButtonTipsStr VisibleBar(GamepadNavigationController except)
        {
            foreach (KeyValuePair<GamepadNavigationController, LazyButtonTipsStr> kv in bars)
                if (kv.Key != null && kv.Key != except && kv.Value != null && kv.Value.gameObject.activeInHierarchy && LabelOf(kv.Value) != null && OnScreen(kv.Value)) return kv.Value;
            return null;
        }

        private static bool OnScreen(LazyButtonTipsStr bar)
        {
            var rt = (RectTransform)bar.transform;
            Vector3 c = rt.TransformPoint(rt.rect.center);
            return c.x > 0f && c.x < Screen.width && c.y > 0f && c.y < Screen.height;
        }
    }
}
