// Só leitura: monta um atlas PNG (células de 48 px de arte) com os ícones listados em GK2Insight-dump/icones.txt e grava a posição de cada um em icones.json. Usado pelo planejador (tools/planner).
using System.Collections;
using System.IO;
using System.Linq;
using LazyBearTechnology;
using Newtonsoft.Json.Linq;
using UnityEngine;

public static class Snippet
{
    public static IEnumerator Run()
    {
        string dir = Path.Combine(BepInEx.Paths.BepInExRootPath, "GK2Insight-dump");
        var ids = File.ReadAllLines(Path.Combine(dir, "icones.txt")).Where(l => l.Length > 0).ToList();
        var col = LazySingletonSO<EasySpritesCollection>.Instance;
        const int C = 48, N = 24;
        var atlas = new Texture2D(C * N, C * (ids.Count / N + 1), TextureFormat.RGBA32, false);
        atlas.SetPixels32(new Color32[atlas.width * atlas.height]);
        var map = new JObject(); int k = 0, miss = 0; string faltou = "";
        foreach (string id in ids)
        {
            Sprite s = null; try { s = col.GetSprite(id); } catch { }
            if (s == null) { miss++; faltou += id + " "; continue; }
            Rect r = s.textureRect; int w = Mathf.Min(C, (int)r.width), h = Mathf.Min(C, (int)r.height);
            var rt = RenderTexture.GetTemporary(s.texture.width, s.texture.height, 0, RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB);
            Graphics.Blit(s.texture, rt); var prev = RenderTexture.active; RenderTexture.active = rt;
            int cx = k % N * C, cy = k / N * C;
            atlas.ReadPixels(new Rect(r.x + (r.width - w) / 2, r.y + (r.height - h) / 2, w, h), cx + (C - w) / 2, atlas.height - cy - C + (C - h) / 2);
            RenderTexture.active = prev; RenderTexture.ReleaseTemporary(rt);
            map[id] = k++;
            if (k % 40 == 0) yield return null;
        }
        atlas.Apply();
        File.WriteAllBytes(Path.Combine(dir, "icones.png"), atlas.EncodeToPNG());
        File.WriteAllText(Path.Combine(dir, "icones.json"), map.ToString(Newtonsoft.Json.Formatting.None));
        Object.Destroy(atlas);
        yield return k + " ícones, faltaram " + miss + ": " + faltou;
    }
}
