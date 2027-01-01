// Controle simulado (só green): ACAO = "item" (foco num item do inventário, R3 abre e fecha o detalhe), "calendario"
// (LB/RB passam pela aba; dias, grupos e rolagem), "perk" (X pede o refund), "escolha" (Y troca a ordem; precisa da
// escolha de itens aberta), "pausa" (motivo do Save bloqueado no foco) ou "mouse" (fecha a escolha de itens e volta ao mouse). O modo controle fica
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
            PadSim.Off(true);
            yield return "OK gamepad=" + LazyInput.IsGamepadActive;
            yield break;
        }
        PadSim.On();
        IEnumerator body = ACAO == "item" ? Item() : ACAO == "calendario" ? Calendar() : ACAO == "perk" ? Perk() : ACAO == "escolha" ? Picker() : Pause();
        while (body.MoveNext()) yield return body.Current;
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

    static IEnumerator Item()
    {
        CharacterWindow w = Window();
        yield return Wait(10);
        Page(w, CharacterWindowData.CharPage.Main);
        yield return Wait(15);
        var cells = w.GetComponentsInChildren<UIItemCell>(false).Where(c => c.GamepadNavigationItem != null && c.DisplayingItem != null && !c.DisplayingItem.IsEmpty).ToList();
        UIItemCell cell = cells.FirstOrDefault(c => ITEM != "" && c.DisplayingItem.id.Contains(ITEM)) ?? cells.FirstOrDefault(c => { w.NavigationController.SetFocusedItem(c.GamepadNavigationItem); return ITEM == "" && c.DisplayingItem.Definition.isTool; }) ?? cells[0];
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
