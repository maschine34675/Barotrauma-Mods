using System;
using Barotrauma;
using Barotrauma.Plugins;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Stahlschraenke80;

public sealed class Plugin : IBarotraumaPlugin
{
    public void Init() => PluginServiceProvider.GetService<IHarmonyProvider>().PatchAll();
    public void OnContentLoaded() { }
    public void Dispose() { }
}

[HarmonyPatch(typeof(Inventory), nameof(Inventory.CreateSlots))]
internal static class CabinetLayout
{
    private const int OriginalSlots = 35, CrateSlots = 5, Columns = 11, RegularSlots = Columns * 9;

    private static bool IsLargeCabinet(Identifier id) => id == "steelcabinet" || id == "medcabinet";

    [HarmonyPostfix]
    private static void PlaceCrateRow(Inventory __instance)
    {
        if (__instance is not ItemInventory { Container: { MainContainerCapacity: OriginalSlots, SlotsPerRow: Columns } }
            || __instance.visualSlots is not { Length: RegularSlots + CrateSlots } slots
            || __instance.Owner is not Item { Prefab: { } prefab }
            || (!IsLargeCabinet(prefab.Identifier) && !IsLargeCabinet(prefab.VariantOf)
                && prefab.Identifier != "steelcabinetwrecked" && prefab.Identifier != "medcabinetwrecked")) return;

        // Only move the rectangles. Slot objects, selection references, inventory indices,
        // saved item IDs and network order all stay intact.
        // Save all five positions before shifting. The 64 extra cells do not
        // form an integral number of groups of five.
        Span<(Rectangle rect, Rectangle hitbox)> bottom = stackalloc (Rectangle, Rectangle)[CrateSlots];
        for (int i = 0; i < CrateSlots; i++)
        {
            var slot = slots[RegularSlots + i];
            bottom[i] = (slot.Rect, slot.InteractRect);
        }
        for (int j = slots.Length - 1; j >= OriginalSlots + CrateSlots; j--)
        {
            slots[j].Rect = slots[j - CrateSlots].Rect;
            slots[j].InteractRect = slots[j - CrateSlots].InteractRect;
        }
        for (int i = 0; i < CrateSlots; i++)
        {
            slots[OriginalSlots + i].Rect = bottom[i].rect;
            slots[OriginalSlots + i].InteractRect = bottom[i].hitbox;
        }
    }
}
