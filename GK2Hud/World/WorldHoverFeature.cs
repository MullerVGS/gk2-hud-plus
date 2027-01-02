using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using GK2Hud.Tooltips;
using HarmonyLib;
using LazyBearTechnology;
using UnityEngine;
using UnityEngine.EventSystems;
using Object = UnityEngine.Object;

namespace GK2Hud.World
{
    /// <summary>
    /// Tooltip ao parar o mouse sobre algo em andamento no mundo (craft, canteiro, corpo...). O desenho é do
    /// <see cref="WorldTip"/>, o mesmo da vista do mapa; aqui fica quando mostrar e para qual objeto. Escolha do alvo a ~5 Hz; conteúdo refeito a ~4 Hz e só redesenhado quando muda (sem piscar, sem som repetido).
    /// Só leitura do estado do jogo.
    /// </summary>
    internal sealed class WorldHoverFeature : IDisposable
    {
        internal static WorldHoverFeature Current;

        internal const string ProxyName = PinStack.Prefix + "WorldProxy";
        private const float PickInterval = 0.2f;
        private const float RefreshInterval = 0.25f;
        private const float MoveThreshold = 4f;   // px de tela: menos que isso conta como mouse parado

        private readonly ConfigEntry<float> delay;
        internal readonly WorldTargets Targets = new WorldTargets();
        internal readonly WorldContent Content = new WorldContent();

        private WorldTip tip;
        private WorldTarget target;
        private float targetSince, stillSince, nextPick, nextRefresh;
        private Vector2 stillAnchor;
        private bool dismissed;
        private bool loggedError;
        private readonly List<RaycastResult> uiHits = new List<RaycastResult>();
        private PointerEventData pointer;
        private EventSystem pointerOwner;

        /// <summary>Modo de teste (cenários gk2hud-mundo-*.cs): no green o mouse não mexe.</summary>
        internal Vector2? VirtualMouse { get; set; }

        public WorldHoverFeature(HarmonyLib.Harmony harmony, ConfigEntry<float> delay)
        {
            this.delay = delay;
            TipWidgets.Acquire(harmony, TipWidgets.User.World);
            Current = this;
            int orphans = DestroyOrphans();
            if (orphans > 0) HudModule.Log.LogInfo($"proxies de mundo órfãos destruídos: {orphans}");
            tip = new WorldTip(ProxyName, Content);
        }

        public void Dispose()
        {
            tip.Dispose();
            TipWidgets.Release();
            target = null;
            if (Current == this) Current = null;
        }

        /// <summary>Restos de uma carga anterior: procura pelo nome entre os filhos do pai do UITooltip.</summary>
        private static int DestroyOrphans()
        {
            UITooltip native = Native.Instance;
            if (native == null || native.transform.parent == null) return 0;
            int n = 0;
            Transform parent = native.transform.parent;
            for (int i = parent.childCount - 1; i >= 0; i--)
            {
                Transform ch = parent.GetChild(i);
                if (ch.name == ProxyName) { Object.Destroy(ch.gameObject); n++; }
            }
            return n;
        }

        public void Update()
        {
            try { Tick(); }
            catch (Exception ex)
            {
                if (!loggedError) HudModule.Log.LogError("hover no mundo: " + ex);
                loggedError = true;
                tip.Hide();
                target = null;
            }
        }

        private void Tick()
        {
            float now = Time.unscaledTime;
            Vector2 mouse = PadCursor.At(VirtualMouse);
            if ((mouse - stillAnchor).sqrMagnitude > MoveThreshold * MoveThreshold)
            {
                stillAnchor = mouse;
                stillSince = now;
            }

            if (!Ready())
            {
                Lose();
                return;
            }

            if (now >= nextPick)
            {
                nextPick = now + PickInterval;
                WorldTarget picked = OverUI(mouse) ? null : Targets.Pick(mouse);
                if (!WorldTarget.Same(picked, target))
                {
                    tip.Release();
                    target = picked;
                    targetSince = now;
                    dismissed = false;
                }
                else if (picked != null)
                {
                    target = picked;   // mesmo objeto, retângulo atualizado
                }
            }
            if (target == null || !target.Alive) { Lose(); return; }

            target.UpdateRect();
            if (!tip.Place(target.Rect)) return;

            if (tip.Taken)
            {
                tip.Hide();   // não volta por cima do que tomou o lugar
                dismissed = true;
            }
            if (dismissed) return;

            if (!tip.Showing)
            {
                // Tentativas a 4 Hz: se o funil recusar (alvo recém-fixado sob o mouse), não remonta o conteúdo por frame.
                if (now - Mathf.Max(stillSince, targetSince) < delay.Value || now < nextRefresh) return;
                nextRefresh = now + RefreshInterval;
                tip.Show(target, false, true);
            }
            else if (now >= nextRefresh)
            {
                nextRefresh = now + RefreshInterval;
                tip.Show(target, false, false);
            }
        }

        private void Lose()
        {
            tip.Hide();
            target = null;
            dismissed = false;
        }

        /// <summary>Gameplay livre com ponteiro (mouse ou o <see cref="PadCursor"/>): sem janela, sem cutscene/diálogo/sono, sem mira/ataque, sem construir nem carregar objeto para plantar/colocar.</summary>
        private static bool Ready()
        {
            // Na abertura do jogo (antes de existir partida) algum getter abaixo lança NRE: não é erro, só "não pronto".
            try { return ReadyUnsafe(); }
            catch (NullReferenceException) { return false; }
        }

        private static bool ReadyUnsafe()
        {
            if (LazyInput.IsGamepadActive && !PadCursor.Visible) return false;
            MainGame game = MainGame.Instance;
            PlayerController pc = MainGame.PlayerController;
            if (game == null || game.GameSave == null || pc == null || MainGame.PlayerData == null) return false;
            if (CameraSystem.Instance == null || CameraSystem.Instance.WorldCamera == null) return false;
            if (LazyWindowsStackController.ActiveWindow != null || LazyWindowsStackController.HasAnyModalWindowOpened) return false;
            if (!pc.IsControlsEnabledExcept(TakenControlType.ByWork)) return false;
            if (PlayerInputHandler.IsAttackFocusHeld()) return false;
            SSMState st = pc.Ssm?.CurState;
            if (st != null && (st is PlantingPlayerState || st.GetType().Name.StartsWith("Attack", StringComparison.Ordinal))) return false;
            // Modo de construção (BuildManager já tira o controle por ByBuilding; o campo direto evita o getter Instance,
            // que procura na cena e loga erro quando não acha).
            BuildController bc = BuildControllerRef();
            if (bc != null && bc.IsBuildModeActive) return false;
            return Native.Instance != null;
        }

        private static readonly AccessTools.FieldRef<BuildController> BuildControllerRef =
            AccessTools.StaticFieldRefAccess<BuildController>(AccessTools.Field(typeof(BuildController), "cachedInstance"));

        /// <summary>
        /// Ponteiro sobre UI (HUD, bolhas fixadas...). Raycast próprio em vez de IsPointerOverGameObject para valer também
        /// com o mouse virtual; as bolhas nativas sobre objetos (UIObjectBubbleManager) contam como mundo.
        /// </summary>
        private bool OverUI(Vector2 mouse)
        {
            EventSystem es = EventSystem.current;
            if (es == null) return false;
            if (pointer == null || pointerOwner != es) { pointer = new PointerEventData(es); pointerOwner = es; }
            pointer.position = mouse;
            uiHits.Clear();
            es.RaycastAll(pointer, uiHits);
            Transform bubbles = UIObjectBubbleManager.Instance != null ? UIObjectBubbleManager.Instance.transform : null;
            foreach (RaycastResult h in uiHits)
            {
                if (h.gameObject == null) continue;
                if (bubbles != null && h.gameObject.transform.IsChildOf(bubbles)) continue;
                return true;
            }
            return false;
        }

        /// <summary>Resumo do estado para os cenários.</summary>
        internal string Describe()
        {
            return "target=" + (target?.Describe() ?? "-") + " showing=" + tip.Showing + " dismissed=" + dismissed + tip.Describe();
        }
    }
}
