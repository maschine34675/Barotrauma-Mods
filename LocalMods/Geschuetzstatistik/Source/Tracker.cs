using System.Globalization;
using System.Runtime.CompilerServices;
using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;

namespace Geschuetzstatistik;

internal class Counters(bool beam)
{
    internal static readonly NumberFormatInfo Numbers = NumberFormatInfo.InvariantInfo;
    internal readonly bool Beam = beam;
    internal long Fired, Hits, Kills;
    internal double Damage;
    internal double Accuracy => Fired == 0 ? 0 : (double)Hits / Fired;
    internal double Units => Beam ? Fired / 60d : Fired;
    internal double Average => Fired == 0 ? 0 : Damage / Units;
    internal string Count(long value) => Beam ? (value / 60d).ToString("0.00", Numbers) + " s" : value.ToString("N0", Numbers);
    internal string Ratio => Fired == 0 ? "–" : (Accuracy * 100).ToString("0.#", Numbers) + "%";
    internal string DamageText => Damage.ToString("N1", Numbers);
    internal string AverageText => Fired == 0 ? "–" : Average.ToString("N1", Numbers);
}

// Entity IDs are remapped between levels. Use local half-pixel coordinates,
// normalized for a mirrored sub, plus the weapon installed at that location.
internal readonly record struct Mount(string Type, int X, int Y)
{
    internal static Mount From(Item item)
    {
        var local = item.Position - item.Submarine.HiddenSubPosition;
        if (item.Submarine.FlippedX) { local.X = -local.X; }
        return new(item.Prefab.Identifier.Value, (int)MathF.Round(local.X * 2), (int)MathF.Round(local.Y * 2));
    }

    internal static string Describe(Vector2 p) =>
        (p.Y >= 0 ? "Top" : "Bottom") + (p.X < -300 ? " left" : p.X > 300 ? " right" : "");
}

internal sealed class Gun(Item weapon) : Counters(weapon.Prefab.Identifier == "cuttinglaserturret")
{
    internal readonly Item Weapon = weapon;
    internal string Name => Weapon.Name;
    internal Vector2 Offset => Weapon.Position - Weapon.Submarine.HiddenSubPosition;
    internal string Position => Mount.Describe(Offset);
    internal Counters? Total;
}

internal readonly record struct StatRow(string Name, string Position, Counters Values, ushort? Id);

internal sealed class Shot(Gun gun)
{
    internal readonly Gun Gun = gun;
    private bool hit;
    internal void Hit()
    {
        if (hit) { return; }
        hit = true;
        Gun.Hits++;
        if (Gun.Total is { } total) { total.Hits++; History.Changed(); }
    }

    internal void Record(float lost, bool killed)
    {
        if (!float.IsFinite(lost) || (lost <= 0 && !killed)) { return; }
        Hit();
        Gun.Damage += Math.Max(0, lost);
        if (killed) { Gun.Kills++; }
        if (Gun.Total is { } total)
        {
            total.Damage += Math.Max(0, lost);
            if (killed) { total.Kills++; }
            History.Changed();
        }
    }
}

internal static class Tracker
{
    private static readonly Identifier TurretTag = new("turret");
    private static readonly Dictionary<Item, Gun> Guns = new();
    // Shells can detonate after launch. Do not retain spent projectiles.
    private static readonly ConditionalWeakTable<Item, Shot> Shots = new();
    [ThreadStatic] internal static Shot? Current;

    internal static void Clear()
    {
        Current = null;
        Guns.Clear();
        Shots.Clear();
    }

    // In-flight shots keep the old round counters, so late impacts still count
    // towards the lifetime record but cannot affect the new comparison.
    internal static void ResetComparison() => Guns.Clear();

    internal static bool IsGun(Item item) =>
        !item.Removed && item.Submarine != null && item.Submarine == Submarine.MainSub &&
        item.HasTag(TurretTag) && item.GetComponent<Turret>() != null;

    private static Gun Get(Item item)
    {
        if (!Guns.TryGetValue(item, out var gun)) { Guns.Add(item, gun = new Gun(item)); }
        return gun;
    }

    internal static List<Gun> Snapshot() =>
        Item.ItemList.Where(IsGun).Select(Get).OrderByDescending(g => g.Offset.Y >= 0)
            .ThenBy(g => g.Offset.X).ThenBy(g => g.Weapon.ID).ToList();

    internal static List<StatRow> Report(bool overall)
    {
        var guns = Snapshot();
        var rows = new List<StatRow>();
        var records = overall ? History.ForCurrentBoat() : null;
        var used = new HashSet<Mount>();
        foreach (var gun in guns)
        {
            string position = gun.Position;
            if (guns.Count(g => g.Name == gun.Name && g.Position == position) > 1)
            { position += $" #{gun.Weapon.ID}"; }
            Counters values = gun;
            if (overall)
            {
                var mount = Mount.From(gun.Weapon);
                if (!used.Add(mount)) { continue; }
                values = records?.Guns.GetValueOrDefault(mount) ?? new Counters(gun.Beam);
            }
            rows.Add(new(gun.Name, position, values, gun.Weapon.ID));
        }
        if (records != null)
        {
            foreach (var (mount, old) in records.Guns)
            {
                if (used.Contains(mount)) { continue; }
                var p = new Vector2(mount.X / 2f, mount.Y / 2f);
                if (Submarine.MainSub.FlippedX) { p.X = -p.X; }
                rows.Add(new(old.Name + " (previous)", Mount.Describe(p), old, null));
            }
        }
        return rows;
    }

    internal static Shot? Launch(Item weapon, Item? projectile)
    {
        if (!GameMain.IsSingleplayer || !IsGun(weapon)) { return null; }
        var gun = Get(weapon);
        // A canister has several directly launched pellet items but consumes one shell.
        Item? shell = projectile?.Container;
        bool canister = shell?.Prefab.Identifier == "railguncanistershell";
        if (canister && Shots.TryGetValue(shell!, out var group) && group.Gun == gun)
        {
            Shots.AddOrUpdate(projectile!, group);
            return group;
        }
        gun.Fired++;
        gun.Total ??= History.ForShot(gun);
        if (gun.Total is { } total) { total.Fired++; History.Changed(); }
        var shot = new Shot(gun);
        if (projectile != null) { Shots.AddOrUpdate(projectile, shot); }
        if (canister) { Shots.AddOrUpdate(shell!, shot); }
        return shot;
    }

    internal static Shot? Resolve(Item? source)
    {
        if (source == null) { return null; }
        if (Shots.TryGetValue(source, out var shot)) { return shot; }
        if (Current?.Gun.Weapon == source) { return Current; }
        // A railgun shell can carry a separate explosive payload.
        for (int i = 0; i < 4 && source.Container is { } parent; ++i)
        {
            if (Shots.TryGetValue(parent, out shot)) { return shot; }
            source = parent;
        }
        return null;
    }

    internal static void Link(Item? parent, Item? child)
    {
        if (parent != null && child != null && Shots.TryGetValue(parent, out var shot)) { Shots.AddOrUpdate(child, shot); }
    }

    internal static bool IsTarget(Character? target) =>
        target is { Removed: false, IsDead: false, IsPet: false, IsHostileToPlayerTeam: true };
}
