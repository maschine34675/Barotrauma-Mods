using System.Runtime.CompilerServices;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Fensterueberlappung;

[HarmonyPatch]
internal static class ContainerScale
{
    internal const int Minimum = 60, Step = 5;

    // Keep the unscaled values for each actual frame. Tag and resolution changes
    // replace the GUI on the same container, including its text blocks.
    private sealed class View(GUIFrame frame)
    {
        internal readonly GUIFrame Frame = frame;
        private readonly Vector2 original = frame.RectTransform.LocalScale;
        private readonly (GUITextBlock Text, float Scale)[] labels = frame.GetAllChildren<GUITextBlock>()
            .Select(t => (t, t.TextScale)).ToArray();

        internal void Apply(int percent)
        {
            float factor = percent / 100f;
            Frame.RectTransform.LocalScale = original * factor;
            foreach (var (text, scale) in labels) text.TextScale = scale * factor;
        }
    }

    private sealed class State
    {
        internal readonly string? Key;
        internal int Percent;
        internal View? View;

        internal State(ItemContainer container)
        {
            Key = ScaleSettings.KeyFor(container);
            Percent = ScaleSettings.Read(Key);
        }
    }

    private static readonly ConditionalWeakTable<ItemContainer, State> States = new();
    private static State For(ItemContainer c) => States.GetValue(c, static item => new State(item));
    internal static int Get(ItemContainer c) => For(c).Percent;

    // A built-in input/output grid inside another device has no window of its own.
    internal static bool IsWindow(ItemContainer c)
    {
        if (!c.CanBeSelected || !c.DrawInventory || !string.IsNullOrEmpty(c.LinkUIToComponent) ||
            c.GuiFrame is not { } frame || c.Inventory?.RectTransform is not { } grid) return false;
        for (var t = grid; t != null; t = t.Parent)
            if (t == frame.RectTransform) return true;
        return false;
    }

    internal static void Set(ItemContainer c, int percent)
    {
        if (!IsWindow(c)) return;
        var state = For(c);
        percent = Math.Clamp(percent, Minimum, 100);
        if (percent == state.Percent) return;
        bool growing = percent > state.Percent;
        state.Percent = percent;
        Apply(c, state);
        if (growing) c.GuiFrame.ClampToArea(HUDLayoutSettings.ItemHUDArea);
        c.Inventory.CreateSlots();
        ScaleSettings.Store(state.Key, percent);
    }

    private static void Apply(ItemContainer c, State state)
    {
        if (state.View?.Frame != c.GuiFrame) state.View = new View(c.GuiFrame);
        state.View.Apply(state.Percent);
        if (state.Percent == 100) state.View = null;
    }

    // Apply saved sizes before Barotrauma computes the positions of linked panels.
    [HarmonyPrefix, HarmonyPatch(typeof(Item), nameof(Item.SetHUDLayout))]
    private static void BeforeLayout(Item __instance)
    {
        foreach (var part in __instance.ActiveHUDs)
        {
            if (part is not ItemContainer c || !IsWindow(c)) continue;
            var state = For(c);
            if (state.Percent != 100 && state.View?.Frame != c.GuiFrame) Apply(c, state);
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(ItemContainer), "CreateGUI")]
    private static void Rebuilt(ItemContainer __instance)
    {
        // Do not resolve a submarine or load a setting during item construction.
        if (States.TryGetValue(__instance, out var state) && state.Percent != 100 && IsWindow(__instance))
            Apply(__instance, state);
    }

    internal static void Reset()
    {
        foreach (var (c, state) in States)
        {
            if (state.View is not { } view || view.Frame != c.GuiFrame || c.Item.Removed) continue;
            view.Apply(100);
            if (c.Inventory.visualSlots != null) c.Inventory.CreateSlots();
        }
        States.Clear();
    }
}
