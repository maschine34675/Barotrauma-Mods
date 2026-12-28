using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Kartenexport;

internal static class LevelPhoto
{
    public const int DefaultLongEdge = 32768;
    public const int MaximumLongEdge = 64000;

    public static int Save(Level level, Survey survey, string destination, int? requestedLongEdge)
    {
        var device = GameMain.Instance.GraphicsDevice;
        var entities = MapEntity.MapEntityList.Where(e => !e.Removed && !e.IsHidden &&
            (e is Structure || e is Item { ParentInventory: null })).ToArray();
        int limit = requestedLongEdge ?? DefaultLongEdge;
        var screen = new Point(GameMain.GraphicsWidth, GameMain.GraphicsHeight);
        var tileLimit = new Point(Math.Min(2048, screen.X), Math.Min(1024, screen.Y));
        string staging = destination + "." + Guid.NewGuid().ToString("N") + ".part";
        Directory.CreateDirectory(staging);
        var written = new List<string>();
        try
        {
            var (min, max) = survey.Bounds();
            foreach (var e in entities)
            {
                var r = e.WorldRect;
                min = Vector2.Min(min, new Vector2(r.X, r.Y - r.Height));
                max = Vector2.Max(max, new Vector2(r.Right, r.Y));
            }
            var center = (max + min) * 0.5f;
            var extent = Vector2.Max(Vector2.One, (max - min) * 1.025f);
            float longest = Math.Max(extent.X, extent.Y);
            float longEdge = requestedLongEdge ?? Math.Clamp(longest, 4096f, DefaultLongEdge);
            float scale = Math.Min(2f, longEdge / longest);
            var camera = level.Renderer == null ? null : TerrainCamera();
            using (var stream = Open("Overview.png"))
                WriteScene(stream, center, extent, scale, entities, level.BackgroundColor, camera);

            int count = 0;
            foreach (var ruin in level.Ruins)
            {
                var sub = ruin.Submarine;
                if (sub == null || sub.Removed) continue;
                var parts = entities.Where(e => e.Submarine == sub).ToArray();
                if (parts.Length == 0) continue;
                var rect = sub.CalculateDimensions(onlyHulls: false);
                if (rect.Width <= 0 || rect.Height <= 0) continue;
                // CalculateDimensions returns entity-space bounds with Y at the bottom.
                // DrawPosition accounts for Barotrauma's hidden submarine coordinates.
                var middle = rect.Center.ToVector2() + sub.DrawPosition;
                var span = rect.Size.ToVector2() + new Vector2(96);
                float zoom = Math.Min(2f, limit / Math.Max(span.X, span.Y));
                using var stream = Open($"Ruin_{++count:00}.png");
                WriteScene(stream, middle, span, zoom, parts, new Color(17, 33, 42), null);
            }
            Directory.Move(staging, destination);
            return count;
        }
        finally
        {
            if (Directory.Exists(staging))
            {
                foreach (string file in written) File.Delete(file);
                Directory.Delete(staging);
            }
        }

        FileStream Open(string name)
        {
            string path = Path.Combine(staging, name);
            var stream = new FileStream(path, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            written.Add(path);
            return stream;
        }

        void WriteScene(Stream stream, Vector2 center, Vector2 span, float scale, MapEntity[] parts, Color background, Camera? camera)
        {
            var size = new Point(Math.Clamp((int)Math.Ceiling(span.X * (double)scale), 1, limit),
                                 Math.Clamp((int)Math.Ceiling(span.Y * (double)scale), 1, limit));
            var transform = Projection(center, size, scale);
            var topLeft = center + new Vector2(-size.X, size.Y) / (2 * scale);
            var visible = new List<MapEntity>(parts.Length);
            TiledPng.Write(device, stream, size, tileLimit, background, (batch, tile) =>
            {
                var origin = topLeft + new Vector2(tile.X, -tile.Y) / scale;
                if (camera != null)
                {
                    // RenderWalls projects against the game's display dimensions. A screen-sized
                    // viewport gives one common pixel scale; the smaller render target crops it.
                    var cameraCenter = origin + new Vector2(screen.X, -screen.Y) / (2 * scale);
                    DrawTerrain(level, device, camera, cameraCenter, screen, scale, tile.Size);
                }
                const int bleed = 96;
                var view = new Rectangle((int)Math.Floor(origin.X) - bleed, (int)Math.Ceiling(origin.Y) + bleed,
                    (int)Math.Ceiling(tile.Width / scale) + 2 * bleed + 2,
                    (int)Math.Ceiling(tile.Height / scale) + 2 * bleed + 2);
                visible.Clear();
                foreach (var e in parts)
                    if (e.IsVisible(view)) visible.Add(e);
                if (visible.Count > 0) DrawEntities(batch, visible, transform * Matrix.CreateTranslation(-tile.X, -tile.Y, 0));
            });
        }
    }

    internal static Matrix Projection(Vector2 center, Point size, float zoom) =>
        Matrix.CreateTranslation(-center.X, center.Y, 0) *
        Matrix.CreateScale(zoom, zoom, 1) *
        Matrix.CreateTranslation(size.X / 2f, size.Y / 2f, 0);

    private static Camera TerrainCamera()
    {
        // Constructing a Camera initializes its audio listener. Restore the player's
        // listener immediately; subsequent camera updates affect rendering only.
        var listener = GameMain.SoundManager.ListenerPosition;
        try { return new Camera { MinZoom = 0.001f, MaxZoom = 10f, AutoUpdateToScreenResolution = false }; }
        finally { GameMain.SoundManager.ListenerPosition = listener; }
    }

    private static void DrawTerrain(Level level, GraphicsDevice device, Camera camera, Vector2 center, Point screen, float zoom, Point crop)
    {
        int tiles = Math.Max(1, (int)Math.Ceiling((GameMain.DebugDraw ? 0.01f : camera.MinZoom) / zoom));
        camera.Zoom = zoom * tiles;
        var span = new Vector2(screen.X, screen.Y) / zoom;
        var viewport = device.Viewport;
        try
        {
            for (int y = 0; y < tiles; y++)
            for (int x = 0; x < tiles; x++)
            {
                int left = x * screen.X / tiles, top = y * screen.Y / tiles;
                if (left >= crop.X || top >= crop.Y) continue;
                device.Viewport = new Viewport(left, top, (x + 1) * screen.X / tiles - left, (y + 1) * screen.Y / tiles - top);
                camera.Position = center + new Vector2(((x + 0.5f) / tiles - 0.5f) * span.X,
                                                       (0.5f - (y + 0.5f) / tiles) * span.Y);
                camera.UpdateTransform(interpolate: false, updateListener: false);
                level.Renderer.RenderWalls(device, camera);
            }
        }
        finally { device.Viewport = viewport; }
    }

    private static void DrawEntities(SpriteBatch batch, List<MapEntity> entities, Matrix transform)
    {
        // Use the wiki-image layer order, but enumerate the captured entities. The
        // normal submarine draw list is culled against the player's current camera.
        Pass(() =>
        {
            foreach (var e in entities)
                if (e.DrawBelowWater && e is Structure s && (s.SpriteDepth >= 0.9f || s.Prefab.BackgroundSprite != null))
                    e.Draw(batch, false, true);
        });
        Pass(() =>
        {
            foreach (var e in entities)
                if (e.DrawBelowWater && (e is not Structure || e.SpriteDepth < 0.9f))
                    e.Draw(batch, false, true);
        });
        Pass(() =>
        {
            foreach (var s in entities.OfType<Structure>())
                if (s.DrawDamageEffect) s.DrawDamage(batch, null, false);
        });
        Pass(() =>
        {
            foreach (var e in entities)
                if (e.DrawOverWater) e.Draw(batch, false, false);
        });

        void Pass(Action draw)
        {
            batch.Begin(SpriteSortMode.BackToFront, BlendState.NonPremultiplied, SamplerState.LinearClamp,
                DepthStencilState.None, RasterizerState.CullNone, null, transform);
            draw();
            batch.End();
        }
    }

}
