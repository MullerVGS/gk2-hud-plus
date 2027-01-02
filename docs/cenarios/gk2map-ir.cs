using System.Collections;
using BepInEx.Bootstrap;
using HarmonyLib;
using LazyBearTechnology;
using UnityEngine;
// GK2Map: abre a vista do mundo aberto no objeto WGO (id) ou, sem ele, no ponto X,Z do mundo, na escala NIVEL (0 longe, 1 perto). Com ANDAR_X/ANDAR_Z, empurra a vista por SEGUNDOS (unidades por segundo) e conta onde parou.
public static class Snippet {
  static string WGO = ""; static float X = 0f; static float Z = 10f; const int NIVEL = 1;
  static float ANDAR_X = 0f; static float ANDAR_Z = 0f; static float SEGUNDOS = 1f;
  public static IEnumerator Run() {
    var plugin = Chainloader.PluginInfos["mullervgs.gk2.hudplus"].Instance;
    var asm = AccessTools.Property(plugin.GetType(), "Map").GetValue(plugin).GetType().Assembly;
    var zoomType = asm.GetType("GK2Map.MapZoom"); var viewType = asm.GetType("GK2Map.PlaceView");
    var cur = AccessTools.Property(viewType, "Current").GetValue(null);
    if (cur != null) { AccessTools.Method(viewType, "Exit").Invoke(cur, null); yield return null; yield return null; }
    var w = LazyUI.GetWindow<CharacterWindow>();
    if (!w.IsShown) { w.Open(new CharacterWindowData(MainGame.Instance.GameSave, CharacterWindowData.CharPage.Map)); }
    float t0 = Time.realtimeSinceStartup;
    object zoom = null, atlas = null;
    while (atlas == null && Time.realtimeSinceStartup - t0 < 3f) { yield return null; zoom = w.GetComponentInChildren(zoomType); if (zoom != null) atlas = AccessTools.Property(zoomType, "Atlas").GetValue(zoom); }
    if (atlas == null) { yield return "mapa sem zoom (funcionalidade desligada?)"; yield break; }
    Vector3 at = new Vector3(X, 0f, Z);
    if (WGO != "") { var data = MainGame.WorldData.GetWgoData(WGO); if (data == null) { yield return "sem " + WGO; yield break; } at = data.Position; }
    var place = AccessTools.Method(atlas.GetType(), "OutdoorAt").Invoke(atlas, new object[] { at, 200f });
    AccessTools.Method(viewType, "Enter").Invoke(null, new object[] { zoom, place });
    cur = AccessTools.Property(viewType, "Current").GetValue(null);
    AccessTools.Field(viewType, "level").SetValue(cur, NIVEL);
    t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 1f) yield return null;
    var focus = AccessTools.Field(viewType, "focus");
    Vector3 from = (Vector3)focus.GetValue(cur);
    if (ANDAR_X != 0f || ANDAR_Z != 0f) {
      t0 = Time.realtimeSinceStartup;
      while (Time.realtimeSinceStartup - t0 < SEGUNDOS) { Vector3 p = (Vector3)focus.GetValue(cur); p.x += ANDAR_X * Time.unscaledDeltaTime; p.z += ANDAR_Z * Time.unscaledDeltaTime; focus.SetValue(cur, p); yield return null; }
      t0 = Time.realtimeSinceStartup; while (Time.realtimeSinceStartup - t0 < 0.5f) yield return null;
    }
    yield return "vista de " + from + " a " + focus.GetValue(cur);
  } }
