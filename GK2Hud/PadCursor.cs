using System;
using GK2Hud.Calendar;
using GK2Hud.Hud;
using GK2Hud.Tooltips;
using GK2Hud.World;
using GK2Shared;
using HarmonyLib;
using LazyBearTechnology;
using UnityEngine;
using Object = UnityEngine.Object;

namespace GK2Hud
{
    /// <summary>
    /// Ponteiro do controle fora das janelas: o analógico direito (que o jogo não usa ali) move um cursor, e tudo o que
    /// segue o mouse no mundo e no HUD (tooltips, medalhão, números das barras) passa a segui-lo. O desenho é o cursor que o
    /// próprio jogo usa no mapa com controle. Ele nasce no personagem, some depois de parado (enquanto não há tooltip para
    /// ler) e some quando o jogador anda. Dentro das janelas quem manda é o foco do jogo.
    /// </summary>
    internal static class PadCursor
    {
        private const string Name = PinStack.Prefix + "PadCursor";
        private const float DeadZone = 0.2f, IdleSeconds = 4f, WalkSeconds = 0.5f, KeepSeconds = 3f;   // 4 s = o mouse do jogo (mouseAutohideTime)
        private const float MinSpeed = 420f, MaxSpeed = 1250f, Accelerate = 1500f;   // px de tela por segundo em 1080p
        private static readonly Vector2 Away = new Vector2(-10000f, -10000f);

        private static GameObject view;
        private static Vector2 pos;
        private static float lastMove = float.NegativeInfinity, hiddenAt = float.NegativeInfinity, speed;
        private static bool visible, failed;

        public static bool Visible => visible;

        /// <summary>Ponteiro em px de tela: o dos testes, o do controle (longe de tudo enquanto escondido) ou o mouse.</summary>
        public static Vector2 At(Vector2? test) => test ?? (Pad.Active ? visible ? pos : Away : (Vector2)Input.mousePosition);

        /// <summary>Há um ponteiro à mostra para passar sobre as coisas.</summary>
        public static bool Usable(Vector2? test) => test.HasValue || (Pad.Active ? visible : Cursor.visible);

        public static void Tick()
        {
            if (failed) return;
            try { TickBody(); }
            catch (Exception e)
            {
                HudModule.Log.LogError("cursor do controle desligado: " + e);
                failed = true;
                Hide();
            }
        }

        private static void TickBody()
        {
            if (!Pad.Active || !Allowed()) { Hide(); return; }
            float now = Time.unscaledTime;
            Vector2 dir = LazyInput.GetDirection2();
            if (dir.magnitude > DeadZone)
            {
                if (!visible && !Show(now)) return;
                lastMove = now;
                speed = Mathf.Min(MaxSpeed, speed + Accelerate * Time.unscaledDeltaTime);
                pos += dir * (speed * Screen.height / 1080f * Time.unscaledDeltaTime);
                pos = new Vector2(Mathf.Clamp(pos.x, 0f, Screen.width), Mathf.Clamp(pos.y, 0f, Screen.height));
            }
            else speed = MinSpeed;
            if (!visible) return;
            bool walking = LazyInput.GetDirection().sqrMagnitude > 0.01f;
            if (walking ? now - lastMove > WalkSeconds : now - lastMove > IdleSeconds && !Reading()) { Hide(); return; }
            if (view != null) view.transform.position = new Vector3(Mathf.Round(pos.x), Mathf.Round(pos.y), 0f);
        }

        /// <summary>Jogo livre, sem janela, diálogo, sono, mira ou construção, e com algo ligado que siga o ponteiro.</summary>
        private static bool Allowed()
        {
            if (WorldHoverFeature.Current == null && WheelFeature.Current == null && HudModule.Instance?.HudInfo == null) return false;
            if (LazyWindowsStackController.ActiveWindow != null || LazyWindowsStackController.HasAnyModalWindowOpened) return false;
            MainGame game = MainGame.Instance;
            if (game == null || game.GameSave == null || game.gameState != MainGame.GameState.InGame) return false;
            PlayerController pc = MainGame.PlayerController;
            if (pc == null || MainGame.PlayerData == null || CameraSystem.Instance == null || CameraSystem.Instance.WorldCamera == null) return false;
            return pc.IsControlsEnabledExcept(TakenControlType.ByWork) && !PlayerInputHandler.IsAttackFocusHeld();
        }

        private static bool Reading()
        {
            if (TooltipFeature.Current != null && TooltipFeature.Current.Stack.AnyFloating) return true;
            RectTransform at = Native.IsVisible(Native.Instance) ? Native.TargetOf(Native.Instance) : null;
            return at != null && (WorldHoverFeature.Current?.IsProxy(at) == true || WheelFeature.Current?.IsProxy(at) == true);
        }

        private static bool Show(float now)
        {
            if (view == null && !Build()) return false;
            if (now - hiddenAt > KeepSeconds)
            {
                // Nasce no peito do personagem, de onde o jogador está olhando.
                pos = WorldTargets.Project(MainGame.PlayerController.transform.position + Vector3.up);
            }
            speed = MinSpeed;
            visible = true;
            view.transform.position = pos;
            view.SetActive(true);
            Canvas canvas = view.GetComponent<Canvas>();   // só pega com o objeto ligado
            canvas.overrideSorting = true;
            canvas.sortingOrder = 699;   // a do seletor de controle do jogo: acima do HUD e das bolhas, abaixo do tooltip nativo (700)
            return true;
        }

        private static void Hide()
        {
            if (!visible) return;
            visible = false;
            hiddenAt = Time.unscaledTime;
            if (view != null) view.SetActive(false);
        }

        private static readonly AccessTools.FieldRef<MapPageWidget, MapVirtualCursor> MapCursorRef = AccessTools.FieldRefAccess<MapPageWidget, MapVirtualCursor>("mapVirtualCursor");

        private static bool Build()
        {
            UITooltip native = Native.Instance;
            if (native == null || native.transform.parent == null) return false;
            Transform parent = native.transform.parent;
            for (int i = parent.childCount - 1; i >= 0; i--) if (parent.GetChild(i).name == Name) Object.Destroy(parent.GetChild(i).gameObject);
            Transform art = null;
            foreach (MapPageWidget m in Object.FindObjectsByType<MapPageWidget>(FindObjectsInactive.Include, FindObjectsSortMode.None))
            {
                MapVirtualCursor c = MapCursorRef(m);
                if (c == null || c.transform.childCount == 0) continue;
                art = c.transform.GetChild(0);
                break;
            }
            if (art == null) throw new InvalidOperationException("cursor do mapa não encontrado");
            view = new GameObject(Name, typeof(RectTransform), typeof(Canvas), typeof(CanvasGroup));
            view.SetActive(false);
            view.transform.SetParent(parent, false);
            CanvasGroup group = view.GetComponent<CanvasGroup>();
            group.blocksRaycasts = group.interactable = false;
            GameObject copy = Object.Instantiate(art.gameObject, view.transform, false);
            copy.name = "View";
            copy.SetActive(true);
            ((RectTransform)copy.transform).anchoredPosition = Vector2.zero;
            return true;
        }

        public static void Dispose()
        {
            visible = false;
            failed = false;
            if (view != null) Object.Destroy(view);
            view = null;
        }
    }
}
