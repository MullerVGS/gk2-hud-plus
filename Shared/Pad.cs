using System;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using LazyBearTechnology;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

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
        /// <summary>
        /// Segundos segurando até <see cref="Press"/> (0 = ao apertar). Em volta do ícone da barra um anel enche enquanto o
        /// botão está apertado, como o do pular cena do jogo; o anel vazio à mostra já diz que é de segurar. Soltar antes
        /// chama <see cref="Tap"/>: o toque curto continua valendo o que já valia.
        /// </summary>
        public float Hold { get; set; }
        public Action Tap { get; set; }
        /// <summary>Com esta ação disponível, só valem e só aparecem na barra as exclusivas e o "Back".</summary>
        public bool Exclusive { get; set; }
        /// <summary>Chamado a cada frame em que a ação está disponível, antes dos botões (telas que leem a entrada sozinhas).</summary>
        public Action Poll { get; set; }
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
        private struct Tip
        {
            public string Icon, Label;
            public PadAction Hold;   // a ação, se for de segurar
            public bool Same(Tip o) => Icon == o.Icon && Label == o.Label && Hold == o.Hold;
        }

        private static readonly List<Tip> shown = new List<Tip>();
        private static readonly List<Tip> now = new List<Tip>();
        private static readonly List<KeyValuePair<PadAction, string>> available = new List<KeyValuePair<PadAction, string>>();
        private static bool exclusive;
        private static PadAction holding;
        private static float holdSince;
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
            holding = null;
            exclusive = false;
            PadRing.DestroyAll();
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
            if (!Active) { holding = null; PadRing.HideAll(); return; }
            var nav = NavField.GetValue(__instance) as GamepadNavigationController;
            if (nav == null) return;
            bool only = Collect(nav);
            bool acted = false;
            for (int i = 0; i < available.Count; i++)
            {
                PadAction a = available[i].Key;
                try
                {
                    a.Poll?.Invoke();
                    acted |= Handle(a);
                }
                catch (Exception e) { a.OnError?.Invoke(e); }
            }
            if (holding != null && !available.Exists(x => x.Key == holding)) holding = null;
            if (acted) only = Collect(nav);   // a ação mudou a tela: a barra já sai certa neste frame

            now.Clear();
            for (int i = 0; i < available.Count; i++)
            {
                PadAction a = available[i].Key;
                if (available[i].Value.Length == 0) continue;
                string icon = a.Icon();
                now.Add(new Tip { Icon = a.Hold > 0f ? PadRing.Room + icon + PadRing.Room : icon, Label = available[i].Value, Hold = a.Hold > 0f ? a : null });
            }
            bool changed = nav != top || only != exclusive || now.Count != shown.Count;
            for (int i = 0; i < now.Count && !changed; i++) changed = !now[i].Same(shown[i]);
            if (changed)
            {
                shown.Clear();
                shown.AddRange(now);
                top = nav;
                exclusive = only;
                RefreshBar(nav);
            }
            DrawRings(nav);
        }

        /// <summary>As ações que a janela tem agora; verdadeiro quando há uma exclusiva (e aí só as exclusivas ficam).</summary>
        private static bool Collect(GamepadNavigationController nav)
        {
            available.Clear();
            bool only = false;
            for (int i = 0; i < actions.Count; i++)
            {
                PadAction a = actions[i];
                try
                {
                    string label = a.Label(nav);
                    if (label == null) continue;
                    available.Add(new KeyValuePair<PadAction, string>(a, label));
                    only |= a.Exclusive;
                }
                catch (Exception e) { a.OnError?.Invoke(e); }
            }
            if (only) available.RemoveAll(x => !x.Key.Exclusive);
            return only;
        }

        private static bool Handle(PadAction a)
        {
            if (a.Key is null || a.Press == null) return false;
            if (holding == a)
            {
                if (LazyInput.GetKey(a.Key))
                {
                    if (Time.unscaledTime - holdSince < a.Hold) return false;
                    holding = null;
                    a.Press();
                    return true;
                }
                holding = null;
                a.Tap?.Invoke();
                return true;
            }
            if (!LazyInput.GetKeyDown(a.Key)) return false;
            // A ação consome o botão inteiro: outras teclas do jogo no mesmo botão não disparam junto.
            ClearButton(a.Key);
            if (a.Hold > 0f)
            {
                holding = a;
                holdSince = Time.unscaledTime;
                return false;
            }
            a.Press();
            return true;
        }

        private static void DrawRings(GamepadNavigationController nav)
        {
            int n = 0;
            TextMeshProUGUI label = null;
            if (bars.TryGetValue(nav, out LazyButtonTipsStr bar) && bar != null) label = LabelOf(borrowed != null ? borrowed : bar);
            for (int i = 0; i < shown.Count && label != null; i++)
            {
                if (shown[i].Hold == null) continue;
                float fill = holding == shown[i].Hold ? Mathf.Clamp01((Time.unscaledTime - holdSince) / shown[i].Hold.Hold) : 0f;
                PadRing.Draw(n++, label, label.text.IndexOf(shown[i].Icon + shown[i].Label, StringComparison.Ordinal), fill);
            }
            PadRing.HideFrom(n);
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
            foreach (Tip t in shown) extra += (extra.Length > 0 ? Separator : "") + t.Icon + t.Label;
            string text = label.text ?? "", back = LazyGameKeyTip.Back().ToString();
            int at = back.Length > 0 ? text.LastIndexOf(back, StringComparison.Ordinal) : -1;
            if (exclusive) label.text = extra + (back.Length > 0 ? Separator + back : "");
            else label.text = at >= 0 ? text.Substring(0, at) + extra + Separator + text.Substring(at) : text.Length > 0 ? text + Separator + extra : extra;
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

    /// <summary>
    /// Anel em volta do ícone de um botão de segurar, na barra de dicas: trilho apagado sempre à mostra e o preenchimento
    /// por cima, no sentido do relógio. O mesmo desenho do anel de pular cena do jogo (<c>titlescreen-skip_progress-bar</c>), mas
    /// claro: o dele é escuro porque tem um fundo próprio, e some sobre o cenário.
    /// </summary>
    internal static class PadRing
    {
        /// <summary>Folga no texto dos dois lados do ícone, para o anel não encostar no vizinho.</summary>
        public const string Room = "<space=5>";

        private const string Name = "GK2Shared.PadRing";
        private const int Size = 25, Thick = 2;
        private static readonly Color Track = new Color(1f, 0.91f, 0.66f, 0.4f), Full = new Color(1f, 0.83f, 0.33f, 1f);

        private static readonly List<Image> rings = new List<Image>();   // o preenchimento; o trilho é o pai
        private static Sprite sprite;

        public static void Draw(int n, TextMeshProUGUI label, int tipAt, float fill)
        {
            while (rings.Count <= n) rings.Add(null);
            Image ring = rings[n];
            if (ring == null || ring.transform.parent.parent != label.transform)
            {
                if (ring != null) UnityEngine.Object.Destroy(ring.transform.parent.gameObject);
                rings[n] = ring = Create(label.transform);
            }
            GameObject go = ring.transform.parent.gameObject;
            Vector3 at = default;
            bool on = tipAt >= 0 && Center(label, tipAt, out at);
            if (on)
            {
                // Centro do sprite na grade de arte.
                Vector3 local = label.transform.InverseTransformPoint(at);
                ((RectTransform)go.transform).anchoredPosition = new Vector2(Mathf.Floor(local.x) + 0.5f, Mathf.Floor(local.y) + 0.5f) - label.rectTransform.rect.center;
                if (ring.fillAmount != fill) ring.fillAmount = fill;
            }
            if (go.activeSelf != on) go.SetActive(on);
        }

        public static void HideFrom(int n)
        {
            for (int i = n; i < rings.Count; i++)
                if (rings[i] != null && rings[i].transform.parent.gameObject.activeSelf) rings[i].transform.parent.gameObject.SetActive(false);
        }

        public static void HideAll() => HideFrom(0);

        public static void DestroyAll()
        {
            foreach (Image r in rings) if (r != null) UnityEngine.Object.Destroy(r.transform.parent.gameObject);
            rings.Clear();
            if (sprite != null)
            {
                UnityEngine.Object.Destroy(sprite.texture);
                UnityEngine.Object.Destroy(sprite);
            }
            sprite = null;
        }

        /// <summary>O primeiro sprite do texto a partir de <paramref name="tipAt"/> (índice no texto com as marcas).</summary>
        private static bool Center(TextMeshProUGUI label, int tipAt, out Vector3 at)
        {
            at = default;
            TMP_TextInfo info = label.textInfo;
            if (info == null) return false;
            for (int i = 0; i < info.characterCount && i < info.characterInfo.Length; i++)
            {
                TMP_CharacterInfo c = info.characterInfo[i];
                if (c.elementType != TMP_TextElementType.Sprite || c.index < tipAt) continue;
                at = label.transform.TransformPoint((c.bottomLeft + c.topRight) * 0.5f);
                return true;
            }
            return false;
        }

        private static Image Create(Transform parent)
        {
            Image track = Make(Name, parent, Track);
            Image fill = Make("Fill", track.transform, Full);
            fill.type = Image.Type.Filled;
            fill.fillMethod = Image.FillMethod.Radial360;
            fill.fillOrigin = (int)Image.Origin360.Top;
            fill.fillClockwise = true;
            fill.fillAmount = 0f;
            return fill;
        }

        private static Image Make(string name, Transform parent, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform));
            var rt = (RectTransform)go.transform;
            rt.SetParent(parent, false);
            rt.anchorMin = rt.anchorMax = rt.pivot = new Vector2(0.5f, 0.5f);
            rt.anchoredPosition = Vector2.zero;
            rt.sizeDelta = new Vector2(Size, Size);
            Image img = go.AddComponent<Image>();
            img.sprite = sprite != null ? sprite : sprite = Art();
            img.color = color;
            img.raycastTarget = false;
            return img;
        }

        private static Sprite Art()
        {
            var tex = new Texture2D(Size, Size, TextureFormat.RGBA32, false) { filterMode = FilterMode.Point, wrapMode = TextureWrapMode.Clamp, name = Name };
            var px = new Color32[Size * Size];
            float c = (Size - 1) * 0.5f, outer = Size * 0.5f, inner = outer - Thick;
            for (int y = 0; y < Size; y++)
                for (int x = 0; x < Size; x++)
                {
                    float d = Mathf.Sqrt((x - c) * (x - c) + (y - c) * (y - c));
                    px[y * Size + x] = d <= outer && d > inner ? new Color32(255, 255, 255, 255) : new Color32(0, 0, 0, 0);
                }
            tex.SetPixels32(px);
            tex.Apply(false, true);
            return Sprite.Create(tex, new Rect(0, 0, Size, Size), new Vector2(0.5f, 0.5f), 50f);
        }
    }
}
