using System.Reflection.Emit;
using System.Runtime.CompilerServices;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;

namespace Fensterueberlappung;

// Only change the order in which the game registers these windows for drawing
// and mouse input. Item.UpdateHUD still sees the original list and priorities.
[HarmonyPatch(typeof(Item), nameof(Item.AddToGUIUpdateList))]
internal sealed class WindowOrder
{
    private static readonly ConditionalWeakTable<Item, WindowOrder> Orders = new();
    private readonly List<ItemComponent> original = new();
    private readonly List<ItemComponent> layers = new();

    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> RegisterInOrder(IEnumerable<CodeInstruction> instructions)
    {
        var active = AccessTools.Field(typeof(Item), "activeHUDs");
        var code = instructions.ToList();
        int index = code.FindIndex(i => i.LoadsField(active));
        if (index >= 0)
        {
            code.Insert(index + 1, new CodeInstruction(OpCodes.Ldarg_0));
            code.Insert(index + 2, CodeInstruction.Call(typeof(WindowOrder), nameof(ForDisplay)));
        }
        return code;
    }

    private static List<ItemComponent> ForDisplay(List<ItemComponent> active, Item device)
    {
        if (active.Count < 2 || device.linkedTo.Count == 0) return active;
        bool linked = false;
        foreach (var part in active)
            if (part.Item != device && LinkedWindows.Includes(device, part.Item))
            {
                linked = true;
                break;
            }
        if (!linked) return active;

        var order = Orders.GetOrCreateValue(device);
        if (!order.original.SequenceEqual(active))
        {
            order.original.Clear();
            order.original.AddRange(active);
            order.layers.Clear();
            order.layers.AddRange(active);
        }
        if (PlayerInput.PrimaryMouseButtonDown() && GUI.MouseOn is { } hit && Inventory.DraggingItems.Count == 0)
        {
            var top = order.AtPointer();
            if (top != null && (hit == top.GuiFrame || top.GuiFrame.IsParentOf(hit, true)))
                order.Raise(top.Item);
        }
        return order.layers;
    }

    private void Raise(Item item)
    {
        // Keep all parts of one device together, in their original relative order.
        int end = layers.Count;
        for (int i = end - 1; i >= 0; i--)
        {
            var part = layers[i];
            if (part.Item != item) continue;
            layers.RemoveAt(i);
            layers.Insert(--end, part);
        }
    }

    private ItemComponent? AtPointer()
    {
        var mouse = PlayerInput.MousePosition;
        for (int i = layers.Count - 1; i >= 0; i--)
        {
            var part = layers[i];
            if (part.CanBeSelected && part.GuiFrame is { Visible: true } frame && frame.Rect.Contains(mouse))
                return part;
        }
        return null;
    }

    internal static bool Covered(ItemContainer container)
    {
        if (Character.Controlled?.SelectedItem is not { } device || !Orders.TryGetValue(device, out var order)
            || !order.layers.Contains(container) || !device.ActiveHUDs.Contains(container)) return false;
        var top = order.AtPointer();
        return top != null && top.Item != container.Item && device.ActiveHUDs.Contains(top) &&
            LinkedWindows.Includes(device, top.Item) && LinkedWindows.Includes(device, container.Item);
    }
}

// Barotrauma checks inventory rectangles separately from the other GUI controls.
// An obscured slot must neither block a button nor accept items through the top window.
[HarmonyPatch(typeof(Inventory))]
internal static class InventoryInput
{
    private static ItemContainer? Visible(ItemContainer? container) =>
        container != null && WindowOrder.Covered(container) ? null : container;

    [HarmonyTranspiler, HarmonyPatch("DetermineMouseOnInventory")]
    private static IEnumerable<CodeInstruction> CheckFrames(IEnumerable<CodeInstruction> instructions)
    {
        foreach (var i in instructions)
        {
            yield return i;
            if (i.opcode == OpCodes.Isinst && Equals(i.operand, typeof(ItemContainer)))
                yield return CodeInstruction.Call(typeof(InventoryInput), nameof(Visible));
        }
    }

    private static bool AcceptMouse(Inventory inventory) => Inventory.IsMouseOnInventory &&
        (inventory is not ItemInventory item || !WindowOrder.Covered(item.Container));

    [HarmonyTranspiler, HarmonyPatch("UpdateSlot")]
    private static IEnumerable<CodeInstruction> CheckHit(IEnumerable<CodeInstruction> instructions)
    {
        var mouse = AccessTools.PropertyGetter(typeof(Inventory), nameof(Inventory.IsMouseOnInventory));
        foreach (var i in instructions)
        {
            if (!i.Calls(mouse)) { yield return i; continue; }
            i.opcode = OpCodes.Ldarg_0;
            i.operand = null;
            yield return i;
            yield return CodeInstruction.Call(typeof(InventoryInput), nameof(AcceptMouse));
        }
    }

    [HarmonyPostfix, HarmonyPatch("CanSelectSlot")]
    private static void CheckSelection(Inventory.SlotReference __0, ref bool __result)
    {
        if (__result && __0 is { IsSubSlot: false, ParentInventory: ItemInventory inv } && WindowOrder.Covered(inv.Container))
            __result = false;
    }
}
