using Barotrauma;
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
    internal const int MinLength = 200, MaxLength = 2500;

    internal static bool Real(Gap? g) => g is {Removed:false, ConnectedDoor: { UseBetweenOutpostModules:true }} && g.ID != 0;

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
            if (!g.IsDisabled && !Workspace.Released(g)) continue;
            var side = Workspace.OldSide(g);
            if (side == Side.None) side = OutpostGenerator.GetGapPosition(g);
            if (side == Side.None && g.IsDisabled && !g.IsRoomToRoom)
            {
                // A disabled exterior door may have no live hull link.
                // Resolve its side from the adjacent room in the same module.
                var p = g.Position;
                var rooms = m.Entities.OfType<Hull>().Where(h => !h.Removed &&
                    Math.Abs(h.Position.X-p.X) <= h.Rect.Width/2f + g.Rect.Width/2f + 6 &&
                    Math.Abs(h.Position.Y-p.Y) <= h.Rect.Height/2f + g.Rect.Height/2f + 6).ToArray();
                if (rooms.Length == 1) side = g.IsHorizontal
                    ? (p.X < rooms[0].Position.X ? Side.Left : Side.Right)
                    : (p.Y < rooms[0].Position.Y ? Side.Bottom : Side.Top);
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
