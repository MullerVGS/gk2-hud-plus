// Prova do modelo de ciclo da oficina (green, muda o save: recarregar depois): troca a fila das bancadas com zumbi, abastece a esteira de entrada e esvazia a de saída a cada quadro, e cronometra os inícios de craft.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

public static class Snippet
{
    const float SEGUNDOS = 270f;
    const float VEZES = 7f;

    public static IEnumerator Run()
    {
        var gs = MainGame.Instance.GameSave;
        var benches = gs.conveyorSystemData.workbenchElements.Where(b => b.WgoData.Worker is ZombieWgoData).ToList();
        var plano = new Dictionary<string, Queue<string>> { ["conveyor_furnace_t1"] = new Queue<string>(new[] { "conv_iron_kit_1", "conv_glass" }), ["conveyor_assemblybench_t2"] = new Queue<string>(new[] { "conv_wooden_kit_1", "conv_box_iron_ingot" }) };
        benches = benches.OrderByDescending(b => b.WgoData.AttachedWorkbenchExtensions.Any(g => gs.worldData.GetWgoData(g).id.EndsWith("hammer"))).ToList();
        var usado = new Dictionary<object, CraftDef>(); var starts = new Dictionary<object, List<float>>(); var was = new Dictionary<object, bool>();
        foreach (var b in benches)
        {
            var cc = b.WgoData.CraftComponent; string id = plano[b.WgoData.id].Dequeue();
            foreach (var q in cc.CraftElementsQueue.ToList()) cc.CraftElementsQueue.Remove(q);
            b.WgoData.CraftableObjectCraftInventory.Data.Inventory.ToList().ForEach(i => b.WgoData.CraftableObjectCraftInventory.RemoveItemById(i.id, i.Count));
            cc.Status = CraftComponentStatus.Finished;
            var def = GameBalance.Me.GetData<CraftDef>(id); usado[b] = def;
            cc.AddToQueue(new CraftElement(def.id, 50, new List<NeedItemData>(def.needItems), new CraftParamsData(def.id, b.WgoData)));
            starts[b] = new List<float>(); was[b] = false;
        }
        float old = Time.timeScale; Time.timeScale = VEZES; float t = 0f;
        while (t < SEGUNDOS)
        {
            yield return null; t += Time.deltaTime;
            foreach (var b in benches)
            {
                var w = b.WgoData; var inv = w.CraftableObjectCraftInventory.Data;
                if (w.CraftComponent.IsStarted && !was[b]) starts[b].Add(t);
                was[b] = w.CraftComponent.IsStarted;
                foreach (var g in b.connectedOutWgoDataUniqueId) { var c = gs.worldData.GetWgoData(g); foreach (var i in c.Inventory.Data.Inventory.ToList()) c.Inventory.RemoveItemById(i.id, i.Count); }
                var falta = usado[b].needItems.Where(n => !inv.HasItemQuantityInInventory(n.id, n.GetCount(w))).Select(n => n.id).ToList();
                if (falta.Count == 0) falta = usado[b].needItems.Select(n => n.id).ToList();
                int k = 0;
                foreach (var g in b.connectedInWgoDataUniqueId)
                {
                    var c = gs.worldData.GetWgoData(g); string quer = falta[k++ % falta.Count];
                    foreach (var i in c.Inventory.Data.Inventory.ToList()) if (i.id != quer) c.Inventory.RemoveItemById(i.id, i.Count);
                    if (c.Inventory.Data.Inventory.Count == 0) c.Inventory.AddItemsToInventory(new List<Item> { new Item(quer, 1) });
                }
            }
        }
        Time.timeScale = old;
        var sb = new StringBuilder();
        foreach (var b in benches)
            sb.AppendLine(usado[b].id + " in " + b.connectedInWgoDataUniqueId.Count + " out " + b.connectedOutWgoDataUniqueId.Count + " maestria " + ((ZombieWgoData)b.WgoData.Worker).GetMasteryLevelForTalentBranch(b.WgoData.Definition.talent, usado[b]) + "/" + usado[b].talentLock + " status " + b.WgoData.CraftComponent.Status + " inícios " + string.Join(" ", starts[b].Select(x => x.ToString("0.0"))));
        yield return sb.ToString();
    }
}
