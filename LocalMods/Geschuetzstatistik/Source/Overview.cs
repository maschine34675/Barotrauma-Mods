using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Geschuetzstatistik;

[HarmonyPatch]
internal static class Overview
{
    private static readonly Color Ink = new(12, 24, 31, 246);
    private static readonly Color Border = new(74, 103, 113);
    private static readonly Color White = new(234, 243, 244);
    private static readonly Color Quiet = new(161, 185, 194);
    private static readonly Color Gold = new(239, 204, 137);
    private static readonly Color Mint = new(115, 218, 183);
    private static readonly string[] Titles = ["Turret", "Position", "Shots", "Hits", "Accuracy", "Damage", "Avg / shot", "Kills"];
    private static readonly int[] Columns = [0, 237, 383, 473, 564, 692, 799, 905, 1010];
    private static readonly List<Row> Rows = new();
    private static bool open, restarted, overall;
    private static double nextSample;
    private static int page, pages;
    private static string title = "", totals = "";

    private sealed record Row(string[] Cells, float Ratio, bool Active);

    [HarmonyPrefix, HarmonyPatch(typeof(GameSession), nameof(GameSession.StartRound), typeof(LevelData), typeof(bool))]
    internal static void NewRound()
    {
        History.NextRound();
        Tracker.Clear();
        restarted = false;
        Show(false);
    }

    internal static void Restart()
    {
        Tracker.ResetComparison();
        restarted = true;
        Show(open);
    }

    internal static void Show(bool value) => SelectView(value, false);

    private static void SelectView(bool value, bool lifetime)
    {
        open = value;
        overall = lifetime;
        nextSample = 0;
        page = 0;
        pages = 1;
        Rows.Clear();
    }

    private static bool InGame => GameMain.GameScreen != null && Screen.Selected == GameMain.GameScreen
        && GameMain.GameSession != null && !GUI.DisableHUD && !GUI.InputBlockingMenuOpen
        && GUIMessageBox.VisibleBox == null;

    [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.Update))]
    private static void Input(GameScreen __instance)
    {
        if (__instance != GameMain.GameScreen) { return; }
        History.Tick();
        if (!InGame || GUI.KeyboardDispatcher?.Subscriber is GUITextBox) { return; }
        bool switchView = PlayerInput.KeyHit(Keys.F6);
        if (switchView || PlayerInput.KeyHit(Keys.F7))
        {
            if (!GameMain.IsSingleplayer)
            {
                GUI.AddMessage("Turret Statistics is only available in single-player.", Gold, 2f);
                return;
            }
            if (switchView) { SelectView(true, !open || !overall); }
            else { Show(!open); }
        }
        if (open && pages > 1 && PlayerInput.KeyHit(Keys.F8)) { page = (page + 1) % pages; }
    }

    private static void Refresh()
    {
        Rows.Clear();
        var guns = Tracker.Report(overall);
        title = (overall ? "Lifetime Statistics" : "Turret Statistics") + $"   /   {Submarine.MainSub?.Info?.Name}";
        long kills = guns.Sum(g => g.Values.Kills);
        string damage = guns.Sum(g => g.Values.Damage).ToString("N1", Counters.Numbers);
        long rounds = History.ForCurrentBoat()?.Rounds ?? 0;
        string period = overall ? (rounds == 1 ? "1 round with shots fired" : $"{rounds} rounds with shots fired") :
            (restarted ? "Since reset" : "This round");
        totals = period +
            $"    ·    {damage} damage    ·    {kills} " + (kills == 1 ? "kill" : "kills");
        foreach (var row in guns)
        {
            var g = row.Values;
            Rows.Add(new Row([row.Name, row.Position, g.Count(g.Fired), g.Count(g.Hits), g.Ratio,
                g.DamageText, g.AverageText, g.Kills.ToString()],
                (float)g.Accuracy, g.Fired > 0));
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GUI), "DrawCursor")]
    private static void Draw(SpriteBatch spriteBatch)
    {
        if (!open || !InGame || !GameMain.IsSingleplayer || Submarine.MainSub == null) { return; }
        if (Timing.TotalTimeUnpaused >= nextSample)
        {
            Refresh();
            nextSample = Timing.TotalTimeUnpaused + .25;
        }
        int sw = GameMain.GraphicsWidth, sh = GameMain.GraphicsHeight;
        float unit = Math.Min(Math.Max(.75f, GUI.Scale), Math.Min(sw / 1140f, sh / 620f));
        if (unit <= 0) { return; }
        int P(float n) => (int)MathF.Round(n * unit);
        int rowH = P(37), header = P(93), footer = P(69), pad = P(20);
        int capacity = Math.Clamp((int)((sh * .83f - header - footer) / rowH), 1, 16);
        pages = Math.Max(1, (Rows.Count + capacity - 1) / capacity);
        page = Math.Min(page, pages - 1);
        int count = Math.Min(capacity, Rows.Count - page * capacity);
        int width = P(1050), height = header + Math.Max(1, count) * rowH + footer;
        int left = (sw - width) / 2, top = (sh - height) / 2, x = left + pad, bottom = top + height;
        int inner = width - 2 * pad;
        var font = GUIStyle.Font;
        void Box(int bx, int by, int w, int h, Color color)
        {
            if (w > 0 && h > 0) { GUI.DrawRectangle(spriteBatch, new Rectangle(bx, by, w, h), color, isFilled: true); }
        }
        void Text(string text, int start, int mid, int maxWidth, Color color, bool right = false, bool large = false)
        {
            if (text.Length == 0 || maxWidth <= 0) { return; }
            var f = font;
            float w = Math.Max(1, f.MeasureString(text).X);
            float h = Math.Max(1, f.LineHeight);
            float scale = Math.Min(large ? 1.25f : 1f, Math.Min((large ? P(27) : P(19)) / h, maxWidth / w));
            Vector2 at = new(right ? start + maxWidth - MathF.Ceiling(w * scale) : start, mid - MathF.Round(h * scale * .5f));
            f.DrawString(spriteBatch, text, at, color, 0, Vector2.Zero, scale, SpriteEffects.None, 0);
        }
        Box(left + P(5), top + P(6), width, height, Color.Black * .4f);
        Box(left - 1, top - 1, width + 2, height + 2, Border);
        Box(left, top, width, height, Ink);
        Box(left, top, width, P(3), Gold);
        int controlsWidth = P(pages > 1 ? 440 : 300);
        Text(title, x, top + P(29), inner - controlsWidth - pad, overall ? Mint : Gold, large: true);
        string controls = overall ? "F6   Round" : "F6   Lifetime";
        if (pages > 1) { controls += $"     ·     F8   Page {page + 1}/{pages}"; }
        Text(controls + "     ·     F7   Close", x + inner - controlsWidth, top + P(29), controlsWidth, Quiet, true);
        Box(left, top + P(56), width, header - P(56), new Color(31, 49, 59));
        void Cells(string[] values, int y, bool heading, bool active)
        {
            for (int c = 0; c < values.Length; c++)
            {
                int start = x + P(Columns[c]), limit = x + P(Columns[c + 1]);
                Color col = heading || !active || c == 1 ? Quiet : c == 4 ? Mint : White;
                Text(values[c], start, y - (!heading && c == 4 ? P(3) : 0),
                    limit - start - (c < values.Length - 1 ? P(13) : 0), col, c >= 2);
            }
        }
        Cells(Titles, top + P(74), true, true);
        if (count == 0) { Text("No turrets found on the main submarine.", x, top + header + rowH / 2, inner, Quiet); }
        for (int i = 0; i < count; ++i)
        {
            var row = Rows[page * capacity + i];
            int y = top + header + i * rowH;
            if (i % 2 == 1) { Box(left, y, width, rowH, new Color(21, 36, 44)); }
            Cells(row.Cells, y + rowH / 2, false, row.Active);
            if (!row.Active) { continue; }
            int barX = x + P(Columns[5] - 100);
            Box(barX, y + rowH - P(7), P(87), P(3), Border);
            Box(barX, y + rowH - P(7), P(87 * row.Ratio), P(3), Mint);
        }
        Box(x, bottom - footer, inner, 1, Border);
        Text(totals, x, bottom - P(48), inner - P(315), Gold);
        string hint = overall ? (History.SaveFailed ? "Save failed" : "Includes the current round") : "F3   turretstats reset";
        Text(hint, x + inner - P(300), bottom - P(48), P(300), overall && History.SaveFailed ? Gold : Quiet, true);
        Text("Cutting laser    ·    Firing time and time on target in seconds    ·    Average damage per second fired",
            x, bottom - P(21), inner, Quiet);
    }
}
