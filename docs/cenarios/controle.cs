// Controle simulado (só green): ACAO = "item" (foco num item do inventário, R3 abre e fecha o detalhe), "calendario"
// (LB/RB passam pela aba; dias, grupos e rolagem), "perk" (X pede o refund), "escolha" (Y troca a ordem; precisa da
// escolha de itens aberta), "pausa" (motivo do Save bloqueado no foco), "mapa" (cursor, LT/RT, A na setinha da igreja; termina na vista do interior),
// "vista" (com a vista aberta: andar, detalhe, porta, B até o mapa; termina no mundo aberto pelo RT), "vista-fim" (B até o mapa), "marcos" (o
// mapa dos marcos: direcional escolhe um, RT até o mundo e A lá dentro não teleporta), "termos" (segurar o analógico direito entra nos termos
// do tooltip), "historia" (segurar A abre a página na árvore), "menu" (menu do HUD+ inteiro pelo controle), "cursor"
// (analógico direito fora das janelas: mundo, medalhão e barras; precisa do hud-exterior-dia.cs) ou "mouse" (fecha a escolha de itens e o mapa dos marcos e volta ao mouse). O modo controle fica
// ligado no fim, para o print. O resultado começa com OK ou FALHOU.
using System.Collections;
using System.Linq;
using System.Text;
using HarmonyLib;
using LazyBearTechnology;
using UnityEngine;

public static class Snippet
{
    const string ACAO = "item";
    const string ITEM = "";
    const string ETAPA = "";   // para prints: "dentro" (termos, historia, menu), "inicio" (menu), "medalhao" ou "mundo" (cursor)

    static readonly StringBuilder log = new StringBuilder();
    static bool ok = true;

    static void Check(string what, bool good)
    {
        ok &= good;
        log.Append(good ? " · " : " · NÃO ").Append(what);
    }

    public static IEnumerator Run()
    {
        if (ACAO == "mouse")
        {
            var picker = LazyUI.GetWindow<UIMultiInventoryWindow>();
            if (picker.IsShown) { picker.Close(); yield return null; }
            var milestones = LazyUI.GetWindow<UIMapWindow>();
            if (milestones.IsShown) { milestones.Close(); yield return null; }
            PadSim.Off(true);
            yield return "OK gamepad=" + LazyInput.IsGamepadActive;
            yield break;
        }
        PadSim.On();
        IEnumerator body = ACAO == "item" ? Item() : ACAO == "calendario" ? Calendar() : ACAO == "perk" ? Perk() : ACAO == "escolha" ? Picker() : ACAO == "mapa" ? Map() : ACAO == "vista" ? View() : ACAO == "vista-fim" ? ViewEnd() : ACAO == "marcos" ? Milestones() : ACAO == "termos" ? Terms() : ACAO == "historia" ? Story() : ACAO == "menu" ? Menu() : ACAO == "cursor" ? StickCursor() : Pause();
        // Etapas aninhadas andam aqui, e não na ponte: exceção numa delas vira falha em vez de travar o pedido.
        var steps = new System.Collections.Generic.Stack<IEnumerator>();
        steps.Push(body);
        while (steps.Count > 0)
        {
            bool more;
            try { more = steps.Peek().MoveNext(); }
            catch (System.Exception e) { Check("exceção: " + e.GetType().Name + ": " + e.Message + " " + e.StackTrace, false); break; }
            if (!more) { steps.Pop(); continue; }
            if (steps.Peek().Current is IEnumerator inner) steps.Push(inner);
            else yield return steps.Peek().Current;
        }
        PadSim.Off(false);
        yield return (ok ? "OK" : "FALHOU") + log;
    }

    static IEnumerator Wait(int n) { for (int i = 0; i < n; i++) yield return null; }

    static CharacterWindow Window()
    {
        var w = LazyUI.GetWindow<CharacterWindow>();
        if (!w.IsShown) w.Open(new CharacterWindowData(MainGame.Instance.GameSave));
        return w;
    }

    static void Page(CharacterWindow w, CharacterWindowData.CharPage p) =>
        AccessTools.Method(typeof(CharacterWindow), "SwitchPage").Invoke(w, new object[] { p, false });

    static float TipHeight()
    {
        var tip = (UITooltip)AccessTools.Field(typeof(UITooltip), "instance").GetValue(null);
        return tip.gameObject.activeSelf ? ((RectTransform)tip.transform).rect.height : 0f;
    }

    /// <summary>O que o tooltip nativo mostra: tipos e textos dos widgets ligados.</summary>
    static string TipContent()
    {
        var tip = (UITooltip)AccessTools.Field(typeof(UITooltip), "instance").GetValue(null);
        return tip.gameObject.activeSelf ? string.Join("|", tip.GetComponentsInChildren<LazyWidgetBase>(false).Select(x => x.GetType().Name + ":" + string.Join(",", x.GetComponentsInChildren<TMPro.TMP_Text>(false).Select(t => t.text)))) : "";
    }

    static IEnumerator Item()
    {
        CharacterWindow w = Window();
        yield return Wait(10);
        Page(w, CharacterWindowData.CharPage.Main);
        yield return Wait(15);
        var cells = w.GetComponentsInChildren<UIItemCell>(false).Where(c => c.GamepadNavigationItem != null && c.DisplayingItem != null && !c.DisplayingItem.IsEmpty).ToList();
        UIItemCell cell = cells.FirstOrDefault(c => ITEM != "" && c.DisplayingItem.id.Contains(ITEM)) ?? cells.FirstOrDefault(c => { w.NavigationController.SetFocusedItem(c.GamepadNavigationItem); return ITEM == "" && c.DisplayingItem.Definition.isTool && GameBalance.Me.GetDataOrNull<CraftDef>(c.DisplayingItem.id) != null; }) ?? cells[0];
        w.NavigationController.SetFocusedItem(cell.GamepadNavigationItem);
        yield return Wait(30);
        float basic = TipHeight();
        log.Append(" " + cell.DisplayingItem.id + " barra=" + PadSim.Bar(w));
        Check("dica com o ícone de apertar o analógico", PadSim.Bar(w).Contains("stick-R_push"));
        yield return PadSim.Press(GamepadButton.RStick, 30);
        float full = TipHeight();
        Check("detalhe abre (" + basic + " → " + full + ")", full > basic);
        yield return PadSim.Press(GamepadButton.RStick, 30);
        Check("fecha (" + TipHeight() + ")", Mathf.Abs(TipHeight() - basic) < 1f);
        yield return PadSim.Press(GamepadButton.RStick, 30);
        yield return PadSim.Press(GamepadButton.DUp, 30);
        yield return PadSim.Press(GamepadButton.DDown, 30);
        log.Append(" · depois de sair e voltar " + TipHeight());
        w.NavigationController.SetFocusedItem(cells.First(c => c != cell).GamepadNavigationItem);
        yield return Wait(20);
        w.NavigationController.SetFocusedItem(cell.GamepadNavigationItem);
        yield return Wait(20);
        Check("volta ao básico ao mudar o foco", Mathf.Abs(TipHeight() - basic) < 1f);
        yield return PadSim.Press(GamepadButton.RStick, 30);
    }

    static object Tab() => Demo.Hud("CalendarTab");
    static bool Open() => (bool)Demo.Prop(Tab(), "IsOpen");
    static string State() => (string)AccessTools.Method(Tab().GetType(), "Describe").Invoke(Tab(), null);
    static string Cut(string s, string key) { int i = s.IndexOf(key); return i < 0 ? "-" : s.Substring(i, Mathf.Min(40, s.Length - i)).Split(' ')[0]; }

    static IEnumerator Calendar()
    {
        CharacterWindow w = Window();
        yield return Wait(15);
        Page(w, CharacterWindowData.CharPage.Main);
        yield return Wait(10);
        var order = new StringBuilder();
        int opened = 0;
        for (int i = 0; i < 7; i++)
        {
            yield return PadSim.Press(GamepadButton.RB, 8);
            if (Open()) opened++;
            order.Append(Open() ? "Calendar" : w.LastOpenedPage.ToString()).Append(">");
        }
        log.Append(" RB: " + order);
        Check("RB passa pela aba uma vez e volta a Main", opened == 1 && !Open() && w.LastOpenedPage == CharacterWindowData.CharPage.Main);
        yield return PadSim.Press(GamepadButton.LB, 15);
        Check("LB a partir da primeira abre o calendário", Open());
        string day = Cut(State(), "selected=");
        yield return PadSim.Press(GamepadButton.DLeft, 15);
        string before = Cut(State(), "selected=");
        Check("direcional troca o dia (" + day + " → " + before + ")", before != day);
        for (int i = 0; i < 12 && !PadSim.Bar(w).Contains("button-A"); i++) yield return PadSim.Press(GamepadButton.DLeft, 6);
        log.Append(" barra=" + PadSim.Bar(w));
        Check("barra do calendário", PadSim.Bar(w).Contains("arrows-LR"));
        if (PadSim.Bar(w).Contains("button-A"))
        {
            string g = State().Substring(State().IndexOf("grupos="));
            yield return PadSim.Press(GamepadButton.A, 15);
            string g2 = State().Substring(State().IndexOf("grupos="));
            Check("A abre/fecha o grupo", g != g2);
            yield return PadSim.Press(GamepadButton.A, 15);
            yield return PadSim.Press(GamepadButton.DDown, 10);
        }
        var content = w.GetComponentsInChildren<UnityEngine.UI.ScrollRect>(false).FirstOrDefault(s => s.name == "Journal" && s.transform.root != null);
        if (PadSim.Bar(w).Contains("stick-R_UD") && content != null)
        {
            float y = content.content.anchoredPosition.y;
            yield return PadSim.RightStick(y > 20f ? Vector2.up : Vector2.down, 15);
            Check("analógico rola o diário (" + y + " → " + content.content.anchoredPosition.y + ")", content.content.anchoredPosition.y != y);
        }
        Check("aba continua aberta", Open());
    }

    static IEnumerator Perk()
    {
        var zw = LazyUI.GetWindow<UIZombieWorkerWindow>();
        var nav = zw.GetComponent<GamepadNavigationController>();
        var refund = Demo.Plugin.GetType().Assembly.GetType("GK2ZombieRefund.Refund");
        var can = AccessTools.Method(refund, "CanRefund");
        var all = zw.GetComponentsInChildren<TalentLevelUpWidget>(false).Where(x => x.Data?.Def != null && x.Data.ZombieWgoData != null).ToList();
        var w = all.FirstOrDefault(x => (bool)can.Invoke(null, new object[] { x.Data.ZombieWgoData, x.Data.Def }));
        if (w == null) { Check("perk devolvível entre " + all.Count, false); yield break; }
        var item = w.GetComponentInChildren<GamepadNavigationItem>(true);
        if (item == null) { Check("perk navegável", false); yield break; }
        nav.ReinitItems(false);
        nav.SetFocusedItem(item);
        yield return Wait(30);
        log.Append(" " + w.Data.Def.id + " barra=" + PadSim.Bar(zw));
        Check("dica do refund com X", PadSim.Bar(zw).Contains("button-X"));
        yield return PadSim.Press(GamepadButton.X, 30);
        var d = LazyUI.GetWindow<UIDialogWindow>();
        Check("X abre a confirmação", d.IsShown);
        if (d.IsShown) { yield return PadSim.Press(GamepadButton.B, 30); Check("B cancela", !d.IsShown); }
        if (d.IsShown) d.Close();
        Check("nada foi devolvido", (bool)can.Invoke(null, new object[] { w.Data.ZombieWgoData, w.Data.Def }));
    }

    static IEnumerator Picker()
    {
        var w = LazyUI.GetWindow<UIMultiInventoryWindow>();
        if (!w.IsShown) { Check("escolha aberta", false); yield break; }
        yield return Wait(20);
        string bar = PadSim.Bar(w);
        log.Append(" barra=" + bar);
        Check("dica da ordem com Y", bar.Contains("button-Y"));
        yield return PadSim.Press(GamepadButton.Y, 20);
        Check("Y troca a ordem (" + PadSim.Bar(w) + ")", PadSim.Bar(w) != bar);
        Check("janela continua aberta", w.IsShown);
        yield return PadSim.Press(GamepadButton.DRight, 15);
        var f = w.GetComponent<GamepadNavigationController>().FocusedItem;
        Check("foco num item da seção", f != null && f.GetComponent<UIItemCell>() != null);
    }

    // ---------- mapa ----------

    static System.Type T(string name) => Demo.Plugin.GetType().Assembly.GetType("GK2Map." + name);
    static object Zoom() => AccessTools.Property(T("MapZoom"), "Shown").GetValue(null);
    static object V() => AccessTools.Property(T("PlaceView"), "Current").GetValue(null);
    static int Level() => (int)AccessTools.Field(Demo.Module("Map").GetType(), "ZoomIndex").GetValue(Demo.Module("Map"));
    static MapVirtualCursor Cursor() => (MapVirtualCursor)Demo.Prop(Zoom(), "Cursor");
    static int Depth() => ((ICollection)AccessTools.Field(T("PlaceView"), "stack").GetValue(V())).Count;
    static Vector3 Focus() => (Vector3)Demo.Prop(V(), "Focus");
    static string PlaceOf() { object p = Demo.Prop(V(), "Place"); return AccessTools.Field(p.GetType(), "ZoneId").GetValue(p) + "/" + AccessTools.Field(p.GetType(), "Outdoor").GetValue(p); }

    static IEnumerator AimArrow(string zone)
    {
        object z = Zoom();
        object place = ((IEnumerable)AccessTools.Field(T("MapZoom"), "places").GetValue(z)).Cast<object>().FirstOrDefault(p => (string)AccessTools.Field(p.GetType(), "ZoneId").GetValue(p) == zone);
        if (place == null) { Check("setinha de " + zone, false); yield break; }
        var arrow = (Vector2)AccessTools.Field(place.GetType(), "MapPos").GetValue(place);
        var scroll = (UnityEngine.UI.ScrollRect)Demo.Prop(z, "Scroll");
        scroll.content.anchoredPosition = (Vector2)AccessTools.Method(T("MapZoom"), "Clamp").Invoke(z, new object[] { -arrow * (float)Demo.Prop(z, "Zoom") });
        yield return null;
        Vector3 at = ((RectTransform)Demo.Prop(z, "Map")).TransformPoint(arrow);
        Cursor().SetPosition(new Vector3(at.x, at.y, Cursor().transform.position.z));
        yield return Wait(12);
    }

    static IEnumerator Map()
    {
        CharacterWindow w = Window();
        yield return Wait(10);
        AccessTools.Property(T("MapZoom"), "VirtualMouse").SetValue(null, null);   // de cenários de mouse
        Page(w, CharacterWindowData.CharPage.Map);
        yield return Wait(25);
        string bar = PadSim.Bar(w);
        log.Append(" barra=" + bar);
        Check("zoom com LT/RT na barra", bar.Contains("button-LT") && bar.Contains("button-RT"));
        Check("sem dicas da aba anterior", !bar.Contains("button-X"));
        Vector2 from = Cursor().transform.position;
        yield return PadSim.LeftStick(Vector2.right, 15);
        var mouse = (Vector2)AccessTools.Property(T("MapZoom"), "Mouse").GetValue(null);
        Check("o mod segue o cursor do jogo (" + from + " → " + mouse + ")", mouse.x > from.x && (mouse - (Vector2)Cursor().transform.position).magnitude < 1f);
        for (int i = 0; i < 4 && Level() > 1; i++) yield return PadSim.Press(GamepadButton.LT, 15);
        int lv = Level();
        yield return PadSim.Press(GamepadButton.RT, 20);
        int near = Level();
        yield return PadSim.Press(GamepadButton.LT, 20);
        Check("RT aproxima e LT afasta (" + lv + ", " + near + ", " + Level() + ")", near == lv + 1 && Level() == lv);
        yield return AimArrow("church");
        bar = PadSim.Bar(w);
        log.Append(" na setinha=" + bar);
        Check("A na barra sobre a setinha", bar.Contains("button-A"));
        yield return PadSim.Press(GamepadButton.A, 45);
        Check("A abre o interior", V() != null);
    }

    static IEnumerator AimTarget(bool door)
    {
        System.Type pi = T("PlaceInspect");
        yield return Wait(45);
        var vp = (RectTransform)Demo.Prop(V(), "Viewport");
        foreach (object c in ((IEnumerable)AccessTools.Field(pi, "Candidates").GetValue(null)).Cast<object>().ToList())
        {
            if ((AccessTools.Field(c.GetType(), "Door").GetValue(c) != null) != door) continue;
            if (!(bool)AccessTools.Method(pi, "TryRect").Invoke(null, new[] { c })) continue;
            Vector2 at = ((Rect)AccessTools.Field(c.GetType(), "Rect").GetValue(c)).center;
            if (!RectTransformUtility.RectangleContainsScreenPoint(vp, at, null)) continue;
            Cursor().SetPosition(new Vector3(at.x, at.y, Cursor().transform.position.z));
            yield return Wait(20);
            string action = AccessTools.Property(pi, "AtCursor").GetValue(null).ToString();
            if (door ? action == "Enter" || action == "Leave" : action == "Details") { log.Append(" · alvo " + action); yield break; }
        }
        Check(door ? "porta à vista" : "objeto com detalhe à vista", false);
    }

    static IEnumerator View()
    {
        CharacterWindow w = Window();
        if (V() == null) { Check("vista aberta", false); yield break; }
        yield return PadSim.Press(GamepadButton.DUp, 15);
        Check("direcional não escolhe marco escondido", ((MapPageWidget)Demo.Prop(Zoom(), "Widget")).CurrentSelected == null);
        Vector3 f = Focus();
        yield return PadSim.RightStick(Vector2.down, 15);
        if (Focus() == f) yield return PadSim.RightStick(Vector2.up, 15);
        Check("analógico direito anda (" + f + " → " + Focus() + ")", Focus() != f);
        yield return AimTarget(true);
        log.Append(" barra=" + PadSim.Bar(w));
        string was = PlaceOf();
        yield return PadSim.Press(GamepadButton.A, 40);
        Check("A atravessa a porta (" + was + " → " + (V() != null ? PlaceOf() : "-") + ")", V() != null && PlaceOf() != was && Depth() == 1);
        yield return PadSim.Press(GamepadButton.B, 40);
        Check("B volta um passo", V() != null && PlaceOf() == was && Depth() == 0);
        yield return PadSim.Press(GamepadButton.B, 30);
        Check("B volta ao mapa com a janela aberta", V() == null && w.IsShown && Zoom() != null);
        for (int i = 0; i < 4 && V() == null; i++)
        {
            yield return AimArrow("home");
            yield return PadSim.Press(GamepadButton.RT, 25);
        }
        Check("RT no zoom máximo desce ao mundo", V() != null);
        if (V() == null) yield break;
        yield return AimTarget(false);
        string basic = TipContent();
        log.Append(" barra=" + PadSim.Bar(w));
        yield return PadSim.Press(GamepadButton.A, 25);
        string full = TipContent();
        yield return PadSim.Press(GamepadButton.A, 25);
        Check("A abre e fecha o detalhe (" + basic + " → " + full + ")", full != basic && TipContent() == basic);
        yield return PadSim.Press(GamepadButton.A, 25);   // aberto, para o print
    }

    // ---------- termos, história, menu e cursor ----------

    static object Tips() => Demo.Hud("Tooltips");
    static string TipsState() => (string)AccessTools.Method(Tips().GetType(), "Describe").Invoke(Tips(), null);
    static int Pinned() => ((ICollection)AccessTools.Field(AccessTools.Field(Tips().GetType(), "Stack").GetValue(Tips()).GetType(), "Pinned").GetValue(AccessTools.Field(Tips().GetType(), "Stack").GetValue(Tips()))).Count;
    static bool Ring(Component w, out float fill)
    {
        var t = w.GetComponentsInChildren<Transform>(false).FirstOrDefault(x => x.name == "GK2Shared.PadRing");
        fill = t != null ? t.GetChild(0).GetComponent<UnityEngine.UI.Image>().fillAmount : -1f;
        return t != null;
    }

    static IEnumerator Terms()
    {
        CharacterWindow w = Window();
        yield return Wait(10);
        Page(w, CharacterWindowData.CharPage.Main);
        yield return Wait(15);
        var cell = w.GetComponentsInChildren<UIItemCell>(false).Where(c => c.GamepadNavigationItem != null && c.DisplayingItem != null && !c.DisplayingItem.IsEmpty)
            .OrderByDescending(c => (GameBalance.Me.GetDataOrNull<CraftDef>(c.DisplayingItem.id) != null ? 2 : 0) + (c.DisplayingItem.Definition.isTool ? 1 : 0)).FirstOrDefault()   /* com receita há detalhe e termos */;
        w.NavigationController.SetFocusedItem(cell.GamepadNavigationItem);
        yield return Wait(30);
        log.Append(" " + cell.DisplayingItem.id + " barra=" + PadSim.Bar(w));
        Check("anel à mostra", Ring(w, out float f0) && f0 == 0f);
        yield return PadSim.Press(GamepadButton.RStick, 25);
        Check("toque abre o detalhe e não entra nos termos", Pinned() == 0 && TipHeight() > 130f);
        yield return PadSim.Press(GamepadButton.RStick, 25);
        yield return PadSim.Hold(GamepadButton.RStick, 0.25f, 0);
        Ring(w, out float half);
        Check("anel enche (" + half.ToString("0.00") + ")", half > 0.2f && half < 0.9f);
        yield return Wait(20);
        if (TipHeight() > 130f) yield return PadSim.Press(GamepadButton.RStick, 25);
        yield return PadSim.Hold(GamepadButton.RStick, 0.8f, 25);
        string s1 = TipsState();
        Check("segurar entra nos termos", Pinned() == 1 && s1.Contains("transient=GK2Hud_Transient"));
        log.Append(" barra=" + PadSim.Bar(w));
        yield return PadSim.Press(GamepadButton.A, 25);
        Check("A entra na bolha do termo (" + Pinned() + ")", Pinned() == 2);
        string before = TipsState();
        yield return PadSim.Press(GamepadButton.DRight, 25);
        Check("direcional troca o termo", TipsState() != before);
        Check("janela e aba não mudaram", w.IsShown && w.LastOpenedPage == CharacterWindowData.CharPage.Main);
        if (ETAPA == "dentro") yield break;
        yield return PadSim.Press(GamepadButton.B, 25);
        Check("B volta uma bolha", Pinned() == 1 && w.IsShown);
        yield return PadSim.Press(GamepadButton.B, 25);
        Check("B sai e o tooltip volta", Pinned() == 0 && w.IsShown && TipHeight() > 0f);
    }

    static IEnumerator Story()
    {
        CharacterWindow w = Window();
        yield return Wait(10);
        Page(w, CharacterWindowData.CharPage.QuestTree);
        yield return Wait(40);
        object q = Demo.Hud("Quests");
        string State() => (string)AccessTools.Method(q.GetType(), "Describe").Invoke(q, null);
        log.Append(" barra=" + PadSim.Bar(w));
        Check("anel na barra", Ring(w, out _));
        yield return PadSim.Hold(GamepadButton.A, 0.9f, 40);
        Check("segurar A abre a página", !State().Contains("selected=-") && Pinned() >= 1);
        var info = LazyUI.GetWindow<UIQuestInfoWindow>();
        Check("sem a janela do jogo", !info.IsShown);
        if (ETAPA == "dentro") yield break;
        yield return PadSim.Press(GamepadButton.B, 40);
        Check("B fecha a página e mantém a janela", State().Contains("selected=-") && w.IsShown);
        yield return PadSim.Press(GamepadButton.A, 30);
        Check("toque no A abre a janela do jogo", info.IsShown);
        if (info.IsShown) { yield return PadSim.Press(GamepadButton.B, 30); if (info.IsShown) info.Close(); }
    }

    static IEnumerator Menu()
    {
        var p = LazyUI.GetWindow<UIGamePauseWindow>();
        p.Open(null);
        yield return Wait(30);
        var nav = p.GetComponent<GamepadNavigationController>();
        for (int i = 0; i < 12 && nav.FocusedItem?.name != "GK2HudPlus_Menu"; i++) yield return PadSim.Press(GamepadButton.DDown, 8);
        Check("direcional chega ao botão do HUD+", nav.FocusedItem?.name == "GK2HudPlus_Menu");
        yield return PadSim.Press(GamepadButton.A, 40);
        var win = Object.FindObjectsByType<LazyWidgetBase>(FindObjectsSortMode.None).FirstOrDefault(x => x.GetType().Name == "HudPlusWindow");
        Check("A abre o menu", win != null && win.gameObject.activeInHierarchy);
        if (win == null) yield break;
        var n = win.GetComponent<GamepadNavigationController>();
        string Caption() => ((TMPro.TMP_Text)AccessTools.Field(AccessTools.Field(win.GetType(), "preview").GetValue(win).GetType(), "caption").GetValue(AccessTools.Field(win.GetType(), "preview").GetValue(win))).text;
        string Row() => n.FocusedItem != null ? n.FocusedItem.name : "-";
        log.Append(" primeiro=" + Row() + " '" + Caption() + "'");
        Check("descrição com ícone do controle", Caption().Contains("<sprite"));
        if (ETAPA == "inicio") yield break;
        string first = Row(), c0 = Caption();
        yield return PadSim.Press(GamepadButton.DDown, 10);
        Check("direcional desce e troca a prévia", Caption() != c0);
        object host = AccessTools.Field(win.GetType(), "host").GetValue(win);
        string On() => string.Join("", ((IEnumerable)Demo.Prop(host, "Features")).Cast<object>().Select(f => ((BepInEx.Configuration.ConfigEntry<bool>)AccessTools.Field(f.GetType(), "Toggle").GetValue(f)).Value ? "1" : "0"));
        string on = On();
        yield return PadSim.Press(GamepadButton.DRight, 20);
        string off = On();
        yield return PadSim.Press(GamepadButton.DLeft, 20);
        if (On() != on) yield return PadSim.Press(GamepadButton.DRight, 20);
        Check("direita/esquerda liga e desliga e volta (" + on + " " + off + " " + On() + ")", off != on && On() == on);
        Check("foco continua na linha", n.FocusedItem != null && Caption() != c0);
        int seen = 0;
        string last = "";
        for (int i = 0; i < 30; i++)
        {
            yield return PadSim.Press(GamepadButton.DDown, 5);
            if (Caption() == last) break;
            last = Caption();
            seen++;
        }
        Check("chega ao fim da lista (" + seen + " linhas, '" + last + "')", seen > 12);
        if (ETAPA == "dentro") yield break;
        yield return PadSim.Press(GamepadButton.B, 30);
        Check("B fecha e volta à pausa", p.IsShown && !win.gameObject.activeInHierarchy);
        p.Close();
    }

    static string Where() { var t = Demo.Plugin.GetType().Assembly.GetType("GK2Hud.PadCursor"); return AccessTools.Property(t, "Visible").GetValue(null) + "@" + AccessTools.Field(t, "pos").GetValue(null); }
    static Vector2 Pos() => (Vector2)AccessTools.Field(Demo.Plugin.GetType().Assembly.GetType("GK2Hud.PadCursor"), "pos").GetValue(null);

    /// <summary>Leva o cursor ao ponto só com o analógico.</summary>
    static IEnumerator Steer(Vector2 to)
    {
        PadSim.SetRightStick((to - Pos()).normalized);
        yield return null;
        yield return null;
        for (int i = 0; i < 240 && (to - Pos()).magnitude >= 8f; i++)
        {
            Vector2 d = to - Pos();
            PadSim.SetRightStick(d.normalized * Mathf.Clamp(d.magnitude / 300f, 0.25f, 1f));
            yield return null;
        }
        PadSim.SetRightStick(Vector2.zero);
        yield return null;
        log.Append(" · cursor a " + (to - Pos()).magnitude.ToString("0") + " px do alvo");
    }

    static IEnumerator StickCursor()
    {
        foreach (string f in new[] { "Tooltips", "HudInfo", "WorldHover", "Wheel" }) AccessTools.Property(Demo.Hud(f).GetType(), "VirtualMouse").SetValue(Demo.Hud(f), null);
        if (Pinned() > 0) yield return PadSim.Press(GamepadButton.B, 10);
        yield return PadSim.LeftStick(Vector2.down, 2);
        Check("escondido antes de mexer", Where().StartsWith("False"));
        yield return PadSim.RightStick(Vector2.right, 10);
        Check("aparece com o analógico (" + Where() + ")", Where().StartsWith("True"));
        var drawn = Object.FindObjectsByType<Canvas>(FindObjectsSortMode.None).FirstOrDefault(c => c.name == "GK2Hud_PadCursor");
        Check("desenhado acima do HUD", drawn != null && drawn.sortingOrder > 600);
        var wheel = (RectTransform)AccessTools.Field(Demo.Hud("Wheel").GetType(), "wheel").GetValue(Demo.Hud("Wheel"));
        if (ETAPA != "mundo")
        {
            yield return Steer(wheel.TransformPoint(wheel.rect.center));
            yield return Wait(60);
            Check("popup da semana no medalhão", TipContent().Length > 0);
            if (ETAPA == "medalhao") yield break;
            var bar = (RectTransform)AccessTools.Field(Demo.Hud("HudInfo").GetType(), "barRect").GetValue(Demo.Hud("HudInfo"));
            yield return Steer(bar.TransformPoint(bar.rect.center));
            yield return Wait(25);
            string hud = (string)AccessTools.Method(Demo.Hud("HudInfo").GetType(), "Describe").Invoke(Demo.Hud("HudInfo"), null);
            Check("números nas barras", hud.Contains("ativo=True"));
        }
        object world = Demo.Hud("WorldHover"), targets = AccessTools.Field(world.GetType(), "Targets").GetValue(world);
        string Target() => (string)AccessTools.Method(world.GetType(), "Describe").Invoke(world, null);
        bool found = false;
        foreach (object t in ((IEnumerable)Demo.Prop(targets, "All")).Cast<object>().ToList())
        {
            var r = (Rect)AccessTools.Field(t.GetType(), "BodyRect").GetValue(t);
            if (r.width <= 0f || r.center.x < 300 || r.center.x > 1700 || r.center.y < 200 || r.center.y > 800) continue;
            yield return Steer(r.center);
            yield return Wait(60);
            if (!Target().Contains("showing=True")) continue;
            found = true;
            break;
        }
        Check("tooltip no mundo (" + Target().Split(' ')[0] + ")", found);
        yield return PadSim.Press(GamepadButton.RStick, 30);
        Check("apertar fixa a bolha com detalhe", Pinned() == 1);
        if (ETAPA == "mundo") yield break;
        yield return PadSim.Press(GamepadButton.B, 20);
        Check("B fecha", Pinned() == 0);
        yield return PadSim.LeftStick(Vector2.down, 50);
        Check("some ao andar (" + Where() + ")", Where().StartsWith("False"));
    }

    static IEnumerator Milestones()
    {
        AccessTools.Property(T("MapZoom"), "VirtualMouse").SetValue(null, null);
        var w = LazyUI.GetWindow<UIMapWindow>();
        w.Open(new MapPageWidgetData(MainGame.Instance.GameSave, true, ""));
        yield return Wait(30);
        Check("zoom na barra", PadSim.Bar(w).Contains("button-RT"));
        for (int i = 0; i < 4 && Level() > 1; i++) yield return PadSim.Press(GamepadButton.LT, 15);
        // O direcional é lido como tecla segurada; o simulador só aperta: chama a mesma navegação.
        foreach (Vector2 d in new[] { Vector2.left, Vector2.right, Vector2.up, Vector2.down })
            if (w.MapPageWidget.NavigateMilestones(d)) break;
        yield return Wait(50);
        Check("marco escolhido", w.MapPageWidget.CurrentSelected != null);
        string bar = PadSim.Bar(w);
        log.Append(" barra=" + bar);
        Check("A continua do jogo no marco", bar.Contains("button-A") && !bar.Contains(LLBase.L("action_inspect")));
        Vector3 at = MainGame.PlayerController.transform.position;
        for (int i = 0; i < 4 && V() == null; i++) yield return PadSim.Press(GamepadButton.RT, 25);
        if (V() == null) { log.Append(" · fora das regiões conhecidas, não desce"); w.Close(); yield break; }
        Check("sem dica de marcos na vista", !PadSim.Bar(w).Contains("arrows"));
        Cursor().SetPosition(new Vector3(700f, 300f, Cursor().transform.position.z));
        yield return Wait(15);
        yield return PadSim.Press(GamepadButton.A, 40);
        Check("A na vista não teleporta", w.IsShown && (MainGame.PlayerController.transform.position - at).magnitude < 1f);
        for (int i = 0; i < 5 && V() != null; i++) yield return PadSim.Press(GamepadButton.B, 25);
        for (int i = 0; i < 4 && Level() > 1; i++) yield return PadSim.Press(GamepadButton.LT, 15);
        yield return Wait(20);
        Check("volta ao mapa", V() == null && w.IsShown);
        Check("marco solto na volta", w.MapPageWidget.CurrentSelected == null && !PadSim.Bar(w).Contains("button-A"));
    }

    static IEnumerator ViewEnd()
    {
        CharacterWindow w = Window();
        for (int i = 0; i < 5 && V() != null; i++) yield return PadSim.Press(GamepadButton.B, 25);
        Check("de volta ao mapa", V() == null && w.IsShown);
        for (int i = 0; i < 4 && Level() > 1; i++) yield return PadSim.Press(GamepadButton.LT, 15);
        Check("zoom normal", Level() == 1);
        yield return PadSim.Press(GamepadButton.B, 20);
        Check("B fecha a janela", !w.IsShown);
    }

    static IEnumerator Pause()
    {
        PlayerController pc = MainGame.PlayerController;
        foreach (bool blocked in new[] { true, false })
        {
            if (blocked) pc.SetControlTakenType(TakenControlType.ByFlow, isEnabled: false);
            var p = LazyUI.GetWindow<UIGamePauseWindow>();
            p.Open(null);
            yield return Wait(30);
            var f = p.GetComponent<GamepadNavigationController>().FocusedItem;
            Check((blocked ? "bloqueado" : "livre") + ": foco em " + (f != null ? f.name : "-"), f != null && f.name == "GK2Saves_Save");
            Check("motivo visível=" + (TipHeight() > 0f), (TipHeight() > 0f) == blocked);
            if (blocked) { yield return PadSim.Press(GamepadButton.DDown, 20); Check("some ao sair do botão", TipHeight() <= 0f); p.Close(); pc.SetControlTakenType(TakenControlType.ByFlow, isEnabled: true); yield return Wait(10); }
        }
    }
}
