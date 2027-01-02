using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Threading;
using LazyBearTechnology;
using Pathfinding;
using Pathfinding.Graphs.Navmesh;
using UnityEngine;

namespace GK2Map
{
    /// <summary>
    /// O que a vista do mundo aberto pode mostrar: o que o jogador vê andando pelas regiões que já conhece. Parte da malha
    /// de navegação (por onde se anda) e alarga cada ponto pelo tamanho da tela do jogo; fora disso o cenário não foi
    /// pintado (terra lisa, franjas de penhasco) porque a câmera do jogo nunca chega lá. Perto da divisa de uma região
    /// desconhecida vale o que está mais perto do lado conhecido. Onde o chão andável termina sem penhasco na beira do
    /// mundo, o trecho além dele não tem malha nem objeto nenhum e também fica de fora.
    ///
    /// Tudo em coordenadas do plano da tela: x do mundo e v = z + altura × <see cref="Lift"/>, porque a câmera é inclinada e
    /// um platô aparece mais acima do que o z dele. A leitura da malha é fatiada entre quadros e a conta roda numa thread.
    /// </summary>
    internal sealed class Coverage
    {
        private const float Cell = 0.5f;
        /// <summary>Metade da tela do jogo em 1080p, em unidades do mundo (x, v): o que se vê em volta do personagem.</summary>
        private const float SeenX = 9.6f, SeenV = 6.75f;
        private const float Margin = 14f;
        private const float MaxHeight = 14f;

        /// <summary>Quanto a altura sobe um ponto no plano da tela (câmera a 53,13°: 0,6 / 0,8).</summary>
        public const float Lift = 0.75f;

        private struct Tri
        {
            public Vector3 A, B, C;
            public uint Area;
        }

        private readonly List<Bounds> known;
        private readonly List<Bounds> unknown;
        private readonly List<Bounds> places;
        private readonly Vector2 view;
        private readonly string signature;
        private readonly List<Tri> tris = new List<Tri>(50000);
        private readonly List<NavmeshBase> graphs = new List<NavmeshBase>();
        private readonly List<Vector4> things = new List<Vector4>(8000);   // objetos fixos: x0, v0, x1, v1
        private readonly List<Chunk> chunks = new List<Chunk>();
        private const float MaxThing = 14f;   // maior que isso é plano de fundo, não cenário
        private int graph, tile, chunk;
        private bool gathered;
        private volatile bool computed;
        private volatile Exception failure;
        private Thread thread;
        private Texture2D mask;

        private int width, height;
        private float x0, v0;
        private float[] room;       // quanto o centro da vista pode estar aqui (≥ 0,5 = pode), suavizado
        private float[] ground;     // altura do chão por onde se anda mais próximo
        private byte[] shade;       // opacidade do preto

        /// <param name="known">Regiões conhecidas do mapa (x, z).</param>
        /// <param name="unknown">Regiões que o jogo ainda cobre de nuvens (x, z).</param>
        /// <param name="places">Onde o jogador já esteve ou pode chegar (<see cref="Atlas.Reached"/>).</param>
        /// <param name="view">Metade da vista na escala normal (x, v).</param>
        private Coverage(List<Bounds> known, List<Bounds> unknown, List<Bounds> places, Vector2 view, string signature)
        {
            this.known = known;
            this.unknown = unknown;
            this.places = places;
            this.view = view;
            this.signature = signature;
            if (AstarPath.active != null)
                foreach (NavGraph g in AstarPath.active.graphs)
                    if (g is NavmeshBase n) graphs.Add(n);
            ChunkManager world = LazySingleton<ChunkManager>.Instance;
            if (world == null) return;
            foreach (object layer in (IList)TerrainMap.Layers.GetValue(world))
            {
                var l = (ChunkManagerLayer)layer;
                if (l.chunks == null || l.layerType != ChunkManagerLayerType.StaticObjects && l.layerType != ChunkManagerLayerType.StaticWso
                    && l.layerType != ChunkManagerLayerType.WsoConstructorParts) continue;
                chunks.AddRange(l.chunks);
            }
        }

        public static Coverage Current { get; private set; }

        /// <summary>Pede a cobertura do save atual; refaz só se o que o jogador conhece mudou.</summary>
        public static void Request(Atlas atlas, Vector2 view)
        {
            List<Bounds> known = atlas.KnownWorld;
            var sb = new System.Text.StringBuilder().Append(AstarPath.active != null ? AstarPath.active.GetHashCode() : 0).Append(view);
            foreach (Bounds b in known) sb.Append(b.min.x).Append(',').Append(b.min.z).Append(';');
            sb.Append(atlas.VisitedCount);
            string sig = sb.ToString();
            if (Current != null && Current.signature == sig && Current.failure == null) return;
            Forget();
            if (known.Count > 0) Current = new Coverage(known, atlas.UnknownWorld, atlas.Reached(), view, sig);
        }

        public static void Forget()
        {
            if (Current != null && Current.mask != null) UnityEngine.Object.Destroy(Current.mask);
            Current = null;
        }

        public bool Ready => computed;

        /// <summary>Lê mais um pedaço da malha, até gastar <paramref name="ms"/>; no fim, a conta vai para uma thread.</summary>
        public void Tick(double ms)
        {
            if (failure != null) { Exception e = failure; Forget(); MapModule.Fail(e, "Coverage"); return; }
            if (gathered) return;
            long end = Stopwatch.GetTimestamp() + (long)(ms * Stopwatch.Frequency / 1000.0);
            while (graph < graphs.Count)
            {
                NavmeshTile[] tiles = graphs[graph].GetTiles();
                if (tiles == null || tile >= tiles.Length) { graph++; tile = 0; continue; }
                Read(tiles[tile++]);
                if (Stopwatch.GetTimestamp() >= end) return;
            }
            while (chunk < chunks.Count)
            {
                Read(chunks[chunk++]);
                if (Stopwatch.GetTimestamp() >= end) return;
            }
            gathered = true;
            graphs.Clear();
            chunks.Clear();
            thread = new Thread(Work) { IsBackground = true, Name = "GK2Map coverage", Priority = System.Threading.ThreadPriority.BelowNormal };
            thread.Start();
        }

        /// <summary>A vista abriu antes da hora: termina já.</summary>
        public void Finish()
        {
            if (!gathered) Tick(60000.0);
            thread?.Join();
        }

        private void Read(NavmeshTile t)
        {
            if (t == null || t.nodes == null) return;
            foreach (TriangleMeshNode n in t.nodes)
            {
                if (n == null || n.Destroyed || !n.Walkable) continue;
                n.GetVertices(out Int3 a, out Int3 b, out Int3 c);
                var tri = new Tri { A = (Vector3)a, B = (Vector3)b, C = (Vector3)c, Area = n.Area };
                if (Near(tri.A)) tris.Add(tri);
            }
        }

        private void Read(Chunk c)
        {
            if (c == null || c.chunkableObjects == null || !Near(c.chunkBounds.center)) return;
            foreach (IChunkableObject o in c.chunkableObjects)
            {
                if (o == null || o is LazyTerrainMeshData || o is UnityEngine.Object u && u == null) continue;
                BurstableBounds b = o.GetChunkableData();
                if (b.size.x > MaxThing || b.size.z > MaxThing) continue;
                things.Add(new Vector4(b.Min.x, b.Min.z + b.Min.y * Lift, b.Max.x, b.Max.z + b.Max.y * Lift));
            }
        }

        private bool Near(Vector3 p)
        {
            foreach (Bounds b in known)
                if (p.x > b.min.x - Margin && p.x < b.max.x + Margin && p.z > b.min.z - Margin && p.z < b.max.z + Margin) return true;
            return false;
        }

        // ---------------- conta (fora da thread do jogo) ----------------

        private void Work()
        {
            try { Compute(); computed = true; }
            catch (Exception e) { failure = e; }
        }

        private void Compute()
        {
            float x1 = float.MinValue, v1 = float.MinValue;
            x0 = v0 = float.MaxValue;
            foreach (Bounds b in known)
            {
                x0 = Math.Min(x0, b.min.x - Margin); x1 = Math.Max(x1, b.max.x + Margin);
                v0 = Math.Min(v0, b.min.z - Margin); v1 = Math.Max(v1, b.max.z + Margin + MaxHeight * Lift);
            }
            width = (int)((x1 - x0) / Cell) + 1;
            height = (int)((v1 - v0) / Cell) + 1;
            int n = width * height;

            HashSet<uint> reached = Reached();
            var walk = new byte[n];   // 1 = conhecido, 2 = o jogador anda ali, mas a região ainda é desconhecida
            ground = new float[n];
            var painted = new bool[n];
            foreach (Tri t in tris)
            {
                bool there = reached.Contains(t.Area);
                Raster(t, (at, x, v, y) =>
                {
                    painted[at] = true;
                    if (!there || walk[at] == 1 && ground[at] >= y) return;
                    bool k = Known(x, v - y * Lift);
                    if (!k && walk[at] == 1) return;
                    walk[at] = (byte)(k ? 1 : 2);
                    ground[at] = y;
                });
            }
            tris.Clear();
            foreach (Vector4 t in things)
                for (int y = Math.Max(0, (int)((t.y - v0) / Cell)); y <= Math.Min(height - 1, (int)((t.w - v0) / Cell)); y++)
                    for (int x = Math.Max(0, (int)((t.x - x0) / Cell)); x <= Math.Min(width - 1, (int)((t.z - x0) / Cell)); x++) painted[y * width + x] = true;
            things.Clear();

            Distance(walk, 1, out float[] toKnown, out int[] nearest);
            Distance(walk, 2, out float[] toUnknown, out _);
            var on = new bool[n];
            for (int i = 0; i < n; i++) on[i] = walk[i] == 1;
            int[] seen = Count(on, (int)(SeenX / Cell), (int)(SeenV / Cell));
            var visible = new bool[n];
            for (int i = 0; i < n; i++) visible[i] = seen[i] > 0 && toKnown[i] <= toUnknown[i] + 1f / Cell;

            HideUnpainted(visible, painted);

            // Onde o centro da vista pode estar: a vista na escala normal cabe no que é visível ou, sobre chão conhecido,
            // perde no máximo um quinto para o preto.
            int rx = Math.Max(1, (int)(view.x / Cell)), rv = Math.Max(1, (int)(view.y / Cell));
            int full = (2 * rx + 1) * (2 * rv + 1);
            int[] inside = Count(visible, rx, rv);
            var free = new bool[n];
            for (int i = 0; i < n; i++) free[i] = inside[i] >= full || on[i] && inside[i] >= full * 4 / 5;
            room = Blur(free, 3);

            float[] soft = Blur(visible, 2);
            shade = new byte[n];
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++)
                {
                    int i = y * width + x;
                    bool edge = x == 0 || y == 0 || x == width - 1 || y == height - 1;
                    // Preto inteiro já na divisa: a transição fica toda do lado de dentro.
                    shade[i] = edge ? (byte)255 : (byte)(255f * Mathf.Clamp01((1f - soft[i]) * 2f));
                }
            var h = new float[n];
            for (int i = 0; i < n; i++) h[i] = nearest[i] >= 0 ? ground[nearest[i]] : 0f;
            ground = h;
        }

        /// <summary>
        /// Trechos da malha ligados a algum lugar alcançado. Há platôs e bordas de penhasco andáveis na malha onde
        /// ninguém chega; eles abririam a vista para o que não foi pintado.
        /// </summary>
        private HashSet<uint> Reached()
        {
            const float Enough = 2f;   // unidades² do trecho dentro do lugar
            var result = new HashSet<uint>();
            var sums = new Dictionary<long, float>();
            foreach (Tri t in tris)
            {
                if (result.Contains(t.Area)) continue;
                Vector3 c = (t.A + t.B + t.C) / 3f;
                float size = Math.Abs((t.B.x - t.A.x) * (t.C.z - t.A.z) - (t.C.x - t.A.x) * (t.B.z - t.A.z)) * 0.5f;
                for (int i = 0; i < places.Count; i++)
                {
                    Vector3 lo = places[i].min, hi = places[i].max;
                    if (c.x < lo.x || c.x > hi.x || c.z < lo.z || c.z > hi.z || c.y < lo.y || c.y > hi.y) continue;
                    long key = ((long)i << 32) | t.Area;
                    sums.TryGetValue(key, out float sum);
                    sums[key] = sum += size;
                    if (sum >= Enough) { result.Add(t.Area); break; }
                }
            }
            return result;
        }

        /// <summary>
        /// O ponto fica numa região conhecida? As áreas de nuvens são retângulos com frestas entre si: na fresta vale a
        /// região mais próxima.
        /// </summary>
        private bool Known(float x, float z)
        {
            float k = Away(known, x, z);
            return k <= 0f || k < MaxGap && k < Away(unknown, x, z);
        }

        private const float MaxGap = 12f;

        private static float Away(List<Bounds> boxes, float x, float z)
        {
            float best = float.MaxValue;
            foreach (Bounds b in boxes)
            {
                float dx = Math.Max(0f, Math.Max(b.min.x - x, x - b.max.x)), dz = Math.Max(0f, Math.Max(b.min.z - z, z - b.max.z));
                float d = (float)Math.Sqrt(dx * dx + dz * dz);
                if (d < best) { best = d; if (d <= 0f) break; }
            }
            return best;
        }

        /// <summary>Tira o que não tem chão nem objeto e é ligado ao lado de fora; clareiras e canteiros no meio do mapa ficam.</summary>
        private void HideUnpainted(bool[] visible, bool[] painted)
        {
            const int Gap = 3;   // células: frestas entre objetos não contam como vazio
            int full = (2 * Gap + 1) * (2 * Gap + 1);
            int[] near = Count(painted, Gap, Gap);
            var wide = new bool[near.Length];
            for (int i = 0; i < wide.Length; i++) wide[i] = near[i] > 0;
            int[] solid = Count(wide, Gap, Gap);
            var open = new Stack<int>();
            var done = new bool[near.Length];
            for (int i = 0; i < done.Length; i++) if (!visible[i]) { done[i] = true; open.Push(i); }
            while (open.Count > 0)
            {
                int i = open.Pop(), x = i % width;
                Visit(i - 1, x > 0); Visit(i + 1, x < width - 1); Visit(i - width, i >= width); Visit(i + width, i < done.Length - width);
            }
            void Visit(int i, bool inside)
            {
                if (!inside || done[i] || solid[i] >= full) return;
                done[i] = true;
                visible[i] = false;
                open.Push(i);
            }
        }

        private delegate void Fill(int at, float x, float v, float y);

        private void Raster(Tri t, Fill fill)
        {
            float y = (t.A.y + t.B.y + t.C.y) / 3f;
            float ax = (t.A.x - x0) / Cell, ay = (t.A.z + t.A.y * Lift - v0) / Cell;
            float bx = (t.B.x - x0) / Cell, by = (t.B.z + t.B.y * Lift - v0) / Cell;
            float cx = (t.C.x - x0) / Cell, cy = (t.C.z + t.C.y * Lift - v0) / Cell;
            float area = (bx - ax) * (cy - ay) - (cx - ax) * (by - ay);
            if (area < 0f) { (bx, cx) = (cx, bx); (by, cy) = (cy, by); }
            int fx = Math.Max(0, (int)Math.Min(ax, Math.Min(bx, cx))), tx = Math.Min(width - 1, (int)Math.Max(ax, Math.Max(bx, cx)));
            int fy = Math.Max(0, (int)Math.Min(ay, Math.Min(by, cy))), ty = Math.Min(height - 1, (int)Math.Max(ay, Math.Max(by, cy)));
            bool tiny = tx - fx <= 1 && ty - fy <= 1;   // menor que a célula: o centro dela pode cair fora
            for (int j = fy; j <= ty; j++)
                for (int i = fx; i <= tx; i++)
                {
                    float px = i + 0.5f, py = j + 0.5f;
                    if (!tiny && ((bx - ax) * (py - ay) - (by - ay) * (px - ax) < 0f || (cx - bx) * (py - by) - (cy - by) * (px - bx) < 0f
                        || (ax - cx) * (py - cy) - (ay - cy) * (px - cx) < 0f)) continue;
                    fill(j * width + i, x0 + px * Cell, v0 + py * Cell, y);
                }
        }

        /// <summary>Distância (em células) até a célula marcada mais próxima, e qual é ela: duas passadas.</summary>
        private void Distance(byte[] marks, byte mark, out float[] dist, out int[] nearest)
        {
            int n = width * height;
            float[] d = dist = new float[n];
            int[] s = nearest = new int[n];
            for (int i = 0; i < n; i++) { bool m = marks[i] == mark; d[i] = m ? 0f : 1e9f; s[i] = m ? i : -1; }
            void Try(int i, int x, int y)
            {
                if (x < 0 || y < 0 || x >= width || y >= height) return;
                int from = s[y * width + x];
                if (from < 0) return;
                float dx = i % width - from % width, dy = i / width - from / width;
                float e = (float)Math.Sqrt(dx * dx + dy * dy);
                if (e < d[i]) { d[i] = e; s[i] = from; }
            }
            for (int y = 0; y < height; y++)
                for (int x = 0; x < width; x++) { int i = y * width + x; if (d[i] == 0f) continue; Try(i, x - 1, y); Try(i, x, y - 1); Try(i, x - 1, y - 1); Try(i, x + 1, y - 1); }
            for (int y = height - 1; y >= 0; y--)
                for (int x = width - 1; x >= 0; x--) { int i = y * width + x; if (d[i] == 0f) continue; Try(i, x + 1, y); Try(i, x, y + 1); Try(i, x + 1, y + 1); Try(i, x - 1, y + 1); }
        }

        /// <summary>Quantas células marcadas há no retângulo de raio (rx, ry) em volta de cada uma.</summary>
        private int[] Count(bool[] on, int rx, int ry)
        {
            int w = width + 1;
            var sum = new int[w * (height + 1)];
            for (int y = 0; y < height; y++)
                for (int x = 0, row = 0; x < width; x++)
                {
                    row += on[y * width + x] ? 1 : 0;
                    sum[(y + 1) * w + x + 1] = sum[y * w + x + 1] + row;
                }
            var result = new int[width * height];
            for (int y = 0; y < height; y++)
            {
                int a = Math.Max(0, y - ry) * w, b = Math.Min(height, y + ry + 1) * w;
                for (int x = 0; x < width; x++)
                {
                    int l = Math.Max(0, x - rx), r = Math.Min(width, x + rx + 1);
                    result[y * width + x] = sum[b + r] - sum[a + r] - sum[b + l] + sum[a + l];
                }
            }
            return result;
        }

        private float[] Blur(bool[] on, int r)
        {
            int[] c = Count(on, r, r);
            float k = 1f / ((2 * r + 1) * (2 * r + 1));
            var f = new float[c.Length];
            for (int i = 0; i < f.Length; i++) f[i] = c[i] * k;
            return f;
        }

        // ---------------- uso ----------------

        /// <summary>O preto por cima do que não se mostra; uma textura pequena, esticada sobre a vista.</summary>
        public Texture2D Mask
        {
            get
            {
                if (mask == null && computed)
                {
                    mask = new Texture2D(width, height, TextureFormat.Alpha8, false) { name = "GK2Map_Coverage", wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
                    mask.LoadRawTextureData(shade);
                    mask.Apply(false, true);
                }
                return mask;
            }
        }

        /// <summary>Parte da máscara que cai sobre uma vista centrada em (x, v) com a metade dada.</summary>
        public Rect MaskRect(Vector2 center, Vector2 half)
        {
            float w = width * Cell, h = height * Cell;
            return new Rect((center.x - half.x - x0) / w, (center.y - half.y - v0) / h, 2f * half.x / w, 2f * half.y / h);
        }

        /// <summary>
        /// Leva o centro da vista para onde ela pode estar. O campo é suave, então empurrar contra uma divisa inclinada
        /// desliza por ela em vez de prender.
        /// </summary>
        public Vector2 Clamp(Vector2 p)
        {
            if (Room(p) >= 0.5f) return p;
            Vector2 q = p;
            for (int i = 0; i < 24; i++)
            {
                var g = new Vector2(Room(q + new Vector2(Cell, 0f)) - Room(q - new Vector2(Cell, 0f)), Room(q + new Vector2(0f, Cell)) - Room(q - new Vector2(0f, Cell)));
                if (g.sqrMagnitude < 1e-6f) break;
                q += g.normalized * (Cell * 0.2f);
                if (Room(q) >= 0.5f) return q;
            }
            int cx = (int)((p.x - x0) / Cell), cy = (int)((p.y - v0) / Cell), best = -1;
            long bestDist = long.MaxValue;
            for (int i = 0; i < room.Length; i++)
            {
                if (room[i] < 0.5f) continue;
                long dx = i % width - cx, dy = i / width - cy, d = dx * dx + dy * dy;
                if (d < bestDist) { bestDist = d; best = i; }
            }
            return best < 0 ? p : new Vector2(x0 + (best % width + 0.5f) * Cell, v0 + (best / width + 0.5f) * Cell);
        }

        /// <summary>Este ponto do mundo aparece (não está sob o preto)?</summary>
        public bool Shows(Vector3 p)
        {
            if (!computed) return true;
            int cx = (int)((p.x - x0) / Cell), cy = (int)((p.z + p.y * Lift - v0) / Cell);
            return cx >= 0 && cy >= 0 && cx < width && cy < height && shade[cy * width + cx] < 160;
        }

        private float Room(Vector2 p)
        {
            float fx = (p.x - x0) / Cell - 0.5f, fy = (p.y - v0) / Cell - 0.5f;
            int ix = Mathf.FloorToInt(fx), iy = Mathf.FloorToInt(fy);
            if (ix < 0 || iy < 0 || ix >= width - 1 || iy >= height - 1) return 0f;
            fx -= ix; fy -= iy;
            int i = iy * width + ix;
            return Mathf.Lerp(Mathf.Lerp(room[i], room[i + 1], fx), Mathf.Lerp(room[i + width], room[i + width + 1], fx), fy);
        }

        /// <summary>Altura do chão no ponto (x, v) da tela.</summary>
        public float Height(Vector2 p)
        {
            int cx = Mathf.Clamp((int)((p.x - x0) / Cell), 0, width - 1), cy = Mathf.Clamp((int)((p.y - v0) / Cell), 0, height - 1);
            return ground[cy * width + cx];
        }

        /// <summary>Ponto do mapa (x, z, sem altura) → ponto da tela: procura a altura que fecha a conta.</summary>
        public Vector2 FromMap(float x, float z)
        {
            float best = float.MaxValue, at = z;
            for (float v = z; v <= z + MaxHeight * Lift; v += Cell * 0.5f)
            {
                float miss = Mathf.Abs(v - Height(new Vector2(x, v)) * Lift - z);
                if (miss < best) { best = miss; at = v; }
            }
            return new Vector2(x, at);
        }
    }
}
