using System.Collections;
using System.Collections.Generic;
using System.Reflection;
using HarmonyLib;
using UnityEngine;

namespace GK2Map
{
    /// <summary>
    /// Onde existe chão dentro de um interior, em células de 1 unidade: as caixas dos ladrilhos de terreno
    /// (<c>LazyTerrainMeshData</c>) registrados no <c>ChunkManager</c>. As áreas internas são maiores que a sala; fora do
    /// chão a câmera mostra vazio. Só olha os pedaços do mundo que tocam o lugar pedido.
    /// </summary>
    internal sealed class TerrainMap
    {
        internal static readonly FieldInfo Layers = AccessTools.Field(typeof(ChunkManager), "layers");

        private readonly HashSet<Vector2Int> ground = new HashSet<Vector2Int>();

        public TerrainMap(ChunkManager cm, List<Bounds> place)
        {
            if (cm == null || place.Count == 0) return;
            Bounds all = place[0];
            foreach (Bounds b in place) all.Encapsulate(b);
            foreach (object layer in (IList)Layers.GetValue(cm))
            {
                var l = (ChunkManagerLayer)layer;
                if (l.layerType != ChunkManagerLayerType.StaticObjects || l.chunks == null) continue;
                foreach (Chunk chunk in l.chunks)
                {
                    if (chunk == null || chunk.chunkableObjects == null || !Touches(all, chunk.chunkBounds.center, chunk.chunkBounds.size)) continue;
                    foreach (IChunkableObject o in chunk.chunkableObjects)
                        if (o is LazyTerrainMeshData tile && Touches(all, tile.bounds.center, tile.bounds.size)) Add(tile.bounds);
                }
            }
        }

        private static bool Touches(Bounds all, Vector3 center, Vector3 size) =>
            Mathf.Abs(center.x - all.center.x) <= all.extents.x + size.x * 0.5f && Mathf.Abs(center.z - all.center.z) <= all.extents.z + size.z * 0.5f;

        /// <summary>Só células cujo centro cai dentro do ladrilho.</summary>
        private void Add(Bounds b)
        {
            for (int z = Mathf.CeilToInt(b.min.z - 0.5f); z <= Mathf.FloorToInt(b.max.z - 0.5f); z++)
                for (int x = Mathf.CeilToInt(b.min.x - 0.5f); x <= Mathf.FloorToInt(b.max.x - 0.5f); x++)
                    ground.Add(new Vector2Int(x, z));
        }

        public bool Empty => ground.Count == 0;

        public bool HasGround(float x, float z) => ground.Contains(new Vector2Int(Mathf.FloorToInt(x), Mathf.FloorToInt(z)));
    }
}
