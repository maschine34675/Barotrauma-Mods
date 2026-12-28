using System.Reflection;
using System.Runtime.CompilerServices;
using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Plugins;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Navigationsanzeige;

public sealed class Plugin : IBarotraumaPlugin
{
    public void Init()
    {
        PanelPosition.Init();
        PluginServiceProvider.GetService<IHarmonyProvider>().PatchAll();
    }

    public void OnContentLoaded() { }
    public void Dispose()
    {
        TerminalHud.Clear();
        PanelPosition.Clear();
    }
}

[HarmonyPatch(typeof(ItemComponent), nameof(ItemComponent.AddToGUIUpdateList))]
internal static class TerminalHud
{
    private static readonly ConditionalWeakTable<Steering, Readings> ByTerminal = new();
    private static GUICustomComponent? panel;
    private static double capturedAt = double.NaN;
    internal static bool Captured => capturedAt == Timing.TotalTime;

    private sealed record Drag(Point Start, Point Offset, bool Reset);

    private sealed class Readings
    {
        public Submarine? Submarine;
        public double RefreshAt;
        public HudValue[] Values = [];
        public int Page;
        public double LastPageInputAt = -1;
        public Drag? Grip;
    }

    private static void Detach()
    {
        if (panel == null) return;
        panel.Visible = false;
        panel.RemoveFromGUIUpdateList(true);
        panel.RectTransform.Parent = null;
        panel = null;
    }

    public static void Clear()
    {
        Detach();
        capturedAt = double.NaN;
        ByTerminal.Clear();
        TerminalPanel.Clear();
    }

    [HarmonyPostfix]
    private static void AddPanel(ItemComponent __instance)
    {
        if (__instance is not Steering terminal || !terminal.HasPower ||
            terminal.GuiFrame is not { Visible: true } frame || GUI.Canvas == null || GUI.DisableHUD) return;
        var readings = ByTerminal.GetOrCreateValue(terminal);
        var submarine = terminal.ControlledSub;
        double now = Timing.TotalTime;
        if (submarine != readings.Submarine || now >= readings.RefreshAt)
        {
            var wired = WiredReadout.Read(terminal.Item);
            readings.Values = wired switch
            {
                null => [],
                { Length: 0 } => [new("Display module", "Connect a device to Value 1–6")],
                _ => wired
            };
            readings.Submarine = submarine;
            readings.RefreshAt = now + 0.5;
            readings.Page = readings.Values.Length == 0 ? 0
                : Math.Min(readings.Page, (readings.Values.Length - 1) / TerminalPanel.PageSize);
        }
        if (readings.Values.Length == 0) { readings.Grip = null; return; }
        bool interactive = !GUI.InputBlockingMenuOpen && GUIMessageBox.VisibleBox == null &&
            !CrewManager.IsCommandInterfaceOpen && Inventory.DraggingItems.Count == 0;
        if (interactive && readings.Values.Length > TerminalPanel.PageSize && now != readings.LastPageInputAt)
        {
            int pages = (readings.Values.Length + TerminalPanel.PageSize - 1) / TerminalPanel.PageSize;
            int direction = PlayerInput.KeyHit(Keys.PageDown) ? 1 : PlayerInput.KeyHit(Keys.PageUp) ? -1 : 0;
            if (direction != 0)
            {
                readings.Page = (readings.Page + pages + direction) % pages;
                readings.LastPageInputAt = now;
            }
        }
        var screen = new Point(GameMain.GraphicsWidth, GameMain.GraphicsHeight);
        var size = TerminalPanel.Prepare(frame.Rect, screen, readings.Values, readings.Page);
        if (size == Point.Zero) return;
        if (panel == null || panel.RectTransform.Parent != GUI.Canvas)
        {
            Detach();
            panel = new GUICustomComponent(new RectTransform(size, GUI.Canvas, Anchor.TopLeft, isFixedSize: true),
                TerminalPanel.Draw, null)
            {
                CanBeFocused = true, AlwaysOverrideCursor = true,
                ToolTip = "Drag with the left mouse button. Ctrl + left-click restores the default position."
            };
        }
        var transform = panel.RectTransform;
        if (transform.NonScaledSize != size) transform.NonScaledSize = size;
        int gap = Math.Max(1, GUI.IntScale(3));
        Point location = PanelPosition.Resolve(frame.Rect, screen, size, gap);
        if (interactive)
            location = Move(panel, readings, location, screen, size);
        else readings.Grip = null;
        if (panel.Rect.Location != location) transform.AbsoluteOffset += location - panel.Rect.Location;
        panel.HoverCursor = readings.Grip is { Reset: false } ? CursorState.Dragging : CursorState.Move;
        panel.AddToGUIUpdateList(order: 1);
    }

    private static Point Move(GUICustomComponent surface, Readings readings, Point location, Point screen, Point size)
    {
        Point mouse = PlayerInput.MousePosition.ToPoint();
        if (PlayerInput.PrimaryMouseButtonDown())
        {
            readings.Grip = new Rectangle(location, size).Contains(mouse)
                ? new Drag(mouse, mouse - location, PlayerInput.IsCtrlDown()) : null;
        }
        else if (GUI.MouseOn != surface || (!PlayerInput.PrimaryMouseButtonHeld() && !PlayerInput.PrimaryMouseButtonClicked()))
            readings.Grip = null;

        if (readings.Grip is not { } drag) return location;
        // Capture before the terminal reads mouse input, including the release tick.
        capturedAt = Timing.TotalTime;
        GUI.ForceMouseOn(surface);
        bool moved = Math.Abs(mouse.X - drag.Start.X) >= 3 || Math.Abs(mouse.Y - drag.Start.Y) >= 3;
        if (moved && !drag.Reset) location = PanelPosition.Clamp(mouse - drag.Offset, screen, size);
        if (!PlayerInput.PrimaryMouseButtonHeld())
        {
            readings.Grip = null;
            if (drag.Reset || moved) PanelPosition.Save(drag.Reset ? null : location, screen, size);
        }
        return location;
    }
}

// Steering and directional sonar read the mouse directly, even behind a focused GUI element.
// Filter only their two button queries, keeping all other updates and input intact.
[HarmonyPatch]
internal static class TerminalInput
{
    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> Targets()
    {
        yield return AccessTools.Method(typeof(Steering), nameof(Steering.UpdateHUDComponentSpecific));
        var sonar = typeof(Steering).Assembly.GetType("Barotrauma.Items.Components.Sonar", throwOnError: true);
        yield return AccessTools.Method(sonar, nameof(ItemComponent.UpdateHUDComponentSpecific));
    }

    private static bool Down() => !TerminalHud.Captured && PlayerInput.PrimaryMouseButtonDown();
    private static bool Held() => !TerminalHud.Captured && PlayerInput.PrimaryMouseButtonHeld();

    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> Filter(IEnumerable<CodeInstruction> instructions)
    {
        var down = AccessTools.Method(typeof(PlayerInput), nameof(PlayerInput.PrimaryMouseButtonDown));
        var held = AccessTools.Method(typeof(PlayerInput), nameof(PlayerInput.PrimaryMouseButtonHeld));
        foreach (var instruction in instructions)
        {
            if (instruction.Calls(down)) instruction.operand = AccessTools.Method(typeof(TerminalInput), nameof(Down));
            else if (instruction.Calls(held)) instruction.operand = AccessTools.Method(typeof(TerminalInput), nameof(Held));
            yield return instruction;
        }
    }
}
