using Barotrauma;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Modulwerft;

// The button belongs to the DLC's actual module tab. It remains in the frame
// when Home & Harbor rebuilds the individual map nodes after a move.
internal sealed class PlanPanel
{
    private static readonly List<WeakReference<PlanPanel>> views = new();
    private static WeakReference<PlanPanel>? last;
    internal static int Attached, Updates, Draws, Clicks;
    private readonly object owner;
    private readonly GUICustomComponent canvas;
    private readonly GUIButton button;
    private readonly PuzzleView board;
    private PlanPanel(object owner, GUICustomComponent canvas, GUIComponent parent)
    {
        this.owner = owner;
        this.canvas = canvas;
        var font = GUIStyle.SmallFont;
        int width = Math.Max(GUI.IntScale(180),(int)Math.Ceiling(font.MeasureString("PUZZLE MODE").X)+32);
        int height = Math.Max(GUI.IntScale(42), (int)Math.Ceiling(font.LineHeight) + 15);
        var rect = new RectTransform(new Point(width,height),parent.RectTransform,Anchor.TopCenter)
            { AbsoluteOffset = new Point(0,Math.Max(6,GUI.IntScale(10))) };
        try
        {
            button = new GUIButton(rect,"Puzzle mode",style:"GUIButtonSmallFreeScale")
            {
                UserData="Modulwerft.Puzzle", Font=font, Text="Puzzle mode",
                TextColor=new Color(255,215,145), HoverTextColor=Color.White,
                ToolTip="Detach individual rooms, move them freely and reconnect them",
                OnClicked=PuzzleClick
            };
            board=new PuzzleView(owner,parent);
        }
        catch
        {
            rect.Parent = null;
            throw;
        }
        // Subscribe to the actual instance instead of relying on a patched
        // drawing routine being called through an already-created delegate.
        canvas.OnDraw += Draw;
        canvas.OnUpdate += Update;
    }

    internal static void Attach(object ui, GUICustomComponent? canvas)
    {
        if (canvas?.Parent is not { } host || !GameMain.IsSingleplayer) return;
        if (last != null && last.TryGetTarget(out var existing) && existing.canvas == canvas &&
            existing.button.Parent == host) return;
        views.RemoveAll(x => !x.TryGetTarget(out _));
        foreach (var weak in views)
            if (weak.TryGetTarget(out var other) && other.canvas == canvas && other.button.Parent == host)
            { last = weak; return; }
        var panel = new PlanPanel(ui,canvas,host);
        last = new WeakReference<PlanPanel>(panel);
        views.Add(last);
        Attached++;
    }

    private bool PuzzleClick(GUIButton sender, object obj)
    {
        if (!GameMain.IsSingleplayer || sender != button || canvas.Parent != sender.Parent || board.Open) return false;
        Clicks++;
        try
        {
            if (Controls.DialogOpen) return false;
            board.Show();
        }
        catch(Exception ex)
        {
            if(ex is not InvalidOperationException) Plugin.Warn("Puzzle mode",ex);
            Controls.PuzzleNotice(ex.Message,true);
        }
        return true;
    }

    private void Update(float deltaTime,GUICustomComponent source)
    {
        if (!GameMain.IsSingleplayer || canvas != source) return;
        Updates++;
        if(board.Open) return;
        try { Controls.Update(owner); }
        catch (Exception ex) { Plugin.Warn("Input",ex); }
    }
    private void Draw(SpriteBatch batch,GUICustomComponent source)
    {
        if (!GameMain.IsSingleplayer || canvas != source) return;
        Draws++;
        if(board.Open) return;
        try { Controls.Draw(owner,batch,canvas.Rect); }
        catch (Exception ex) { Plugin.Warn("Module layout",ex); }
    }

    internal static bool Puzzling => last != null && last.TryGetTarget(out var panel) && panel.board.Open;
    internal static string Describe()
    {
        string state = last != null && last.TryGetTarget(out var v) && v.button.Parent != null
            ? $"Puzzle mode button {(v.button.Visible ? "visible" : "hidden")} ({v.button.Rect.Width}×{v.button.Rect.Height})"
            : "No layout connected. Open Outpost Management and select “Modules”.";
        if (last != null && last.TryGetTarget(out var panel) && panel.board.Open) state=panel.board.Status;
        return $"{state} · Layouts {Attached} · Updates {Updates} · Draws {Draws} · Clicks {Clicks}";
    }
    internal static void RemoveAll()
    {
        foreach (var weak in views)
        {
            if (!weak.TryGetTarget(out var view)) continue;
            view.canvas.OnUpdate -= view.Update;
            view.canvas.OnDraw -= view.Draw;
            view.board.Dispose();
            view.button.OnClicked = null;
            view.button.Parent?.RemoveChild(view.button);
        }
        views.Clear(); last = null;
        Attached = Updates = Draws = Clicks = 0;
    }
}
