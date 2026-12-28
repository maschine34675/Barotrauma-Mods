using Barotrauma;
using Microsoft.Xna.Framework;

namespace Gruppenbefehle;

internal static class Panel
{
    internal static readonly Color Teal = new(111, 230, 205);
    private static readonly Color Sand = new(254, 214, 138);
    private static GUIFrame? frame;
    private static GUIButton? capture;
    private static GUITextBlock? title;
    private static GUIButton? restore;
    private static readonly GUIButton?[] slots = new GUIButton?[3];
    private static bool dirty = true;
    private static Point viewport;
    private static float scale;
    internal static void Changed() => dirty = true;

    internal static void Notify(string message, bool warning = false)
        => GUI.AddMessage(message, warning ? Sand : Teal, lifeTime: 3f, playSound: false);

    internal static void Dispose()
    {
        foreach (GUIComponent? ui in new GUIComponent?[] { frame, capture })
        {
            if (ui == null) continue;
            ui.Visible = false;
            ui.RemoveFromGUIUpdateList(true);
            ui.RectTransform.Parent = null;
        }
        frame = null;
        capture = restore = null;
        title = null;
        Array.Clear(slots);
        dirty = true;
    }

    private static bool Click(Action action)
    {
        if (!Groups.InGame || CrewManager.IsCommandInterfaceOpen) return false;
        try { action(); }
        catch (Exception ex)
        {
            Groups.Aiming = false;
            Plugin.Warn("Group order", ex);
            Notify("Group order failed. Press F3 for details.", true);
        }
        return true;
    }

    private static void Build(Point screen)
    {
        Dispose();
        viewport = screen;
        scale = GUI.Scale;
        int pad = Math.Max(8, GUI.IntScale(10));
        int gap = Math.Max(4, GUI.IntScale(5));
        int cell = Math.Min((screen.X - 4*pad - 2*gap) / 3, Math.Max(108, GUI.IntScale(147)));
        int h = Math.Max(26, GUI.IntScale(36));
        int width = 3*cell + 2*gap + 2*pad;
        int height = 4*h + 3*gap + 2*pad;
        frame = new GUIFrame(new RectTransform(new Point(width, height), GUI.Canvas, Anchor.TopLeft, isFixedSize: true));
        RectTransform At(int x, int y) => new RectTransform(new Point(cell, h), frame!.RectTransform, Anchor.TopLeft, isFixedSize: true)
            { AbsoluteOffset = new Point(pad + (cell + gap)*x, pad + (h + gap)*y) };
        GUIButton Button(int x, int y, string label, string hint, Action action)
        {
            var b = new GUIButton(At(x, y), label, style: null)
            {
                Font = GUIStyle.SmallFont, ToolTip = hint, OnClicked = (_, _) => Click(action),
                Color = new Color(40, 62, 67), HoverColor = new Color(53, 93, 99),
                SelectedColor = new Color(49, 80, 84), PressedColor = new Color(30, 75, 74),
                TextColor = new Color(231, 244, 241), HoverTextColor = Color.White,
                SelectedTextColor = Teal
            };
            b.TextBlock.DisabledTextColor = new Color(135, 155, 155);
            b.TextBlock.Padding = new Vector4(3, 0, 3, 0);
            b.TextBlock.AutoScaleHorizontal = b.TextBlock.AutoScaleVertical = true;
            return b;
        }
        title = new GUITextBlock(At(0, 0), "", textColor: Teal, font: GUIStyle.SmallFont, textAlignment: Alignment.Center)
            { AutoScaleHorizontal = true, CanBeFocused = false };
        Button(1, 0, "All", "Select all your bots (Ctrl + A).", Groups.All);
        Button(2, 0, "Close", "Clear the selection (Ctrl + Backspace). Active orders remain in effect.", Groups.ClearSelection);
        Button(0, 1, "Follow", "Selected bots follow your character. Ctrl + F9 calls all bots.", () => Groups.Command("follow")).TextColor = Teal;
        Button(1, 1, "Wait", "Each bot waits at its current position.", () => Groups.Command("wait"));
        Button(2, 1, "Rally", "Click a meeting point in the game world.", () => Groups.Command("point"));
        Button(0, 2, "Return", "Return to the submarine.", () => Groups.Command("return"));
        Button(1, 2, "Expedition", "Selected bots prepare for an expedition.", () => Groups.Command("prepareforexpedition"));
        restore = Button(2, 2, "Restore orders", "Restore orders from before the first group order. Ctrl + F10 does this for all bots.", () => Groups.Command("restore"));
        restore.TextColor = Sand;
        for (int i = 0; i < slots.Length; i++)
        {
            int index = i;
            slots[i] = Button(i, 3, Plugin.Name(i), "Click to select the group. Ctrl + click to save the current selection.", () => Groups.Slot(index));
            slots[i]!.TextColor = new Color(170, 212, 236);
        }
        capture = new GUIButton(new RectTransform(Vector2.One, GUI.Canvas), style: null, color: Color.Transparent)
        {
            Color = Color.Transparent, HoverColor = Color.Transparent, SelectedColor = Color.Transparent,
            PressedColor = Color.Transparent, OnClicked = (_, _) => Click(Groups.Gather)
        };
        var prompt = new GUIFrame(new RectTransform(new Point(width, h + 2*pad), capture.RectTransform, Anchor.TopCenter, isFixedSize: true)
            { AbsoluteOffset = new Point(0, pad) }) { CanBeFocused = false };
        _ = new GUITextBlock(new RectTransform(new Vector2(.95f, .9f), prompt.RectTransform, Anchor.Center),
            "Click a rally point   ·   Right-click to cancel", textColor: Teal, font: GUIStyle.SmallFont,
            textAlignment: Alignment.Center) { AutoScaleHorizontal = true, CanBeFocused = false };
    }

    internal static void Update(GUIListBox? list, bool expanded)
    {
        var screen = new Point(GameMain.GraphicsWidth, GameMain.GraphicsHeight);
        if (screen.X < 480 || screen.Y < 320 || GUI.Canvas == null) return;
        if (frame == null || viewport != screen || scale != GUI.Scale || frame.RectTransform.Parent != GUI.Canvas)
            Build(screen);
        if (Groups.Aiming)
        {
            capture!.AddToGUIUpdateList(order: 5);
            return;
        }
        int gap = Math.Max(6, GUI.IntScale(10));
        var rect = frame!.Rect;
        int left = expanded && list != null ? list.Rect.Right + gap : (screen.X - rect.Width)/2;
        int top = expanded && list != null ? list.Rect.Top : gap;
        var pos = new Point(Math.Clamp(left, gap, Math.Max(gap, screen.X - rect.Width - gap)),
            Math.Clamp(top, gap, Math.Max(gap, screen.Y - rect.Height - gap)));
        if (frame.RectTransform.AbsoluteOffset != pos) frame.RectTransform.AbsoluteOffset = pos;
        if (dirty)
        {
            title!.Text = $"Group · {Groups.Selected.Count}";
            title.ToolTip = string.Join(", ", Groups.Selected.Select(c => c.Name));
            restore!.Enabled = Groups.Selected.Any(Orders.HasBackup);
            for (int i = 0; i < 3; i++)
            {
                int n = Plugin.Members(i).Count;
                slots[i]!.Text = Plugin.Name(i) + (n > 0 ? $" ({n})" : "");
            }
            dirty = false;
        }
        frame.AddToGUIUpdateList(order: 1);
    }
}
