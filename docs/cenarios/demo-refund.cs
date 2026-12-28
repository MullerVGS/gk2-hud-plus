using System.Collections;
using System.Linq;
using System.Reflection;
using BepInEx.Bootstrap;
using HarmonyLib;
using LazyBearTechnology;
using UnityEngine;
using UnityEngine.EventSystems;

// Demo do clipe "Refund": abre a árvore de perks de um zumbi, o cursor para num perk comprado (o tooltip ganha a dica do
// refund), o clique direito abre o diálogo nativo e o "No" fecha sem devolver nada. FIM = "meio" para com o diálogo aberto.
public static class Snippet
{
    static string PREFIXO = "ztalent";   // perks com nome e descrição antes dos de +1
    static string FIM = "";

    public static IEnumerator Run()
    {
        var ch = LazyUI.GetWindow<CharacterWindow>();
        if (ch != null && ch.IsShown) ch.Close();
        var zw = LazyUI.GetWindow<UIZombieWorkerWindow>();
        if (zw.IsShown) zw.Close();
        yield return null;
        // Perk que dá para devolver agora (a mesma regra do mod); o do save avança com o jogo, então nada de nome fixo.
        MethodInfo can = AccessTools.Method(Chainloader.PluginInfos["mullervgs.gk2.hudplus"].Instance.GetType().Assembly.GetType("GK2ZombieRefund.Refund"), "CanRefund");
        var system = MainGame.ZombieSystemData;
        var options = (from z in system.zombieOnSceneWgoIds.Select(system.GetZombie)
                       where z != null
                       from branch in z.talentData
                       where branch?.studiedLevelUps != null && MainGame.Instance.GameSave.knowledgeSystem.IsTalentBranchUnlocked(branch.id)
                       from id in branch.studiedLevelUps
                       let def = GameBalance.Me.GetDataOrNull<TalentLevelUpDef>(id)
                       where def != null && z.IsTalentLevelUpStudied(id) && (bool)can.Invoke(null, new object[] { z, def })
                       orderby id.StartsWith(PREFIXO) descending, id, z.Name
                       select new { z, branch = branch.id, id }).ToList();
        if (options.Count == 0) throw new System.Exception("nenhum perk devolvível no save");
        var pick = options[0];
        typeof(UIZombieWorkerWindow).GetField("lastOpenedPerksTab", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, true);
        var data = new UIZombieWorkerWindowData(pick.z);
        data.ZombieProgressionWidgetData.SwitchTalent(pick.branch);
        zw.Open(data);
        yield return Demo.Wait(1.0f);
        var node = zw.GetComponentsInChildren<TalentLevelUpWidget>().FirstOrDefault(t => t.Data?.Def?.id == pick.id);
        if (node == null) throw new System.Exception("perk " + pick.id + " não está na árvore");
        Vector2 at = Demo.Center(node.transform);
        Demo.Mouse(at + new Vector2(-220, 140));
        yield return Demo.Wait(0.5f);
        yield return Demo.HoverOn(node.gameObject, 0.8f, 1.8f);
        Demo.Click(node.gameObject, PointerEventData.InputButton.Right);
        yield return Demo.Wait(1.6f);
        if (!LazyUI.GetWindow<UIDialogWindow>().IsShown) throw new System.Exception("o clique direito em " + pick.id + " não abriu o diálogo");
        if (FIM == "meio") { yield return "diálogo aberto"; yield break; }
        var dialog = LazyUI.GetWindow<UIDialogWindow>();
        var no = dialog.GetComponentsInChildren<UIDialogWindowButton>(false).Skip(1).FirstOrDefault()?.GetComponentInChildren<LazyButton>();
        if (no != null)
        {
            yield return Demo.Glide(Demo.Center(no.transform) + new Vector2(3, 5), 0.6f);
            yield return Demo.Wait(0.3f);
            no.onClick.Invoke();
        }
        yield return Demo.Wait(0.8f);
        Demo.Mouse(null);
        yield return "demo refund ok";
    }
}
