using Barotrauma;
using Barotrauma.Lights;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Botkamera;

// Scope the camera to the render pass. No control transfer, item or server-side state.
[HarmonyPatch]
internal static class View
{
    private static readonly AccessTools.FieldRef<Camera, Vector2> Prev =
        AccessTools.FieldRefAccess<Camera, Vector2>("prevPosition");

    internal static Character? Subject { get; private set; }

    internal readonly record struct Saved(Camera Camera, Vector2 Position, Vector2 Previous,
        Entity? LightTarget, float Obstruction, Character? PreviousSubject);

    internal static Saved Begin(Camera camera, Character target, Vector2 previous, Vector2 position)
    {
        var saved = new Saved(camera, camera.Position, Prev(camera), LightManager.ViewTarget,
            GameMain.LightManager.ObstructVisionAmount, Subject);
        camera.Position = position;
        Prev(camera) = previous;
        LightManager.ViewTarget = target;
        Subject = target;
        return saved;
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.Draw))]
    private static void BeforeDraw(GameScreen __instance, out Saved __state)
    {
        __state = default;
        if (Watch.Target == null || __instance != GameMain.GameScreen) return;
        try
        {
            if (Watch.Validate())
                __state = Begin(__instance.Cam, Watch.Target!, Watch.Previous, Watch.Position);
        }
        catch (Exception ex) { Plugin.Fail(ex); }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(LightManager), nameof(LightManager.UpdateObstructVision))]
    private static void Sight(LightManager __instance, ref Vector2 lookAtPosition)
    {
        if (Subject is not { } bot || LightManager.ViewTarget != bot || __instance != GameMain.LightManager) return;
        lookAtPosition = bot.CursorWorldPosition;
        // Skip the helmet cone only. The game still computes line of sight from the bot.
        __instance.ObstructVisionAmount = Exposure.Original ? bot.ObstructVisionAmount : 0f;
    }

    // Also restore on draw failures. The next update must use the player's screen-to-world mapping.
    [HarmonyFinalizer, HarmonyPatch(typeof(GameScreen), nameof(GameScreen.Draw))]
    private static void Restore(Saved __state)
    {
        var camera = __state.Camera;
        if (camera == null) return;
        Subject = __state.PreviousSubject;
        LightManager.ViewTarget = __state.LightTarget;
        GameMain.LightManager.ObstructVisionAmount = __state.Obstruction;
        camera.Position = __state.Position;
        Prev(camera) = __state.Previous;
        camera.UpdateTransform(true, false);
    }
}
