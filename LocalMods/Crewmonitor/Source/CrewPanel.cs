using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Crewmonitor;

internal static class CrewPanel
{
    private static readonly Color Green = new(115, 208, 164);
    private static readonly Color Amber = new(255, 197, 88);
    private static readonly Color Red = new(255, 99, 85);
    private static readonly Color Ink = new(12, 24, 28, 248);
    private static readonly Color White = new(234, 243, 241);
    private static readonly Color Dim = new(182, 206, 205);

    // Each seven-bit row is a horizontal scanline. The symbols remain legible at native HUD scale.
    private static readonly byte[] Drop = [8, 8, 28, 62, 126, 62, 28];
    private static readonly byte[] Bubbles = [14, 17, 17, 14, 48, 72, 48];
    private static readonly byte[] Flask = [28, 20, 20, 34, 62, 127, 127];
    private static readonly byte[] Cross = [28, 28, 127, 127, 127, 28, 28];

    private static Color Accent(Vitals bot) => bot.Severity switch
    {
        Severity.Critical => Red,
        Severity.Warning => Amber,
        _ => Green
    };

    public static void DrawRow(SpriteBatch batch, Rectangle row, Rectangle clip, Vitals bot, double now)
    {
        int pad = Math.Max(1, GUI.IntScale(2));
        int height = Math.Max(3, GUI.IntScale(4));
        int unit = row.Height >= 52 ? 2 : 1;
        int bottom = row.Bottom - pad;
        int left = row.Left + pad, right = row.Right - pad;
        if (row.Height < height + pad || !row.Intersects(clip)) return;
        clip = Rectangle.Intersect(row, clip);

        if (bot.Unconscious) Icon(Cross, White);
        if (bot.Poisoned) Icon(Flask, new Color(192, 216, 92));
        if (bot.OxygenLow) Icon(Bubbles, new Color(102, 207, 255));
        if (bot.Bleeding) Icon(Drop, Red);
        int width = right - left;
        if (width <= 0) return;
        var color = Accent(bot);
        if (bot.RapidLoss) color = Color.Lerp(color, White, 0.4f + 0.4f * MathF.Sin((float)now * 7));
        Fill(new Rectangle(left, bottom - height, width, height), Ink);
        int fill = (int)MathF.Round(width * bot.Percent / 100f);
        Fill(new Rectangle(left, bottom - height, Math.Max(2, fill), height), color);
        if (bot.Severity != Severity.Stable)
            Fill(new Rectangle(left, bottom - 2, width, 1), color * 0.6f);

        void Fill(Rectangle rect, Color tint)
        {
            var visible = Rectangle.Intersect(rect, clip);
            if (visible.Width > 0 && visible.Height > 0)
                GUI.DrawRectangle(batch, visible, tint, isFilled: true);
        }

        void Icon(byte[] shape, Color tint)
        {
            int size = 7 * unit;
            if (right - left < size + 8) return;
            right -= size;
            for (int y = 0; y < shape.Length; y++)
            {
                int x = 0;
                while (x < 7)
                {
                    if ((shape[y] & (64 >> x)) == 0) { x++; continue; }
                    int start = x++;
                    while (x < 7 && (shape[y] & (64 >> x)) != 0) x++;
                    Fill(new Rectangle(right + start * unit, bottom - size + y * unit, (x - start) * unit, unit), tint);
                }
            }
            right -= 2 * pad;
        }
    }

    public static void DrawWarning(SpriteBatch batch, Rectangle area, Vitals bot, int more)
    {
        string suffix = more > 0 ? $"   +{more}" : "";
        DrawCard(batch, area, bot, $"{bot.Percent}%{suffix}", $"{bot.Summary} · {bot.Room}", "");
    }

    public static void DrawDetails(SpriteBatch batch, Rectangle area, Vitals bot) =>
        DrawCard(batch, area, bot, $"{bot.Percent}%", $"{bot.Room} · {bot.Summary}", bot.Details);

    private static void DrawCard(SpriteBatch batch, Rectangle area, Vitals bot, string value,
        string status, string details)
    {
        var font = GUIStyle.SmallFont;
        int pad = Math.Max(4, GUI.IntScale(8));
        int line = (int)MathF.Ceiling(font.LineHeight);
        int inner = area.Width - 2 * pad;
        if (inner < 20 || area.Height < 2 * line) return;
        var accent = Accent(bot);
        GUI.DrawRectangle(batch, area, Ink, isFilled: true);
        GUI.DrawRectangle(batch, area, new Color(70, 95, 100));
        GUI.DrawRectangle(batch, new Rectangle(area.X, area.Y, Math.Max(2, GUI.IntScale(3)), area.Height),
            accent, isFilled: true);
        int left = area.X + pad;
        int y = area.Y + Math.Min(pad, (area.Height - 2 * line) / 2);
        int valueWidth = Width(value);
        if (valueWidth < inner)
            font.DrawString(batch, value, new Vector2(area.Right - pad - valueWidth, y), accent);
        Write(bot.Name, inner - valueWidth - pad, White);
        Write(status, inner, accent);
        if (details.Length == 0) return;
        while (details.Length > 0 && y + line <= area.Bottom - 1)
        {
            if (Width(details) <= inner || y + 2 * line > area.Bottom - 1)
            {
                Write(details, inner, Dim);
                break;
            }
            int cut = PrefixLength(details, inner);
            if (cut < 1) break;
            int space = details.LastIndexOf(' ', cut - 1);
            if (space > 0) cut = space;
            Write(details[..cut], inner, Dim);
            details = details[cut..].TrimStart();
        }

        int Width(string text) => (int)Math.Ceiling(font.MeasureString(text).X);

        int PrefixLength(string text, int limit)
        {
            int low = 0, high = text.Length;
            while (low < high)
            {
                int mid = (low + high + 1) / 2;
                int end = char.IsHighSurrogate(text[mid - 1]) ? mid - 1 : mid;
                if (Width(text[..end]) <= limit) low = mid;
                else high = mid - 1;
            }
            return low > 0 && char.IsHighSurrogate(text[low - 1]) ? low - 1 : low;
        }

        void Write(string text, int limit, Color color)
        {
            text = text.ReplaceLineEndings(" ");
            if (Width(text) > limit)
            {
                int count = PrefixLength(text, limit - Width("…"));
                text = count > 0 ? text[..count] + "…" : "";
            }
            if (text.Length != 0) font.DrawString(batch, text, new Vector2(left, y), color);
            y += line;
        }
    }
}
