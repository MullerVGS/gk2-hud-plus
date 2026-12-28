using System;
using HarmonyLib;
using LazyBearTechnology;

// Troca o idioma do jogo em memória (sem gravar configurações) — só no green, para ver textos em outra língua. Volte com LANG = "en".
public static class Snippet
{
    const string LANG = "pt-br";

    public static object Run()
    {
        LLBase.LoadLanguageResource(LANG);
        // O que o jogo faz ao trocar o idioma nas opções (UIGameSettingsWindow), menos gravar: refaz rótulos e fontes.
        ((Delegate)AccessTools.Field(typeof(GameSettings), "OnLanguageChanged").GetValue(null))?.DynamicInvoke();
        GUIElements.Instance.UpdateLocalizedLabels();
        TextStyleComponent.RefreshAll();
        return "idioma: " + LLBase.CurrentLang + " | ui_crafted_at = " + LLBase.L("ui_crafted_at") + " | energy = " + LLBase.L("energy") + " | insanity = " + LLBase.L("insanity");
    }
}
