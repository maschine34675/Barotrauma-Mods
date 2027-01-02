using Barotrauma;
using Barotrauma.Items.Components;
using Microsoft.Xna.Framework;
using Side = Barotrauma.OutpostModuleInfo.GapPosition;

namespace Modulwerft;

internal sealed record Port(PlacedModule Owner, Gap Door, Side Side)
{
    // The generator returns the direction into the room. Build outwards from the target.
    internal Vector2 Direction => -OutpostGenerator.GetGapDirection(Side);
}

internal sealed record Link(Port Source, Port Target);

internal static class Layout
{
    internal const int MinLength = 200, MaxLength = 2500, DirectLimit = 32;

    internal static bool Real(Gap? g) => g is {Removed:false, ConnectedDoor: { UseBetweenOutpostModules:true }} && g.ID != 0;

    // Sample the same points as Gap.FindHulls, but only in the owning room.
    // A previous hallway or a flush neighbor may still fill the other side.
    internal static Side Exterior(PlacedModule room, Gap gap, out float inset)
    {
        inset = 0;
        var r = gap.Rect;
        var a = gap.IsHorizontal ? new Vector2(r.X-1, r.Y-r.Height/2) : new Vector2(r.Center.X, r.Y+1);
        var b = gap.IsHorizontal ? new Vector2(r.Right+1, a.Y) : new Vector2(a.X, r.Y-r.Height-1);
        Hull? first = null, second = null;
        foreach (var e in room.Entities)
        {
            if (e is not Hull { Removed:false } h) continue;
            if (Submarine.RectContains(h.Rect, a, true)) first = h;
            if (Submarine.RectContains(h.Rect, b, true)) second = h;
        }
        if ((first == null) == (second == null)) return Side.None;
        var hull = (first ?? second)!.Rect;
        var p = gap.Position;
        if (gap.IsHorizontal)
        {
            inset = first != null ? hull.Right - p.X : p.X - hull.X;
            return first != null ? Side.Right : Side.Left;
        }
        inset = first != null ? p.Y - (hull.Y - hull.Height) : hull.Y - p.Y;
        return first != null ? Side.Bottom : Side.Top;
    }

    internal static bool IsDock(Gap g) => DockingPort.List.Any(d => d.Item.Submarine == g.Submarine &&
        Submarine.RectContains(d.Item.Rect, g.ConnectedDoor!.Item.Position));

    internal static bool HasWall(Gap g) => g.ConnectedDoor!.Item.linkedTo.Any(e => e is Structure { Removed:false });

    internal static string CheckTree(IReadOnlyCollection<PlacedModule> modules)
    {
        if (modules.Count < 2 || modules.Count(m => m.PreviousModule == null) != 1 ||
            modules.Select(m => m.Index).Distinct().Count() != modules.Count)
            return "Expected a single starting module.";
        var used = new HashSet<Gap>();
        foreach (var m in modules)
        {
            if (m.PreviousModule is not { } parent) continue;
            if (!modules.Contains(parent) || parent.Index != m.PreviousModuleIndex) return "The module chain is incomplete.";
            if (m.ThisGap != null && !used.Add(m.ThisGap)) return "Two links share a connection point.";
            if (m.PreviousGap != null && !used.Add(m.PreviousGap)) return "Two links share a connection point.";
            var seen = new HashSet<PlacedModule>();
            for (var p = m; p != null; p = p.PreviousModule)
                if (!seen.Add(p)) return "The module chain forms a loop.";
        }
        return "";
    }

    internal static IEnumerable<Port> Spare(PlacedModule m, HashSet<Gap> used)
    {
        var seen = new HashSet<Gap>();
        foreach (var info in m.AllGaps)
        {
            var g = info.Gap;
            if (g == null || !Real(g) || !seen.Add(g) || used.Contains(g)) continue;
            if (IsDock(g)) continue;
            var side = Workspace.OldSide(g);
            if (side == Side.None)
            {
                if (!g.IsDisabled && !HasWall(g)) continue;
                side = Exterior(m, g, out _);
            }
            if (side is Side.Left or Side.Right or Side.Top or Side.Bottom) yield return new Port(m,g,side);
        }
    }

    internal static Vector2 Pos(PlacedModule m) => m.PositionRelativeToSub + m.TemporaryMoveOffset;
    internal static Rectangle Box(PlacedModule m, Vector2 shift, bool hull = false)
    {
        var r = hull ? m.HullBounds : m.Bounds;
        if (r.Width <= 0 || r.Height <= 0) r = m.HullBounds;
        r.Location += (Pos(m) + shift).ToPoint();
        return r;
    }

    internal static bool Above(Rectangle a, Rectangle b)
        => a.Y+a.Height > b.Y+b.Height && a.Left+16 < b.Right && a.Right-16 > b.Left;

    internal static Rectangle Path(Vector2 a,Vector2 b)
    {
        const int half = 80;
        return new Rectangle((int)MathF.Min(a.X,b.X)-half,(int)MathF.Min(a.Y,b.Y)-half,
            (int)MathF.Abs(a.X-b.X)+2*half,(int)MathF.Abs(a.Y-b.Y)+2*half);
    }
}
