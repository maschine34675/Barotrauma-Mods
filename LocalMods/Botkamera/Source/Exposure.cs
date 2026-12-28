using System.Reflection.Emit;
using Barotrauma;
using Barotrauma.Lights;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Botkamera;

[HarmonyPatch(typeof(LightManager), nameof(LightManager.RenderLightMap))]
internal static class Exposure
{
    private enum Mode { Auto, Bright, Original }
    private static Mode mode;
    private static BlendState? minimum;
    private static bool failed;

    internal static bool Original => mode == Mode.Original;
    internal static string Label => $"View · {mode}";
    internal static void Next() => mode = mode switch
    {
        Mode.Auto => Mode.Bright,
        Mode.Bright => Mode.Original,
        _ => Mode.Auto
    };

    internal static void Reset()
    {
        minimum?.Dispose();
        minimum = null;
        failed = false;
        mode = Mode.Auto;
    }

    // The light map discards its contents when rebound. Draw after the last batch ends
    // while the map is still bound, before the game resets its target and blend state.
    [HarmonyTranspiler]
    private static IEnumerable<CodeInstruction> InsertLight(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var end = AccessTools.Method(typeof(SpriteBatch), nameof(SpriteBatch.End), Type.EmptyTypes);
        var reset = AccessTools.Method(typeof(GraphicsDevice), nameof(GraphicsDevice.SetRenderTarget),
            new[] { typeof(RenderTarget2D) });
        for (int i = code.Count - 4; i >= 0; i--)
        {
            if (!code[i].Calls(end) || code[i+1].opcode != OpCodes.Ldarg_1 ||
                code[i+2].opcode != OpCodes.Ldnull || !code[i+3].Calls(reset)) continue;
            code.InsertRange(i + 1, new[]
            {
                new CodeInstruction(OpCodes.Ldarg_0), // LightManager
                new CodeInstruction(OpCodes.Ldarg_2), // SpriteBatch
                new CodeInstruction(OpCodes.Ldarg_3), // Camera
                new CodeInstruction(OpCodes.Call, AccessTools.Method(typeof(Exposure), nameof(Draw)))
            });
            return code;
        }
        Plugin.Warn("Light map unavailable. The camera will use the original lighting.");
        return code;
    }

    private static void Draw(LightManager manager, SpriteBatch batch, Camera camera)
    {
        if (View.Subject is not { } bot || Original || failed || LightManager.ViewTarget != bot ||
            manager != GameMain.LightManager || camera != GameMain.GameScreen?.Cam) return;
        try
        {
            float zoom = camera.Zoom * manager.LightMap.Width / camera.Resolution.X;
            DrawFloor(batch, LightSource.LightTexture, zoom, bot.CurrentHull == null);
        }
        catch (Exception ex)
        {
            failed = true;
            Plugin.Warn($"Extra lighting disabled. {ex.Message}");
        }
    }

    internal static void DrawFloor(SpriteBatch batch, Texture2D texture, float zoom, bool outside)
    {
        if (Original) return;
        // Per-channel maximum preserves brighter lights and leaves the alpha mask intact.
        minimum ??= new BlendState
        {
            ColorBlendFunction = BlendFunction.Max,
            ColorSourceBlend = Blend.One,
            ColorDestinationBlend = Blend.One,
            ColorWriteChannels = ColorWriteChannels.Red | ColorWriteChannels.Green | ColorWriteChannels.Blue
        };
        var (tint, radius) = mode == Mode.Bright
            ? (new Color(132, 140, 146), outside ? 1650f : 950f)
            : outside ? (new Color(104, 115, 120), 1300f) : (new Color(70, 80, 86), 650f);
        var viewport = batch.GraphicsDevice.Viewport;
        var center = new Vector2(viewport.Width * .5f, viewport.Height * .5f);
        var origin = new Vector2(texture.Width * .5f, texture.Height * .5f);
        batch.Begin(SpriteSortMode.Deferred, minimum, SamplerState.LinearClamp);
        try
        {
            batch.Draw(texture, center, null, tint, 0f, origin, radius * zoom / origin.X, SpriteEffects.None, 0f);
        }
        finally { batch.End(); }
    }
}
