using System.Reflection;
using System.Reflection.Emit;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;

namespace Fensterueberlappung;

[HarmonyPatch(typeof(Item), nameof(Item.UpdateHUD))]
internal static class ScaleWheel
{
    [HarmonyPostfix]
    private static void AfterHud(Item __instance)
    {
        int delta = PlayerInput.ScrollWheelSpeed;
        if (delta == 0 || !PlayerInput.IsCtrlDown() || Character.Controlled?.SelectedItem != __instance ||
            Inventory.DraggingItems.Count != 0 || Inventory.IsMouseOnSubInventoryHoverArea ||
            PlayerInput.PrimaryMouseButtonHeld() || PlayerInput.SecondaryMouseButtonHeld()) return;

        foreach (var part in __instance.ActiveHUDs)
        {
            if (part is not ItemContainer c || !ContainerScale.IsWindow(c) || !c.GuiFrame.Visible ||
                !c.GuiFrame.Rect.Contains(PlayerInput.MousePosition) || WindowOrder.Covered(c) || !Hovered(c)) continue;
            int steps = Math.Sign(delta) * Math.Max(1, Math.Abs(delta) / 120);
            ContainerScale.Set(c, ContainerScale.Get(c) + steps * ContainerScale.Step);
            return;
        }
    }

    // Over an inventory slot the game can leave GUI.MouseOn empty. Never let a
    // stale slot selection override an actual control, popup or other window.
    private static bool Hovered(ItemContainer c) => GUI.MouseOn != null
        ? GUI.IsMouseOn(c.GuiFrame)
        : Inventory.IsMouseOnInventory &&
          Inventory.SelectedSlot is { IsSubSlot: false, ParentInventory: ItemInventory inv, Slot: { } slot } &&
          inv == c.Inventory && Inventory.IsMouseOnSlot(slot);
}

[HarmonyPatch]
internal static class ScaleMenu
{
    [HarmonyTargetMethod]
    private static MethodBase GearClick() => AccessTools.GetDeclaredMethods(typeof(ItemComponent))
        .Single(m => m.Name.StartsWith("<TryCreateDragHandle>b__", StringComparison.Ordinal)
            && m.ReturnType == typeof(bool) && m.GetParameters() is [{ ParameterType: var t }, _]
            && t == typeof(GUIButton));

    // Append to the gear menu, preserving the game's own lock and reset actions.
    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> AddOptions(IEnumerable<CodeInstruction> instructions)
    {
        var show = AccessTools.Method(typeof(GUIContextMenu), nameof(GUIContextMenu.CreateContextMenu),
            new[] { typeof(ContextMenuOption[]) });
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(show))
            {
                yield return new CodeInstruction(OpCodes.Ldarg_0);
                yield return CodeInstruction.Call(typeof(ScaleMenu), nameof(Extend));
            }
            yield return instruction;
        }
    }

    private static ContextMenuOption[] Extend(ContextMenuOption[] options, ItemComponent owner)
    {
        if (owner is not ItemContainer c || !ContainerScale.IsWindow(c)) return options;
        int current = ContainerScale.Get(c);
        var sizes = new List<ContextMenuOption>();
        for (int p = 100; p >= ContainerScale.Minimum; p -= ContainerScale.Step)
        {
            int target = p;
            sizes.Add(new ContextMenuOption(target == 100 ? "100% (Default)" : $"{target}%",
                target != current, () => ContainerScale.Set(c, target)));
        }
        var menu = new ContextMenuOption($"Window size ({current}%)", true, sizes.ToArray())
        {
            Tooltip = "Hold Ctrl and scroll over this window to resize it."
        };
        return [.. options, menu];
    }
}
