using Barotrauma;
using Barotrauma.Items.Components;
using System.Xml.Linq;
using Side = Barotrauma.OutpostModuleInfo.GapPosition;

namespace Modulwerft;

internal static class Connections
{
    // Both endpoints are occupied at a flush seam, but the generator keeps
    // only the child door. A corridor or shaft needs both doors.
    private static bool Direct(PlacedModule child, Gap input, PlacedModule parent, Gap output)
    {
        Layout.Exterior(child, input, out float a);
        Layout.Exterior(parent, output, out float b);
        var d = input.Position - output.Position;
        return Math.Abs(input.IsHorizontal ? d.X : d.Y) - a - b <= Layout.DirectLimit;
    }

    private static Dictionary<MapEntity,bool> DisabledStates(Submarine sub)
    {
        var modules = sub.OutpostModules;
        var states = new Dictionary<MapEntity,bool>();
        if (Layout.CheckTree(modules) != "") return states;
        var used = new HashSet<Gap>();
        var duplicates = new HashSet<Gap>();
        foreach (var m in modules)
        {
            if (m.PreviousModule is not { } parent) continue;
            if (m.ThisGap is not { } input || m.PreviousGap is not { } output ||
                !m.IsGapInThisModule(input) || !parent.IsGapInThisModule(output)) return states;
            used.Add(input);
            used.Add(output);
            if (Layout.Real(input) && Layout.Real(output) && Direct(m, input, parent, output))
                duplicates.Add(output);
        }

        var parts = new Dictionary<MapEntity, HashSet<Gap>>();
        foreach (var m in modules)
        foreach (var info in m.AllGaps)
        {
            var g = info.Gap;
            if (g == null || !Layout.Real(g) || g.Submarine != sub || Layout.IsDock(g)) continue;
            // Some interior doors are also marked UseBetweenOutpostModules.
            // Only recover a free one if it has a wall and faces out of its module.
            if (!used.Contains(g) && (!Layout.HasWall(g) || Layout.Exterior(m, g, out _) == Side.None)) continue;
            var door = g.ConnectedDoor!.Item;
            if (door.Removed || door.Submarine != sub) continue;
            states[door] = states[g] = !used.Contains(g) || duplicates.Contains(g);
            foreach (var e in door.linkedTo)
            {
                if (e.Removed || e.Submarine != sub || e is not (Structure or Item)) continue;
                if (e is Item item && (item.GetComponent<PowerTransfer>() != null || item.GetComponent<Door>() != null))
                    continue;
                if (!parts.TryGetValue(e, out var links)) parts.Add(e, links = new());
                links.Add(g);
            }
        }

        // RemoveIfLinkedOutpostDoorInUse is a prefab rule. Apply both outcomes
        // and resolve shared pieces once, independently of module iteration order.
        foreach (var (part, links) in parts)
        {
            bool inUse = links.Overlaps(used);
            bool remove = part.RemoveIfLinkedOutpostDoorInUse;
            if (part is Item { IsLadder:true } && links.Count > 1)
                states[part] = !remove && !inUse;
            else
                states[part] = remove == inUse || (part is Structure && links.IsSubsetOf(duplicates));
        }

        // WayPointList omits disabled points, including the ones that need
        // to come back when a direct join becomes a shaft.
        foreach (var point in modules.SelectMany(m => m.Entities).OfType<WayPoint>())
        {
            if (point.Removed) continue;
            if (point.ConnectedGap is { } gap && states.TryGetValue(gap, out bool closed))
                states[point] = closed;
            else if (point.Ladders is { } ladder && states.TryGetValue(ladder.Item, out bool hidden))
                states[point] = hidden;
        }

        // Item.SetDisabled also switches its wires. A door already restored
        // from XML won't call it again. Keep a wire off if either end is off.
        var wires = new HashSet<Wire>();
        foreach (var item in states.Keys.OfType<Item>())
        {
            if (item.Connections == null) continue;
            foreach (var connection in item.Connections)
                foreach (var wire in connection.Wires)
                    if (wire != null && !wire.Item.Removed && wire.Item.Submarine == sub) wires.Add(wire);
        }
        foreach (var wire in wires)
            states[wire.Item] = wire.Connections.Any(c => c != null &&
                states.GetValueOrDefault(c.Item, c.Item.IsDisabled));
        return states;
    }

    // At a direct join the generator links the child waypoint straight to
    // neighbors in the parent. There is no hallway entity to remove that link.
    private static Dictionary<ushort,HashSet<ushort>> OldPaths()
    {
        var cuts = new Dictionary<ushort,HashSet<ushort>>();
        void Cut(ushort from, ushort to)
        {
            if (!cuts.TryGetValue(from, out var targets)) cuts.Add(from, targets = new());
            targets.Add(to);
        }
        foreach (var (child, before) in Workspace.ChangedPassages())
        {
            foreach (var point in child.Entities.OfType<WayPoint>())
            {
                if (point.Removed || point.ConnectedGap != before.Input) continue;
                foreach (var neighbor in point.linkedTo.OfType<WayPoint>())
                {
                    if (neighbor.Removed || !before.Parent!.Entities.Contains(neighbor)) continue;
                    Cut(point.ID, neighbor.ID);
                    Cut(neighbor.ID, point.ID);
                }
            }
        }
        return cuts;
    }

    // Update only the DLC's in-memory save. Never toggle live physics on Apply.
    internal static void Save(Submarine sub, XElement outpost)
    {
        var states = DisabledStates(sub);
        if (states.Count == 0) return;
        var cuts = OldPaths();
        var changed = states.Where(pair => pair.Key.IsDisabled != pair.Value)
            .ToDictionary(pair => pair.Key.ID, pair => pair.Value);
        if (changed.Count == 0 && cuts.Count == 0) return;
        foreach (var element in outpost.Elements())
        {
            if (!ushort.TryParse((string?)element.Attribute("ID"), out var id)) continue;
            if (element.Name == "WayPoint" && cuts.TryGetValue(id, out var remove))
            {
                // WayPoint.Load stops at the first missing linkedto index.
                int next = 0;
                for (int i = 0; element.Attribute($"linkedto{i}") is { } link; i++)
                {
                    string value = link.Value;
                    link.Remove();
                    if (!ushort.TryParse(value, out var other) || !remove.Contains(other))
                        element.SetAttributeValue($"linkedto{next++}", value);
                }
            }
            if (!changed.TryGetValue(id, out bool disabled)) continue;
            element.SetAttributeValue("IsDisabled", disabled);
            if (element.Name == "WayPoint" && Enum.TryParse<SpawnType>((string?)element.Attribute("spawn"), out var spawn))
                element.SetAttributeValue("spawn", disabled ? spawn | SpawnType.Disabled : spawn & ~SpawnType.Disabled);
        }
    }

    // Reconcile after hallway generation as well. The DLC can re-enable
    // overlapping walls, or enable just a Door component on a disabled Item.
    internal static void Restore(Submarine sub)
    {
        foreach (var (entity, disabled) in DisabledStates(sub))
            if (entity.IsDisabled != disabled) entity.SetDisabled(disabled);
    }
}
