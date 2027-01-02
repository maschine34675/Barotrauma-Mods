using Barotrauma;
using System.Reflection;
using Microsoft.Xna.Framework;
using Side = Barotrauma.OutpostModuleInfo.GapPosition;

namespace Modulwerft;

internal sealed record State(PlacedModule? Parent, int ParentIndex, Gap? Input, Gap? Output,
    Side Direction, Side Used, Vector2 Shift, Vector2 OriginalPosition)
{
    internal static State Read(PlacedModule m) => new(m.PreviousModule, m.PreviousModuleIndex, m.ThisGap, m.PreviousGap,
        m.ThisGapPosition, m.UsedGapPositions, m.TemporaryMoveOffset, m.PositionRelativeToSub);
    private static readonly PropertyInfo ParentProperty = typeof(PlacedModule).GetProperty("PreviousModule")!;
    private static readonly PropertyInfo IndexProperty = typeof(PlacedModule).GetProperty("PreviousModuleIndex")!;
    internal static void Attach(PlacedModule m, PlacedModule? parent, int parentIndex)
    {
        ParentProperty.SetValue(m,parent);
        IndexProperty.SetValue(m,parentIndex);
    }
    internal void Write(PlacedModule m)
    {
        Attach(m,Parent,ParentIndex);
        m.ThisGap = Input;
        m.PreviousGap = Output;
        m.ThisGapPosition = Direction;
        m.UsedGapPositions = Used;
        m.TemporaryMoveOffset = Shift;
    }
}

internal sealed class Snapshot(IEnumerable<PlacedModule> modules)
{
    internal readonly Dictionary<PlacedModule, State> Values = modules.ToDictionary(m => m, State.Read);
    internal bool Matches(List<PlacedModule> current) => current.Count == Values.Count &&
        current.All(m => Values.TryGetValue(m, out var saved) && State.Read(m) == saved);
    internal void Restore()
    {
        foreach (var (m,s) in Values) if (s != State.Read(m)) s.Write(m);
    }
}

internal static class Workspace
{
    internal static Submarine? Outpost { get; private set; }
    internal static object? Data { get; private set; }
    private static readonly Stack<(Snapshot Before, Snapshot After)> history = new();
    private static Snapshot? original;
    internal static bool Pending => history.Count != 0;

    internal static void Reset()
    {
        Controls.Reset();
        Outpost = null; Data = null; history.Clear(); original = null;
    }
    internal static void Enter(Submarine station, object data)
    {
        if (Outpost == station && ReferenceEquals(Data,data)) return;
        Reset();
        Outpost = station;
        Data = data;
    }
    internal static bool Rewired(PlacedModule m)
        => original != null && original.Values.TryGetValue(m,out var s) &&
            (s.Parent != m.PreviousModule || s.Input != m.ThisGap || s.Output != m.PreviousGap);

    internal static Side OldSide(Gap gap)
    {
        if (original != null)
            foreach (var s in original.Values.Values)
            {
                if (s.Input == gap) return s.Direction;
                if (s.Output == gap) return OutpostGenerator.GetOpposingGapPosition(s.Direction);
            }
        return Side.None;
    }
    internal static bool Occupied(Gap gap) => Outpost != null &&
        Outpost.OutpostModules.Any(m => m.ThisGap == gap || m.PreviousGap == gap);

    // Called after the DLC has applied and cleared the temporary offsets.
    internal static IEnumerable<(PlacedModule Child, State Before)> ChangedPassages()
    {
        if (original == null) yield break;
        foreach (var (child, before) in original.Values)
        {
            if (before.Parent is not { } parent) continue;
            if (Rewired(child) || child.PositionRelativeToSub - before.OriginalPosition !=
                                  parent.PositionRelativeToSub - original.Values[parent].OriginalPosition)
                yield return (child, before);
        }
    }

    internal static string Undo()
    {
        if (Outpost == null || history.Count == 0) return "No pending layout change.";
        var (before,after) = history.Peek();
        if (!after.Matches(Outpost.OutpostModules)) return "The layout has changed since you applied the draft.";
        try { before.Restore(); }
        catch { after.Restore(); throw; }
        history.Pop();
        if (!Pending) original = null;
        return "";
    }

    internal static string ApplyPuzzle(Puzzle plan)
    {
        if(Outpost==null || Data==null || Outpost.Removed || !GameMain.IsSingleplayer || !Bridge.Owned(Data))
            return "Open an outpost you own in single-player.";
        if(Bridge.Busy(Data)) return "Finish pending construction and removal orders first.";
        var modules=Outpost.OutpostModules;
        string error=plan.ValidateForApply(modules,out var order);
        if(error!="") return error;
        bool accepted=false;
        try
        {
            foreach(var link in order)
            {
                var m=link.Source.Owner;
                State.Attach(m,link.Target.Owner,link.Target.Owner.Index);
                m.ThisGap=link.Source.Door; m.PreviousGap=link.Target.Door;
                m.ThisGapPosition=link.Source.Side;
                if(m.PreviousGapId!=link.Target.Door.ID || m.ThisGapId!=link.Source.Door.ID)
                    return "Invalid connection data.";
            }
            foreach(var m in modules)
            {
                m.TemporaryMoveOffset += plan.Shift(m);
                m.UsedGapPositions = Side.None;
            }
            foreach(var p in plan.Occupied) p.Owner.UsedGapPositions |= p.Side;
            error=Layout.CheckTree(modules);
            if(error!="") return error;
            foreach(var m in modules)
            {
                var others=modules.Where(n=>plan.Shift(n)!=plan.Shift(m)).ToArray();
                if(OutpostGenerator.FindOverlap(new[]{m},others,out _,out _,true,true))
                    return $"Module {m.Index} overlaps another room.";
                if(Bridge.Restricted(m,others)) return "Keep the space above the module clear.";
                if(plan.Shift(m).Y<0 && OutpostGenerator.ModuleBelowInitialModule(m,plan.Root,true))
                    return "A room extends below the docking airlock.";
            }
            history.Push((plan.Start,new Snapshot(modules)));
            original ??= plan.Start;
            accepted=true;
            return "";
        }
        finally
        {
            if(!accepted) plan.Start.Restore();
        }
    }
}
