using Barotrauma;
using Microsoft.Xna.Framework;

namespace Botkamera;

internal static class Panel
{
    private static readonly Color Mint = new(101, 236, 205);
    private static readonly Color Pale = new(201, 220, 219);
    private static readonly Dictionary<GUIComponent, GUIButton> Eyes = new();
    private static readonly List<GUIComponent> Removed = new();
    private static GUIFrame? bar;
    private static GUITextBlock? title, subtitle;
    private static Point viewport;
    private static float scale;
    private static double nextRefresh;
    internal static GUIListBox? List { get; private set; }

    internal static void UpdateEyes(GUIListBox list, Character player)
    {
        if (list != List) { ClearEyes(); List = list; }
        foreach (var row in Eyes.Keys)
        {
            if (row.Parent != list.Content) Removed.Add(row);
        }
        foreach (var row in Removed)
        {
            Detach(Eyes[row]);
            Eyes.Remove(row);
        }
        Removed.Clear();
        foreach (var row in list.Content.Children)
        {
            if (row.UserData is not Character bot) continue;
            bool visible = row.Visible && Watch.Eligible(bot, player);
            if (!Eyes.TryGetValue(row, out var button))
            {
                if (!visible) continue;
                // The native objective icon occupies the left square of this two-icon frame.
                var host = row.FindChild("extraicons", recursive: true);
                if (host == null) continue;
                button = new GUIButton(new RectTransform(new Vector2(.46f, .96f),
                    host.RectTransform, Anchor.CenterRight), style: "EyeButton")
                {
                    IgnoreLayoutGroups = true, ClampMouseRectToParent = true,
                    SelectedColor = Mint, HoverColor = Color.White,
                    Color = new Color(178, 202, 195), PressedColor = Mint,
                    ToolTip = "Open Bot Camera", OnClicked = (_, _) => Watch.Toggle(bot)
                };
                Eyes.Add(row, button);
            }
            button.Visible = visible;
            bool watching = bot == Watch.Target;
            if (button.Selected != watching)
            {
                button.Selected = watching;
                button.ToolTip = watching ? "Return to your character" : "Open Bot Camera";
            }
        }
    }

    private static void Build(Point screen)
    {
        Detach(bar);
        viewport = screen;
        scale = GUI.Scale;
        int height = Math.Max(54, GUI.IntScale(62));
        int pad = Math.Max(6, GUI.IntScale(9));
        int buttonWidth = Math.Max(80, GUI.IntScale(94));
        int modeWidth = Math.Max(105, GUI.IntScale(128));
        int width = Math.Min(screen.X - 20, Math.Max(340, GUI.IntScale(430)) + modeWidth + pad);
        var frame = new GUIFrame(new RectTransform(new Point(width, height), GUI.Canvas,
            Anchor.BottomCenter, isFixedSize: true));
        bar = frame;
        GUIButton Button(string text, int size, int right, string tip)
        {
            var button = new GUIButton(new RectTransform(new Point(size, height - 2*pad),
                frame.RectTransform, Anchor.CenterRight, isFixedSize: true)
                { AbsoluteOffset = new Point(right, 0) }, text, style: null)
            {
                Font = GUIStyle.SmallFont, Color = new Color(35, 75, 76), HoverColor = new Color(49, 99, 98),
                TextColor = Mint, HoverTextColor = Color.White, PressedColor = new Color(24, 55, 59),
                ToolTip = tip
            };
            button.TextBlock.AutoScaleHorizontal = button.TextBlock.AutoScaleVertical = true;
            return button;
        }
        var back = Button("Back", buttonWidth, pad, "Return to your character (Backspace or a movement key)");
        back.OnClicked = (_, _) => { Watch.Stop(); return true; };
        var mode = Button(Exposure.Label, modeWidth, buttonWidth + 2*pad,
            "Click to cycle modes. Auto adds more light outside. Bright lights a wider area. Original keeps the helmet view.");
        mode.OnClicked = (_, _) =>
        {
            Exposure.Next();
            mode.TextBlock.Text = Exposure.Label;
            return true;
        };
        int line = (height - pad) / 2;
        GUITextBlock Label(int y, Color color, GUIFont font) =>
            new(new RectTransform(new Point(width - buttonWidth - modeWidth - 5*pad, line), frame.RectTransform,
                Anchor.TopLeft, isFixedSize: true) { AbsoluteOffset = new Point(2*pad, y) },
                "", textColor: color, font: font, textAlignment: Alignment.CenterLeft)
            { AutoScaleHorizontal = true, AutoScaleVertical = true, CanBeFocused = false };
        title = Label(pad/2, Mint, GUIStyle.Font);
        subtitle = Label(pad/2 + line, Pale, GUIStyle.SmallFont);
        Refresh();
    }

    internal static void Show(Character bot, GUIListBox list)
    {
        var screen = new Point(GameMain.GraphicsWidth, GameMain.GraphicsHeight);
        if (GUI.Canvas == null || screen.X < 400 || screen.Y < 240) { Watch.Stop(); return; }
        if (bar == null || viewport != screen || scale != GUI.Scale || bar.RectTransform.Parent != GUI.Canvas)
            Build(screen);
        int margin = Math.Max(8, GUI.IntScale(12));
        int offset = Math.Clamp(screen.Y - HUDLayoutSettings.InventoryTopY, 0, screen.Y/4) + margin;
        var position = new Point(0, offset);
        if (bar!.RectTransform.AbsoluteOffset != position) bar.RectTransform.AbsoluteOffset = position;
        bar.Visible = true;
        if (Timing.TotalTime >= nextRefresh)
        {
            nextRefresh = Timing.TotalTime + 0.25;
            string room = bot.CurrentHull == null ? "Outside" : bot.CurrentHull.DisplayName?.Value ?? "";
            if (string.IsNullOrWhiteSpace(room)) room = "Unnamed room";
            string task = Activity(bot, list);
            title!.Text = $"Bot Camera   ·   {bot.Name}";
            subtitle!.Text = string.IsNullOrWhiteSpace(task) ? room : $"{room}   ·   {task}";
        }
        bar.AddToGUIUpdateList(order: 2);
    }

    private static string Activity(Character bot, GUIListBox list)
    {
        if (bot.IsUnconscious) return "Unconscious";
        var ai = (bot.AIController as HumanAIController)?.ObjectiveManager;
        if (GameMain.IsSingleplayer && ai?.CurrentObjective is { } current)
        {
            // A queued order may be on hold while the bot handles another objective.
            foreach (var order in ai.CurrentOrders)
                if (order.Objective == current) return order.Name.Value;
        }
        var icon = list.Content.GetChildByUserData(bot)?.FindChild("objectiveicon", recursive: true);
        return icon?.Visible == true ? icon.GetChild<GUIImage>()?.ToolTip?.SanitizedValue ?? "" : "";
    }

    internal static void Refresh() => nextRefresh = 0;
    internal static void Hide()
    {
        if (bar != null) bar.Visible = false;
        Refresh();
    }

    private static void Detach(GUIComponent? component)
    {
        if (component == null) return;
        component.Visible = false;
        component.RemoveFromGUIUpdateList(true);
        component.RectTransform.Parent = null;
    }

    private static void ClearEyes()
    {
        foreach (var button in Eyes.Values) Detach(button);
        Eyes.Clear();
        Removed.Clear();
        List = null;
    }

    internal static void Clear()
    {
        ClearEyes();
        Detach(bar);
        bar = null;
        title = subtitle = null;
    }
}
