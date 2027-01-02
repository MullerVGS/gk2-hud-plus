// GK2Saves (só green): salva pela pausa com o controle simulado e diz o que estava na tela no último quadro desenhado antes de
// o jogo parar para gravar (a tela congela nele durante o save): a moldura de seleção e a janela não podem aparecer.
using System.Collections;
using System.Diagnostics;
using HarmonyLib;
using LazyBearTechnology;
using UnityEngine;
using Object = UnityEngine.Object;

public static class Snippet
{
    static string drawn = "-", atSave;
    static readonly Stopwatch clock = new Stopwatch();
    static bool watching;

    static string Screen()
    {
        var d = Object.FindFirstObjectByType<GamepadDynamicSelector>();
        var r = (RectTransform)AccessTools.Field(typeof(GamepadDynamicSelector), "selectorRectTransform").GetValue(d);
        return "moldura=" + r.gameObject.activeInHierarchy + " pausa=" + LazyUI.GetWindow<UIGamePauseWindow>().gameObject.activeInHierarchy;
    }

    static IEnumerator Watch()
    {
        var end = new WaitForEndOfFrame();
        while (watching) { yield return end; drawn = Screen(); }
    }

    static void BeforeSave() { atSave = drawn; clock.Restart(); }
    static void AfterSave() => clock.Stop();

    public static IEnumerator Run()
    {
        var h = new Harmony("quadro." + System.Guid.NewGuid());
        h.Patch(AccessTools.Method(typeof(SaveSystem), nameof(SaveSystem.Save)), new HarmonyMethod(typeof(Snippet), nameof(BeforeSave)), new HarmonyMethod(typeof(Snippet), nameof(AfterSave)));
        PadSim.On();
        watching = true;
        var host = Object.FindFirstObjectByType<GUIElements>();
        host.StartCoroutine(Watch());
        yield return PadSim.Press(GamepadButton.Start, 40);
        yield return PadSim.Press(GamepadButton.A, 60);
        watching = false;
        h.UnpatchSelf();
        PadSim.Off(true);
        bool ok = atSave == "moldura=False pausa=False";
        yield return (ok ? "OK" : "FALHOU") + " na tela durante o save: " + (atSave ?? "não salvou") + " · gravação " + clock.ElapsedMilliseconds + " ms";
    }
}
