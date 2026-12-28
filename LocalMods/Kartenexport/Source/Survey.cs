using Barotrauma;
using Microsoft.Xna.Framework;
using Voronoi2;

namespace Kartenexport;

internal enum Mark { Start, Destination, Submarine, Cave, Wreck, Ruin, Beacon, Outpost }
internal sealed record Rock(Vector2[] Polygon, (Vector2 From, Vector2 To)[] Edges, bool Ice);
internal sealed record Marker(Mark Kind, Vector2 Position);

internal sealed class Survey
{
    public required string Seed { get; init; }
    public required Vector2 Lower { get; init; }
    public required Vector2 Upper { get; init; }
    public List<Rock> Rocks { get; } = new();
    public List<Marker> Markers { get; } = new();

    public (Vector2 Min, Vector2 Max) Bounds()
    {
        Vector2 min = Lower, max = Upper;
        void Include(Vector2 point) { min = Vector2.Min(min, point); max = Vector2.Max(max, point); }
        foreach (var marker in Markers) Include(marker.Position);
        foreach (var rock in Rocks)
        {
            foreach (var point in rock.Polygon) Include(point);
            foreach (var edge in rock.Edges) { Include(edge.From); Include(edge.To); }
        }
        return (min, max);
    }

    public static Survey Capture(Level level)
    {
        var map = new Survey
        {
            Seed = level.Seed,
            Lower = new Vector2(0, Math.Min(0, level.BottomPos)),
            Upper = new Vector2(level.Size.X, level.Size.Y)
        };
        var seen = new HashSet<VoronoiCell>();
        // Classify extra walls first in case they are also returned by the spatial grid.
        foreach (var wall in level.ExtraWalls.Concat(level.UnsyncedExtraWalls))
        {
            if (wall is DestructibleLevelWall { Destroyed: true })
            {
                foreach (var cell in wall.Cells) seen.Add(cell);
                continue;
            }
            foreach (var cell in wall.Cells) Add(cell, wall is DestructibleLevelWall);
        }
        foreach (var cell in level.GetAllCells()) Add(cell, false);
        foreach (var island in level.AbyssIslands)
            foreach (var cell in island.Cells) Add(cell, false);

        map.Markers.Add(new Marker(Mark.Start, level.StartPosition));
        map.Markers.Add(new Marker(Mark.Destination, level.EndPosition));
        foreach (var cave in level.Caves)
            map.Markers.Add(new Marker(Mark.Cave, cave.StartPos.ToVector2()));
        foreach (var wreck in level.Wrecks) MarkSub(Mark.Wreck, wreck);
        foreach (var ruin in level.Ruins) MarkSub(Mark.Ruin, ruin.Submarine);
        MarkSub(Mark.Beacon, level.BeaconStation);
        MarkSub(Mark.Outpost, level.StartOutpost);
        MarkSub(Mark.Outpost, level.EndOutpost);
        var current = Character.Controlled?.Submarine;
        MarkSub(Mark.Submarine, current?.Info.Type == SubmarineType.Player ? current : Submarine.MainSub);
        return map;

        void MarkSub(Mark kind, Submarine? sub)
        {
            if (sub != null && !sub.Removed) map.Markers.Add(new Marker(kind, sub.WorldPosition));
        }

        void Add(VoronoiCell cell, bool ice)
        {
            if (!seen.Add(cell) || cell.CellType != CellType.Solid || cell.Edges.Count == 0) return;
            var edges = cell.Edges.Where(e => e.IsSolid)
                .Select(e => (e.Point1 + cell.Translation, e.Point2 + cell.Translation)).ToArray();
            var vertices = cell.BodyVertices is { Count: >= 3 } ? cell.BodyVertices :
                cell.Edges.SelectMany(e => new[] { e.Point1, e.Point2 }).Distinct().ToList();
            if (vertices.Count < 3 && edges.Length == 0) return;
            var center = vertices.Aggregate(Vector2.Zero, (sum, p) => sum + p) / Math.Max(1, vertices.Count);
            var polygon = vertices.OrderBy(p => MathF.Atan2(p.Y - center.Y, p.X - center.X))
                .Select(p => p + cell.Translation).ToArray();
            map.Rocks.Add(new Rock(polygon, edges, ice));
        }
    }
}
