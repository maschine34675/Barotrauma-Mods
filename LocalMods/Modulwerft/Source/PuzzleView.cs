using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Modulwerft;

internal sealed partial class PuzzleView : IDisposable
{
    private readonly object owner;
    private readonly GUICustomComponent surface;
    private Puzzle? draft;
    private readonly Dictionary<PlacedModule,string> names = new();
    private Puzzle Plan => draft!;
    private enum ActionId { None, Undo, Split, Fit, Close, Apply }
    private readonly Dictionary<ActionId,Rectangle> buttons = new();
    private Rectangle area, board;
    private float scale;
    private Vector2 center, cursor, down, panStart, anchor;
    private PlacedModule? pressed, selected;
    private Port? first;
    private HashSet<Port> matches=new();
    private bool movingGroup, panning;
    private ActionId pushed;
    private string note="";
    private double until, confirmClose;
    private int pad, line;
    internal bool Open => draft!=null;
    internal string Status => !Open ? "Puzzle mode closed" :
        $"Puzzle mode · {Plan.Rooms.Length} rooms · {Plan.Loose} detached · {Plan.Changes} steps" +
        $" · {Plan.Ports.Count(p=>p.Door.IsHorizontal)} doors · {Plan.Ports.Count(p=>!p.Door.IsHorizontal)} hatches · {Plan.Ports.Count(Plan.IsFree)} free" +
        (Plan.Problem.Length>0 ? " · "+Plan.Problem : "");

    internal PuzzleView(object owner,GUIComponent parent)
    {
        this.owner=owner;
        surface=new GUICustomComponent(new RectTransform(Vector2.One,parent.RectTransform,Anchor.TopLeft),
            Render,Update) { Visible=false, CanBeFocused=true, UserData="Modulwerft.PuzzlePlan" };
    }
    public void Dispose()
    {
        Clear();
        surface.OnDraw=null; surface.OnUpdate=null;
        surface.Parent?.RemoveChild(surface);
    }
    internal void Show()
    {
        if(!GameMain.IsSingleplayer || Bridge.Read(owner,"outpost") is not Submarine sub || sub.Removed ||
           Bridge.Read(owner,"outpostData") is not {} data || !Bridge.Owned(data))
            throw new InvalidOperationException("Open an outpost you own in single-player.");
        if(Bridge.Busy(data)) throw new InvalidOperationException("Finish pending construction and removal orders first.");
        if(Bridge.Read(owner,"movingModule")!=null || Bridge.Read(owner,"movingPendingModule")!=null ||
           Bridge.Read(owner,"selectedModulePrefab")!=null)
            throw new InvalidOperationException("Right-click to cancel the current build selection first.");
        if(GUI.KeyboardDispatcher?.Subscriber is GUITextBox {Selected:true} edit &&
            surface.Parent is {} host && edit.IsChildOf(host,true)) edit.Deselect();
        Workspace.Enter(sub,data);
        var plan=new Puzzle(sub.OutpostModules);
        names.Clear();
        foreach(var m in plan.Rooms)
        {
            string? name=m.Info?.DisplayName?.Value;
            if(string.IsNullOrWhiteSpace(name) || name==m.Info?.Name)
            {
                string key=m.Info?.Name?.Split('_')[0] ?? "";
                name=key switch
                {
                    "FarmingModule" or "EmptyFarming"=>"Farm", "EmptyMine"=>"Mining",
                    "EmptyRanching"=>"Ranching", "MedicalModule" or "EmptyMedical"=>"Medical",
                    "Admin" or "EmptyAdmin"=>"Admin", "ResearchModule"=>"Research",
                    "StorageModule"=>"Storage", "CrewModule" or "EmptyCrew"=>"Crew quarters",
                    "ShipyardModule"=>"Shipyard", "Engineering" or "EmptyEngineering"=>"Engineering",
                    "CivBunksModule"=>"Housing", "BasicModule"=>"Basic module",
                    _ when key.StartsWith("TurretModule")=>"Turret",
                    _=>m.Info?.Name
                };
            }
            if(string.IsNullOrWhiteSpace(name)) name=$"Module {m.Index}";
            names[m]=name.Replace('\n',' ').Replace('\r',' ');
        }
        draft=plan;
        try
        {
            selected=Bridge.Read(owner,"selectedModule") as PlacedModule;
            if(selected!=null && !names.ContainsKey(selected)) selected=null;
            surface.SetAsLastChild();
            surface.Visible=true;
            Resize();
        }
        catch { Clear(); throw; }
    }
    private void Clear()
    {
        surface.Visible=false; draft=null; names.Clear();
        pressed=selected=null; first=null; matches.Clear(); markers.Clear(); panning=false;
        pushed=ActionId.None; confirmClose=until=0; note="";
    }
    private void End(string text,bool bad=false)
    {
        Clear();
        Controls.PuzzleNotice(text,bad);
    }
    private void Message(string text)
    {
        note=text; until=Timing.TotalTime+3.5;
    }
    private void Resize()
    {
        area=surface.Rect;
        pad=Math.Max(6,GUI.IntScale(11));
        line=Math.Max(15,(int)Math.Ceiling(GUIStyle.SmallFont.LineHeight)+4);
        int head=Math.Max(line+pad*4,GUI.IntScale(64)), foot=2*line+pad*3;
        board=new Rectangle(area.X+1,area.Y+head,Math.Max(1,area.Width-2),Math.Max(1,area.Height-head-foot));
        buttons.Clear();
        int right=area.Right-pad;
        void Add(ActionId id,string longest)
        {
            int w=(int)Math.Ceiling(GUIStyle.SmallFont.MeasureString(longest).X)+pad*3;
            buttons[id]=new Rectangle(right-w,area.Y+pad,w,head-2*pad);
            right-=w+pad;
        }
        Add(ActionId.Apply,"Apply layout"); Add(ActionId.Close,"Discard?");
        Add(ActionId.Fit,"Fit all"); Add(ActionId.Split,"Detach all"); Add(ActionId.Undo,"Undo");
        Fit();
    }
    private void Fit()
    {
        var boxes=Plan.Rooms.Select(m=>Plan.Box(m)).ToArray();
        int x=boxes.Min(b=>b.Left), right=boxes.Max(b=>b.Right);
        int y=boxes.Min(b=>b.Y), top=boxes.Max(b=>b.Bottom);
        center=new Vector2((right+x)*.5f,(y+top)*.5f);
        scale=Math.Clamp(MathF.Min(board.Width*.81f/Math.Max(1,right-x),board.Height*.76f/Math.Max(1,top-y)),.001f,1.2f);
    }
    private static Vector2 Flip(Vector2 v)=>new(v.X,-v.Y);
    private Vector2 Screen(Vector2 world)=>board.Center.ToVector2()+Flip(world-center)*scale;
    private Vector2 World(Vector2 point)=>center+Flip(point-board.Center.ToVector2())/scale;
    private Rectangle RoomRect(PlacedModule room)
    {
        var b=Plan.Box(room);
        var p=Screen(new Vector2(b.X,b.Bottom));
        return new Rectangle((int)MathF.Round(p.X),(int)MathF.Round(p.Y),
            Math.Max(5,(int)MathF.Round(b.Width*scale)),Math.Max(5,(int)MathF.Round(b.Height*scale)));
    }
    private Vector2 Pixel(Port p)=>Screen(Plan.At(p));
    private PlacedModule? UnderMouse()
    {
        if(selected!=null && RoomRect(selected).Contains(cursor.ToPoint())) return selected;
        return Plan.Rooms.Reverse().FirstOrDefault(m=>RoomRect(m).Contains(cursor.ToPoint()));
    }
    private static readonly Color FreePort=new(55,235,222), BusyPort=new(165,180,195),
        PickedPort=new(255,215,67), MatchPort=new(121,243,108);
    private Color MarkerColor(Port p)
    {
        if(p==first || Plan.Snap?.Source==p) return PickedPort;
        if(Plan.Snap?.Target==p || (first!=null && matches.Contains(p))) return MatchPort;
        return Plan.IsFree(p) ? FreePort : BusyPort;
    }
    private static Rectangle Symbol(Point pt,bool door)
    {
        int a=Math.Max(4,GUI.IntScale(6)), b=Math.Max(7,GUI.IntScale(10));
        int dx=door?a:b,dy=door?b:a;
        return new Rectangle(pt.X-dx,pt.Y-dy,2*dx+1,2*dy+1);
    }
    private Rectangle InsetSymbol(Port p)
    {
        // Keep both ends of a flush joint independently visible and clickable.
        // Only the glyph moves inward. Its anchor and snap geometry stay exact.
        var r=Symbol(Pixel(p).ToPoint(),p.Door.IsHorizontal);
        var room=RoomRect(p.Owner);
        var dir=Flip(p.Direction);
        if(dir.X>0) r.X-=Math.Clamp(r.Right-room.Right+1,0,r.Width/2+2);
        if(dir.X<0) r.X+=Math.Clamp(room.Left-r.Left+1,0,r.Width/2+2);
        if(dir.Y>0) r.Y-=Math.Clamp(r.Bottom-room.Bottom+1,0,r.Height/2+2);
        if(dir.Y<0) r.Y+=Math.Clamp(room.Top-r.Top+1,0,r.Height/2+2);
        return r;
    }
    private readonly Dictionary<Port,Rectangle> markers=new();
    private Rectangle Marker(Port p)=>markers[p];
    private void PlaceMarkers()
    {
        // The wall sprites in two neighbouring modules may overlap. At a shared
        // seam, put one symbol on each side so we can also pick them after Split.
        var ports=Plan.Ports;
        for(int i=0;i<ports.Length;i++)
        {
            var a=ports[i];
            var r=InsetSymbol(a);
            for(int j=0;j<i;j++)
            {
                var b=ports[j];
                if(a.Door.IsHorizontal!=b.Door.IsHorizontal || a.Owner==b.Owner) continue;
                var t=markers[b];
                if(Math.Abs(t.X-r.X)>=r.Width+2 || Math.Abs(t.Y-r.Y)>=r.Height+2) continue;
                if(!Puzzle.Fits(a,b)) continue;
                var direction=Flip(a.Direction);
                if(a.Door.IsHorizontal)
                {
                    int mid=(r.Center.X+t.Center.X)/2;
                    r.X=mid+(direction.X>0 ? -1-r.Width : 1);
                    t.X=mid+(direction.X>0 ? 1 : -1-r.Width);
                }
                else
                {
                    int mid=(r.Center.Y+t.Center.Y)/2;
                    r.Y=mid+(direction.Y>0 ? -1-r.Height : 1);
                    t.Y=mid+(direction.Y>0 ? 1 : -1-r.Height);
                }
                markers[b]=t;
            }
            markers[a]=r;
        }
    }
    private Port? NearPort()
    {
        Port? best=null;
        float distance=float.MaxValue;
        foreach(var p in Plan.Ports)
        {
            var r=Marker(p);
            if(!board.Intersects(r)) continue;
            bool inside=r.Contains(cursor.ToPoint());
            int margin=Math.Max(3,GUI.IntScale(5));
            r.Inflate(margin,margin);
            if(!r.Contains(cursor.ToPoint())) continue;
            float d=Vector2.DistanceSquared(cursor,r.Center.ToVector2())+(inside?0:10000);
            if(first!=null && matches.Contains(p)) d-=2f;
            if(d<distance) { best=p; distance=d; }
        }
        return best;
    }
    private string Describe(Port p)
    {
        string kind=p.Door.IsHorizontal?"Door":"Hatch";
        string room=p.Owner==Plan.Root?"Docking airlock":names[p.Owner];
        string state=!Plan.IsFree(p)?"in use":p==first?"selected":first==null?"free":
            matches.Contains(p)?"matches selection":"does not match";
        return $"{kind} · {room} #{p.Owner.Index} · {state}";
    }
    private ActionId HitButton()=>buttons.FirstOrDefault(b=>b.Value.Contains(cursor.ToPoint())).Key;
    private bool Confirming => confirmClose>Timing.TotalTime;
    private void Run(ActionId id)
    {
        if(id!=ActionId.Close) confirmClose=0;
        first=null; pressed=null; note="";
        switch(id)
        {
            case ActionId.Undo:
                if(Plan.CanUndo || Plan.Dragging) Plan.Undo();
                else Message("Nothing to undo yet.");
                break;
            case ActionId.Split:
                Plan.SeparateAll();
                Message("All rooms detached. Select Undo to restore the connections.");
                break;
            case ActionId.Fit: Fit(); break;
            case ActionId.Close:
                if(Plan.Changed && !Confirming)
                { confirmClose=Timing.TotalTime+4; Message("Click “Discard?” to delete the draft."); }
                else End("Puzzle mode closed. Your original layout is unchanged.");
                break;
            case ActionId.Apply:
                if(!Plan.Ready)
                {
                    Message(Plan.Problem!="" ? Plan.Problem : Plan.Loose>0 ?
                        "Connect all rooms to the docking airlock first." : "The layout has not changed.");
                    break;
                }
                var error=Workspace.ApplyPuzzle(Plan);
                if(error!=""){ Message(error); break; }
                End("Layout pending · Ctrl + Z to undo the entire layout change.");
                Bridge.Refresh(owner);
                break;
        }
    }

    private void Update(float dt,GUICustomComponent component)
    {
        if(!Open) return;
        try
        {
            if(!GameMain.IsSingleplayer || Workspace.Outpost is not {} station || station.Removed ||
               station!=Bridge.Read(owner,"outpost") || Workspace.Data is not {} data ||
               !ReferenceEquals(data,Bridge.Read(owner,"outpostData")) || !Bridge.Owned(data) ||
               Bridge.Busy(data) || !Plan.Start.Matches(station.OutpostModules))
            { End("The layout has changed. Reopen puzzle mode.",true); return; }
            if(Controls.InputSuspended)
            { Plan.CancelDrag(); pressed=null; panning=false; pushed=ActionId.None; return; }
            if(area!=surface.Rect) { Plan.CancelDrag(); pressed=null; Resize(); }
            Handle();
        }
        catch(Exception ex)
        {
            Plugin.Warn("Puzzle input",ex);
            End("Puzzle input error. Use outpostshipyard diagnostics for details.",true);
        }
    }
    private void Handle()
    {
        cursor=PlayerInput.MousePosition;
        bool inside=board.Contains(cursor.ToPoint());
        if(PlayerInput.KeyHit(Keys.Z) && PlayerInput.IsCtrlDown())
        { Run(ActionId.Undo); return; }
        if(PlayerInput.SecondaryMouseButtonClicked() || PlayerInput.KeyHit(Keys.Escape))
        {
            Plan.CancelDrag(); first=null; pressed=null; pushed=ActionId.None; confirmClose=0;
            note=""; panning=false; return;
        }
        if(!Plan.Dragging && pressed==null)
        {
            if(inside && PlayerInput.MidButtonDown())
            { panning=true; panStart=cursor; anchor=center; }
            if(!PlayerInput.MidButtonHeld()) panning=false;
            if(panning){ center=anchor-Flip(cursor-panStart)/scale; return; }
            int wheel=PlayerInput.ScrollWheelSpeed;
            if(inside && wheel!=0)
            {
                var old=World(cursor);
                scale=Math.Clamp(scale*(wheel>0?1.18f:1/1.18f),.001f,1.5f);
                center+=old-World(cursor);
            }
        }
        if(PlayerInput.PrimaryMouseButtonDown())
        {
            down=cursor; pushed=HitButton();
            if(pushed!=ActionId.None) return;
            if(!inside) return;
            note=""; confirmClose=0;
            pressed=UnderMouse(); movingGroup=PlayerInput.IsCtrlDown();
        }
        bool release=PlayerInput.PrimaryMouseButtonClicked();
        if(pushed!=ActionId.None)
        {
            if(release || !PlayerInput.PrimaryMouseButtonHeld())
            {
                var id=pushed; pushed=ActionId.None;
                if(release && id==HitButton()) Run(id);
            }
            return;
        }
        if(pressed!=null && !Plan.Dragging && Vector2.DistanceSquared(cursor,down)>16)
        {
            selected=pressed; first=null;
            if(!Plan.Begin(pressed,movingGroup))
            {
                Message(pressed==Plan.Root ? "The docking airlock stays in place." : "Only detached groups can move together.");
                pressed=null; return;
            }
        }
        if(Plan.Dragging)
        {
            if(inside && (PlayerInput.PrimaryMouseButtonHeld() || release))
            {
                float radius=PlayerInput.IsShiftDown() ? 0 : Math.Clamp(Math.Max(14,GUI.IntScale(24))/scale,30,310);
                Plan.Drag(Flip(cursor-down)/scale,radius);
            }
            if(release || !PlayerInput.PrimaryMouseButtonHeld())
            {
                if(release && inside) Plan.Drop(); else Plan.CancelDrag();
                pressed=null;
            }
            return;
        }
        if(!release) return;
        pressed=null;
        if(!inside || Vector2.DistanceSquared(cursor,down)>16) return;
        PlaceMarkers();
        var port=NearPort();
        if(port==null) { first=null; selected=UnderMouse(); return; }
        if(!Plan.IsFree(port)) { Message(Describe(port)+" · Drag the room to detach it."); return; }
        if(first==null){ first=port; matches=Plan.Partners(port); selected=port.Owner; return; }
        if(first!=port)
        {
            var reason=Plan.Join(first,port);
            if(reason!="") Message(reason);
            else { selected=port.Owner; note=""; }
        }
        first=null;
    }

    private static readonly Color Ink=new(10,22,29), Sheet=new(16,35,45), Grid=new(26,49,60),
        Panel=new(21,43,53), Mint=new(111,235,204), Amber=new(255,185,99), Red=new(255,113,102),
        Text=new(225,240,245), Muted=new(151,183,195), Axis=new(41,73,83);
    private void Render(SpriteBatch sb,GUICustomComponent c)
    {
        if(!Open) return;
        try { Paint(sb); }
        catch(Exception ex)
        {
            Plugin.Warn("Puzzle view",ex);
            End("Puzzle view error. Use outpostshipyard diagnostics for details.",true);
        }
    }

    private void Paint(SpriteBatch sb)
    {
        if(area!=surface.Rect) Resize();
        if(area.Width<120 || area.Height<100) return;
        var small=GUIStyle.SmallFont;
        var regular=GUIStyle.Font;
        void Fill(Rectangle rect,Color color,bool clip=false)
        {
            var r=Rectangle.Intersect(rect,clip?board:area);
            if(r.Width>0 && r.Height>0) GUI.DrawRectangle(sb,r,color,isFilled:true);
        }
        void Frame(Rectangle r,Color color,int n=1,bool clip=false)
        {
            Fill(new(r.X,r.Y,r.Width,n),color,clip); Fill(new(r.X,r.Bottom-n,r.Width,n),color,clip);
            Fill(new(r.X,r.Y,n,r.Height),color,clip); Fill(new(r.Right-n,r.Y,n,r.Height),color,clip);
        }
        int Width(string s,GUIFont f)=>(int)Math.Ceiling(f.MeasureString(s).X);
        void Label(string s, GUIFont f, int x,int y,int max,Color col,bool alignCenter=false)
        {
            if(max<=0 || s.Length==0) return;
            int width=Width(s,f);
            if(width>max)
            {
                if(max<Width("...",f)) return;
                int len=s.Length;
                while(len>0 && Width(s[..len]+"...",f)>max) len--;
                s=s[..len]+"..."; width=Width(s,f);
            }
            if(alignCenter) x-=width/2;
            int yy=(int)(y-f.LineHeight/2);
            if(yy<area.Y || yy+f.LineHeight>area.Bottom || x<area.Left || x+width>area.Right) return;
            f.DrawString(sb,s,new Vector2(x,yy),col);
        }
        Fill(area,Ink); Fill(board,Sheet);
        int step=Math.Max(22,GUI.IntScale(40));
        var origin=Screen(Plan.Box(Plan.Root).Center.ToVector2()).ToPoint();
        int Start(int refPoint,int min)=>min+((refPoint-min)%step+step)%step;
        for(int x=Start(origin.X,board.X);x<board.Right;x+=step)
            Fill(new(x,board.Top,1,board.Height),x==origin.X?Axis:Grid,true);
        for(int y=Start(origin.Y,board.Y);y<board.Bottom;y+=step)
            Fill(new(board.Left,y,board.Width,1),y==origin.Y?Axis:Grid,true);
        Color Tint(PlacedModule m)=>Plan.Conflict.Contains(m)?Red:Plan.Connected.Contains(m)?Mint:Amber;
        var hover=board.Contains(cursor.ToPoint()) ? UnderMouse():null;
        PlaceMarkers();
        var near=board.Contains(cursor.ToPoint()) && !Plan.Dragging ? NearPort():null;
        int thick=Math.Max(3,GUI.IntScale(5));
        foreach(var e in Plan.Links)
        {
            var a=Pixel(e.Source).ToPoint(); var b=Pixel(e.Target).ToPoint();
            var color=Plan.Conflict.Contains(e.Target.Owner)||Plan.Conflict.Contains(e.Source.Owner)?Red:
                Plan.Snap==e ? Color.White : Tint(e.Source.Owner);
            var r=new Rectangle(Math.Min(a.X,b.X)-thick/2,Math.Min(a.Y,b.Y)-thick/2,
                Math.Abs(a.X-b.X)+thick,Math.Abs(a.Y-b.Y)+thick);
            var rim=r; rim.Inflate(2,2);
            Fill(rim,Ink,true); Fill(r,color,true);
        }
        void DrawRoom(PlacedModule m)
        {
            var r=RoomRect(m); var tint=Tint(m);
            if(!board.Intersects(r)) return;
            bool focus=Plan.Moving.Contains(m) || selected==m || (hover==m && !Plan.Dragging);
            var bg=Color.Lerp(Ink,tint,focus ? .29f : .13f);
            if(focus)
            {
                var outline=r; outline.Inflate(3,3);
                Frame(outline,Color.White,1,true);
            }
            Fill(r,bg,true);
            Frame(r,tint,focus?2:1,true);
            if(m==Plan.Root)
            {
                var inner=r; inner.Inflate(-4,-4); Frame(inner,tint,1,true);
            }
            var inside=Rectangle.Intersect(board,r);
            if(inside.Height<line+2 || inside.Width<14) return;
            string name=m==Plan.Root ? "Docking airlock" : names[m];
            string id=$"#{m.Index}";
            int max=inside.Width-12;
            bool full=inside.Height>2*line+10 && max>58;
            string main=Width(name,small)<=max || full ? name : id;
            Label(main,small,inside.Center.X,inside.Center.Y-(full?line/2:0),max,Text,true);
            if(full) Label(m==Plan.Root ? "START" : id,small,inside.Center.X,inside.Center.Y+line/2,max,tint,true);
        }
        foreach(var m in Plan.Rooms) if(!Plan.Moving.Contains(m) && m!=selected) DrawRoom(m);
        if(selected!=null && !Plan.Moving.Contains(selected)) DrawRoom(selected);
        foreach(var m in Plan.Moving) DrawRoom(m);
        void DrawSymbol(Rectangle r,bool door,Color tint,bool hot,bool clip)
        {
            var edge=r; edge.Inflate(2,2);
            Fill(edge,Ink,clip);
            if(hot) Frame(edge,Color.White,1,clip);
            int n=Math.Max(2,GUI.IntScale(2));
            Frame(r,tint,n,clip);
            if(door)
                Fill(new Rectangle(r.Right-2*n-1,r.Center.Y-n/2,n+1,n),tint,clip);
            else
                for(int direction=-1;direction<=1;direction+=2)
                    Fill(new Rectangle(r.Center.X+direction*(r.Width/6)-n/2,r.Top+n,n,r.Height-2*n),tint,clip);
        }
        void DrawMarker(Port p,bool hot=false)
        {
            var r=Marker(p);
            if(board.Intersects(r)) DrawSymbol(r,p.Door.IsHorizontal,MarkerColor(p),hot,true);
        }
        foreach(var p in Plan.Ports)
            if(p!=near && p!=first) DrawMarker(p);
        if(first!=null && first!=near) DrawMarker(first);
        if(near!=null) DrawMarker(near,true);

        int headerY=(area.Top+board.Top)/2;
        int width=buttons[ActionId.Undo].Left-area.Left-pad*3;
        Fill(new Rectangle(area.X,area.Y,4,board.Y-area.Y),Mint);
        Label("Puzzle mode",regular,area.Left+pad*2,headerY,width,Text);
        int keyX=area.Left+pad*2+Width("Puzzle mode",regular)+pad*4;
        void Key(string name,Color tint,bool? door=null)
        {
            int w=Width(name,small);
            var icon=Symbol(new Point(keyX,headerY),door==true);
            if(keyX+icon.Width+pad+w>buttons[ActionId.Undo].Left-2*pad) return;
            if(door.HasValue) DrawSymbol(icon,door.Value,tint,false,false);
            else Fill(new Rectangle(keyX-line/4,headerY-line/4,line/2,line/2),tint);
            keyX+=icon.Width/2+pad;
            Label(name,small,keyX,headerY,w,door.HasValue?Text:tint);
            keyX+=w+3*pad;
        }
        Key("Door",Text,true); Key("Hatch",Text,false);
        Key("free",FreePort); Key("in use",BusyPort);
        Key("selected",PickedPort); Key("match",MatchPort);
        var hot=HitButton();
        foreach(var (id,r) in buttons)
        {
            bool apply=id==ActionId.Apply, close=id==ActionId.Close;
            bool enabled=id switch
            {
                ActionId.Undo=>Plan.CanUndo, ActionId.Apply=>Plan.Ready,
                ActionId.Split=>Plan.Links.Any(), _=>true
            };
            var tint=!enabled?Axis:apply?Mint:close && Confirming?Red:hot==id?Text:Muted;
            Fill(r,apply && enabled ? (hot==id?Text:Mint) : hot==id?Axis:Panel);
            Frame(r,tint);
            string caption=id switch
            {
                ActionId.Undo=>"Undo", ActionId.Fit=>"Fit all", ActionId.Split=>"Detach all",
                ActionId.Close=>Confirming?"Discard?":"Close", _=>"Apply layout"
            };
            Label(caption,small,r.Center.X,r.Center.Y,r.Width-6,apply&&enabled?Ink:enabled?Text:Muted,true);
        }
        Fill(new Rectangle(board.X,board.Bottom,board.Width,1),Axis);
        int y1=board.Bottom+pad+line/2;
        string count=$"{Plan.Connected.Count}/{Plan.Rooms.Length} connected";
        Color accent=Plan.Problem!=""?Red:Plan.Loose!=0?Amber:Mint;
        int marker=Width(count,small)+pad*3;
        Label(count,small,area.X+pad*2,y1,area.Width-4*pad,accent);
        string info;
        var what=Plan.Dragging ? selected : hover ?? selected;
        if(note!="" && Timing.TotalTime<until) info=note;
        else if(near!=null) info=Describe(near);
        else if(Plan.Problem!="") info=Plan.Problem;
        else if(first!=null) info=matches.Count==0 ? "No matching point is free. Detach a room first." : "Click a green point to join the groups.";
        else if(Plan.Snap is {} link) info=Vector2.Distance(Plan.At(link.Source),Plan.At(link.Target))<2 ?
            "Direct link · Release to connect." : "Passage fits · Release to connect.";
        else if(what!=null) info=$"#{what.Index}  {names[what]}" +
            (what==Plan.Root ? "  ·  fixed" : !Plan.Connected.Contains(what) ? "  ·  detached" : "");
        else if(Plan.Ready) info="All rooms connected. You can apply the layout.";
        else info="Drag a room or click two free connection points in turn.";
        Label(info,small,area.X+marker+pad,y1,area.Width-marker-3*pad,Text);
        Label("Shift to disable snapping   ·   Ctrl to move groups   ·   Scroll to zoom   ·   Middle mouse to pan   ·   Ctrl + Z to undo",
            small,area.X+2*pad,y1+line+pad/2,area.Width-4*pad,Muted);
        Frame(area,Axis);
    }
}
