using Microsoft.Xna.Framework;
using SharpDX.Mathematics.Interop;
using D2 = SharpDX.Direct2D1;
using DW = SharpDX.DirectWrite;
using Wic = SharpDX.WIC;

namespace Kartenexport;

internal static class Chart
{
    private sealed record Key(string Code, string Name, uint Color);
    private static readonly Dictionary<Mark, Key> Keys = new()
    {
        [Mark.Start] = new("S", "Start", 0x96E4A5),
        [Mark.Destination] = new("D", "Destination", 0xF5C86D),
        [Mark.Submarine] = new("Y", "Your submarine", 0xFFFFFF),
        [Mark.Cave] = new("C", "Cave", 0xC2B2FF),
        [Mark.Wreck] = new("W", "Wreck", 0xFFA383),
        [Mark.Ruin] = new("R", "Ruin", 0xF3A9D6),
        [Mark.Beacon] = new("B", "Beacon station", 0x65DDDF),
        [Mark.Outpost] = new("O", "Outpost", 0xBAD27D)
    };

    public static void Write(Survey map, Stream output)
    {
        var (min, max) = map.Bounds();
        var extent = Vector2.Max(Vector2.One, max - min);
        float scale = 4096f / Math.Max(extent.X, extent.Y);
        const int margin = 52, header = 92, footer = 82;
        int width = Math.Max(1640, (int)Math.Ceiling(extent.X * scale) + 2 * margin);
        int height = (int)Math.Ceiling(extent.Y * scale) + header + footer + 2 * margin;
        float left = (width - extent.X * scale) / 2;
        RawVector2 Project(Vector2 p) => new(left + (p.X - min.X) * scale, header + margin + (max.Y - p.Y) * scale);

        using var imaging = new Wic.ImagingFactory();
        using var surface = new Wic.Bitmap(imaging, width, height, Wic.PixelFormat.Format32bppPBGRA, Wic.BitmapCreateCacheOption.CacheOnLoad);
        using var factory = new D2.Factory();
        using var fonts = new DW.Factory();
        var properties = new D2.RenderTargetProperties(D2.RenderTargetType.Software,
            new D2.PixelFormat(SharpDX.DXGI.Format.B8G8R8A8_UNorm, D2.AlphaMode.Premultiplied),
            96, 96, D2.RenderTargetUsage.None, D2.FeatureLevel.Level_DEFAULT);
        using var target = new D2.WicRenderTarget(factory, surface, properties);
        using var brush = new D2.SolidColorBrush(target, Rgb(0xFFFFFF));
        using var title = new DW.TextFormat(fonts, "Segoe UI", DW.FontWeight.SemiBold, DW.FontStyle.Normal, 38);
        using var label = new DW.TextFormat(fonts, "Segoe UI", 22);
        using var symbol = new DW.TextFormat(fonts, "Segoe UI", DW.FontWeight.Bold, DW.FontStyle.Normal, 17)
        {
            TextAlignment = DW.TextAlignment.Center,
            ParagraphAlignment = DW.ParagraphAlignment.Center
        };
        target.BeginDraw();
        target.Clear(Rgb(0x0C202B));
        void Ink(uint rgb) => brush.Color = Rgb(rgb);
        void Text(string s, DW.TextFormat font, float x, float y, float w, float h, uint color)
        {
            Ink(color);
            target.DrawText(s, font, new RawRectangleF(x, y, x + w, y + h), brush, D2.DrawTextOptions.Clip);
        }
        void Bar(float top, float bottom)
        {
            Ink(0x142E3B);
            target.FillRectangle(new RawRectangleF(0, top, width, bottom), brush);
        }
        Bar(0, header);
        Bar(height - footer, height);
        Text("Dive map", title, 36, 16, 280, 62, 0xF1F6F5);
        Text("Seed  " + map.Seed, label, 310, 31, width - 350, 42, 0xB4C9CE);

        // Fill adjacent cells without antialiasing to keep internal seams invisible.
        target.AntialiasMode = D2.AntialiasMode.Aliased;
        foreach (var rock in map.Rocks)
        {
            if (rock.Polygon.Length < 3) continue;
            using var path = new D2.PathGeometry(factory);
            using (var sink = path.Open())
            {
                sink.BeginFigure(Project(rock.Polygon[0]), D2.FigureBegin.Filled);
                for (int i = 1; i < rock.Polygon.Length; i++) sink.AddLine(Project(rock.Polygon[i]));
                sink.EndFigure(D2.FigureEnd.Closed);
                sink.Close();
            }
            Ink(rock.Ice ? 0x42838Fu : 0x375661u);
            target.FillGeometry(path, brush);
        }
        target.AntialiasMode = D2.AntialiasMode.PerPrimitive;
        foreach (var rock in map.Rocks)
        {
            Ink(rock.Ice ? 0xB8F3F4u : 0x9CC8C7u);
            foreach (var edge in rock.Edges) target.DrawLine(Project(edge.From), Project(edge.To), brush, 1.8f);
        }

        var occupied = new List<Vector2>();
        foreach (var marker in map.Markers)
        {
            var anchor = Project(marker.Position);
            var actual = new Vector2(anchor.X, anchor.Y);
            var pos = actual;
            // Docked submarines, outposts and endpoints can share a coordinate.
            for (int step = 0; occupied.Any(p => Vector2.DistanceSquared(pos, p) < 34 * 34); step++)
            {
                float radius = 36 * (1 + step / 8);
                float angle = step * (MathF.PI / 4);
                pos = actual + radius * new Vector2(MathF.Cos(angle), MathF.Sin(angle));
                pos = Vector2.Clamp(pos, new Vector2(18, header + 18), new Vector2(width - 18, height - footer - 18));
                if (step > 160) break;
            }
            var key = Keys[marker.Kind];
            if (pos != actual)
            {
                Ink(key.Color);
                target.DrawLine(anchor, new RawVector2(pos.X, pos.Y), brush, 1.7f);
            }
            occupied.Add(pos);
            Badge(key, pos.X, pos.Y);
        }
        float legendX = 36;
        foreach (var entry in Keys)
        {
            if (!map.Markers.Any(m => m.Kind == entry.Key)) continue;
            float y = height - footer / 2;
            Badge(entry.Value, legendX + 16, y);
            using var layout = new DW.TextLayout(fonts, entry.Value.Name, label, 500, 60);
            Text(entry.Value.Name, label, legendX + 42, y - 16, layout.Metrics.Width + 4, 36, 0xDBE9E8);
            legendX += 76 + layout.Metrics.Width;
        }
        target.EndDraw();

        using var encoder = new Wic.PngBitmapEncoder(imaging, output);
        using var frame = new Wic.BitmapFrameEncode(encoder);
        frame.Initialize();
        frame.SetSize(width, height);
        var pixelFormat = Wic.PixelFormat.Format24bppBGR;
        frame.SetPixelFormat(ref pixelFormat);
        frame.WriteSource(surface);
        frame.Commit();
        encoder.Commit();

        void Badge(Key key, float x, float y)
        {
            Ink(0x0A1820);
            target.FillEllipse(new D2.Ellipse(new RawVector2(x, y), 16, 16), brush);
            Ink(key.Color);
            target.FillEllipse(new D2.Ellipse(new RawVector2(x, y), 13, 13), brush);
            Text(key.Code, symbol, x - 13, y - 13, 26, 26, 0x0B1920);
        }
    }

    private static RawColor4 Rgb(uint rgb) =>
        new(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, 1);
}
