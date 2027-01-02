// Cronometra as bancadas da oficina no green: a cada craft concluído, o intervalo desde o anterior, para conferir o modelo de ciclo do planejador. SEGUNDOS = tempo de jogo medido, VEZES = aceleração, ENCHER = põe matéria-prima nos contêineres e esvazia os baús a cada passo (muda o save: recarregar depois).
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using UnityEngine;

public static class Snippet
{
    const float SEGUNDOS = 200f;
    const float VEZES = 4f;
    const bool ENCHER = true;

    public static IEnumerator Run()
    {
        var sys = MainGame.Instance.conveyorSystem;
        var benches = MainGame.Instance.GameSave.conveyorSystemData.workbenchElements.ToList();
        var last = new Dictionary<object, string>(); var ends = new Dictionary<object, List<float>>(); var starts = new Dictionary<object, List<float>>();
        foreach (var b in benches) { last[b] = ""; ends[b] = new List<float>(); starts[b] = new List<float>(); }
        var conts = MainGame.Instance.GameSave.conveyorSystemData.conveyorComponents.Select(c => c.WgoData).Where(w => w.id.EndsWith("_container_conveyor")).ToList();
        var fill = new Dictionary<string, string> { ["wood"] = "wood", ["stone"] = "stone", ["sand"] = "sand", ["clay"] = "clay", ["coal"] = "coal", ["iron_ore"] = "iron_ore" };
        var log = new StringBuilder();
        foreach (var c in conts) log.Append(c.id + "=" + string.Join("/", c.Inventory.Data.Inventory.Select(i => i.id + "x" + i.Count)) + " ");
        float old = Time.timeScale; Time.timeScale = VEZES;
        float t = 0f;
        while (t < SEGUNDOS)
        {
            yield return null; t += Time.deltaTime;
            if (ENCHER) foreach (var c in conts)
            {
                string key = c.id.Replace("_container_conveyor", "");
                var it = c.Inventory.Data.Inventory.FirstOrDefault(i => i != null && !i.IsEmpty);
                if (it != null && it.Count < 20) it.Count = 40;
                else if (it == null && fill.ContainsKey(key)) c.Inventory.AddItemsToInventory(new List<Item> { new Item(fill[key], 40) });
            }
            foreach (var b in benches)
            {
                var cc = b.WgoData.CraftComponent; string st = cc.Status + (cc.IsStarted ? "+" : "-");
                if (st != last[b])
                {
                    if (cc.Status.ToString() == "WaitingForOutputDrop") ends[b].Add(t);
                    if (cc.IsStarted && !last[b].EndsWith("+")) starts[b].Add(t);
                    last[b] = st;
                }
            }
        }
        Time.timeScale = old;
        var sb = new StringBuilder("quadro " + Time.deltaTime + " escala antiga " + old + " energia ok " + sys.HasEnoughPower + "\n" + log + "\n");
        foreach (var b in benches)
        {
            var q = b.WgoData.CraftComponent.CraftElementsQueue;
            if (starts[b].Count > 0) sb.AppendLine(b.WgoData.id + "@" + b.WgoData.Position.x.ToString("0.0") + "," + b.WgoData.Position.z.ToString("0.0") + " craft " + (q.Count > 0 ? q[0].CraftId : "-") + " status " + last[b] + " in " + b.connectedInWgoDataUniqueId.Count + " out " + b.connectedOutWgoDataUniqueId.Count
                + " | inícios " + string.Join(" ", starts[b].Select(x => x.ToString("0.0"))) + " | fins " + string.Join(" ", ends[b].Select(x => x.ToString("0.0"))));
        }
        yield return sb.ToString();
    }
}
