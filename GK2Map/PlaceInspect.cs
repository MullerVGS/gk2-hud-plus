using System.Collections.Generic;
using GK2Hud;
using GK2Hud.Tooltips;
using GK2Hud.World;
using GK2Shared;
using LazyBearTechnology;
using TMPro;
using UnityEngine;

namespace GK2Map
{
    /// <summary>
    /// Inspeção na vista do local, só leitura. O tooltip é o mesmo do mundo (<see cref="WorldTip"/>,
    /// <see cref="WorldContent"/>): parar o mouse num objeto mostra o básico e fixar (botão do meio ou clique) abre a bolha
    /// com o detalhe; no controle, e sem a funcionalidade de tooltips, o detalhe abre no lugar. Aqui fica só o que é do
    /// mapa: quais objetos contam, qual está sob o cursor e as portas.
    /// </summary>
    internal static class PlaceInspect
    {
        private const float RebuildSeconds = 0.5f;
        private const float PickSeconds = 0.1f;
        private const float RefreshSeconds = 0.25f;

        private sealed class Target
        {
            public WorldTarget World;
            public WgoData Data;
            /// <summary>Personagem (NPC, zumbi): os limites do esqueleto são bem maiores que o desenho.</summary>
            public bool Character;
            /// <summary>Objeto de uso, personagem ou porta ganha contorno; natureza que está voltando só tem o tooltip.</summary>
            public bool Outlined;
            /// <summary>Porta ou escada: clicar atravessa em vez de fixar o tooltip.</summary>
            public Door Door;
            public string Name;
            public bool Unnamed;
            public Rect Rect;
        }

        private static readonly WorldContent Content = new WorldContent();
        private static WorldTip tip;
        private static List<Target> Candidates = new List<Target>();
        private static List<Target> spare = new List<Target>();
        private static Dictionary<object, Target> byKey = new Dictionary<object, Target>();
        private static Dictionary<object, Target> byKeyNext = new Dictionary<object, Target>();
        private static readonly List<WorldZone> TmpZones = new List<WorldZone>();
        private static readonly List<KeyValuePair<WgoData, Wgo>> Busy = new List<KeyValuePair<WgoData, Wgo>>();
        private static readonly List<KeyValuePair<DropData, DropView>> Drops = new List<KeyValuePair<DropData, DropView>>();
        private static float nextRebuild, nextPick, nextRefresh;
        private static Target hover;
        private static bool detail;   // o detalhe aberto no lugar

        public static string Describe => (hover == null ? "nada" : (detail ? "detalhe " : "hover ") + Id(hover)) + " candidatos " + Candidates.Count + (tip != null ? " showing=" + tip.Showing + tip.Describe() : "");

        private static string Id(Target t) => t.Data != null ? t.Data.id : "drop:" + t.World.Drop.Id;

        internal enum Action { None, Enter, Leave, Details }

        private static Action doorAction;

        /// <summary>O que o botão de seleção faz no que está sob o cursor.</summary>
        public static Action AtCursor => hover == null ? Action.None : hover.Door != null ? doorAction : WorldContent.HasDetail(hover.World) ? Action.Details : Action.None;

        /// <summary>Renderers do objeto sob o cursor, para o contorno.</summary>
        public static Renderer[] HoverRenderers
        {
            get
            {
                Renderer[] r = hover != null && hover.Outlined && hover.World.Alive ? hover.World.Renderers : null;
                return r != null && r.Length > 0 ? r : null;
            }
        }

        /// <summary>Porta sob o cursor ou a mais próxima dele dentro de <paramref name="radius"/> pixels.</summary>
        public static Door DoorNear(Vector2 mouse, float radius)
        {
            Door best = null;
            float bestDist = radius;
            foreach (Target t in Candidates)
            {
                if (t.Door == null || !TryRect(t)) continue;
                float d = t.Rect.Contains(mouse) ? 0f : Vector2.Distance(t.Rect.center, mouse);
                if (d < bestDist) { best = t.Door; bestDist = d; }
            }
            return best;
        }

        /// <returns>A porta clicada, quando o clique foi numa porta; senão null.</returns>
        public static Door Tick(PlaceView view, Vector2 mouse, bool over, bool clicked)
        {
            float now = Time.unscaledTime;
            if (now >= nextRebuild)
            {
                nextRebuild = now + RebuildSeconds;
                Rebuild(view);
            }
            if (clicked || now >= nextPick)
            {
                nextPick = now + PickSeconds;
                Target at = over ? Pick(mouse) : null;
                // O nome só é procurado sob o cursor (alguns milissegundos por tipo de objeto); sem nome, não conta.
                while (at != null && at.Data != null && at.Name == null && (at.Name = Names.Wgo(at.Data.id)) == null)
                {
                    at.Unnamed = true;
                    at = Pick(mouse);
                }
                if (clicked && at != null && at.Door != null) return at.Door;
                if (at != hover)
                {
                    tip?.Release();
                    hover = at;
                    detail = false;
                    if (at != null) Show(view, true);
                }
                if (clicked && at != null && WorldContent.HasDetail(at.World))
                {
                    if (!Pad.Active && TooltipFeature.Current != null) tip.Pin();
                    else
                    {
                        detail = !detail;   // o mesmo botão abre e fecha
                        Show(view, true);
                    }
                }
            }
            if (hover == null) return null;
            if (hover.Door == null && !hover.World.Alive)
            {
                tip.Release();
                hover = null;
                return null;
            }
            if (TryRect(hover)) tip.Place(hover.Rect);
            if (now >= nextRefresh && tip.Showing && !tip.Taken) Show(view, false);
            return null;
        }

        public static void Clear()
        {
            tip?.Dispose();
            tip = null;
            TooltipFeature.Current?.Stack.CloseFloating();
            hover = null;
            detail = false;
            Candidates.Clear();
            byKey.Clear();
            nextRebuild = nextPick = nextRefresh = 0f;
        }

        // ---------------- candidatos ----------------

        /// <summary>
        /// O que dá para inspecionar agora, dentro da vista: portas e escadas, lugares de construção, objetos de uso e
        /// personagens das zonas visitadas, e tudo o que tem tooltip no mundo por estar em andamento.
        /// </summary>
        private static void Rebuild(PlaceView view)
        {
            Atlas atlas = view.Atlas;
            if (atlas == null) return;
            bool outdoor = view.Place.Outdoor;
            spare.Clear();
            byKeyNext.Clear();

            foreach (Door door in atlas.Doors)
            {
                if (!Here(view, atlas, door.Data.Position, outdoor)) continue;
                Wgo w = GameScene.GetWgoViewGlobal(door.Data.UniqueId);
                if (w != null && !w.gameObject.activeInHierarchy) w = null;
                if (!byKey.TryGetValue(door, out Target t))
                {
                    string name = DoorName(atlas, door);
                    if (name == null) continue;
                    t = new Target { World = new WorldTarget { Data = door.Data }, Data = door.Data, Door = door, Name = name, Outlined = true };
                }
                t.World.View = w;
                t.World.Renderers = w != null ? WorldTargets.RenderersCached(w.gameObject) : null;
                if (w != null) byKeyNext[w] = t;   // o mesmo objeto não entra de novo pela zona
                Keep(door, t);
            }
            foreach (WgoData site in atlas.Sites)
                if (!site.IsHidden && Here(view, atlas, site.Position, outdoor)) AddWgo(GameScene.GetWgoViewGlobal(site.UniqueId), true);

            atlas.VisitedZonesIn(view, TmpZones);
            foreach (WorldZone zone in TmpZones)
                foreach (Wgo w in zone.Wgos)
                    if (w != null && view.Sees(w.transform.position, 2f)) AddWgo(w, false);

            Busy.Clear();
            WorldProcesses.WgosWithProcess(Busy);
            foreach (KeyValuePair<WgoData, Wgo> kv in Busy)
                if (Here(view, atlas, kv.Value.transform.position, outdoor)) AddWgo(kv.Value, false);
            Drops.Clear();
            WorldProcesses.DropsWithProcess(Drops);
            foreach (KeyValuePair<DropData, DropView> kv in Drops)
            {
                if (!Here(view, atlas, kv.Value.transform.position, outdoor)) continue;
                if (!byKey.TryGetValue(kv.Key, out Target t) || t.World.DropView != kv.Value)
                    t = new Target { World = new WorldTarget { Drop = kv.Key, DropView = kv.Value }, Outlined = true };
                t.World.Renderers = WorldTargets.RenderersCached(kv.Value.gameObject);
                Keep(kv.Key, t);
            }

            (Candidates, spare) = (spare, Candidates);
            (byKey, byKeyNext) = (byKeyNext, byKey);
        }

        private static void Keep(object key, Target t)
        {
            byKeyNext[key] = t;
            spare.Add(t);
        }

        /// <summary>Dentro da vista, do mesmo lado (rua ou interior) e num trecho que a vista mostra.</summary>
        private static bool Here(PlaceView view, Atlas atlas, Vector3 p, bool outdoor)
        {
            if (!view.Sees(p, 2f) || (atlas.AreaOf(p) == null) != outdoor) return false;
            return !outdoor || Coverage.Current == null || Coverage.Current.Shows(p);
        }

        /// <summary>
        /// Só o que importa: personagens e objetos de uso (bancada, baú, canteiro, estação...). Natureza colhível (árvore,
        /// arbusto, toco: tipo Work) e enfeite (tipo None) entram só enquanto têm algo em andamento, e sem contorno.
        /// </summary>
        private static void AddWgo(Wgo w, bool always)
        {
            if (w == null || !w.gameObject.activeInHierarchy || !w.HasData || w.Data.IsHidden || byKeyNext.ContainsKey(w)) return;
            WgoData data = w.Data;
            if (!byKey.TryGetValue(w, out Target t) || t.Data != data || t.Door != null)
            {
                t = new Target { World = new WorldTarget { View = w, Data = data, Idle = true }, Data = data };
            }
            WGODef.InteractionType kind = data.Definition.interactionType;
            bool used = always || kind != WGODef.InteractionType.None && kind != WGODef.InteractionType.Work;
            if (t.World.Renderers == null || used || t.Character) t.World.Renderers = WorldTargets.RenderersCached(w.gameObject);
            if (!t.Outlined && !t.Character)
                foreach (Renderer r in t.World.Renderers) if (r != null && r.name == "bdy") { t.Character = true; break; }
            t.Outlined = used || t.Character;
            if (!t.Outlined && !WorldProcesses.HasCraftProcess(data.CraftComponent)) { byKeyNext[w] = t; return; }
            if (t.World.Renderers.Length > 0) Keep(w, t);
        }

        /// <summary>Para onde a porta leva: o nome da zona de destino, ou "Lado de fora"; null se o destino é desconhecido.</summary>
        private static string DoorName(Atlas atlas, Door door)
        {
            Place target = atlas.Through(door);
            if (target == null) return null;
            if (!target.Outdoor) return string.IsNullOrEmpty(target.Title) ? null : target.Title;
            WorldZone zone = atlas.TitleZoneAt(door.Dest.Position);
            string title = zone != null ? LLBase.L("wz_" + zone.Id) : null;
            return string.IsNullOrEmpty(title) || title == "wz_" + zone.Id ? L10n.Outside : title;
        }

        // ---------------- escolha ----------------

        /// <summary>Entre os objetos sob o cursor (o desenho ou a bolha nativa sobre ele) vence o de menor retângulo.</summary>
        private static Target Pick(Vector2 mouse)
        {
            Target best = null;
            float bestArea = float.MaxValue;
            foreach (Target t in Candidates)
            {
                if (t.Unnamed || !TryRect(t)) continue;
                float area = t.Rect.width * t.Rect.height;
                if (t.Door == null && !t.Character && WorldTargets.NearBubble(t.World.BodyRect, mouse))
                {
                    t.World.AddBubble();
                    t.Rect = t.World.Rect;
                }
                if (area < bestArea && t.Rect.Contains(mouse)) { best = t; bestArea = area; }
            }
            return best;
        }

        private static bool TryRect(Target t)
        {
            bool drawn = t.Door == null ? t.World.Alive : t.World.View != null && t.World.Renderers != null && t.World.Renderers.Length > 0;
            if (t.Door == null && !drawn) return false;
            if (t.Character) t.Rect = Box(t.World.Pivot, 0.4f, 1.3f);   // do tamanho do desenho, a partir dos pés
            else if (!drawn) t.Rect = Box(t.Data.Position, 0.6f, 1.4f);   // porta sem desenho próprio (só o gatilho no vão)
            else if (t == hover && t.Door == null)
            {
                t.World.UpdateRect();
                t.Rect = t.World.Rect;
            }
            else
            {
                t.World.UpdateBody();
                t.Rect = t.World.BodyRect;
            }
            return true;
        }

        private static Rect Box(Vector3 feet, float halfWidth, float height)
        {
            Transform cam = CameraSystem.Instance.WorldCamera.transform;
            Vector2 a = WorldTargets.Project(feet - cam.right * halfWidth), b = WorldTargets.Project(feet + cam.right * halfWidth + cam.up * height);
            return Rect.MinMaxRect(Mathf.Min(a.x, b.x), Mathf.Min(a.y, b.y), Mathf.Max(a.x, b.x), Mathf.Max(a.y, b.y));
        }

        private static void Show(PlaceView view, bool first)
        {
            nextRefresh = Time.unscaledTime + RefreshSeconds;
            if (tip == null) tip = new WorldTip("GK2Map_Target", Content);
            if (!TryRect(hover) || !tip.Place(hover.Rect)) return;
            if (hover.Door == null) { tip.Show(hover.World, detail, first); return; }
            Styles s = Styles.Read();
            if (s == null) return;
            doorAction = view.Atlas.AreaOf(hover.Door.Dest.Position) != null ? Action.Enter : Action.Leave;
            tip.Draw(new List<LazyWidgetDataBase>
            {
                new UITooltipTextWidgetData(hover.Name, TextAlignmentOptions.Center, s.Header),
                new UITooltipSeparatorWidgetData(),
                new UITooltipTextWidgetData(Pad.Active ? Pad.Icon(GameKey.Select) : doorAction == Action.Enter ? L10n.DoorEnter : L10n.DoorLeave, TextAlignmentOptions.Center, s.Description),
            }, first);
        }
    }
}
