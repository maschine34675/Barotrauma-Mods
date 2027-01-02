using Barotrauma;
using Microsoft.Xna.Framework;
using Side = Barotrauma.OutpostModuleInfo.GapPosition;

namespace Modulwerft;

// Edges have no parent/child direction until Apply. The draft may be a forest.
// All coordinates are offsets from the plan as it was when this view opened.
internal sealed class Puzzle
{
    internal readonly Snapshot Start;
    internal readonly PlacedModule[] Rooms;
    internal readonly PlacedModule Root;
    internal readonly Port[] Ports;
    internal readonly HashSet<PlacedModule> Conflict = new();
    internal readonly HashSet<Port> Occupied = new();
    internal readonly HashSet<Port> OriginalPorts = new();
    internal readonly HashSet<PlacedModule> Connected = new();
    internal readonly HashSet<PlacedModule> Moving = new();
    private readonly Dictionary<PlacedModule,bool> restricted;
    private readonly Dictionary<PlacedModule,Vector2> shifts;
    private readonly Dictionary<Port,Vector2> origin;
    private readonly Dictionary<Port,float> insets;
    private readonly List<Link> edges = new();
    private readonly HashSet<Link> initial = new();
    private sealed record Step(Vector2[] Offsets, Link[] Edges);
    private readonly Stack<Step> history = new();
    private Step? held;
    internal Link? Snap { get; private set; }
    internal IEnumerable<Link> Links => edges;
    internal bool Dragging => held != null;
    internal bool CanUndo => history.Count != 0;
    internal int Loose => Rooms.Length - Connected.Count;
    internal int Changes => history.Count;
    internal string Problem { get; private set; } = "";
    internal bool Changed => edges.Count != initial.Count || shifts.Values.Any(v => v!=Vector2.Zero)
        || edges.Any(e => !Old(e));
    internal bool Ready => !Dragging && Changed && Loose == 0 && Problem == "";
    internal Vector2 Shift(PlacedModule room) => shifts[room];
    // The map uses submarine-relative coordinates. A live Gap.Position includes
    // HiddenSubPosition, which is absent from both module boxes and GapInfo.Rect.
    // Normalize once on opening the plan. Drawing, picking, snapping and checking
    // the passageways then all read the same point throughout the draft.
    private static Vector2 PortOrigin(Port p)
    {
        var room=p.Owner;
        var gap=p.Door;
        var hidden=gap.Submarine?.HiddenSubPosition.ToPoint().ToVector2() ?? Vector2.Zero;
        var live=gap.Position-hidden;
        var entry=room.AllGaps.FirstOrDefault(x=>x.Gap==gap && x.Rect.Width>0 && x.Rect.Height>0);
        if(entry!=null)
        {
            var r=entry.Rect;
            var local=new Vector2(r.X+r.Width*.5f,r.Y-r.Height*.5f);
            var expected=room.PositionRelativeToSub+local;
            // Keep the actual half-pixel centres for alignment. The local
            // rectangle is also usable when the live gap hasn't been assigned
            // a submarine or the level was recentered during the load.
            var bounds=room.Bounds;
            bounds.Inflate(Math.Max(48,r.Width),Math.Max(48,r.Height));
            if(Vector2.DistanceSquared(expected,live)>4 && bounds.Contains(local.ToPoint()))
                live=expected;
        }
        return live+room.TemporaryMoveOffset;
    }
    internal Vector2 At(Port p) => origin[p] + shifts[p.Owner];
    internal Rectangle Box(PlacedModule room,bool hull=false) => Layout.Box(room,shifts[room],hull);
    internal bool Old(Link e) => initial.Contains(e) || initial.Contains(new Link(e.Target,e.Source));
    internal bool Unchanged(Link e) => Old(e) && Shift(e.Source.Owner)==Shift(e.Target.Owner);
    internal bool IsFree(Port p) => !Occupied.Contains(p);

    internal Puzzle(List<PlacedModule> modules)
    {
        string issue=Layout.CheckTree(modules);
        if (issue!="") throw new InvalidOperationException(issue);
        Rooms=modules.ToArray();
        Root=Rooms.Single(m=>m.PreviousModule==null);
        Start=new Snapshot(Rooms);
        shifts=Rooms.ToDictionary(m=>m,_=>Vector2.Zero);
        restricted=Rooms.ToDictionary(m=>m,Bridge.NoBuildingAbove);
        var used=new HashSet<Gap>();
        var doors=new List<Port>();
        foreach(var m in Rooms)
        {
            if (m.PreviousModule is not { } parent) continue;
            if (!Layout.Real(m.ThisGap) || !Layout.Real(m.PreviousGap) || m.ThisGapPosition==Side.None)
                throw new InvalidOperationException($"Module {m.Index} has no detachable door or hatch.");
            var a=new Port(m,m.ThisGap!,m.ThisGapPosition);
            var b=new Port(parent,m.PreviousGap!,OutpostGenerator.GetOpposingGapPosition(a.Side));
            used.Add(a.Door); used.Add(b.Door);
            doors.Add(a); doors.Add(b);
            OriginalPorts.Add(a); OriginalPorts.Add(b);
            edges.Add(new(a,b));
        }
        foreach(var m in Rooms)
            foreach(var p in Layout.Spare(m,used))
            { used.Add(p.Door); doors.Add(p); }
        Ports=doors.ToArray();
        origin=Ports.ToDictionary(p=>p,PortOrigin);
        insets=Ports.ToDictionary(p=>p,p=>{
            Layout.Exterior(p.Owner,p.Door,out float inset);
            return inset;
        });
        initial.UnionWith(edges);
        Evaluate();
    }
    private Step Capture()=>new(Rooms.Select(Shift).ToArray(),edges.ToArray());
    private void Restore(Step s)
    {
        for(int i=0;i<Rooms.Length;i++) shifts[Rooms[i]]=s.Offsets[i];
        edges.Clear(); edges.AddRange(s.Edges);
        held=null; Moving.Clear(); Snap=null;
        Evaluate();
    }
    internal void Undo()
    {
        if (held!=null) Restore(held);
        else if(history.TryPop(out var s)) Restore(s);
    }
    internal void CancelDrag()
    {
        if(held!=null) Restore(held);
    }
    internal void SeparateAll()
    {
        if(Dragging || edges.Count==0) return;
        history.Push(Capture());
        edges.Clear(); Evaluate();
    }
    private void Flood(PlacedModule from,HashSet<PlacedModule> group)
    {
        group.Clear(); group.Add(from);
        var queue=new Queue<PlacedModule>(); queue.Enqueue(from);
        while(queue.TryDequeue(out var room))
        {
            foreach(var l in edges)
            {
                var other=l.Source.Owner==room ? l.Target.Owner : l.Target.Owner==room ? l.Source.Owner : null;
                if(other!=null && group.Add(other)) queue.Enqueue(other);
            }
        }
    }
    internal HashSet<Port> Partners(Port chosen)
    {
        var group=new HashSet<PlacedModule>();
        Flood(chosen.Owner,group);
        return Ports.Where(p=>IsFree(p) && !group.Contains(p.Owner) && Fits(chosen,p)).ToHashSet();
    }
    internal bool Begin(PlacedModule m,bool group)
    {
        if(Dragging || m==Root || !shifts.ContainsKey(m)) return false;
        Moving.Clear();
        if(group)
        {
            Flood(m,Moving);
            if(Moving.Contains(Root)){ Moving.Clear(); return false; }
        }
        else Moving.Add(m);
        held=Capture();
        if(!group) edges.RemoveAll(e=>e.Source.Owner==m || e.Target.Owner==m);
        Evaluate();
        return true;
    }
    internal static bool Fits(Port a,Port b) => a.Owner!=b.Owner && a.Door!=b.Door &&
        a.Door.IsHorizontal==b.Door.IsHorizontal &&
        a.Side==OutpostGenerator.GetOpposingGapPosition(b.Side);
    private static Vector2 Units(Vector2 v)=>new(MathF.Round(v.X),MathF.Round(v.Y));
    private Vector2 Align(Port moving,Port target,bool manual)
    {
        var difference=At(moving)-At(target);
        float projected=Vector2.Dot(difference,target.Direction);
        // The generator measures clearance between hull edges, not door centers.
        // Vertical shafts need over 200 units of clear space for a path node.
        float inset=insets[moving]+insets[target];
        float minimum=moving.Door.IsHorizontal ? Layout.MinLength :
            Math.Max(Layout.MinLength, (MathF.Floor((200+inset)/10)+1)*10);
        float length=Math.Clamp(MathF.Round(projected/10)*10,minimum,Layout.MaxLength);
        if(projected>=-Layout.DirectLimit && projected-inset<=Layout.DirectLimit) length=0;
        else if(manual && (projected<0 || projected>Layout.MaxLength)) length=400;
        return Units(target.Direction*length-difference);
    }
    internal void Drag(Vector2 delta,float tolerance)
    {
        if(held==null) return;
        if(Snap!=null) edges.Remove(Snap);
        Snap=null;
        for(int i=0;i<Rooms.Length;i++)
            if(Moving.Contains(Rooms[i])) shifts[Rooms[i]]=held.Offsets[i]+Units(delta);
        IndexPorts();
        if(tolerance>0)
        {
            float best=float.MaxValue; Vector2 correction=Vector2.Zero;
            foreach(var a in Ports)
            {
                if(!Moving.Contains(a.Owner) || !IsFree(a)) continue;
                foreach(var b in Ports)
                {
                    if(Moving.Contains(b.Owner) || !IsFree(b) || !Fits(a,b)) continue;
                    var adjust=Align(a,b,false);
                    float distance=adjust.Length();
                    if(distance>tolerance) continue;
                    float score=distance+Vector2.Distance(At(a),At(b))*.025f;
                    if(score>=best) continue;
                    best=score; correction=adjust; Snap=new(a,b);
                }
            }
            if(Snap!=null)
            {
                foreach(var m in Moving) shifts[m]+=correction;
                edges.Add(Snap);
            }
        }
        Evaluate();
    }
    internal void Drop()
    {
        if(held==null) return;
        history.Push(held);
        held=null; Moving.Clear(); Snap=null;
        Evaluate();
    }
    // Click a pair of free hatches to join whole groups. The anchored group
    // always stays fixed, regardless of which hatch was selected first.
    internal string Join(Port first,Port second)
    {
        if(Dragging || !Ports.Contains(first) || !Ports.Contains(second) || !IsFree(first) || !IsFree(second))
            return "This connection point is already in use.";
        if(!Fits(first,second)) return "Select two doors or two hatches facing each other.";
        var moving=second; var target=first;
        if(Connected.Contains(second.Owner)) (moving,target)=(first,second);
        var group=new HashSet<PlacedModule>();
        Flood(moving.Owner,group);
        if(group.Contains(target.Owner) || group.Contains(Root)) return "These rooms are already connected.";
        history.Push(Capture());
        var correction=Align(moving,target,true);
        foreach(var m in group) shifts[m]+=correction;
        edges.Add(new(moving,target)); Evaluate();
        return "";
    }

    private void IndexPorts()
    {
        Occupied.Clear();
        foreach(var e in edges){ Occupied.Add(e.Source); Occupied.Add(e.Target); }
    }
    // Mirror the game's clearance between hulls and surrounding wall sprites.
    private bool Overlap(PlacedModule a,PlacedModule b)
    {
        var ra=Box(a); var rb=Box(b);
        if(!ra.Intersects(rb)) return false;
        if(edges.Any(e=>(e.Source.Owner==a && e.Target.Owner==b) || (e.Source.Owner==b && e.Target.Owner==a)))
        { ra.Inflate(-16,-16); rb.Inflate(-16,-16); }
        var ha=Box(a,true); var hb=Box(b,true);
        ha.Inflate(-32,-32); hb.Inflate(-32,-32);
        return ha.Intersects(hb) || ha.Intersects(rb) || hb.Intersects(ra);
    }

    // Path pads both ends. At a corner the door and hatch padding can meet
    // inside their room, where the generator builds no passage. Use a single
    // hull, since the module's bounding box can also contain empty space.
    private bool InsideSharedHull(Link first,Link second,Rectangle overlap)
    {
        if(first.Source.Door.IsHorizontal==second.Source.Door.IsHorizontal) return false;
        bool Shared(Port p) => p.Owner==second.Source.Owner || p.Owner==second.Target.Owner;
        var port=Shared(first.Source) ? first.Source : Shared(first.Target) ? first.Target : null;
        if(port==null) return false;

        // Translate the draft overlap back to live coordinates via the shared port.
        overlap.Location+=(port.Door.Position-At(port)).ToPoint();
        foreach(var entity in port.Owner.Entities)
        {
            if(entity is not Hull { Removed:false } hull) continue;
            var r=hull.Rect;
            r.Y-=r.Height;
            if(r.Contains(overlap)) return true;
        }
        return false;
    }

    private void Evaluate()
    {
        IndexPorts(); Flood(Root,Connected);
        Conflict.Clear(); Problem="";
        void Mark(PlacedModule a,PlacedModule b,string why)
        {
            Conflict.Add(a); Conflict.Add(b);
            if(Problem=="") Problem=why;
        }
        var bottom=Box(Root).Y;
        for(int i=0;i<Rooms.Length;i++)
        {
            var a=Rooms[i]; var ra=Box(a);
            if(Shift(a).Y<0 && ra.Y<bottom) Mark(a,a,"A room extends below the docking airlock.");
            for(int j=0;j<i;j++)
            {
                var b=Rooms[j];
                // Preserve flush seams on modules that were already side by side.
                if(Shift(a)==Shift(b)) continue;
                if(Overlap(a,b)) Mark(a,b,"Modules overlap.");
                if((restricted[b] && Layout.Above(Box(a,true),Box(b,true))) ||
                   (restricted[a] && Layout.Above(Box(b,true),Box(a,true))))
                    Mark(a,b,"Keep the space above this module clear.");
            }
        }
        for(int i=0;i<edges.Count;i++)
        {
            var l=edges[i]; var a=l.Source.Owner; var b=l.Target.Owner;
            var diff=At(l.Source)-At(l.Target);
            float length=Vector2.Dot(diff,l.Target.Direction);
            if(!Fits(l.Source,l.Target) || (!Unchanged(l) &&
                ((MathF.Abs(length)>1 && length<Layout.MinLength-1) || length>Layout.MaxLength+1 ||
                 (diff-length*l.Target.Direction).Length()>1)))
                Mark(a,b,"Connection points do not line up.");
            var route=Layout.Path(At(l.Source),At(l.Target));
            foreach(var other in Rooms)
            {
                if(other==a || other==b || (Unchanged(l) && Shift(a)==Shift(other))) continue;
                if(route.Intersects(Box(other,true)))
                { Mark(a,other,"A passage intersects a room."); Conflict.Add(b); }
            }
            for(int j=0;j<i;j++)
            {
                var o=edges[j];
                if(Unchanged(l) && Unchanged(o) && Shift(a)==Shift(o.Source.Owner)) continue;
                var overlap=Rectangle.Intersect(route,Layout.Path(At(o.Source),At(o.Target)));
                if(overlap.IsEmpty || InsideSharedHull(l,o,overlap)) continue;
                Mark(a,b,"Passages intersect.");
                Conflict.Add(o.Source.Owner); Conflict.Add(o.Target.Owner);
            }
        }
        if(Occupied.Count!=2*edges.Count) Problem="Two links share a connection point.";
    }

    internal string ValidateForApply(List<PlacedModule> live,out List<Link> ordered)
    {
        ordered=new();
        if(!Start.Matches(live)) return "The outpost has changed. Reopen puzzle mode.";
        if(Dragging) return "Release the module first.";
        Evaluate();
        if(Problem!="") return Problem;
        if(Loose!=0) return $"Rooms disconnected from the airlock · {Loose}";
        if(!Changed) return "No changes pending.";
        if(edges.Count!=Rooms.Length-1 || Shift(Root)!=Vector2.Zero) return "Invalid connections.";
        var used=OriginalPorts.Select(p=>p.Door).ToHashSet();
        var current=new HashSet<Port>(OriginalPorts);
        foreach(var room in Rooms) current.UnionWith(Layout.Spare(room,used));
        if(Occupied.Any(p=>!Layout.Real(p.Door) || !current.Contains(p)))
            return "A connection point is no longer available.";
        // Orient all edges from the dock outwards, including reversed subtrees.
        var seen=new HashSet<PlacedModule>{Root};
        var queue=new Queue<PlacedModule>(); queue.Enqueue(Root);
        while(queue.TryDequeue(out var room))
        {
            foreach(var l in edges)
            {
                if(l.Source.Owner!=room && l.Target.Owner!=room) continue;
                var link=l.Target.Owner==room ? l : new Link(l.Target,l.Source);
                if(!seen.Add(link.Source.Owner)) continue;
                ordered.Add(link); queue.Enqueue(link.Source.Owner);
            }
        }
        return ordered.Count==Rooms.Length-1 ? "" : "Some rooms are still disconnected.";
    }
}
