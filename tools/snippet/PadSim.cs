using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using LazyBearTechnology;
using UnityEngine;

/// <summary>
/// Controle simulado para os cenários (o green não tem um ligado): força o modo controle do jogo e injeta botões depois
/// do <c>LazyInput.Update</c>, com todas as teclas do jogo ligadas àquele botão, como um controle de verdade faria.
/// </summary>
public static class PadSim
{
    private static Harmony harmony;
    private static GamepadButton next;
    private static Vector2 stick, leftStick;
    private static readonly AccessTools.FieldRef<LazyInput, List<GameKey>> Pressed = AccessTools.FieldRefAccess<LazyInput, List<GameKey>>("pressedKeys");
    private static readonly AccessTools.FieldRef<LazyInput, Vector2> Direction2 = AccessTools.FieldRefAccess<LazyInput, Vector2>("direction2");

    private static readonly AccessTools.FieldRef<LazyInput, Vector2> Direction = AccessTools.FieldRefAccess<LazyInput, Vector2>("direction");

    public static void On()
    {
        LazyInput.ForceGamepadActivityState(true);
        LazyInput.NotifyInputChanged();
        if (harmony != null) return;
        harmony = new Harmony("padsim." + Guid.NewGuid());
        harmony.Patch(AccessTools.Method(typeof(LazyInput), "Update"), postfix: new HarmonyMethod(typeof(PadSim), nameof(Inject)));
    }

    /// <summary>Solta a injeção; <paramref name="mouse"/> também devolve o jogo ao mouse.</summary>
    public static void Off(bool mouse)
    {
        harmony?.UnpatchSelf();
        harmony = null;
        if (mouse) LazyInput.ClearGamepadActivityState();
    }

    /// <summary>Aperta o botão por um frame e espera a tela assentar.</summary>
    public static IEnumerator Press(GamepadButton b, int settle = 12)
    {
        next = b;
        for (int i = 0; i < settle; i++) yield return null;
    }

    private static GamepadButton held;
    private static readonly AccessTools.FieldRef<LazyInput, List<GameKey>> Holded = AccessTools.FieldRefAccess<LazyInput, List<GameKey>>("holdedKeys");

    /// <summary>Aperta e segura o botão por <paramref name="seconds"/> e espera a tela assentar.</summary>
    public static IEnumerator Hold(GamepadButton b, float seconds, int settle = 12)
    {
        next = held = b;
        float until = Time.unscaledTime + seconds;
        while (Time.unscaledTime < until) yield return null;
        held = null;
        for (int i = 0; i < settle; i++) yield return null;
    }

    private static IEnumerable<GameKey> KeysOf(GamepadButton b) => LazyInput.GameBindings.gamepadBindings.Where(x => x.gamepadButton == b).Select(x => x.gameKey);

    /// <summary>Segura o analógico direito por <paramref name="frames"/> frames.</summary>
    public static IEnumerator RightStick(Vector2 dir, int frames)
    {
        stick = dir;
        for (int i = 0; i < frames; i++) yield return null;
        stick = Vector2.zero;
        yield return null;
    }

    /// <summary>Deixa o analógico direito nesta posição até a próxima chamada (zero = solto).</summary>
    public static void SetRightStick(Vector2 dir) => stick = dir;

    /// <summary>Segura o analógico esquerdo por <paramref name="frames"/> frames (só a direção, sem a navegação por foco).</summary>
    public static IEnumerator LeftStick(Vector2 dir, int frames)
    {
        leftStick = dir;
        for (int i = 0; i < frames; i++) yield return null;
        leftStick = Vector2.zero;
        yield return null;
    }

    private static void Inject(LazyInput __instance)
    {
        if (stick != Vector2.zero) Direction2(__instance) = stick;
        if (leftStick != Vector2.zero) Direction(__instance) = leftStick;
        if (!(held is null))
            foreach (GameKey k in KeysOf(held)) if (!Holded(__instance).Contains(k)) Holded(__instance).Add(k);
        if (next is null) return;
        foreach (GameKey k in KeysOf(next))
            if (!Pressed(__instance).Contains(k)) Pressed(__instance).Add(k);
        next = null;
    }

    /// <summary>Texto da barra de dicas à mostra na janela.</summary>
    public static string Bar(Component window) =>
        string.Join(" | ", window.GetComponentsInChildren<LazyButtonTipsStr>(false).Select(t => ((TMPro.TextMeshProUGUI)AccessTools.Field(typeof(LazyButtonTipsStr), "label").GetValue(t)).text));
}
