using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Reflection;
using GK2Hud.Tooltips;
using GK2Hud.World;
using GK2Shared;
using HarmonyLib;
using LazyBearTechnology;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace GK2Map
{
    /// <summary>
    /// Vista do mundo (interior ou ar livre) a partir do mapa. Não cria câmera nem carrega cena: o mundo inteiro
    /// (interiores incluídos) vive na mesma cena e só é ligado por pedaços conforme a câmera do mundo. A vista desliga o
    /// Cinemachine, leva a câmera do mundo para o local e liga só o que cabe no vão da janela, do centro para as bordas,
    /// com um limite de tempo por quadro (<see cref="Load"/>). Ao ar livre ela anda por tudo o que o jogador já viu e o
    /// resto fica no preto (<see cref="Coverage"/>). Na janela, o pergaminho e o fundo da moldura somem e o mundo aparece
    /// pelo vão; ao sair (scroll para trás, botão direito, fechar a janela ou trocar de aba) tudo volta como estava.
    /// </summary>
    internal class PlaceView : MonoBehaviour
    {
        private const float CameraBack = 10f;
        private const float ZoomSeconds = 0.15f;
        private const float DragThreshold = 6f;
        private const float KeyboardSpeed = 14f;

        public static PlaceView Current { get; private set; }
        public static bool Active => Current != null;

        /// <summary>Para os cenários do green: clique esquerdo/direito simulados na posição do mouse virtual.</summary>
        public static bool TestLeftClick { get; set; }
        public static bool TestRightClick { get; set; }

        private MapZoom owner;
        private Place place;
        private Camera cam;
        private Behaviour brain;
        private bool brainWasEnabled;
        private Vector3 savedPos;
        private float savedOrtho;
        private Vector3 focus;
        private float ortho;
        private int level;
        private bool exited;

        private TimeOfDayPresets savedLight;
        private bool lightChanged;
        private readonly List<GameObject> hidden = new List<GameObject>();

        private GameObject content;
        private Image back;
        private Image shadow;
        private readonly List<GameObject> created = new List<GameObject>();

        private bool pressed;
        private bool dragging;
        private Vector2 pressPos;
        private Vector2 lastMouse;

        private struct Frame
        {
            public Place Place;
            public Vector3 Focus;
            public int Level;
        }

        private readonly List<Frame> stack = new List<Frame>();
        private TextMeshProUGUI title;
        private const float TitleSeconds = 2f;   // a qualidade soma todos os objetos da zona
        private float nextTitle;
        private WorldZone titleZone;
        private bool anchoring;
        private Vector2 anchorPx;
        private Vector3 anchorWorld;
        private readonly Outline outline = new Outline();

        public Place Place => place;
        public Atlas Atlas => owner.Atlas;
        public float Ortho => ortho;
        public Vector3 Focus => focus;
        private static WorldZoneWidget hudZone;
        public Camera Camera => cam;
        public RectTransform Viewport => owner.Scroll.viewport;

        public static bool Enter(MapZoom owner, Place place)
        {
            if (Active || owner == null || place == null) return false;
            CameraSystem cs = CameraSystem.Instance;
            Camera cam = cs != null ? cs.WorldCamera : null;
            if (cam == null || !cam.orthographic) return false;
            PlaceView v = owner.gameObject.AddComponent<PlaceView>();
            v.owner = owner;
            v.place = place;
            v.cam = cam;
            MapPad.LeaveMilestone(owner);
            v.Begin();
            Current = v;
            MapPad.RefreshTips(owner);
            return true;
        }

        private void Begin()
        {
            brain = cam.GetComponent("CinemachineBrain") as Behaviour;
            brainWasEnabled = brain != null && brain.enabled;
            savedPos = cam.transform.position;
            savedOrtho = cam.orthographicSize;
            if (brain != null) brain.enabled = false;
            BuildUi();
            savedLight = EnvironmentEngine.Instance != null ? LightField.GetValue(EnvironmentEngine.Instance) as TimeOfDayPresets : null;
            outline.Attach(cam);
            // Com a tela ampliada pelo jogo (pixel maior que 2) a câmera desenha um pouco além da tela: mede a escala real.
            float px = WorldTargets.Project(cam.transform.position + cam.transform.right).x - WorldTargets.Project(cam.transform.position).x;
            if (px > 1f) unitScale = Screen.height / (2f * savedOrtho * px);
            Show(place, place.Center, place.Outdoor ? 0 : -1);
        }

        /// <summary>Troca o lugar mostrado (sem mexer na pilha): foco, enquadramento, luz, título e carga do mundo.</summary>
        private void Show(Place next, Vector3 at, int lvl)
        {
            place = next;
            focus = at;
            level = lvl >= 0 ? lvl : FitsNear() ? 1 : 0;
            ortho = OrthoFor(level);
            anchoring = false;
            pressed = dragging = false;
            hasLastGround = false;
            terrain = null;
            if (place.Outdoor) Coverage.Current?.Finish();
            focus = ClampFocus(focus);
            PlaceInspect.Clear();
            ApplyLight();
            loaded = 0f;
            ApplyCamera();
            nextTitle = 0f;
            UpdateTitle();
            UITooltip.Hide();
            LazyAudio.PlayAndForget("gui_click");
        }

        /// <summary>
        /// Atravessa uma porta ou escada. Se ela leva de volta ao lugar de onde a vista veio, desfaz o passo (a pilha
        /// encolhe); senão empilha o lugar atual, e o scroll para trás volta por ele.
        /// </summary>
        public void Through(Door door)
        {
            Place next = Atlas != null ? Atlas.Through(door) : null;
            if (next == null) return;
            if (stack.Count > 0 && SamePlace(stack[stack.Count - 1].Place, next))
            {
                Frame f = stack[stack.Count - 1];
                stack.RemoveAt(stack.Count - 1);
                Show(f.Place, next.Outdoor ? door.Dest.Position : f.Focus, f.Level);
                return;
            }
            stack.Add(new Frame { Place = place, Focus = focus, Level = level });
            Show(next, next.Center, next.Outdoor ? 1 : -1);
        }

        private static bool SamePlace(Place a, Place b)
        {
            return a.Outdoor == b.Outdoor && (a.Outdoor || a.Area == b.Area);
        }

        /// <summary>Um passo para trás: o lugar anterior da pilha ou, sem pilha, o mapa (centrado onde a vista estava).</summary>
        private void Back()
        {
            if (stack.Count == 0)
            {
                Place was = place;
                Vector3 at = focus;
                MapZoom map = owner;
                Exit();
                if (was.Outdoor && map != null) map.CenterOnWorld(at);
                return;
            }
            Frame f = stack[stack.Count - 1];
            stack.RemoveAt(stack.Count - 1);
            Show(f.Place, f.Focus, f.Level);
        }

        /// <summary>O B do controle: o mesmo passo para trás da roda.</summary>
        public void StepBack()
        {
            if (!exited) Back();
        }

        private float OrthoFor(int lvl) => lvl == 0 ? savedOrtho * 2f : savedOrtho;

        /// <summary>O local cabe inteiro na área do mapa na escala normal do jogo? Senão a vista abre afastada (metade).</summary>
        private bool FitsNear()
        {
            Vector3[] c = Corners();
            float units = Units(savedOrtho);
            float width = (c[2].x - c[0].x) * units;
            float depth = (c[2].y - c[0].y) * units / Mathf.Max(0.1f, cam.transform.up.z);
            Bounds b = place.Boxes[0];
            return b.size.x <= width && b.size.z <= depth;
        }

        private void Update()
        {
            try { UpdateBody(); }
            catch (System.Exception e) { MapModule.Fail(e, "PlaceView.Update"); }
        }

        private void UpdateBody()
        {
            if (exited) return;
            if (cam == null || owner == null || owner.Scroll == null) { Exit(); return; }
            Vector2 mouse = MapZoom.Mouse;
            TooltipFeature tips = TooltipFeature.Current;
            bool onBubble = tips != null && tips.OverBubble(mouse);
            bool over = !onBubble && RectTransformUtility.RectangleContainsScreenPoint(Viewport, mouse, null);

            int steps = MapZoom.ReadScroll();
            if (steps != 0 && over)
            {
                if (steps < 0 && level == 0) { Back(); return; }
                if (steps > 0 && level == 1)
                {
                    // Já na escala normal: mais um passo de scroll sobre uma porta ou escada entra por ela.
                    Door door = PlaceInspect.DoorNear(mouse, DoorScrollRadius);
                    if (door != null) { Through(door); return; }
                }
                int nextLevel = Mathf.Clamp(level + steps, 0, 1);
                if (nextLevel != level)
                {
                    level = nextLevel;
                    anchoring = true;
                    anchorPx = mouse - ViewCenter();
                    anchorWorld = focus + GroundOffset(anchorPx, ortho);
                }
            }
            if (Input.GetMouseButtonDown(1) && !onBubble && (tips == null || !tips.TookRightClick) || TestRightClick)
            {
                TestRightClick = false;
                Exit();
                return;
            }

            float units = Units(ortho);
            if (Input.GetMouseButtonDown(0) && over)
            {
                pressed = true;
                dragging = false;
                pressPos = lastMouse = mouse;
            }
            if (pressed && Input.GetMouseButton(0))
            {
                if (!dragging && (mouse - pressPos).sqrMagnitude > DragThreshold * DragThreshold) dragging = true;
                if (dragging)
                {
                    Vector2 d = mouse - lastMouse;
                    focus.x -= d.x * units;
                    focus.z -= d.y * units / Mathf.Max(0.1f, cam.transform.up.z);
                }
                lastMouse = mouse;
            }
            bool clicked = TestLeftClick || MapZoom.PadClick;
            TestLeftClick = MapZoom.PadClick = false;
            if (pressed && Input.GetMouseButtonUp(0))
            {
                if (!dragging && over) clicked = true;
                pressed = dragging = false;
            }
            Vector2 dir = Pad.Active ? LazyInput.GetDirection2() : LazyInput.GetDirection();
            if (dir.sqrMagnitude > 0.0001f)
            {
                float k = KeyboardSpeed * (ortho / savedOrtho) * Time.unscaledDeltaTime;
                focus.x += dir.x * k;
                focus.z += dir.y * k;
            }
            if (Pad.Active) PushEdge(mouse, units);
            float target = OrthoFor(level);
            if (!Mathf.Approximately(ortho, target))
            {
                ortho = Mathf.MoveTowards(ortho, target, savedOrtho * Time.unscaledDeltaTime / ZoomSeconds);
                // O ponto do chão sob o cursor fica parado enquanto a escala muda.
                if (anchoring && !dragging) focus = anchorWorld - GroundOffset(anchorPx, ortho);
            }
            else anchoring = false;
            focus = ClampFocus(focus);
            ApplyCamera();
            UpdateTitle();
            Door through = PlaceInspect.Tick(this, mouse, over && !dragging, clicked);
            outline.Draw(PlaceInspect.HoverRenderers, Units(ortho));
            if (through != null) Through(through);
        }

        /// <summary>Cursor do controle encostado na borda e ainda empurrando: a vista anda com ele, como no mapa nativo.</summary>
        private void PushEdge(Vector2 at, float units)
        {
            MapVirtualCursor cursor = owner.Cursor;
            if (cursor == null) return;
            Vector2 d = cursor.DesiredMovementDelta;
            if (d.sqrMagnitude <= 0.0001f) return;
            Vector3[] c = Corners();
            float margin = EdgeMarginRef(owner.Widget) * LazyUI.ScaleFactor;
            if (d.x < 0f && at.x < c[0].x + margin || d.x > 0f && at.x > c[2].x - margin) focus.x += d.x * units;
            if (d.y < 0f && at.y < c[0].y + margin || d.y > 0f && at.y > c[2].y - margin) focus.z += d.y * units / Mathf.Max(0.1f, cam.transform.up.z);
        }

        private static readonly AccessTools.FieldRef<MapPageWidget, float> EdgeMarginRef = AccessTools.FieldRefAccess<MapPageWidget, float>("cursorBorderMargin");

        private const float DoorScrollRadius = 70f;
        private float unitScale = 1f;

        /// <summary>Unidades do mundo por pixel de tela.</summary>
        private float Units(float atOrtho) => 2f * atOrtho / Screen.height * unitScale;

        private static readonly Vector3[] CornerBuffer = new Vector3[4];

        /// <summary>Cantos do vão da janela em px de tela (0 = embaixo à esquerda, 2 = em cima à direita).</summary>
        private Vector3[] Corners()
        {
            Viewport.GetWorldCorners(CornerBuffer);
            return CornerBuffer;
        }

        private Vector2 ViewCenter()
        {
            Vector3[] c = Corners();
            return (c[0] + c[2]) * 0.5f;
        }

        /// <summary>Deslocamento no chão (XZ) de um ponto a <paramref name="px"/> pixels do centro da vista.</summary>
        private Vector3 GroundOffset(Vector2 px, float atOrtho)
        {
            float units = Units(atOrtho);
            return new Vector3(px.x * units, 0f, px.y * units / Mathf.Max(0.1f, cam.transform.up.z));
        }

        /// <summary>O mesmo na escala normal do jogo, antes de a vista abrir.</summary>
        public static Vector2 NearHalfExtents(RectTransform viewport)
        {
            viewport.GetWorldCorners(CornerBuffer);
            Camera cam = CameraSystem.Instance.WorldCamera;
            float units = cam.orthographicSize / Screen.height;
            return new Vector2((CornerBuffer[2].x - CornerBuffer[0].x) * units, (CornerBuffer[2].y - CornerBuffer[0].y) * units / Mathf.Max(0.1f, cam.transform.up.z));
        }

        /// <summary>Metade do que a vista mostra do chão, em unidades do mundo (X e Z).</summary>
        public Vector2 ViewHalfExtents()
        {
            Vector3[] c = Corners();
            Vector3 half = GroundOffset((c[2] - c[0]) * 0.5f, ortho);
            return new Vector2(half.x, half.z);
        }

        /// <summary>Um ponto do mundo está na vista? <paramref name="margin"/> em unidades além da borda.</summary>
        public bool Sees(Vector3 p, float margin)
        {
            Vector2 half = ViewHalfExtents(), d = OnScreen(p) - OnScreen(focus);
            return Mathf.Abs(d.x) <= half.x + margin && Mathf.Abs(d.y) <= half.y + margin;
        }

        private static Vector2 OnScreen(Vector3 p) => new Vector2(p.x, p.z + p.y * Coverage.Lift);

        /// <summary>
        /// Ao ar livre o centro da vista anda por onde o jogador já viu (<see cref="Coverage"/>) e segue a altura do chão
        /// dali. Interior: dentro das zonas visitadas e sobre chão (a sala é menor que a vista, e fora dela é só preto).
        /// </summary>
        private Vector3 ClampFocus(Vector3 p)
        {
            Coverage seen = place.Outdoor ? Coverage.Current : null;
            if (seen != null && seen.Ready)
            {
                Vector2 at = seen.Clamp(OnScreen(p));
                float y = seen.Height(at);
                return new Vector3(at.x, y, at.y - y * Coverage.Lift);
            }
            p = ClampToBoxes(p);
            if (place.Outdoor) return p;
            if (terrain == null) terrain = new TerrainMap(LazySingleton<ChunkManager>.Instance, place.Boxes);
            if (terrain.Empty) return p;
            if (terrain.HasGround(p.x, p.z)) { lastGround = p; hasLastGround = true; return p; }
            return hasLastGround ? lastGround : p;
        }

        private TerrainMap terrain;
        private Vector3 lastGround;
        private bool hasLastGround;

        private Vector3 ClampToBoxes(Vector3 p)
        {
            Vector2 shrink = place.Outdoor ? ViewHalfExtents() : Vector2.zero;
            Vector3 best = p;
            float bestDist = float.MaxValue;
            foreach (Bounds b in place.Boxes)
            {
                float x0 = b.min.x + shrink.x, x1 = b.max.x - shrink.x, z0 = b.min.z + shrink.y, z1 = b.max.z - shrink.y;
                float x = x0 > x1 ? b.center.x : Mathf.Clamp(p.x, x0, x1);
                float z = z0 > z1 ? b.center.z : Mathf.Clamp(p.z, z0, z1);
                float d = (x - p.x) * (x - p.x) + (z - p.z) * (z - p.z);
                if (d < bestDist)
                {
                    bestDist = d;
                    best = new Vector3(x, p.y, z);
                }
            }
            return best;
        }

        private void UpdateTitle()
        {
            if (title == null) return;
            WorldZone zone = Atlas != null ? Atlas.TitleZoneAt(focus) : null;
            if (zone == titleZone && Time.unscaledTime < nextTitle) return;
            titleZone = zone;
            nextTitle = Time.unscaledTime + TitleSeconds;
            string text = zone != null ? ZoneInfo.Label(zone, hudZone) : string.Empty;
            if (title.text != text) title.text = text ?? string.Empty;
        }

        /// <summary>Põe o ponto <see cref="focus"/> no centro da área do mapa (que não é o centro da tela).</summary>
        private void ApplyCamera()
        {
            Transform t = cam.transform;
            Vector2 off = (ViewCenter() - new Vector2(Screen.width, Screen.height) * 0.5f) * Units(ortho);
            Vector3 pos = focus - t.forward * CameraBack - t.right * off.x - t.up * off.y;
            bool moved = pos != t.position || !Mathf.Approximately(cam.orthographicSize, ortho);
            t.position = pos;
            cam.orthographicSize = ortho;
            Load(off, moved);
            if (moved || Time.unscaledTime >= nextNotice)
            {
                nextNotice = Time.unscaledTime + StillSeconds;
                NotifyCameraMoved();
            }
            PlaceMask();
        }

        /// <summary>Com a vista parada, de quanto em quanto tempo o mundo é conferido (personagem que entra ou sai).</summary>
        private const float StillSeconds = 0.2f;
        private const double LoadMs = 12.0;
        private float nextNotice, nextCull;
        private float loaded;           // campo de visão (como ortho) já carregado em volta do foco
        private float loadStep = 0.2f;  // quanto dele cada passo acrescenta; se ajusta ao tempo medido

        /// <summary>
        /// Liga o que a vista mostra. Num lugar novo começa pelo centro e cresce até as bordas, tantos passos quantos
        /// couberem em <see cref="LoadMs"/> por quadro; enquanto isso as cortinas cobrem o que falta. Um computador lento
        /// leva mais quadros, sem travar nenhum. Depois só refaz quando a vista anda.
        /// </summary>
        private void Load(Vector2 off, bool moved)
        {
            if (loaded >= ortho)
            {
                loaded = ortho;
                if (moved || Time.unscaledTime >= nextCull) Cull(off, ortho);
            }
            else
            {
                double spent = 0, ms;
                do
                {
                    loaded = Mathf.Min(ortho, loaded + loadStep * ortho);
                    ms = Cull(off, loaded);
                    spent += ms;
                    loadStep = Mathf.Clamp(loadStep * (float)(LoadMs * 0.5 / System.Math.Max(0.3, ms)), 0.15f, 0.5f);   // cada passagem tem um custo fixo: passos miúdos só demoram
                }
                while (loaded < ortho && spent + ms < LoadMs);
            }
            float hide = (1f - loaded / ortho) * 0.5f;
            if (curtains.Count < 4) return;
            SetAnchors(curtains[0], 0f, 0f, hide, 1f);
            SetAnchors(curtains[1], 1f - hide, 0f, 1f, 1f);
            SetAnchors(curtains[2], hide, 0f, 1f - hide, hide);
            SetAnchors(curtains[3], hide, 1f - hide, 1f - hide, 1f);
        }

        private static void SetAnchors(RectTransform rt, float x0, float y0, float x1, float y1)
        {
            if (rt.gameObject.activeSelf != (x1 > x0 && y1 > y0)) rt.gameObject.SetActive(x1 > x0 && y1 > y0);
            rt.anchorMin = new Vector2(x0, y0);
            rt.anchorMax = new Vector2(x1, y1);
        }

        private static readonly MethodInfo ProcessChunks = AccessTools.Method(typeof(ChunkManager), "TryProcessChunkVisibility");
        private static readonly FieldInfo ChunkLastPos = AccessTools.Field(typeof(ChunkManager), "lastVisibilityCameraPosition");
        private static readonly FieldInfo ChunkHasLastPos = AccessTools.Field(typeof(ChunkManager), "hasLastVisibilityCameraPosition");
        private static readonly object[] AsCameraUpdate = { true };

        /// <summary>
        /// Refaz a visibilidade dos pedaços do mundo só para o vão da janela (a tela em volta está coberta), no campo de
        /// visão dado. O <c>ChunkManager</c> tira os planos de corte da câmera, então ela recebe por um instante a projeção
        /// desse recorte, como o próprio jogo faz ao trocar de resolução. Ele só carrega as partes dos objetos aos poucos
        /// quando entende que a câmera está andando devagar: a posição anterior diz isso.
        /// </summary>
        /// <returns>Milissegundos gastos.</returns>
        private double Cull(Vector2 off, float atOrtho)
        {
            nextCull = Time.unscaledTime + StillSeconds;
            ChunkManager chunks = LazySingleton<ChunkManager>.Instance;
            if (chunks == null) return 0;
            long t0 = Stopwatch.GetTimestamp();
            Vector3[] c = Corners();
            Vector2 half = (Vector2)(c[2] - c[0]) * (0.5f * Units(atOrtho));
            cam.projectionMatrix = Matrix4x4.Ortho(off.x - half.x, off.x + half.x, off.y - half.y, off.y + half.y, cam.nearClipPlane, cam.farClipPlane);
            try
            {
                ChunkLastPos.SetValue(chunks, cam.transform.position - cam.transform.right * 0.01f);
                ChunkHasLastPos.SetValue(chunks, true);
                ProcessChunks.Invoke(chunks, AsCameraUpdate);
            }
            finally { cam.ResetProjectionMatrix(); }
            return (Stopwatch.GetTimestamp() - t0) * 1000.0 / Stopwatch.Frequency;
        }

        private readonly List<RectTransform> curtains = new List<RectTransform>();
        private RawImage mask;

        /// <summary>O preto da <see cref="Coverage"/> por cima do que o jogador nunca viu, alinhado ao mundo.</summary>
        private void PlaceMask()
        {
            if (mask == null) return;
            Coverage seen = place.Outdoor ? Coverage.Current : null;
            Texture2D tex = seen != null && seen.Ready ? seen.Mask : null;
            if (mask.enabled != (tex != null)) mask.enabled = tex != null;
            if (tex == null) return;
            if (mask.texture != tex) mask.texture = tex;
            mask.uvRect = seen.MaskRect(OnScreen(focus), ViewHalfExtents());
        }

        /// <summary>
        /// Com o Cinemachine desligado ninguém avisa o jogo que a câmera andou, e é nesse aviso
        /// (<c>CinemachineCore.CameraUpdatedEvent</c>) que as bolhas dos objetos se reposicionam. A vista dispara o mesmo
        /// aviso; o <c>ChunkManager</c>, que também o ouve, fica de fora porque <see cref="Cull"/> já fez a parte dele.
        /// </summary>
        private void NotifyCameraMoved()
        {
            if (brain == null || brainEventMissing) return;
            if (cameraEvent == null)
            {
                Assembly cine = brain.GetType().Assembly;
                Type core = cine.GetType("Cinemachine.CinemachineCore") ?? cine.GetType("Unity.Cinemachine.CinemachineCore");
                FieldInfo f = core?.GetField("CameraUpdatedEvent", BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static);
                cameraEvent = f?.GetValue(null);
                cameraEventInvoke = cameraEvent?.GetType().GetMethod("Invoke", new[] { brain.GetType() });
                cameraEventArgs = new object[] { brain };
                if (cameraEventInvoke == null)
                {
                    MapModule.Log.LogWarning("CameraUpdatedEvent não encontrado: bolhas não vão acompanhar a vista");
                    brainEventMissing = true;
                    return;
                }
            }
            ChunkManager chunks = LazySingleton<ChunkManager>.Instance;
            bool was = chunks != null && chunks.IsActive;
            if (was) chunks.IsActive = false;
            try { cameraEventInvoke.Invoke(cameraEvent, cameraEventArgs); }
            finally { if (was) chunks.IsActive = true; }
        }

        private object cameraEvent;
        private MethodInfo cameraEventInvoke;
        private object[] cameraEventArgs;
        private bool brainEventMissing;

        private static readonly FieldInfo LightField = AccessTools.Field(typeof(EnvironmentEngine), "timesOfDay");
        private static readonly FieldInfo LightsField = AccessTools.Field(typeof(EnvironmentEngine), "availablePresets");
        private static readonly MethodInfo LightChanged = AccessTools.Method(typeof(EnvironmentEngine), "OnTimeOfDayChanged");

        /// <summary>
        /// Luz e som ambiente do interior, como ao entrar pela porta, mas trocando só o preset em uso: o nome do preset
        /// que vai para o save (<c>EnvironmentData.timeOfDayPresetName</c>) não muda.
        /// </summary>
        private void ApplyLight()
        {
            EnvironmentEngine env = EnvironmentEngine.Instance;
            if (env == null || string.IsNullOrEmpty(place.Light)) return;
            var all = LightsField.GetValue(env) as Dictionary<string, TimeOfDayPresets>;
            if (all == null || !all.TryGetValue(place.Light, out TimeOfDayPresets wanted) || wanted == null) return;
            if (LightField.GetValue(env) as TimeOfDayPresets == wanted) return;
            SetLight(env, wanted);
            lightChanged = true;
        }

        /// <summary>
        /// O que o jogo faz ao trocar de preset no teleporte (<c>SetTimeOfDayPresetAsync</c>), menos gravar o nome no
        /// save: luz, som ambiente e o clima pausado em interior (sem isso chove dentro de casa).
        /// </summary>
        private static void SetLight(EnvironmentEngine env, TimeOfDayPresets preset)
        {
            LightField.SetValue(env, preset);
            LightChanged.Invoke(env, new object[] { env.Data.TimeOfDay, true });
            WeatherSystem weather = WeatherSystem.Instance;
            if (weather != null)
            {
                weather.SetPauseState(WeatherSystemPauseFlag.TimeOfDay, preset.indoorPreset);
                weather.ApplySoundParameters(preset.indoorPreset, preset.applySfxFromOutdoor);
            }
            env.SyncIndoorAudioSnapshot();
        }

        private void BuildUi()
        {
            content = owner.Scroll.content.gameObject;
            content.SetActive(false);
            // As bordas esfumadas do pergaminho (irmãs do conteúdo) não fazem sentido sobre o mundo.
            foreach (Transform t in Viewport)
                if (t.gameObject != content && t.gameObject.activeSelf && t.name.StartsWith("Fade"))
                {
                    t.gameObject.SetActive(false);
                    hidden.Add(t.gameObject);
                }

            Transform root = owner.transform;
            while (root != null && root.Find("BgShadow") == null) root = root.parent;
            if (root != null)
            {
                back = FindBack(root);
                if (back != null) back.enabled = false;
                shadow = root.Find("BgShadow").GetComponent<Image>();
                if (shadow != null && shadow.enabled)
                {
                    shadow.enabled = false;
                    BuildShadowStrips(shadow);
                }
                else shadow = null;
            }
            BuildTitle();
        }

        /// <summary>
        /// Fundo opaco da moldura da janela atrás do mapa: a imagem "Back" (fora da página do mapa) que cobre a área
        /// visível. O caminho muda entre a janela do TAB e a janela de mapa dos marcos; o nome não.
        /// </summary>
        private Image FindBack(Transform root)
        {
            Vector3[] c = Corners();
            Vector2 center = (c[0] + c[2]) * 0.5f;
            foreach (Image img in root.GetComponentsInChildren<Image>(false))
            {
                if (img.name != "Back" || !img.enabled || img.transform.IsChildOf(owner.transform)) continue;
                if (RectTransformUtility.RectangleContainsScreenPoint(img.rectTransform, center, null)) return img;
            }
            return null;
        }

        private const int BlackSortingOrder = 45;

        /// <summary>
        /// Em volta do vão: o escurecimento nativo (que cobria a tela toda) é refeito em quatro faixas, e por baixo
        /// do HUD entra um fundo preto, porque o mundo ali é o do local visto e vazaria pela borda da moldura. O preto
        /// fica acima das bolhas de objetos (ordem 40) e abaixo do HUD (50).
        /// </summary>
        private void BuildShadowStrips(Image shadowImage)
        {
            RectTransform host = shadowImage.rectTransform;
            Strips(host, shadowImage.color, shadowImage.sprite, shadowImage.raycastTarget);

            Canvas rootCanvas = host.GetComponentInParent<Canvas>();
            Transform uiRoot = rootCanvas != null ? rootCanvas.transform.parent : null;
            if (uiRoot == null) return;
            var go = new GameObject("GK2Map_Black", typeof(RectTransform), typeof(Canvas));
            var rt = (RectTransform)go.transform;
            rt.SetParent(uiRoot, false);
            rt.anchorMin = Vector2.zero;
            rt.anchorMax = Vector2.one;
            rt.offsetMin = rt.offsetMax = Vector2.zero;
            Canvas canvas = go.GetComponent<Canvas>();
            canvas.overrideSorting = true;
            canvas.sortingOrder = BlackSortingOrder;
            created.Add(go);
            Strips(rt, Color.black, null, false);

            var hole = new GameObject("GK2Map_Hole", typeof(RectTransform));
            var ht = (RectTransform)hole.transform;
            ht.SetParent(rt, false);
            Vector3[] c = Corners();
            Vector2 lo = rt.InverseTransformPoint(c[0]), hi = rt.InverseTransformPoint(c[2]);
            ht.anchorMin = ht.anchorMax = rt.pivot;
            ht.pivot = Vector2.zero;
            ht.anchoredPosition = lo;
            ht.sizeDelta = hi - lo;
            mask = Cover<RawImage>(ht, "Mask");
            for (int i = 0; i < 4; i++) curtains.Add(Cover<Image>(ht, "Curtain").rectTransform);
        }

        /// <summary>Um preto do tamanho do vão da janela.</summary>
        private static T Cover<T>(RectTransform parent, string name) where T : MaskableGraphic
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(CanvasRenderer));
            T g = go.AddComponent<T>();
            g.color = Color.black;
            g.raycastTarget = false;
            g.rectTransform.SetParent(parent, false);
            g.rectTransform.anchorMin = Vector2.zero;
            g.rectTransform.anchorMax = Vector2.one;
            g.rectTransform.offsetMin = g.rectTransform.offsetMax = Vector2.zero;
            return g;
        }

        private void Strips(RectTransform host, Color color, Sprite sprite, bool raycast)
        {
            Vector3[] c = Corners();
            Vector2 lo = host.InverseTransformPoint(c[0]);
            Vector2 hi = host.InverseTransformPoint(c[2]);
            Rect r = host.rect;
            Strip(host, color, sprite, raycast, r.xMin, r.yMin, lo.x, r.yMax);
            Strip(host, color, sprite, raycast, hi.x, r.yMin, r.xMax, r.yMax);
            Strip(host, color, sprite, raycast, lo.x, hi.y, hi.x, r.yMax);
            Strip(host, color, sprite, raycast, lo.x, r.yMin, hi.x, lo.y);
        }

        private void Strip(RectTransform host, Color color, Sprite sprite, bool raycast, float x0, float y0, float x1, float y1)
        {
            if (x1 - x0 <= 0f || y1 - y0 <= 0f) return;
            var go = new GameObject("GK2Map_Shadow", typeof(RectTransform), typeof(CanvasRenderer), typeof(Image));
            var rt = (RectTransform)go.transform;
            rt.SetParent(host, false);
            rt.anchorMin = rt.anchorMax = host.pivot;
            rt.pivot = Vector2.zero;
            rt.anchoredPosition = new Vector2(x0, y0);
            rt.sizeDelta = new Vector2(x1 - x0, y1 - y0);
            Image img = go.GetComponent<Image>();
            img.sprite = sprite;
            img.color = color;
            img.raycastTarget = raycast;
            created.Add(go);
        }

        private static readonly AccessTools.FieldRef<WorldZoneWidget, TextMeshProUGUI> HudLabelRef = AccessTools.FieldRefAccess<WorldZoneWidget, TextMeshProUGUI>("worldZoneLabel");

        /// <summary>
        /// Nome e informação do local no alto da vista ("Morgue 5/7"), no rótulo clonado da placa de zona do HUD: mesma
        /// fonte, estilo e ícones que o jogo usa para dizer onde o jogador está.
        /// </summary>
        private void BuildTitle()
        {
            if (hudZone == null) hudZone = FindFirstObjectByType<WorldZoneWidget>(FindObjectsInactive.Include);
            TextMeshProUGUI model = hudZone != null ? HudLabelRef(hudZone) : null;
            if (model == null) return;
            GameObject go = Instantiate(model.gameObject, Viewport, false);
            go.name = "GK2Map_Title";
            foreach (LocalizedLabel l in go.GetComponents<LocalizedLabel>()) DestroyImmediate(l);
            foreach (LayoutElement l in go.GetComponents<LayoutElement>()) DestroyImmediate(l);
            var rt = (RectTransform)go.transform;
            rt.localScale = Vector3.one;
            rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 1f);
            rt.pivot = new Vector2(0.5f, 1f);
            rt.sizeDelta = new Vector2(400f, 24f);
            rt.anchoredPosition = new Vector2(0f, -8f);
            TextMeshProUGUI text = go.GetComponent<TextMeshProUGUI>();
            text.alignment = TextAlignmentOptions.Top;
            text.textWrappingMode = TextWrappingModes.NoWrap;
            text.raycastTarget = false;
            text.text = string.Empty;
            title = text;
            go.SetActive(true);
            created.Add(go);
        }

        public void Exit()
        {
            if (exited) return;
            exited = true;
            if (Current == this) Current = null;
            outline.Detach();
            stack.Clear();
            PlaceInspect.Clear();
            foreach (GameObject go in created) if (go != null) Destroy(go);
            created.Clear();
            foreach (GameObject go in hidden) if (go != null) go.SetActive(true);
            hidden.Clear();
            EnvironmentEngine env = EnvironmentEngine.Instance;
            if (lightChanged && env != null && savedLight != null) SetLight(env, savedLight);
            lightChanged = false;
            if (shadow != null) shadow.enabled = true;
            if (back != null) back.enabled = true;
            if (content != null) content.SetActive(true);
            if (cam != null)
            {
                cam.transform.position = savedPos;
                cam.orthographicSize = savedOrtho;
                if (brain != null) brain.enabled = brainWasEnabled;
                LazySingleton<ChunkManager>.Instance?.ForceProcessVisibility();
            }
            MapPad.RefreshTips(MapZoom.Shown);
            Destroy(this);
        }

        private void OnDisable()
        {
            Exit();
        }
    }
}
