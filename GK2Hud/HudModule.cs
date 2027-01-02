using BepInEx.Configuration;
using BepInEx.Logging;
using GK2Hud.Calendar;
using GK2Hud.Hud;
using GK2Hud.Journal;
using GK2Hud.Quests;
using GK2Hud.Tooltips;
using GK2Hud.World;
using GK2Shared;
using UnityEngine;

namespace GK2Hud
{
    /// <summary>
    /// Interface com cara nativa: tooltips enriquecidos, fixáveis e aninhados (Tooltips/), números no HUD e medalhão
    /// (Hud/), tooltip de coisas em andamento no mundo (World/), calendário e diário (Calendar/, Journal/) e árvore de
    /// quests (Quests/). Cada funcionalidade liga e desliga sozinha pelo <see cref="ModHost"/>.
    /// </summary>
    internal sealed class HudModule
    {
        /// <summary>GUID do mod avulso: nome do .cfg antigo e da pasta do diário em BepInEx/config.</summary>
        public const string LegacyGuid = "arthur.gk2.hud";

        internal static ManualLogSource Log;
        internal static HudModule Instance;

        internal readonly ModHost Host;
        internal ConfigFile Config => Host.Config;
        internal ModGuard Guard => Host.Guard;

        /// <summary>Acessado por reflexão nos cenários de teste (docs/cenarios/gk2hud-*.cs).</summary>
        internal TooltipFeature Tooltips { get; private set; }
        internal HudFeature HudInfo { get; private set; }
        internal WorldHoverFeature WorldHover { get; private set; }
        internal WheelFeature Wheel { get; private set; }
        internal WheelSpinFeature WheelSpin { get; private set; }
        internal CalendarTab CalendarTab { get; private set; }
        internal JournalTracker Journal { get; private set; }
        internal QuestTreeFeature Quests { get; private set; }

        /// <summary>Pasta do diário (por save) em BepInEx/config.</summary>
        internal string DataDir => Host.DataDir(LegacyGuid, null);

        private readonly LeakSweeper leakSweeper = new LeakSweeper();

        public HudModule(ModHost host)
        {
            Host = host;
            Log = host.Log;
            Instance = this;
            host.Module("hud", () => { leakSweeper.Tick(); PadCursor.Tick(); }, () => { PadCursor.Dispose(); TextStyles.Dispose(); if (Instance == this) Instance = null; });
            ConfigFile cfg = host.Config;

            // ---- Tooltips
            ConfigEntry<KeyboardShortcut> pinKey = cfg.Bind("Tooltips", "PinKey", new KeyboardShortcut(KeyCode.Mouse2),
                "Pins the visible tooltip (or closes the pinned bubble under the mouse). Default: middle mouse button (T is the game's Tech Tree).");
            ConfigEntry<float> linkDelay = cfg.Bind("Tooltips", "LinkHoverDelay", 0.25f, "Seconds on a highlighted term before its nested tooltip opens.");
            ConfigEntry<int> maxDepth = cfg.Bind("Tooltips", "MaxDepth", 6, "Most pinned bubbles stacked at once.");
            host.Feature("Tooltips", "tooltips", "Tooltips", "Enabled",
                h => Tooltips = new TooltipFeature(h, pinKey, linkDelay, maxDepth),
                f => f.Update(), f => { f.Dispose(); Tooltips = null; }, options: new ConfigEntryBase[] { linkDelay, maxDepth });

            ConfigEntry<float> worldDelay = cfg.Bind("World", "HoverDelay", 0.5f,
                new ConfigDescription("Seconds with the mouse still on an object before its tooltip shows.", new AcceptableValueRange<float>(0f, 5f)));
            host.Feature("World", "tooltips", "World", "Enabled",
                h => WorldHover = new WorldHoverFeature(h, worldDelay),
                f => f.Update(), f => { f.Dispose(); WorldHover = null; }, options: worldDelay);

            // ---- HUD
            ConfigEntry<int> clockStep = cfg.Bind("Hud", "ClockStepMinutes", 10,
                new ConfigDescription("Clock step in game minutes (1 game minute is about 0.3 s).", new AcceptableValueRange<int>(1, 60)));
            ConfigEntry<HudNumbersMode> barsMode = HudConfig.BindNumbersMode(cfg);
            ConfigEntry<float> fade = cfg.Bind("Hud", "FadeDuration", 0.25f, new ConfigDescription(
                "Fade time in seconds when the plate and numbers appear or hide. 0.25 is the game's own HUD fade; 0 turns the animation off.",
                new AcceptableValueRange<float>(0f, 2f)));
            FeatureInfo plate = null, clock = null, weekDay = null, showMax = null;
            FeatureInfo hud = host.Feature("Hud", "hud", "Hud", "Enabled",
                h => HudInfo = new HudFeature(plate.Toggle, clock.Toggle, weekDay.Toggle, barsMode, showMax.Toggle, clockStep, fade),
                f => f.Update(), f => { f.Dispose(); HudInfo = null; }, options: new ConfigEntryBase[] { barsMode, clockStep, fade });
            showMax = host.Option(hud, "HudShowMax", "Hud", "EnergyInsanityShowMax", false);
            plate = host.Option(hud, "HudDayPlate", "Hud", "DayPlate", false);
            clock = host.Option(plate, "HudClock", "Hud", "Clock", true);
            weekDay = host.Option(plate, "HudWeekDay", "Hud", "WeekDay", true);

            FeatureInfo spin = null;
            spin = host.Feature("WheelSpin", "hud", "Hud", "WheelRotation",
                h => WheelSpin = new WheelSpinFeature(spin.Toggle),
                f => f.Update(), f => { f.Dispose(); WheelSpin = null; });

            // ---- Calendário
            host.Feature("Journal", "calendar", "Calendar", "Journal",
                h => Journal = new JournalTracker(),
                f => f.Update(), f => { f.Dispose(); Journal = null; });

            ConfigEntry<HudNumbersMode> wheelClock = cfg.Bind("Calendar", "WheelClockMode", HudNumbersMode.Hover,
                "Time above the medallion. Hover: with the mouse on the medallion; Always; Off.");
            ConfigEntry<float> wheelDelay = cfg.Bind("Calendar", "HoverDelay", 0.35f,
                new ConfigDescription("Seconds with the mouse still on the medallion before the popup shows.", new AcceptableValueRange<float>(0f, 5f)));
            FeatureInfo popup = null, carousel = null;
            FeatureInfo wheel = host.Feature("Wheel", "calendar", "Calendar", "Wheel",
                h => Wheel = new WheelFeature(wheelClock, clockStep, wheelDelay, fade, popup.Toggle, carousel.Toggle),
                f => f.Update(), f => { f.Dispose(); Wheel = null; }, options: new ConfigEntryBase[] { wheelClock, wheelDelay, clockStep, fade });
            popup = host.Option(wheel, "WheelPopup", "Calendar", "WheelPopup", true);
            carousel = host.Option(wheel, "WheelCarousel", "Calendar", "WeekCarousel", false);

            host.Feature("CalendarTab", "calendar", "Calendar", "Tab",
                h => CalendarTab = new CalendarTab(h),
                f => f.Update(), f => { f.Dispose(); CalendarTab = null; });

            // ---- Quests
            ConfigEntry<float> questsDelay = cfg.Bind("Quests", "HoverDelay", 0.8f,
                new ConfigDescription("Seconds with the mouse still on a quest node before the short tooltip shows.", new AcceptableValueRange<float>(0f, 5f)));
            host.Feature("Quests", "tooltips", "Quests", "Enabled",
                h => Quests = new QuestTreeFeature(h, questsDelay),
                f => f.Update(), f => { f.Dispose(); Quests = null; }, options: questsDelay);

            host.ImportLegacy(LegacyGuid, old =>
            {
                // No mod avulso, [Calendar] Enabled ligava diário, medalhão e aba juntos, e [Hud] Enabled incluía o giro.
                if (old.TryGetValue("Calendar\nEnabled", out string cal) && cal.Trim().ToLowerInvariant() == "false")
                    foreach (string id in new[] { "Journal", "Wheel", "CalendarTab" }) host.Find(id).Toggle.Value = false;
                if (old.TryGetValue("Hud\nEnabled", out string h) && h.Trim().ToLowerInvariant() == "false") host.Find("WheelSpin").Toggle.Value = false;
            });
            leakSweeper.Sweep();   // vazamentos da 0.1.0 (o hotfix entra por hot-reload, com o jogo aberto)
        }
    }
}
