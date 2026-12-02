using BepInEx.Logging;
using GK2Shared;

namespace GK2Crafting
{
    /// <summary>
    /// Atalhos nas janelas das estações de craft. Por ora, os disponíveis primeiro na escolha de item dos baús
    /// (<see cref="ItemFinder"/>).
    /// </summary>
    internal sealed class CraftingModule
    {
        public const string StandaloneGuid = "mullervgs.gk2.crafting";

        internal static CraftingModule Instance;
        internal static ManualLogSource Log;

        internal readonly ModHost Host;

        public CraftingModule(ModHost host)
        {
            Host = host;
            Instance = this;
            Log = host.Log;
            host.Module("crafting", null, () => { if (Instance == this) Instance = null; });
            FeatureInfo hideChests = null;
            FeatureInfo finder = host.Feature("ItemFinder", "crafting", "ItemPicker", "Available",
                new Loc("Available items first", "Disponíveis primeiro"),
                new Loc("When picking an item from your chests, the items you can use come first, added up across all chests and sorted for that station.",
                    "Ao escolher um item dos baús, os itens que servem vêm primeiro, somados de todos os baús e na ordem que importa para a mesa."),
                h => new ItemFinder(h, hideChests != null && hideChests.Toggle.Value), dispose: f => f.Dispose());
            hideChests = host.Option(finder, "ItemFinderHideChests", "ItemPicker", "HideChests", true,
                new Loc("Hide the chest lists", "Esconder a lista dos baús"),
                new Loc("Show only the available items, without each chest below them.",
                    "Mostra só os disponíveis, sem cada baú embaixo."));
        }

        /// <summary>Erro fora dos patches (clique, hover): conta para a parte e, repetido, desliga a funcionalidade.</summary>
        internal static void Fail(string part, System.Exception e, string where) => Instance?.Host.Guard.Report(part, e, where);
    }
}
