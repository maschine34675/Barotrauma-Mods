using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;
using Microsoft.Xna.Framework.Input;

namespace Gruppenbefehle;

[HarmonyPatch]
internal static class Groups
{
    internal static readonly HashSet<Character> Selected = new();
    private static CrewManager? manager;
    private static Character? leader;
    private static GUIListBox? list;
    internal static bool Aiming;
    internal static bool InGame => manager is { IsSinglePlayer: true } && manager == GameMain.GameSession?.CrewManager
        && GameMain.IsSingleplayer && GameMain.GameScreen != null && Screen.Selected == GameMain.GameScreen
        && leader != null && leader == Character.Controlled && !leader.Removed && !leader.IsDead
        && !GUI.DisableHUD && !GUI.DisableUpperHUD && !GUI.InputBlockingMenuOpen && GUIMessageBox.VisibleBox == null;

    internal static bool Eligible(Character bot) => leader != null && bot != leader && !bot.Removed && !bot.IsDead
        && bot.TeamID == leader.TeamID && !bot.IsPlayer && bot.IsHuman && bot.AIController is HumanAIController
        && bot.Info != null && bot.CurrentOrders != null;

    private static IEnumerable<Character> Bots() => manager!.GetCharacters().Where(Eligible).Distinct();
    private static string Key(Character c)
    {
        // Original name survives renaming. Using the job as well prevents most namesakes
        // from being confused. The game identifier also includes changeable hair styles.
        string original = string.IsNullOrEmpty(c.Info.OriginalName) ? c.Info.Name : c.Info.OriginalName;
        var text = original + "\n" + c.Info.Job?.Prefab.Identifier.Value;
        return Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(text));
    }

    private static void Replace(IEnumerable<Character> members)
    {
        Aiming = false;
        Selected.Clear();
        Selected.UnionWith(members);
        Panel.Changed();
    }

    internal static void All() => Replace(Bots());
    internal static void ClearSelection() => Replace(Array.Empty<Character>());
    internal static void Slot(int i)
    {
        if (PlayerInput.IsCtrlDown())
        {
            if (Selected.Count == 0) { Panel.Notify("Select bots first.", true); return; }
            var members = Selected.Select(Key).ToHashSet();
            if (Bots().Any(b => !Selected.Contains(b) && members.Contains(Key(b))))
            {
                Panel.Notify("Two bots share the same original name and job. Select both.", true);
                return;
            }
            bool saved = Plugin.Save(i, members);
            Panel.Notify($"{Plugin.Name(i)} · {Selected.Count} selected · " + (saved ? "Group saved" : "Saved for this session only"), !saved);
        }
        else
        {
            var keys = Plugin.Members(i);
            var bots = Bots().Where(b => keys.Contains(Key(b))).ToArray();
            if (bots.Length == 0)
            {
                Panel.Notify(keys.Count == 0 ? "Ctrl + click a group to save your selection." :
                    "No members of this group are available.", true);
                return;
            }
            Replace(bots);
            Panel.Notify($"{Plugin.Name(i)} · {bots.Length} selected");
        }
        Panel.Changed();
    }

    internal static void Command(string id)
    {
        if (!InGame) return;
        if (id == "point") { Aiming = true; return; }
        var order = id == "restore" ? null : Orders.Make(id, leader!);
        Orders.Send(Selected.ToArray(), order);
        Panel.Changed();
    }

    internal static void Gather()
    {
        if (!Aiming || !InGame) return;
        Aiming = false;
        Orders.Send(Selected.ToArray(), Orders.Make("wait", leader!, Orders.PointAtCursor(leader!)));
        Panel.Changed();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CrewManager), nameof(CrewManager.Reset))]
    private static void AfterReset(CrewManager __instance) { if (manager == __instance) Reset(); }
    [HarmonyPrefix, HarmonyPatch(typeof(CrewManager), nameof(CrewManager.InitRound))]
    private static void RoundChanged(CrewManager __instance)
    {
        if (manager == __instance) Reset();
    }

    internal static void Reset()
    {
        Selected.Clear();
        Aiming = false;
        leader = null;
        list = null;
        manager = null;
        Orders.Clear();
        Panel.Dispose();
    }

    [HarmonyPostfix, HarmonyPatch(typeof(CrewManager), nameof(CrewManager.AddToGUIUpdateList))]
    private static void Tick(CrewManager __instance, GUIListBox ___crewList)
    {
        try
        {
            if (__instance != GameMain.GameSession?.CrewManager) return;
            if (manager != __instance) { Reset(); manager = __instance; }
            if (!__instance.IsSinglePlayer || !GameMain.IsSingleplayer) return;
            if (leader != Character.Controlled) { ClearSelection(); leader = Character.Controlled; }
            list = ___crewList;
            if (!InGame || CrewManager.IsCommandInterfaceOpen)
            {
                Aiming = false;
                return;
            }
            if (Selected.Count > 0 && Selected.RemoveWhere(c => !Eligible(c) || !manager.GetCharacters().Contains(c)) > 0)
                Panel.Changed();
            var focus = GUI.KeyboardDispatcher?.Subscriber;
            if ((focus == null || focus == list) && PlayerInput.IsCtrlDown())
            {
                if (PlayerInput.KeyHit(Keys.A)) All();
                else if (PlayerInput.KeyHit(Keys.Back)) ClearSelection();
                else if (PlayerInput.KeyHit(Keys.F9)) { All(); Command("follow"); }
                else if (PlayerInput.KeyHit(Keys.F10))
                {
                    Aiming = false;
                    Orders.Send(Bots().Where(Orders.HasBackup).ToArray(), null);
                    Panel.Changed();
                }
            }
            if (Selected.Count == 0) { Aiming = false; return; }
            if (Aiming && (PlayerInput.SecondaryMouseButtonDown() || PlayerInput.KeyHit(Keys.Escape)))
                Aiming = false;
            Panel.Update(list, __instance.IsCrewMenuOpen);
        }
        catch (Exception ex) { Plugin.Warn("Order panel", ex); Aiming = false; }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(CrewManager), nameof(CrewManager.CharacterClicked))]
    private static bool Pick(CrewManager __instance, object selection, ref bool __result)
    {
        if (__instance != manager || !InGame || selection is not Character bot || !PlayerInput.IsCtrlDown()
            || !__instance.IsCrewMenuOpen || CrewManager.IsCommandInterfaceOpen) return true;
        if (Eligible(bot))
        {
            if (!Selected.Add(bot)) Selected.Remove(bot);
            Aiming = false;
            Panel.Changed();
        }
        __result = false;
        return false;
    }

    // The native wheel still handles its own navigation and target selection. Only a
    // confirmed movement order for a marked character is fanned out to the selection.
    [HarmonyPrefix, HarmonyPatch(typeof(CrewManager), nameof(CrewManager.SetCharacterOrder))]
    private static bool Wheel(CrewManager __instance, Character character, Order order, bool isNewOrder, GUIFrame ___commandFrame)
    {
        if (__instance != manager || !isNewOrder || ___commandFrame == null || character == null ||
            !Selected.Contains(character) || order == null || order.OrderGiver != leader || !InGame ||
            !Orders.IsMovement(order)) return true;
        try { Orders.Send(Selected.ToArray(), order); Panel.Changed(); }
        catch (Exception ex) { Plugin.Warn("Order wheel", ex); }
        return false;
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GUIListBox), "Draw")]
    private static void DrawRows(GUIListBox __instance, SpriteBatch spriteBatch)
    {
        if (__instance != list || Selected.Count == 0 || manager?.IsCrewMenuOpen != true || !__instance.Visible || !InGame) return;
        var clip = __instance.Content.Rect;
        foreach (var row in __instance.Content.Children)
        {
            if (!row.Visible || row.UserData is not Character c || !Selected.Contains(c)) continue;
            var rect = Rectangle.Intersect(row.Rect, clip);
            if (rect.Width < 10 || rect.Height < 3) continue;
            GUI.DrawRectangle(spriteBatch, rect, Panel.Teal * 0.13f, isFilled: true);
            GUI.DrawRectangle(spriteBatch, new Rectangle(rect.X, rect.Y, Math.Max(3, GUI.IntScale(4)), rect.Height),
                Panel.Teal, isFilled: true);
        }
    }
}
