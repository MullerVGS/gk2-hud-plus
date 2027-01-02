using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using BepInEx.Bootstrap;
using HarmonyLib;
using LazyBearTechnology;
using Unity.Profiling;
using UnityEngine;

// GK2Map: mede a vista do mundo aberto em X,Z na escala NIVEL, com o mapa já aberto (gk2map-zoom.cs): quadros da abertura, tempos e draws parada e andando, custo das rotinas do mod e saída.
public static class Snippet
{
    static float X = -2f;
    static float Z = 10f;
    static int NIVEL = 0;
    const int QUADROS = 150;

    static readonly (string label, string name, double div)[] Stats =
    {
        ("main", "CPU Main Thread Frame Time", 1e6), ("render", "CPU Render Thread Frame Time", 1e6), ("gpu", "GPU Frame Time", 1e6),
        ("draws", "Draw Calls Count", 1), ("setpass", "SetPass Calls Count", 1), ("sombras", "Shadow Casters Count", 1),
    };

    static double Med(List<double> l) => l.Count == 0 ? -1 : l.OrderBy(v => v).ElementAt(l.Count / 2);

    static double Ms(Action a)
    {
        var s = Stopwatch.StartNew();
        a();
        return s.Elapsed.TotalMilliseconds;
    }

    public static IEnumerator Run()
    {
        var plugin = Chainloader.PluginInfos["mullervgs.gk2.hudplus"].Instance;
        var asm = AccessTools.Property(plugin.GetType(), "Map").GetValue(plugin).GetType().Assembly;
        Type zoomType = asm.GetType("GK2Map.MapZoom"), viewType = asm.GetType("GK2Map.PlaceView"), inspect = asm.GetType("GK2Map.PlaceInspect");
        object Cur() => AccessTools.Property(viewType, "Current").GetValue(null);
        void Exit() => AccessTools.Method(viewType, "Exit").Invoke(Cur(), null);
        if (Cur() != null) { Exit(); for (int i = 0; i < 3; i++) yield return null; }
        var zoom = LazyUI.GetWindow<CharacterWindow>().GetComponentInChildren(zoomType);
        if (zoom == null) { yield return "abra o mapa antes (gk2map-zoom.cs)"; yield break; }
        string o = $"montar lugares {Ms(() => AccessTools.Method(zoomType, "BuildPlaces").Invoke(zoom, null)):0.0} ms\n";
        for (int i = 0; i < 90; i++) yield return null;   // a cobertura fica pronta numa thread
        object atlas = AccessTools.Property(zoomType, "Atlas").GetValue(zoom);
        object place = AccessTools.Method(atlas.GetType(), "OutdoorAt").Invoke(atlas, new object[] { new Vector3(X, 6f, Z), 200f });
        o += $"abrir {Ms(() => AccessTools.Method(viewType, "Enter").Invoke(null, new object[] { zoom, place })):0.0} ms, quadros:";
        object cur = Cur();
        AccessTools.Field(viewType, "level").SetValue(cur, NIVEL);
        for (int i = 0; i < 30; i++) { yield return null; o += " " + (Time.unscaledDeltaTime * 1000f).ToString("0"); }
        float t0 = Time.realtimeSinceStartup;
        while (Time.realtimeSinceStartup - t0 < 1f) yield return null;
        var focus = AccessTools.Field(viewType, "focus");
        foreach (bool moving in new[] { false, true })
        {
            var recs = Stats.Select(s => ProfilerRecorder.StartNew(ProfilerCategory.Render, s.name)).ToArray();
            var vals = Stats.Select(_ => new List<double>()).ToArray();
            var dt = new List<double>();
            yield return null;
            for (int i = 0; i < QUADROS; i++)
            {
                if (moving) { var p = (Vector3)focus.GetValue(cur); p.x += i < QUADROS / 2 ? 0.12f : -0.12f; focus.SetValue(cur, p); }
                yield return null;
                dt.Add(Time.unscaledDeltaTime * 1000);
                for (int k = 0; k < recs.Length; k++) vals[k].Add(recs[k].LastValue / Stats[k].div);
            }
            foreach (var r in recs) r.Dispose();
            o += $"\n{(moving ? "andando" : "parada")}: quadro {Med(dt):0.0} ms (pior {dt.Max():0.0})";
            for (int k = 0; k < Stats.Length; k++) o += $" · {Stats[k].label} {Med(vals[k]):0.#}";
        }
        o += $"\nlista de objetos {Ms(() => AccessTools.Method(inspect, "Rebuild").Invoke(null, new[] { cur })):0.00} ms";
        o += $" · escolha {Ms(() => AccessTools.Method(inspect, "Pick").Invoke(null, new object[] { new Vector2(960f, 540f) })):0.00} ms";
        yield return null;
        o += $" · sair {Ms(Exit):0.0} ms, quadros:";
        for (int i = 0; i < 5; i++) { yield return null; o += " " + (Time.unscaledDeltaTime * 1000f).ToString("0"); }
        yield return o;
    }
}
