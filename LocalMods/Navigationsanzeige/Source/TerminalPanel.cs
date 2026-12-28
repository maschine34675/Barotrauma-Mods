using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Navigationsanzeige;

internal static class TerminalPanel
{
    public const int PageSize = 6;
    private static readonly Color Background = new(12, 24, 28, 248);
    private static readonly Color Border = new(78, 111, 116);
    private static readonly Color Label = new(180, 203, 202);
    private static readonly Color Value = new(227, 244, 241);

    private readonly record struct Style(GUIFont Font, int Line, int Pad, int WidthLimit, int Page, int Pages);
    private readonly record struct Cell(string Label, string Value, Point Offset);
    private sealed record Layout(Style Style, HudValue[] Source, Cell[] Cells, Point Size, string Footer);
    private static Layout? lastLayout;

    public static Point Prepare(Rectangle terminal, Point screen, HudValue[] values, int page)
    {
        var font = GUIStyle.SmallFont;
        int available = Math.Min(terminal.Width, screen.X);
        if (font == null || available < 12 || screen.Y <= 0 || values.Length == 0) return Point.Zero;
        int pages = 1 + (values.Length - 1) / PageSize;
        page = Math.Clamp(page, 0, pages - 1);
        int start = page * PageSize;
        var entries = values.AsSpan(start, Math.Min(PageSize, values.Length - start));
        var style = new Style(font, (int)Math.Ceiling(font.LineHeight), Math.Max(4, GUI.IntScale(8)), available, page, pages);
        var layout = lastLayout;
        if (layout == null || layout.Style != style || !entries.SequenceEqual(layout.Source))
            lastLayout = layout = Measure(style, entries);
        return layout.Size.Y > screen.Y ? Point.Zero : layout.Size;
    }

    public static void Clear() => lastLayout = null;

    public static void Draw(SpriteBatch batch, GUICustomComponent panel)
    {
        if (lastLayout is not { } layout) return;
        var area = panel.Rect;
        var style = layout.Style;
        var font = style.Font;
        int left = area.Left, top = area.Top;
        GUI.DrawRectangle(batch, area, Background, isFilled: true);
        GUI.DrawRectangle(batch, area, GUI.MouseOn == panel ? new Color(115, 218, 198) : Border);

        foreach (var cell in layout.Cells)
        {
            var position = new Vector2(left + cell.Offset.X, top + cell.Offset.Y);
            font.DrawString(batch, cell.Label, position, Label);
            position.Y += style.Line;
            font.DrawString(batch, cell.Value, position, Value);
        }
        if (layout.Footer.Length > 0)
            font.DrawString(batch, layout.Footer, new Vector2(left + style.Pad, area.Bottom - style.Pad - style.Line), Label);
    }

    private static Layout Measure(Style style, ReadOnlySpan<HudValue> entries)
    {
        int pad = style.Pad, line = style.Line;
        int columns = Math.Clamp(style.WidthLimit / Math.Max(1, 7 * line + 2 * pad), 1, Math.Min(3, entries.Length));
        int rows = (entries.Length + columns - 1) / columns;
        var labels = new string[entries.Length];
        var values = new string[entries.Length];
        var widths = new int[columns];
        int Pixels(string s) => (int)MathF.Ceiling(style.Font.MeasureString(s).X);

        for (int i = 0; i < entries.Length; i++)
        {
            labels[i] = SingleLine(entries[i].Label);
            values[i] = SingleLine(entries[i].Value);
            int column = i % columns;
            widths[column] = Math.Max(widths[column], Math.Max(Pixels(labels[i]), Pixels(values[i])));
        }
        int width = Math.Min(style.WidthLimit, widths.Sum() + 2 * columns * pad);
        // Give short columns their natural width and share the remaining space among the longer ones.
        int remaining = Math.Max(0, width - 2 * columns * pad);
        int leftToSize = columns;
        foreach (int column in Enumerable.Range(0, columns).OrderBy(c => widths[c]).ToArray())
        {
            widths[column] = Math.Min(widths[column], remaining / leftToSize);
            remaining -= widths[column];
            leftToSize--;
        }

        string footer = style.Pages > 1 ? $"Page {style.Page + 1}/{style.Pages}  ·  Page Up / Page Down" : "";
        footer = Fit(footer, Math.Max(0, style.WidthLimit - 2 * pad));
        if (footer.Length > 0) width = Math.Max(width, Math.Min(style.WidthLimit, Pixels(footer) + 2 * pad));
        int height = pad + rows * (2 * line + pad) + (footer.Length == 0 ? 0 : line + pad);
        var cells = new Cell[entries.Length];
        int x = pad;
        for (int i = 0; i < entries.Length; i++)
        {
            int column = i % columns;
            if (column == 0) x = pad;
            cells[i] = new Cell(Fit(labels[i], widths[column]), Fit(values[i], widths[column]),
                new Point(x, pad + i / columns * (2 * line + pad)));
            x += widths[column] + 2 * pad;
        }
        return new Layout(style, entries.ToArray(), cells, new Point(width, height), footer);

        string Fit(string text, int limit)
        {
            if (text.Length == 0 || Pixels(text) <= limit) return text;
            const string dots = "…";
            if (Pixels(dots) > limit) return "";
            int lo = 0, hi = text.Length;
            while (lo < hi)
            {
                int mid = (lo + hi + 1) / 2;
                if (Pixels(Prefix(text, mid) + dots) <= limit) lo = mid;
                else hi = mid - 1;
            }
            return Prefix(text, lo) + dots;
        }
    }

    private static string SingleLine(string? text)
    {
        if (string.IsNullOrEmpty(text)) return "";
        // Keep received signal strings bounded before measuring them with the game font.
        if (text.Length > 256) text = Prefix(text, 255) + "…";
        return text.ReplaceLineEndings(" ").Replace('\t', ' ');
    }

    private static string Prefix(string text, int length)
    {
        if (length > 0 && length < text.Length && char.IsHighSurrogate(text[length - 1])) length--;
        return text[..length];
    }
}
