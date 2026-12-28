using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Wic = SharpDX.WIC;

namespace Kartenexport;

internal static class TiledPng
{
    // The encoder accepts complete scanlines. Keep one horizontal band in memory
    // while rendering smaller GPU textures, including the partial tiles at the edges.
    public static void Write(GraphicsDevice device, Stream output, Point size, Point maxTile, Color background,
        Action<SpriteBatch, Rectangle> draw)
    {
        int stride = checked(size.X * 3);
        int tileWidth = Math.Min(size.X, maxTile.X);
        int tileHeight = Math.Min(Math.Min(size.Y, maxTile.Y), Math.Max(1, (48 * 1024 * 1024) / stride));
        var band = new byte[checked(stride * tileHeight)];
        var pixels = new Color[tileWidth * tileHeight];

        using var imaging = new Wic.ImagingFactory();
        using var encoder = new Wic.PngBitmapEncoder(imaging, output);
        using var frame = new Wic.BitmapFrameEncode(encoder);
        frame.Initialize();
        frame.SetSize(size.X, size.Y);
        var format = Wic.PixelFormat.Format24bppBGR;
        frame.SetPixelFormat(ref format);
        if (format != Wic.PixelFormat.Format24bppBGR) throw new IOException("The PNG encoder does not support the requested pixel format.");

        var targets = device.GetRenderTargets();
        var viewport = device.Viewport;
        var scissor = device.ScissorRectangle;
        var rasterizer = device.RasterizerState;
        var depth = device.DepthStencilState;
        var blend = device.BlendState;
        var sampler = device.SamplerStates[0];
        var texture = device.Textures[0];
        var indices = device.Indices;
        using var target = new RenderTarget2D(device, tileWidth, tileHeight, false, SurfaceFormat.Color, DepthFormat.None,
            0, RenderTargetUsage.PreserveContents);
        using var batch = new SpriteBatch(device);
        try
        {
            for (int y = 0; y < size.Y; y += tileHeight)
            {
                int rows = Math.Min(tileHeight, size.Y - y);
                for (int x = 0; x < size.X; x += tileWidth)
                {
                    int columns = Math.Min(tileWidth, size.X - x);
                    device.SetRenderTarget(target);
                    device.DepthStencilState = DepthStencilState.None;
                    device.BlendState = BlendState.NonPremultiplied;
                    device.Clear(new Color(background.R, background.G, background.B));
                    draw(batch, new Rectangle(x, y, columns, rows));
                    device.SetRenderTarget(null);
                    target.GetData(0, new Rectangle(0, 0, columns, rows), pixels, 0, columns * rows);
                    for (int row = 0; row < rows; row++)
                    {
                        int dst = row * stride + x * 3;
                        int end = (row + 1) * columns;
                        for (int src = row * columns; src < end; src++)
                        {
                            var p = pixels[src];
                            band[dst++] = p.B;
                            band[dst++] = p.G;
                            band[dst++] = p.R;
                        }
                    }
                }
                frame.WritePixels(rows, stride, band);
            }
        }
        finally
        {
            device.SetRenderTargets(targets);
            device.Viewport = viewport;
            device.ScissorRectangle = scissor;
            device.RasterizerState = rasterizer;
            device.DepthStencilState = depth;
            device.BlendState = blend;
            device.SamplerStates[0] = sampler;
            device.Textures[0] = texture;
            device.SetVertexBuffer(null);
            device.Indices = indices;
        }
        frame.Commit();
        encoder.Commit();
    }
}
