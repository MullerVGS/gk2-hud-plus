// Mede no jogo tudo o que o planejador da oficina usa (só green): tamanho, conectores e encaixes de cada construção da esteira em cada rotação, o chão construível, o que já está montado e o que o save conhece. Grava BepInEx/GK2Insight-dump/oficina.json.
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using HarmonyLib;
using LazyBearTechnology;
using Newtonsoft.Json.Linq;
using UnityEngine;

public static class Snippet
{
    static JArray R(Bounds b, Vector3 o) => new JArray(System.Math.Round(b.min.x - o.x, 3), System.Math.Round(b.min.z - o.z, 3), System.Math.Round(b.size.x, 3), System.Math.Round(b.size.z, 3));
    static JArray P(Vector3 p) => new JArray(System.Math.Round(p.x, 3), System.Math.Round(p.z, 3));

    static JObject Measure(Wgo w)
    {
        Physics.SyncTransforms();
        Vector3 o = w.transform.position;
        var st = new JObject { ["var"] = w.MainWgoPart.WgoPartData.variationId, ["rot"] = w.MainWgoPart.WgoPartData.rotationIndex };
        var foot = new JArray(); var slots = new JArray(); var buff = new JArray(); var conn = new JArray();
        foreach (var c in w.GetComponentsInChildren<Collider>())
        {
            int layer = c.gameObject.layer;
            var area = c.GetComponent<BuildArea>();
            if (area != null) { slots.Add(new JObject { ["id"] = area.Id, ["r"] = R(c.bounds, o), ["layer"] = layer, ["ign"] = area.ignoreForPointerPlacement, ["full"] = area.fullCoveringMode }); if (area.ignoreForPointerPlacement || area.foprceShowAsBuffAreaForPointerPlacement) continue; }
            if (layer == 19) foot.Add(R(c.bounds, o));
            else if (layer == 28) buff.Add(R(c.bounds, o));
        }
        foreach (var b in w.GetComponentsInChildren<BuildConnector>())
        {
            var d = AccessTools.Field(b.GetType(), "direction");
            conn.Add(new JObject { ["t"] = b.ConnectionType.ToString(), ["d"] = d != null ? d.GetValue(b).ToString() : "", ["p"] = P(b.transform.position - o), ["r"] = R(b.BoxCollider.bounds, o), ["k"] = b.GetType().Name });
        }
        var auto = w.GetComponentInChildren<ConveyorCellAutoBuilder>();
        if (auto != null) st["auto"] = new JArray(P(auto.transform.position - o)[0], P(auto.transform.position - o)[1], auto.RotationIndex);
        var seq = new JArray(w.GetComponentsInChildren<ConveyorCellSequenceIdentifier>().Select(s => new JObject { ["start"] = s.isStartElement, ["p"] = P(s.transform.position - o) }));
        if (seq.Count > 0) st["seq"] = seq;
        st["dock"] = new JArray((w.DockPoints ?? new List<DockPoint>()).Where(x => x != null).Select(x => P(x.transform.position - o)));
        st["foot"] = foot; st["slots"] = slots; st["buff"] = buff; st["conn"] = conn;
        return st;
    }

    public static IEnumerator Run()
    {
        var save = MainGame.Instance.GameSave;
        var all = save.WorldData.gameSceneDataList.SelectMany(s => s.wgoDataList).Where(d => d != null && d.Definition != null).ToList();
        var desk = all.FirstOrDefault(d => d.WorldZoneData != null && d.WorldZoneData.id == "conveyor" && d is ConveyorWgoData);
        if (desk == null) { yield return "sem esteira no save"; yield break; }
        var tp = new WgoTeleportData(desk.id, "indoor", "", true);
        AccessTools.Field(typeof(WgoTeleportData), "wgoData").SetValue(tp, desk);
        AccessTools.Field(typeof(WgoTeleportData), "gameSceneData").SetValue(tp, MainGame.WorldData.GetGameSceneDataById(desk.WorldId));
        PlayerController.Teleport(tp);
        yield return new WaitForSecondsRealtime(5f);

        var zone = desk.WorldZoneData;
        var root = new JObject { ["version"] = Application.version, ["day"] = save.environmentData.Day, ["cell"] = new JArray(BuildConsts.CELL_SIZE.x, BuildConsts.CELL_SIZE.y) };
        WorldZone view = Object.FindObjectsByType<WorldZone>(FindObjectsSortMode.None).First(z => z.Id == "conveyor");
        Vector3 pos = view.GetBuildPos();
        root["buildPos"] = P(pos); root["zone"] = new JArray(zone.wholeZoneRect.x, zone.wholeZoneRect.y, zone.wholeZoneRect.width, zone.wholeZoneRect.height);

        // Chão: por célula, áreas de construção sem dono e obstáculos que não são objetos construídos.
        var grid = new JArray(); var cols = new Collider[60];
        for (int j = -100; j < 100; j++) for (int i = -100; i < 100; i++)
        {
            Vector3 c = pos + new Vector3((i + .5f) * BuildConsts.CELL_SIZE.x, 0, (j + .5f) * BuildConsts.CELL_SIZE.y);
            if (!zone.wholeZoneRect.Contains(new Vector2(c.x, c.z))) continue;
            int n = Physics.OverlapBoxNonAlloc(c, BuildConsts.CASTING_BOX_HALF_EXTENTS, cols, Quaternion.identity, 269091072);
            bool inZone = false, block = false; var ids = new HashSet<string>(); string fixedWgo = null;
            for (int k = 0; k < n; k++)
            {
                if (cols[k].TryGetComponent<WorldZone>(out var z)) { inZone |= z.Id == "conveyor"; continue; }
                var owner = cols[k].GetComponentInParent<Wgo>();
                if (cols[k].TryGetComponent<BuildArea>(out var a)) { if (owner == null) ids.Add(a.Id); continue; }
                int l = cols[k].gameObject.layer;
                if (owner == null) { if (l == 8 || l == 19) block = true; }
                else if (owner.Data != null && !(owner.Data is ConveyorWgoData) && l == 19) fixedWgo = owner.Data.id;
            }
            if (inZone) grid.Add(new JArray(i, j, string.Join(",", ids), block ? 1 : 0, fixedWgo));
        }
        root["grid"] = grid;
        yield return null;

        // Peças: cada rotação de cada construção da mesa da esteira e da bancada pronta.
        var parts = new JObject();
        var defs = GameBalance.Me.buildingDefs.Where(b => b.buildsIn != null && b.buildsIn.Contains("builder_conveyor") && b.buildingMode.ToString().Contains("Place")).ToList();
        var idsToMeasure = new HashSet<string>(defs.Select(d => d.wgoId));
        foreach (var d in defs) if (d.wgoId.EndsWith("_place")) idsToMeasure.Add(d.wgoId.Substring(0, d.wgoId.Length - 6));
        foreach (string id in idsToMeasure)
        {
            if (GameBalance.Me.wgoDefs.All(x => x.id != id)) { parts[id] = "sem def"; continue; }
            Wgo w = null; string err = null;
            try
            {
                w = Wgo.Spawn(new WgoData(id, pos + new Vector3(0, 40, 0), desk.WorldId, string.Empty, isTempObject: true), view.transform, registerInChunkManagerIfStatic: true, ignoreChunkRegistration: true, applyDefaultWgoPartState: true);
                w.UpdateChunkVisibility(isVisible: true);
            }
            catch (System.Exception e) { err = e.Message; }
            for (int f = 0; f < 120 && err == null && w.MainWgoPart == null; f++) yield return null;
            if (err != null || w.MainWgoPart == null) { parts[id] = "falhou " + err; continue; }
            var states = new JArray();
            try
            {
                var vs = w.MainWgoPart.Variations;
                if (vs == null || vs.Count == 0) states.Add(Measure(w));
                else foreach (var v in w.MainWgoPart.WgoPartData.AvailableVariations.ToList()) { w.MainWgoPart.ApplyWgoPartState(v.id, v.rotationIndex); states.Add(Measure(w)); }
            }
            catch (System.Exception e) { err = e.ToString(); }
            parts[id] = new JObject { ["states"] = states, ["err"] = err, ["rotates"] = w.CanBeRotated() };
            Object.Destroy(w.gameObject);
            yield return null;
        }
        root["parts"] = parts;

        // O que está montado.
        var built = new JArray();
        foreach (var d in all.Where(x => x.WorldZoneData == zone))
        {
            var o = new JObject { ["id"] = d.id, ["g"] = d.UniqueId.Guid.ToString(), ["p"] = P(d.Position), ["var"] = d.MainWgoPartData?.variationId, ["rot"] = d.MainWgoPartData?.rotationIndex ?? -1, ["conv"] = d is ConveyorWgoData };
            if (d.AttachedWorkbenchExtensions.Count > 0) o["ext"] = new JArray(d.AttachedWorkbenchExtensions.Select(g => g.Guid.ToString()));
            try
            {
                if (d.CraftComponent != null && d.CraftComponent.CraftElementsQueue.Count > 0) o["queue"] = new JArray(d.CraftComponent.CraftElementsQueue.Select(q => q.CraftId));
                if (d.Worker is ZombieWgoData z)
                {
                    o["zombie"] = LLBase.L(z.Name ?? "");
                    var m = new JObject();
                    foreach (var c in d.CraftComponent.AvailableCrafts.Where(x => x != null)) m[c.id] = z.GetMasteryLevelForTalentBranch(d.Definition.talent, c);
                    o["mastery"] = m;
                }
            }
            catch (System.Exception e) { o["err"] = e.Message; }
            if (d is ConveyorWgoData cw && cw.ConveyorComponent is ConveyorChestComponent chest)
                o["slots"] = new JObject(chest.SlotsData.Where(x => !string.IsNullOrEmpty(x.slotItemId)).Select(x => new JProperty(x.slotPosDirection.ToString(), x.slotItemId)));
            if (d.Inventory != null && d is ConveyorWgoData) o["inv"] = new JArray(d.Inventory.Data.Inventory.Where(i => i != null && !i.IsEmpty).Select(i => i.id).Distinct());
            built.Add(o);
        }
        root["built"] = built;

        var kn = new JObject();
        foreach (var f in typeof(KnowledgeSystem).GetFields())
            if (f.GetValue(save.knowledgeSystem) is List<string> l) kn[f.Name] = new JArray(l);
        root["knowledge"] = kn;
        root["present"] = new JArray(all.Select(d => d.id).Distinct());
        var wz = new JObject(); foreach (var q in new[] { WorldZoneWgoQualityType.ConveyorPowerSource, WorldZoneWgoQualityType.ConveyorCells }) wz[q.ToString()] = zone.GetTotalQuality(q);
        root["power"] = wz;
        root["enoughPower"] = MainGame.Instance.conveyorSystem.HasEnoughPower;
        string path = Path.Combine(BepInEx.Paths.BepInExRootPath, "GK2Insight-dump", "oficina.json");
        File.WriteAllText(path, root.ToString(Newtonsoft.Json.Formatting.None));
        yield return "ok: " + grid.Count + " células, " + parts.Count + " peças, " + built.Count + " objetos, energia " + wz;
    }
}
