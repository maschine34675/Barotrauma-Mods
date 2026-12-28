using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace Navigationsanzeige;

internal static class PanelPosition
{
    private static readonly FloatSetting X = Coordinate("positionx");
    private static readonly FloatSetting Y = Coordinate("positiony");
    private static ISettingsService? settings;
    private static IDebugConsole? console;

    private static FloatSetting Coordinate(string name) => new(name.ToIdentifier(), -1f, name)
    {
        Range = new Vector2(-1, 1), ShowInUI = false, SyncMode = SettingSyncMode.NoSync
    };

    internal static void Init()
    {
        console = PluginServiceProvider.GetService<IDebugConsole>();
        settings = PluginServiceProvider.GetService<ISettingsService>();
        settings.RegisterSetting(X);
        settings.RegisterSetting(Y);
        try
        {
            LegacySettings.Folder(settings, "Navigationsanzeige");
            settings.Load();
        }
        catch (Exception ex)
        {
            X.Value = Y.Value = -1;
            console.AddWarning($"Navigation Display could not load the saved position. {ex.Message}");
        }
    }

    internal static void Clear()
    {
        settings = null;
        console = null;
        X.Value = Y.Value = -1;
    }

    internal static Point Clamp(Point location, Point screen, Point size) =>
        new(Math.Clamp(location.X, 0, screen.X - size.X), Math.Clamp(location.Y, 0, screen.Y - size.Y));

    internal static Point Resolve(Rectangle terminal, Point screen, Point size, int gap)
    {
        if (X.Value is >= 0 and <= 1 && Y.Value is >= 0 and <= 1)
            return Clamp(new Point((int)MathF.Round(X.Value * screen.X), (int)MathF.Round(Y.Value * screen.Y)), screen, size);

        int below = terminal.Bottom + gap;
        int top = below + size.Y <= screen.Y ? below : terminal.Top - gap - size.Y;
        return Clamp(new Point(terminal.Right - size.X, top), screen, size);
    }

    internal static void Save(Point? location, Point screen, Point size)
    {
        // Anchor at the top left so changing digit widths cannot move the panel.
        // At the right/bottom edge keep it flush even when changing pages.
        static float Fraction(int offset, int span, int length) =>
            offset > 0 && offset + length == span ? 1f : (float)offset / span;
        X.Value = location is { } p ? Fraction(p.X, screen.X, size.X) : -1;
        Y.Value = location is { } q ? Fraction(q.Y, screen.Y, size.Y) : -1;
        try { settings?.Save(); }
        catch (Exception ex)
        {
            console?.AddWarning($"Navigation Display can only keep this position for the current session. {ex.Message}");
        }
    }
}
