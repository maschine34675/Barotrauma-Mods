using System.Reflection;
using System.Reflection.Emit;
using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Plugins;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Fensterueberlappung;

public sealed class Plugin : IBarotraumaPlugin
{
    public void Init()
    {
        var console = PluginServiceProvider.GetService<IDebugConsole>();
        ScaleSettings.Open(() => LegacySettings.Folder(PluginServiceProvider.GetService<ISettingsService>(),
                "Verknüpfte Fenster", "Fenstergroessen.xml"),
            message => console.AddWarning(message));
        PluginServiceProvider.GetService<IHarmonyProvider>().PatchAll();
    }
    public void OnContentLoaded() { }
    public void Dispose()
    {
        ContainerScale.Reset();
        ScaleSettings.Close();
    }
}

internal static class LinkedWindows
{
    // The device and all its side-by-side links share one active HUD list.
    // Two cabinets can belong to that list without being linked to one another.
    internal static bool Includes(Item device, Item item) =>
        item == device || (item.DisplaySideBySideWhenLinked && device.linkedTo.Contains(item));
}

[HarmonyPatch]
internal static class DragValidation
{
    [HarmonyTargetMethod]
    private static MethodBase Validator() => typeof(ItemComponent)
        .GetNestedTypes(BindingFlags.NonPublic)
        .SelectMany(t => AccessTools.GetDeclaredMethods(t))
        .Single(m => m.Name.StartsWith("<TryCreateDragHandle>b__", StringComparison.Ordinal)
            && m.ReturnType == typeof(bool) && m.GetParameters() is [{ ParameterType: var t }] && t == typeof(RectTransform));

    // Keep the original callback, including slot refresh, offset storage and multiplayer sync.
    // Only skip the drag-handle collision check against another window in the same group.
    private static bool CheckCollision(ItemComponent other, ItemComponent moving)
    {
        if (!other.CanBeSelected) return false;
        if (other.Item == moving.Item) return true;
        Item device = Character.Controlled?.SelectedItem ?? moving.Item;
        return !LinkedWindows.Includes(device, moving.Item) || !LinkedWindows.Includes(device, other.Item);
    }

    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> Filter(IEnumerable<CodeInstruction> instructions, MethodBase original)
    {
        var owner = AccessTools.GetDeclaredFields(original.DeclaringType!).Single(f => f.FieldType == typeof(ItemComponent));
        var selectable = AccessTools.PropertyGetter(typeof(ItemComponent), nameof(ItemComponent.CanBeSelected));
        var code = instructions.ToList();
        int index = Enumerable.Range(0, code.Count).Single(i => code[i].Calls(selectable));
        code[index].opcode = OpCodes.Ldarg_0;
        code[index].operand = null;
        code.Insert(index + 1, new CodeInstruction(OpCodes.Ldfld, owner));
        code.Insert(index + 2, CodeInstruction.Call(typeof(DragValidation), nameof(CheckCollision)));
        return code;
    }
}

[HarmonyPatch(typeof(Item), nameof(Item.SetHUDLayout))]
internal static class Reopen
{
    // Intercept this one call, leaving menus and other uses of PreventElementOverlap alone.
    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> PatchLayout(IEnumerable<CodeInstruction> instructions)
    {
        var prevent = AccessTools.Method(typeof(GUI), nameof(GUI.PreventElementOverlap));
        var code = instructions.ToList();
        int index = Enumerable.Range(0, code.Count).Single(i => code[i].Calls(prevent));
        code[index].opcode = OpCodes.Ldarg_0;
        code[index].operand = null;
        code.Insert(index + 1, CodeInstruction.Call(typeof(Reopen), nameof(Arrange)));
        return code;
    }

    private static void Arrange(IList<GUIComponent> frames, IList<Rectangle> reserved, Rectangle? area, Item device)
    {
        List<ItemComponent>? positioned = null;
        foreach (var component in device.ActiveHUDs)
        {
            if (component.GuiFrameOffset == Point.Zero || component.GuiFrame is not { } frame ||
                !frames.Contains(frame) || !LinkedWindows.Includes(device, component.Item)) continue;
            if (!device.ActiveHUDs.Any(other => other.Item != component.Item && other.GuiFrame != null &&
                other.CanBeSelected && LinkedWindows.Includes(device, other.Item))) continue;

            (positioned ??= new()).Add(component);
            frame.RectTransform.ScreenSpaceOffset = Point.Zero;
        }

        // First compute the normal starting positions, so untouched windows remain accessible
        // and don't drift when the player drags one of their neighbours.
        GUI.PreventElementOverlap(frames, reserved, area);
        if (positioned == null) return;
        foreach (var component in positioned)
        {
            var frame = component.GuiFrame;
            frame.RectTransform.ScreenSpaceOffset = component.GuiFrameOffset;
            if (area is { } bounds) frame.ClampToArea(bounds);
        }
    }
}
