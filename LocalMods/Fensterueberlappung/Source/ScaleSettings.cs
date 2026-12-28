using System.Xml;
using System.Xml.Linq;
using Barotrauma;
using Barotrauma.Items.Components;

namespace Fensterueberlappung;

internal static class ScaleSettings
{
    private static readonly Dictionary<string, int> Sizes = new(StringComparer.Ordinal);
    private static string? file;
    private static Action<string>? warn;

    // Entity IDs can change between rounds. Use the fixed mounting point on the
    // player's boat, compensating for mirroring. Portable containers stay transient.
    internal static string? KeyFor(ItemContainer c)
    {
        var item = c.Item;
        if (item.Submarine is not { } sub || sub != Submarine.MainSub ||
            sub.Info?.Name is not { Length: > 0 } name || item.GetComponent<Pickable>() != null)
            return null;
        var pos = item.Position - sub.HiddenSubPosition;
        if (sub.FlippedX) pos.X = -pos.X;
        return FormattableString.Invariant(
            $"{name}|{item.Prefab.Identifier.Value}|{(int)MathF.Round(pos.X * 2)}|{(int)MathF.Round(pos.Y * 2)}|{item.GetComponentIndex(c)}");
    }

    internal static void Open(Func<string> getFolder, Action<string> warning)
    {
        Close();
        warn = warning;
        try
        {
            string folder = getFolder();
            Directory.CreateDirectory(folder);
            var path = Path.Combine(folder, "Fenstergroessen.xml");
            if (File.Exists(path))
            {
                var root = XElement.Load(path);
                if (root.Name != "Fenstergroessen") throw new InvalidDataException("Unknown window settings format.");
                foreach (var row in root.Elements("Fenster"))
                    if ((string?)row.Attribute("id") is { Length: > 0 } key &&
                        int.TryParse((string?)row.Attribute("prozent"), out int p) &&
                        p is >= ContainerScale.Minimum and < 100 && p % ContainerScale.Step == 0)
                        Sizes[key] = p;
            }
            file = path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException
            or ArgumentException or InvalidDataException)
        {
            warning("Window sizes will only apply to this session. " + ex.Message);
        }
    }

    internal static int Read(string? key) => key == null ? 100 : Sizes.GetValueOrDefault(key, 100);

    internal static void Store(string? key, int percent)
    {
        if (key == null) return;
        if (percent == 100) Sizes.Remove(key);
        else Sizes[key] = percent;
        if (file == null) return;
        try
        {
            var xml = new XElement("Fenstergroessen", Sizes.Select(pair =>
                new XElement("Fenster", new XAttribute("id", pair.Key), new XAttribute("prozent", pair.Value))));
            xml.Save(file + ".tmp");
            File.Move(file + ".tmp", file, overwrite: true);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException or ArgumentException)
        {
            file = null;
            warn?.Invoke("Could not save window sizes. " + ex.Message);
        }
    }

    internal static void Close()
    {
        Sizes.Clear();
        file = null;
        warn = null;
    }
}
