using Barotrauma;
using Barotrauma.Plugins;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Input;

namespace Botkamera;

public sealed class Plugin : IBarotraumaPlugin
{
    private static IDebugConsole? console;
    private static bool reported;

    public void Init()
    {
        console = PluginServiceProvider.GetService<IDebugConsole>();
        PluginServiceProvider.GetService<IHarmonyProvider>().PatchAll();
    }

    public void OnContentLoaded() { }

    internal static void Warn(string message) => console?.AddWarning($"Bot Camera - {message}");

    internal static void Fail(Exception ex)
    {
        Watch.Stop();
        if (reported) return;
        reported = true;
        Warn($"{ex.GetType().Name} - {ex.Message}");
    }

    public void Dispose()
    {
        Watch.Reset();
        Exposure.Reset();
        console = null;
        reported = false;
    }
}

[HarmonyPatch]
internal static class Watch
{
    private static CrewManager? manager;
    private static Character? observer;
    internal static Character? Target { get; private set; }
    internal static Vector2 Previous { get; private set; }
    internal static Vector2 Position { get; private set; }

    internal static bool Eligible(Character bot, Character player) =>
        bot != player && !bot.Removed && !bot.IsDead && !bot.IsPlayer &&
        bot.TeamID == player.TeamID && bot.IsHuman && bot.AIController is HumanAIController;

    private static bool Available => manager != null && manager == GameMain.GameSession?.CrewManager &&
        GameMain.GameScreen != null && Screen.Selected == GameMain.GameScreen &&
        Character.Controlled is { Removed: false, IsDead: false, IsIncapacitated: false } &&
        !GUI.DisableHUD && !GUI.DisableUpperHUD && !GUI.InputBlockingMenuOpen &&
        GUIMessageBox.VisibleBox == null && CharacterHealth.OpenHealthWindow == null &&
        !CrewManager.IsCommandInterfaceOpen;

    internal static bool Validate()
    {
        if (Target == null) return false;
        if (Available && observer != null && observer == Character.Controlled &&
            Eligible(Target, observer) && manager!.GetCharacters().Contains(Target)) return true;
        Stop();
        return false;
    }

    internal static bool Toggle(Character bot)
    {
        if (Target == bot) { Stop(); return true; }
        try
        {
            var player = Character.Controlled;
            if (!Available || player == null || !Eligible(bot, player) ||
                !manager!.GetCharacters().Contains(bot) || Inventory.DraggingItems.Count != 0) return false;
            if (player.SelectedItem?.ActiveHUDs.Any() == true || player.SelectedCharacter != null ||
                (player.ViewTarget != null && player.ViewTarget != player))
            {
                GUI.AddMessage("Finish your current interaction first.", Color.White, lifeTime: 2f, playSound: false);
                return false;
            }
            var position = bot.WorldPosition;
            if (!MathUtils.IsValid(position)) return false;
            observer = player;
            Target = bot;
            Previous = Position = position;
            Panel.Refresh();
            return true;
        }
        catch (Exception ex) { Plugin.Fail(ex); return false; }
    }

    internal static void Stop()
    {
        Target = observer = null;
        Panel.Hide();
    }

    internal static void Reset()
    {
        Stop();
        manager = null;
        Panel.Clear();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(CrewManager), nameof(CrewManager.Reset))]
    private static void ResetRound(CrewManager __instance)
    {
        if (__instance == manager) Reset();
    }

    [HarmonyPrefix, HarmonyPatch(typeof(CrewManager), nameof(CrewManager.InitRound))]
    private static void StartRound(CrewManager __instance) => ResetRound(__instance);

    [HarmonyPrefix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.Deselect))]
    private static void LeaveGame() => Reset();

    [HarmonyPostfix, HarmonyPatch(typeof(CrewManager), nameof(CrewManager.AddToGUIUpdateList))]
    private static void UpdatePanel(CrewManager __instance, GUIListBox ___crewList)
    {
        try
        {
            if (__instance != GameMain.GameSession?.CrewManager) return;
            if (manager != __instance) { Reset(); manager = __instance; }
            if (!Available) { Stop(); return; }
            if (Validate()) Panel.Show(Target!, ___crewList);
            if (__instance.IsCrewMenuOpen) Panel.UpdateEyes(___crewList, Character.Controlled);
        }
        catch (Exception ex) { Plugin.Fail(ex); }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.Update))]
    private static void Track(GameScreen __instance)
    {
        if (Target == null || __instance != GameMain.GameScreen) return;
        try
        {
            if (!Validate()) return;
            var next = Target!.WorldPosition;
            if (!MathUtils.IsValid(next)) { Stop(); return; }
            // Interpolate simulation ticks, never frames. Snap across teleports.
            Previous = Vector2.DistanceSquared(next, Position) < 1000f * 1000f ? Position : next;
            Position = next;
        }
        catch (Exception ex) { Plugin.Fail(ex); }
    }

    // Let the game reset its own key states. DisableControls is cleared by ControlLocalPlayer.
    [HarmonyPrefix, HarmonyPatch(typeof(Character), nameof(Character.ControlLocalPlayer))]
    private static void Input(Character __instance)
    {
        if (__instance != observer || !Validate()) return;
        var focus = GUI.KeyboardDispatcher?.Subscriber;
        if ((focus == null || focus == Panel.List) && !PlayerInput.IsCtrlDown() &&
            (PlayerInput.KeyHit(Keys.Back) || PlayerInput.KeyDown(InputType.Left) ||
             PlayerInput.KeyDown(InputType.Right) || PlayerInput.KeyDown(InputType.Up) ||
             PlayerInput.KeyDown(InputType.Down)))
        {
            Stop();
            return;
        }
        Character.DisableControls = true;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(Character), nameof(Character.UpdateLocalCursor))]
    private static bool UpdateCursor(Character __instance) => __instance != observer;

    [HarmonyPostfix, HarmonyPatch(typeof(Character), nameof(Character.ShouldLockHud))]
    private static void LockInventory(Character __instance, ref bool __result)
    {
        if (__instance == observer) __result = true;
    }
}
