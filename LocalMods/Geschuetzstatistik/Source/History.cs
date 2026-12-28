using System.Xml;
using System.Xml.Linq;
using Barotrauma;
using HarmonyLib;

namespace Geschuetzstatistik;

// Only plain data lives past the end of a round. Never keep a submarine,
// projectile or character reference in a historical record.
internal sealed class LifetimeGun(string name, bool beam) : Counters(beam)
{
    internal readonly string Name = name;
}

internal sealed class Boat
{
    internal long Rounds;
    internal bool Counted;
    internal readonly Dictionary<Mount, LifetimeGun> Guns = new();
}

[HarmonyPatch]
internal static class History
{
    private static readonly Dictionary<string, Boat> Fleet = new(StringComparer.OrdinalIgnoreCase);
    private static string? file;
    private static Action<string>? warn;
    private static bool dirty;
    private static double nextSave;
    internal static bool SaveFailed { get; private set; }

    internal static void Open(Func<string> getFolder, Action<string> warning)
    {
        Fleet.Clear();
        file = null;
        dirty = SaveFailed = false;
        nextSave = 0;
        warn = warning;
        try
        {
            var folder = getFolder();
            if (string.IsNullOrWhiteSpace(folder)) { throw new IOException("The mod data folder is unavailable."); }
            Directory.CreateDirectory(folder);
            // Retain the original filename and XML keys to keep existing statistics readable.
            string path = Path.Combine(folder, "Gesamtstatistik.xml");
            try { Read(XElement.Load(path)); }
            catch (FileNotFoundException) { /* First run. */ }
            file = path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException
            or FormatException or InvalidDataException or ArgumentException or OverflowException)
        {
            // Leave an unreadable or newer file intact and keep the round UI usable.
            Fleet.Clear();
            SaveFailed = true;
            warn("Could not load lifetime statistics. New totals will only last for this session. " + ex.Message);
        }
    }

    private static void Read(XElement root)
    {
        if (root.Name != "Geschuetzstatistik" || (string?)root.Attribute("version") != "1")
        { throw new InvalidDataException("Unknown statistics file format."); }
        static string Required(XElement node, string key) =>
            node.Attribute(key)?.Value is { Length: > 0 } s ? s : throw new InvalidDataException($"Missing field '{key}'.");
        foreach (var node in root.Elements("Boot"))
        {
            var boat = new Boat { Rounds = XmlConvert.ToInt64(Required(node, "runden")) };
            if (boat.Rounds < 0) { throw new InvalidDataException("Invalid round count."); }
            Fleet.Add(Required(node, "name"), boat);
            foreach (var row in node.Elements("Geschuetz"))
            {
                var mount = new Mount(Required(row,"typ"), XmlConvert.ToInt32(Required(row,"x2")), XmlConvert.ToInt32(Required(row,"y2")));
                var stats = new LifetimeGun(Required(row, "name"), XmlConvert.ToBoolean(Required(row, "strahl")))
                {
                    Fired = XmlConvert.ToInt64(Required(row, "schuesse")),
                    Hits = XmlConvert.ToInt64(Required(row, "treffer")),
                    Kills = XmlConvert.ToInt64(Required(row, "abschuesse")),
                    Damage = XmlConvert.ToDouble(Required(row, "schaden"))
                };
                if (stats.Hits < 0 || stats.Hits > stats.Fired || stats.Kills < 0 ||
                    !double.IsFinite(stats.Damage) || stats.Damage < 0)
                { throw new InvalidDataException("Invalid turret statistics."); }
                boat.Guns.Add(mount, stats);
            }
        }
    }

    internal static Boat? ForCurrentBoat() =>
        Submarine.MainSub?.Info?.Name is { Length: > 0 } name ? Fleet.GetValueOrDefault(name) : null;

    internal static Counters? ForShot(Gun gun)
    {
        if (gun.Weapon.Submarine?.Info?.Name is not { Length: > 0 } name) { return null; }
        if (!Fleet.TryGetValue(name, out var boat)) { Fleet.Add(name, boat = new Boat()); }
        if (!boat.Counted) { boat.Counted = true; boat.Rounds++; }
        var mount = Mount.From(gun.Weapon);
        if (!boat.Guns.TryGetValue(mount, out var stats))
        {
            boat.Guns.Add(mount, stats = new LifetimeGun(gun.Name, gun.Beam));
        }
        return stats;
    }

    internal static void Changed() => dirty = true;

    internal static void NextRound()
    {
        Flush();
        foreach (var boat in Fleet.Values) { boat.Counted = false; }
        nextSave = 0;
    }

    internal static void Tick()
    {
        if (!dirty || file == null || Timing.TotalTimeUnpaused < nextSave) { return; }
        nextSave = Timing.TotalTimeUnpaused + 15;
        Flush();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GameSession), nameof(GameSession.EndRound))]
    private static void RoundEnded() => Flush();

    [HarmonyPrefix, HarmonyPatch(typeof(Submarine), nameof(Submarine.Unload))]
    private static void Unloading() => Flush();

    [HarmonyPrefix, HarmonyPatch(typeof(GameMain), nameof(GameMain.CleanUpReferencesToGameSession))]
    private static void ReturningToMenu() => Flush();

    [HarmonyPrefix, HarmonyPatch(typeof(GameMain), "OnExiting")]
    private static void Exiting() => Flush();

    // Replace a complete snapshot. Repeated end-of-round and shutdown callbacks
    // must not add the last round to the totals a second time.
    internal static void Flush()
    {
        if (!dirty || file == null) { return; }
        try
        {
            var root = new XElement("Geschuetzstatistik", new XAttribute("version", 1));
            foreach (var (name, boat) in Fleet)
            {
                var node = new XElement("Boot", new XAttribute("name", name), new XAttribute("runden", boat.Rounds));
                foreach (var (m, g) in boat.Guns)
                {
                    node.Add(new XElement("Geschuetz", new XAttribute("typ", m.Type), new XAttribute("name", g.Name),
                        new XAttribute("x2", m.X), new XAttribute("y2", m.Y), new XAttribute("strahl", g.Beam),
                        new XAttribute("schuesse", g.Fired), new XAttribute("treffer", g.Hits),
                        new XAttribute("abschuesse", g.Kills), new XAttribute("schaden", g.Damage)));
                }
                root.Add(node);
            }
            string temp = file + ".tmp";
            root.Save(temp);
            File.Move(temp, file, overwrite: true);
            dirty = SaveFailed = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or XmlException or ArgumentException)
        {
            if (!SaveFailed) { warn?.Invoke("Could not save lifetime statistics. " + ex.Message); }
            SaveFailed = true;
        }
    }
}
