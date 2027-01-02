// Prova no green (muda o save: recarregar depois) das lições do planejador: monta uma forja com Carvão, Carvão e Argila em fila na mesma esteira, uma vez com a esteira acabando na entrada e outra passando por ela até um baú, e relata o que a bancada pegou e o que ficou parado.
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public static class Snippet
{
    static readonly List<Wgo> feitos = new List<Wgo>();
    static Wgo Poe(string id, int x, int y, int rot, string var, bool forja = false)
    {
        var gs = MainGame.PlayerController.CurrentGameScene; var def = GameBalance.Me.conveyorWgosCache[id];
        var p = new Vector3(-106.88f + .64f * (forja ? x - .125f : x), MainGame.PlayerController.transform.position.y, -413.1f + .6f * (forja ? y - .5f : y + .5f));
        var d = new ConveyorWgoData(def.conveyorType, id, p, gs.Id);
        d.MainWgoPartData.variationId = var; d.MainWgoPartData.rotationIndex = rot;
        var w = gs.AddWgoData(d); feitos.Add(w); return w;
    }
    static string Inv(WgoData d) => string.Join("+", d.Inventory.Data.Inventory.Select(i => i.id + "x" + i.Count));

    public static IEnumerator Run()
    {
        string r = "";
        foreach (bool passa in new[] { false, true })
        {
            feitos.Clear();
            var a = Poe("conveyor_cell", -1, -11, 2, "single"); var b = Poe("conveyor_cell", -1, -10, 2, "single"); var c = Poe("conveyor_cell", -1, -9, passa ? 3 : 2, "single");
            Wgo d = null, bau = null;
            if (passa) { d = Poe("conveyor_cell", 0, -9, 3, "single"); bau = Poe("conveyor_chest_t1", 1, -9, 0, "conveyor_cell"); }
            var f = Poe("conveyor_furnace_t1", -3, -8, 1, "conveyor_furnace_t1", true);
            for (int i = 0; i < 20; i++) yield return null;
            foreach (var w in feitos.ToList()) ConveyorBuildPointer.ConnectConveyorElement(w);
            var fd = (ConveyorWgoData)f.Data; var def = GameBalance.Me.GetData<CraftDef>("conv_brick");
            fd.CraftComponent.AddToQueue(new CraftElement(def.id, 5, new List<NeedItemData>(def.needItems), new CraftParamsData(def.id, fd)));
            c.Data.Inventory.AddItemsToInventory(new List<Item> { new Item("coal", 1) }); b.Data.Inventory.AddItemsToInventory(new List<Item> { new Item("coal", 1) }); a.Data.Inventory.AddItemsToInventory(new List<Item> { new Item("clay", 1) });
            r += (passa ? "PASSA" : "ACABA") + " entradas " + ((ConveyorWorkbenchComponent)fd.ConveyorComponent).connectedInWgoDataUniqueId.Count;
            float t = 0; while (t < 16f) { yield return null; t += Time.deltaTime; }
            r += " | forja pegou " + string.Join("+", fd.CraftableObjectCraftInventory.Data.Inventory.Select(i => i.id + "x" + i.Count)) + " | esteira " + Inv(a.Data) + " , " + Inv(b.Data) + " , ponta " + Inv(c.Data) + (passa ? " | baú " + Inv(bau.Data) : "") + "\n";
            if (!passa) { foreach (var w in feitos) { ((ConveyorWgoData)w.Data).ConveyorComponent.DisconnectChilds(); MainGame.Instance.conveyorSystem.RemoveConveyorObject(((ConveyorWgoData)w.Data).ConveyorComponent); w.RemoveWithData(); } for (int i = 0; i < 20; i++) yield return null; }
        }
        yield return r;
    }
}
