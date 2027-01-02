using System;
using System.Collections;
using System.Collections.Generic;
using GK2Shared;
using HarmonyLib;
using LazyBearTechnology;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GK2Hud.Calendar
{
    /// <summary>
    /// Aba "Calendário" na janela do TAB (<c>CharacterWindow</c>), depois de "Mapa". O botão é uma cópia do prefab de
    /// aba do próprio jogo (<c>CharPageTabButton</c>) e a página é nossa (<see cref="CalendarPage"/>). A janela só conhece
    /// as páginas do enum <c>CharPage</c> e grava a última aberta no save (<c>PlayerData.lastOpenedPage</c>): por isso
    /// <c>LastOpenedPage</c> nunca recebe valor nosso. Ao abrir o calendário escondemos a página nativa atual; ao clicar
    /// numa aba nativa (ou fechar a janela) o patch em <c>SwitchPage</c> fecha o calendário e força o redesenho, mesmo
    /// que a aba clicada seja a <c>LastOpenedPage</c>.
    /// Controle: LB/RB passam pela aba (ela fica entre a última e a primeira nativas), direcional ou analógico esquerdo
    /// para os lados troca o dia, para cima e para baixo escolhe um grupo do diário, A abre e fecha o grupo e o analógico
    /// direito rola. Com a aba aberta os outros botões não chegam à página nativa escondida.
    /// </summary>
    internal sealed class CalendarTab : IDisposable
    {
        internal static CalendarTab Current;

        private const string ButtonName = "GK2Hud.CalendarPage_Button";
        private const float AttachRetry = 1f;
        private const float RefreshInterval = 0.25f;

        private CharacterWindow window;
        private CharPageTabButton button;
        private CharPageTabButton lastNativeButton;
        private CalendarPage page;
        private bool open;
        private string lang;
        private float nextAttach, nextRefresh;
        private bool loggedError;
        private readonly PadAction[] pad;

        public CalendarTab(Harmony harmony)
        {
            Current = this;
            harmony.Patch(AccessTools.Method(typeof(CharacterWindow), "SwitchPage"), prefix: new HarmonyMethod(typeof(CalendarTab), nameof(SwitchPagePrefix)));
            harmony.Patch(AccessTools.Method(typeof(CharacterWindow), nameof(CharacterWindow.Hide)), prefix: new HarmonyMethod(typeof(CalendarTab), nameof(HidePrefix)));
            harmony.Patch(AccessTools.Method(typeof(CharacterWindow), nameof(CharacterWindow.Redraw)), postfix: new HarmonyMethod(typeof(CalendarTab), nameof(RedrawPostfix)));
            harmony.Patch(AccessTools.Method(typeof(CharacterWindow), nameof(CharacterWindow.OnPressedNextTab)), prefix: new HarmonyMethod(typeof(CalendarTab), nameof(NextTabPrefix)));
            harmony.Patch(AccessTools.Method(typeof(CharacterWindow), nameof(CharacterWindow.OnPressedPrevTab)), prefix: new HarmonyMethod(typeof(CalendarTab), nameof(PrevTabPrefix)));
            harmony.Patch(AccessTools.DeclaredMethod(typeof(CharacterWindow), "PrintTips", new[] { typeof(GamepadNavigationItem) }), prefix: new HarmonyMethod(typeof(CalendarTab), nameof(PrintTipsPrefix)));
            pad = new[]
            {
                Tip(() => Pad.Icon(GameKey.Dpad, "-LR"), () => CalendarL10n.T("pad_day"), ReadPad),
                Tip(() => Pad.Icon(GameKey.Select), () => page.PadGroup != null ? LLBase.L("tip_unfold") : null),
                Tip(() => Pad.Icon(GameKey.RightStickAsGameKey), () => page.CanScroll ? CalendarL10n.T("journal") : null),
            };
            foreach (PadAction a in pad) Pad.Register(a);
        }

        /// <summary>Dica na barra da janela enquanto o calendário está aberto; os botões são lidos em <see cref="ReadPad"/>.</summary>
        private PadAction Tip(Func<string> icon, Func<string> label, Action poll = null) => new PadAction
        {
            Icon = icon, Poll = poll, Label = nav => IsOpen && window != null && nav.gameObject == window.gameObject ? label() : null,
            OnError = e => HudModule.Instance?.Guard.Report("CalendarTab", e, "controle"),
        };

        private static readonly AccessTools.FieldRef<Dictionary<Type, LazyWidgetBase>> WindowsCache =
            AccessTools.StaticFieldRefAccess<Dictionary<Type, LazyWidgetBase>>(AccessTools.Field(typeof(LazyUI), "windowsCache"));

        /// <summary>
        /// A janela sem procurar na cena: <c>LazyUI.GetWindow</c> faz <c>FindObjectsOfType</c> e loga erro quando ela
        /// não existe (menu principal). Fonte: o cache do LazyUI (preenchido quando o jogo abre a janela) ou o postfix do Redraw.
        /// </summary>
        private CharacterWindow FindWindow()
        {
            if (seenWindow != null) return seenWindow;
            try
            {
                Dictionary<Type, LazyWidgetBase> cache = WindowsCache();
                if (cache != null && cache.TryGetValue(typeof(CharacterWindow), out LazyWidgetBase w) && w != null) return (CharacterWindow)w;
            }
            catch (Exception) { }
            return null;
        }

        private CharacterWindow seenWindow;

        private static void RedrawPostfix(CharacterWindow __instance)
        {
            CalendarTab t = Current;
            if (t == null || __instance == null) return;
            t.seenWindow = __instance;
            if (t.window != __instance)
            {
                t.nextAttach = 0f;
                try { t.EnsureAttached(); }   // abre já com a aba (sem esperar o próximo Update)
                catch (Exception ex) { HudModule.Log.LogWarning("calendário: montar no Redraw: " + ex.Message); }
            }
            t.FitBar();
            t.fitAgain = true;   // com as medidas finais do quadro
        }

        public bool IsOpen => open && page != null;

        /// <summary>
        /// A barra com uma aba a mais. A cada redesenho da janela o jogo apaga o separador (a gema) da última aba dele, e as
        /// destravadas podem ter mudado.
        /// </summary>
        private void FitBar()
        {
            if (button == null || fit == null) return;
            CharPageTabButton last = LastNative();
            lastNativeButton = last;
            SetSeparator(last, true);
            fit.Apply();
            fitPad = Pad.Active;
        }

        public void Dispose()
        {
            foreach (PadAction a in pad) Pad.Unregister(a);
            try
            {
                if (open && window != null && window.IsShown)
                {
                    // Descarregado com o calendário aberto: devolve a janela à página nativa em que estava.
                    Close();
                    SwitchPageM.Invoke(window, new object[] { window.LastOpenedPage, false });
                }
            }
            catch (Exception ex) { HudModule.Log.LogWarning("calendário: restaurar a página nativa: " + ex.Message); }
            Detach();
            if (Current == this) Current = null;
        }

        public void Update()
        {
            try
            {
                float now = Time.unscaledTime;
                if (!EnsureAttached()) return;
                if (LLBase.CurrentLang != lang)
                {
                    lang = LLBase.CurrentLang;
                    SetLabel();
                    page.Restyle();
                }
                if (window.IsShown && (fitAgain || fitPad != Pad.Active))   // o X só existe no mouse
                {
                    fitAgain = false;
                    FitBar();
                }
                if (open && now >= nextRefresh && window.IsShown)
                {
                    nextRefresh = now + RefreshInterval;
                    page.Refresh();
                }
                if (open && window.IsShown) page.Tick();   // colunas vizinhas da faixa, aos poucos
                else WeekStrip.WarmUp(0.5);                // arte dos cartões decodificada antes da primeira abertura
            }
            catch (Exception ex)
            {
                if (!loggedError) HudModule.Log.LogError("calendário: " + ex);
                loggedError = true;
            }
        }

        // ---------------- patches ----------------

        private static void SwitchPagePrefix(CharacterWindow __instance, ref bool checkCurrent)
        {
            CalendarTab t = Current;
            if (t == null || !t.open || t.window != __instance) return;
            t.Close();
            checkCurrent = false;   // a aba clicada pode ser a LastOpenedPage, que estava escondida
        }

        private static void HidePrefix(CharacterWindow __instance)
        {
            CalendarTab t = Current;
            if (t != null && t.open && t.window == __instance) t.Close();
        }

        // ---------------- controle ----------------

        private static bool NextTabPrefix(CharacterWindow __instance, ref bool __result) => !StepTab(__instance, 1, ref __result);

        private static bool PrevTabPrefix(CharacterWindow __instance, ref bool __result) => !StepTab(__instance, -1, ref __result);

        /// <summary>O calendário fica depois da última aba nativa destravada e antes da primeira; no resto o jogo decide.</summary>
        private static bool StepTab(CharacterWindow w, int dir, ref bool handled)
        {
            CalendarTab t = Current;
            if (t == null || t.window != w || t.button == null || t.page == null) return false;
            CharacterWindowData.CharPage first = EdgePage(w, 1), last = EdgePage(w, -1);
            if (first == CharacterWindowData.CharPage.Undefined) return false;
            if (!t.open && w.LastOpenedPage != (dir > 0 ? last : first)) return false;
            if (LazyInput.IsGamepadActive) LazyAudio.PlayAndForget("tab_click");
            if (t.open) SwitchPageM.Invoke(w, new object[] { dir > 0 ? first : last, false });
            else t.OnClick();
            return handled = true;
        }

        private static readonly System.Reflection.MethodInfo SwitchPageM = AccessTools.Method(typeof(CharacterWindow), "SwitchPage");
        private static readonly AccessTools.FieldRef<CharacterWindow, Dictionary<CharacterWindowData.CharPage, LazyWidgetBase>> PagesRef =
            AccessTools.FieldRefAccess<CharacterWindow, Dictionary<CharacterWindowData.CharPage, LazyWidgetBase>>("pages");

        /// <summary>Primeira (1) ou última (-1) aba nativa destravada, na ordem do enum, como o LB/RB do jogo.</summary>
        private static CharacterWindowData.CharPage EdgePage(CharacterWindow w, int dir)
        {
            int n = PagesRef(w).Count;
            for (int i = dir > 0 ? 1 : n; i >= 1 && i <= n; i += dir)
                if (!MainGame.Instance.GameSave.knowledgeSystem.IsCharTabLocked((CharacterWindowData.CharPage)i)) return (CharacterWindowData.CharPage)i;
            return CharacterWindowData.CharPage.Undefined;
        }

        /// <summary>A barra nativa fala da página escondida: com o calendário aberto sobra o "Back", e as dicas dele entram pelo <see cref="Pad"/>.</summary>
        private static bool PrintTipsPrefix(CharacterWindow __instance)
        {
            CalendarTab t = Current;
            if (t == null || !t.open || t.window != __instance) return true;
            TipsRef(__instance)?.Print(LazyGameKeyTip.Back());
            return false;
        }

        private static readonly AccessTools.FieldRef<CharacterWindow, LazyButtonTipsStr> TipsRef =
            AccessTools.FieldRefAccess<CharacterWindow, LazyButtonTipsStr>("lazyButtonTips");

        /// <summary>Lê os botões antes da janela e tira do frame os que agiriam na página nativa escondida.</summary>
        private void ReadPad()
        {
            int dx = Down(GameKey.DpadRight, GameKey.Right) ? 1 : Down(GameKey.DpadLeft, GameKey.Left) ? -1 : 0;
            int dy = Down(GameKey.DpadDown, GameKey.Down) ? 1 : Down(GameKey.DpadUp, GameKey.Up) ? -1 : 0;
            bool select = LazyInput.GetKeyDown(GameKey.Select);
            foreach (GameKey k in Swallowed) Pad.ClearButton(k);
            if (dx != 0 && page.StepSelected(dx)) LazyAudio.PlayAndForget("gui_hover_light");
            else if (dy != 0 && page.StepGroup(dy)) LazyAudio.PlayAndForget("gui_hover_light");
            else if (select && page.PadGroup != null) { LazyAudio.PlayAndForget("gui_click"); page.ToggleGroup(page.PadGroup); }
            page.PadScroll(LazyInput.GetDirection2().y * Time.unscaledDeltaTime);
        }

        private static readonly GameKey[] Swallowed =
        {
            GameKey.DpadLeft, GameKey.DpadRight, GameKey.DpadUp, GameKey.DpadDown, GameKey.Left, GameKey.Right, GameKey.Up, GameKey.Down,
            GameKey.Select, GameKey.ItemMove, GameKey.MoveAllItemsFromPlayer, GameKey.PrevSubTab, GameKey.NextSubTab,
        };

        private static bool Down(GameKey a, GameKey b) => LazyInput.GetKeyDown(a) || LazyInput.GetKeyDown(b);

        // ---------------- montagem ----------------

        private bool EnsureAttached()
        {
            if (seenWindow == null && !ReferenceEquals(seenWindow, null)) seenWindow = null;   // destruída (troca de cena)
            if (window != null && window == FindWindow() && button != null && page != null) return true;
            float now = Time.unscaledTime;
            if (now < nextAttach) return false;
            nextAttach = now + AttachRetry;
            CharacterWindow w = FindWindow();
            if (window != null || button != null || page != null) Detach();
            if (w == null || !CalendarModel.Ready) return false;
            Traverse t = Traverse.Create(w);
            CharPageTabButton prefab = t.Field("charPageTabButtonPrefab").GetValue<CharPageTabButton>();
            GameObject parent = t.Field("charPageTabButtonParent").GetValue<GameObject>();
            var buttons = t.Field("pagesButtons").GetValue<Dictionary<CharacterWindowData.CharPage, CharPageTabButton>>();
            Transform pages = w.transform.Find("Content/Pages");
            if (prefab == null || parent == null || buttons == null || buttons.Count == 0 || pages == null)
            {
                if (!loggedError) HudModule.Log.LogWarning("calendário: estrutura do CharacterWindow não encontrada.");
                loggedError = true;
                return false;
            }
            for (int i = parent.transform.childCount - 1; i >= 0; i--)
                if (parent.transform.GetChild(i).name == ButtonName) Object.DestroyImmediate(parent.transform.GetChild(i).gameObject);
            CalendarPage.DestroyOrphans(pages);

            window = w;
            lang = LLBase.CurrentLang;
            page = CalendarPage.Create(w, pages);
            if (page == null) { Detach(); return false; }

            GameObject go = Object.Instantiate(prefab.gameObject, parent.transform, false);
            go.name = ButtonName;
            go.SetActive(true);
            button = go.GetComponent<CharPageTabButton>();
            button.Init(CalendarL10n.T("tab"), OnClick, isLastTab: true);
            button.UpdateState(false);
            nativeButtons = buttons;
            fit = new TabBarFit(w, parent);
            FitBar();
            loggedError = false;
            return true;
        }

        private Dictionary<CharacterWindowData.CharPage, CharPageTabButton> nativeButtons;
        private TabBarFit fit;
        private bool fitPad, fitAgain;

        /// <summary>A última aba do jogo à mostra (as travadas ficam escondidas).</summary>
        private CharPageTabButton LastNative()
        {
            CharPageTabButton last = null;
            int idx = -1;
            foreach (CharPageTabButton b in nativeButtons.Values)
                if (b != null && b.gameObject.activeSelf && b.transform.GetSiblingIndex() > idx) { idx = b.transform.GetSiblingIndex(); last = b; }
            return last;
        }

        private static void SetSeparator(CharPageTabButton b, bool on)
        {
            GameObject sep = b != null ? Traverse.Create(b).Field("rightSeparator").GetValue<GameObject>() : null;
            if (sep != null) sep.SetActive(on);
        }

        private void SetLabel()
        {
            if (button == null) return;
            Traverse.Create(button).Field("tabName").SetValue(CalendarL10n.T("tab"));
            button.SetLabel();
            FitBar();
        }

        private void Detach()
        {
            open = false;
            if (button != null) Object.Destroy(button.gameObject);
            SetSeparator(lastNativeButton, false);
            fit?.Restore();
            fit = null;
            nativeButtons = null;
            if (page != null) page.Destroy();
            if (window != null) { try { window.RefreshCharPageTabButtonParentContentFitter(); } catch (Exception) { } }
            button = null;
            lastNativeButton = null;
            page = null;
            window = null;
        }

        // ---------------- abrir/fechar ----------------

        private void OnClick()
        {
            if (open || window == null || page == null) return;
            Traverse t = Traverse.Create(window);
            var pages = t.Field("pages").GetValue<Dictionary<CharacterWindowData.CharPage, LazyWidgetBase>>();
            var buttons = t.Field("pagesButtons").GetValue<Dictionary<CharacterWindowData.CharPage, CharPageTabButton>>();
            if (pages != null && pages.TryGetValue(window.LastOpenedPage, out LazyWidgetBase current) && current != null) current.Hide();
            if (buttons != null) foreach (CharPageTabButton b in buttons.Values) b?.UpdateState(false);
            CloseContextMenu();
            button.UpdateState(true);
            open = true;
            page.Show();
            nextRefresh = Time.unscaledTime + RefreshInterval;
            FitBar();
            if (LazyInput.IsGamepadActive)
            {
                window.NavigationController.ReinitItems(focusOnFirstActive: false);   // solta o foco da página escondida
                PrintTipsPrefix(window);
            }
        }

        private void Close()
        {
            if (!open) return;
            open = false;
            if (page != null) page.Hide();
            if (button != null) button.UpdateState(false);
        }

        private static void CloseContextMenu()
        {
            UIContextMenuWindow menu = LazyUI.GetWindow<UIContextMenuWindow>();
            if (menu != null && menu.IsShown) menu.Close();
        }

        /// <summary>Para os cenários: abre o calendário como um clique na aba.</summary>
        internal void TestOpen(int? selectDay = null)
        {
            OnClick();
            if (selectDay.HasValue) page?.Select(selectDay.Value);
        }

        internal void TestHover(int? day) => page?.Select(day ?? -1);

        internal void TestOffset(int offset) => page?.SelectOffset(offset);

        internal void TestGroup(string kind) => page?.ToggleGroup(kind);

        internal void TestJournalScroll(int y) => page?.ScrollJournal(y);

        internal void TestScroll(int dx) => page?.ScrollBy(dx, 0);

        internal string Describe() => $"window={(window != null ? window.name : "-")} shown={(window != null && window.IsShown)} open={open} " +
                                      $"last={(window != null ? window.LastOpenedPage.ToString() : "-")} page={(page != null ? page.Describe() : "-")}";
    }
}
