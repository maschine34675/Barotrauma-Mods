using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Modulwerft;

internal static class Controls
{
    // The native module tab owns the undo of a complete, accepted draft.
    // While the puzzle is open, PuzzleView handles its own undo stack.
    private static readonly Color Mint = new(101,235,199), Sand = new(255,209,127),
        Ink = new(11,28,34,245), Pale = new(226,241,245);
    private static object? active;
    private static string notice = "", block = "", input = "No input yet";
    private static Color noticeColor;
    private static double until, lastTick = -1;
    private static int roomCount;
    private static readonly System.Reflection.PropertyInfo? consoleOpen =
        typeof(GameMain).Assembly.GetType("Barotrauma.DebugConsole")?.GetProperty("IsOpen",Bridge.Any);

    private static bool ConsoleOpen => consoleOpen?.GetValue(null) is true;
    private static bool Modal => GUIMessageBox.VisibleBox is GUIMessageBox {Visible:true} box &&
        box.MessageBoxType!=GUIMessageBox.Type.Hint;
    internal static bool DialogOpen => ConsoleOpen || GUI.PauseMenuOpen || GUI.SettingsMenuOpen || Modal;
    internal static bool InputSuspended => DialogOpen || GUI.KeyboardDispatcher?.Subscriber is GUITextBox {Selected:true};
    internal static string LastAction => $"Last input · {input}" +
        (notice.Length>0 ? $" · {notice}" : "");
    internal static string Describe()
    {
        if (active == null) return "No active module layout detected yet.";
        string state = block == "" ? "Puzzle mode ready" : "Blocked · " + block;
        return $"Last layout · {roomCount} modules · {state}";
    }
    internal static string Details()
    {
        string age = lastTick < 0 ? "never" : $"{Math.Max(0,(int)(Timing.TotalTime-lastTick))} s ago";
        return $"Last update {age} · Pending changes {(Workspace.Pending ? "yes" : "no")}";
    }
    internal static void ClearDiagnostics()
    {
        lastTick = -1; block = ""; input = "No input yet"; roomCount = 0;
    }
    internal static void Reset()
    {
        active = null; notice = ""; until = 0;
        ClearDiagnostics();
    }
    private static void Say(string text,bool bad=false)
    {
        notice = text; until = Timing.TotalTime + 4; noticeColor = bad ? Sand : Mint;
    }
    internal static void PuzzleNotice(string text,bool bad=false)
    {
        input = "Puzzle mode";
        Say(text,bad);
    }

    private static string BlockReason(object ui, Submarine? sub, object? data)
    {
        if (sub == null || sub.Removed || data == null) return "No outpost loaded.";
        if (!Bridge.IsOwn(data)) return "You do not own this outpost.";
        if (!Bridge.CanManage()) return "You need permission to manage this outpost.";
        if (GUI.PauseMenuOpen || GUI.SettingsMenuOpen) return "A menu is open.";
        if (Modal) return "Close the open dialog first.";
        if (GUI.KeyboardDispatcher?.Subscriber is GUITextBox {Selected:true}) return "A text field has focus.";
        if (Bridge.Read(ui,"movingModule") != null || Bridge.Read(ui,"movingPendingModule") != null)
            return "Finish dragging the module first.";
        if (Bridge.Read(ui,"selectedModulePrefab") != null) return "Right-click to cancel the current build selection first.";
        if (Bridge.Busy(data)) return "Finish pending construction and removal orders first.";
        if ((sub.OutpostModules?.Count ?? 0)<2) return "You need at least two rooms to change the layout.";
        return "";
    }

    internal static void Update(object ui)
    {
        if (!GameMain.IsSingleplayer || ConsoleOpen) return;
        var sub = Bridge.Read(ui,"outpost") as Submarine;
        object? data = Bridge.Read(ui,"outpostData");
        if (sub != null && !sub.Removed && data != null) Workspace.Enter(sub,data);
        if (ui != active) { Reset(); active = ui; }
        lastTick = Timing.TotalTime;
        roomCount = sub?.OutpostModules?.Count ?? 0;
        block = BlockReason(ui, sub, data);
        if (block.Length!=0 || !PlayerInput.IsCtrlDown() || !PlayerInput.KeyHit(Keys.Z)) return;
        input = "Ctrl + Z";
        var error = Workspace.Undo();
        if (error == "") { Bridge.Refresh(ui); Say("Undid the last layout change."); }
        else Say(error,true);
    }

    internal static void Draw(object ui, SpriteBatch batch, Rectangle area)
    {
        if (ui != active || area.Width < 180 || area.Height < 100) return;
        var font = GUIStyle.SmallFont;
        int pad = Math.Max(5,GUI.IntScale(8)), line = Math.Max(14,(int)Math.Ceiling(font.LineHeight)+3);
        void Fill(Rectangle r, Color c)
        {
            var clipped = Rectangle.Intersect(area,r);
            if (clipped.Width>0 && clipped.Height>0) GUI.DrawRectangle(batch,clipped,c,isFilled:true);
        }
        void Caption(string top,string sub, Color color)
        {
            int h = line*(sub.Length>0?2:1)+pad*2;
            int y = area.Bottom-h-pad;
            int width = Math.Min(area.Width-2*pad,(int)Math.Ceiling(Math.Max(font.MeasureString(top).X,font.MeasureString(sub).X))+4*pad);
            var card = new Rectangle(area.Center.X-width/2,y,width,h);
            Fill(card,Ink); Fill(new(card.X,y,3,h),color);
            void Write(string text,int offset,Color tint)
            {
                if (font.MeasureString(text).X > width - 3*pad)
                {
                    while (text.Length>1 && font.MeasureString(text+"…").X>width-3*pad) text=text[..^1];
                    text+="…";
                }
                font.DrawString(batch,text,new Vector2(card.X+pad*2,y+pad+offset),tint);
            }
            Write(top,0,color);
            if (sub!="") Write(sub,line,Pale);
        }

        if (notice.Length>0 && Timing.TotalTime<until) Caption(notice,"",noticeColor);
        else if (Workspace.Pending && Workspace.Outpost == (Bridge.Read(ui,"outpost") as Submarine))
            Caption("Layout pending · Ctrl + Z to undo", "Select “Finish module construction” to reload.", Mint);
    }
}
