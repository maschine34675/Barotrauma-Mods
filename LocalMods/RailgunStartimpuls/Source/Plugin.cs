using System.Reflection.Emit;
using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Plugins;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace RailgunStartimpuls;

public sealed class Plugin : IBarotraumaPlugin
{
    public void Init()
    {
        var provider = PluginServiceProvider.GetService<IHarmonyProvider>();
        try { provider.PatchAll(); }
        catch
        {
            // Keep the launch, movement and network changes together on version mismatches.
            provider.GetHarmony().UnpatchSelf();
            throw;
        }
    }
    public void OnContentLoaded() { }
    public void Dispose() { } // Barotrauma owns and removes the Harmony patches.
}

[HarmonyPatch]
internal static class RailgunSpeed
{
    private static readonly Identifier Railgun = new("railgun");
    private static readonly Identifier RailAmmo = new("railgunammo");
    private const float StandardSetting = 80f;
    private const float StandardSpeed = 60.8f;
    private const float BodyLimit = 64f;
    private const float MaxSpeed = 120f; // Two simulation units per fixed 1/60 s step.

    private static bool IsShell(Item item) => item.Prefab is { } prefab && prefab.Tags.Contains(RailAmmo);

    private static float LaunchLimit(float original, Projectile projectile)
    {
        if (projectile.Launcher is not { } launcher || launcher.Prefab.Identifier != Railgun ||
            launcher.GetComponent<Turret>() is not { } turret || !IsShell(projectile.Item))
            return original;
        float setting = turret.LaunchImpulse;
        if (!float.IsFinite(setting) || setting <= StandardSetting) return original;
        return Math.Min(MaxSpeed, original * (setting / StandardSetting));
    }

    // Only called when the original UpdateTransform would have clipped a component.
    // Preserve the current velocity (including drag and collisions), never reaccelerate.
    private static void ApplyItemLimit(PhysicsBody body, Vector2 vanillaValue)
    {
        if (body.FarseerBody.IsBullet && body.UserData is Item item &&
            item.GetComponent<Projectile>() is { IsActive: true, IsStuckToTarget: false } projectile &&
            LaunchLimit(StandardSpeed, projectile) > StandardSpeed)
        {
            body.LinearVelocity = Vector2.Clamp(body.LinearVelocity, new Vector2(-MaxSpeed), new Vector2(MaxSpeed));
            return;
        }
        body.LinearVelocity = vanillaValue;
    }

    // Packet range must depend on immutable prefab data shared by both peers.
    // Flight state and launcher references are not guaranteed to arrive together.
    private static float PacketLimit(float original, PhysicsBody body) =>
        body.UserData is Item item && IsShell(item) ? MaxSpeed : original;

    [HarmonyTranspiler, HarmonyPatch(typeof(Projectile), "DoLaunch")]
    private static IEnumerable<CodeInstruction> Launch(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var apply = AccessTools.Method(typeof(PhysicsBody), nameof(PhysicsBody.ApplyLinearImpulse),
            [typeof(Vector2), typeof(float)]);
        int call = code.FindIndex(i => i.Calls(apply));
        if (call < 1 || !IsFloat(code[call - 1], StandardSpeed))
            throw new InvalidOperationException("Railgun Launch Impulse could not recognize DoLaunch in this game version.");
        code.InsertRange(call, [new CodeInstruction(OpCodes.Ldarg_0),
            CodeInstruction.Call(typeof(RailgunSpeed), nameof(LaunchLimit))]);
        return code;
    }

    [HarmonyTranspiler, HarmonyPatch(typeof(Item), nameof(Item.UpdateTransform))]
    private static IEnumerable<CodeInstruction> Movement(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        var setter = AccessTools.PropertySetter(typeof(PhysicsBody), nameof(PhysicsBody.LinearVelocity));
        int pos = code.FindLastIndex(i => i.Calls(setter));
        if (pos < 4 || code[pos - 1].opcode != OpCodes.Newobj ||
            !IsFloat(code[pos - 3], BodyLimit) || !IsFloat(code[pos - 4], -BodyLimit))
            throw new InvalidOperationException("Railgun Launch Impulse could not recognize UpdateTransform in this game version.");
        code[pos].opcode = OpCodes.Call;
        code[pos].operand = AccessTools.Method(typeof(RailgunSpeed), nameof(ApplyItemLimit));
        return code;
    }

#if SERVER
    [HarmonyTranspiler, HarmonyPatch(typeof(PhysicsBody), nameof(PhysicsBody.ServerWrite))]
#else
    [HarmonyTranspiler, HarmonyPatch(typeof(PhysicsBody), nameof(PhysicsBody.ClientRead))]
#endif
    private static IEnumerable<CodeInstruction> Positions(IEnumerable<CodeInstruction> instructions)
    {
        var code = instructions.ToList();
        if (code.Count < 2 || !IsFloat(code[0], BodyLimit) || code[1].opcode != OpCodes.Stloc_0)
            throw new InvalidOperationException("Railgun Launch Impulse encountered an unexpected position format.");
        code.InsertRange(1, [new CodeInstruction(OpCodes.Ldarg_0),
            CodeInstruction.Call(typeof(RailgunSpeed), nameof(PacketLimit))]);
        return code;
    }

    private static bool IsFloat(CodeInstruction instruction, float value) =>
        instruction.opcode == OpCodes.Ldc_R4 && instruction.operand is float f && f == value;
}
