using System.Globalization;
using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Plugins;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Taucherlicht;

public sealed class Plugin : IBarotraumaPlugin
{
    public void Init() => PluginServiceProvider.GetService<IHarmonyProvider>().PatchAll();
    public void OnContentLoaded() { }
    public void Dispose() { }
}

[HarmonyPatch]
internal static class DiverLight
{
    private static readonly Identifier Searchlight = new("searchlight");
    private static readonly Identifier DiveTag = new("diverlight");
    private static readonly Identifier LegacyDiveTag = new("taucherlicht");

    private static Submarine? ActiveBoat(Item lamp) =>
        lamp.Prefab.Identifier == Searchlight &&
        GameMain.GameSession is { IsRunning: true, RoundEnding: false } &&
        Submarine.MainSub is { Info.IsPlayer: true } main ? main : null;

    private static Turret? DiverHead(Item lamp, Submarine main)
    {
        if (lamp.Prefab.Identifier != Searchlight || lamp.Submarine != main ||
            lamp.Removed || (!lamp.HasTag(DiveTag) && !lamp.HasTag(LegacyDiveTag))) return null;
        return lamp.GetComponent<Turret>() is { AutoOperate: false } head ? head : null;
    }

    // A wired switch can otherwise turn the beam back on after the item update.
    // Do not interfere with direction, colour, power or unmarked lights.
    private static bool AutomaticSwitch(Item lamp) =>
        ActiveBoat(lamp) is { } main && DiverHead(lamp, main) != null;

    [HarmonyPrefix, HarmonyPatch(typeof(LightComponent), nameof(LightComponent.ReceiveSignal))]
    private static bool AllowLightSignal(LightComponent __instance, Connection connection) =>
        connection.Name is not ("toggle" or "set_state") || !AutomaticSwitch(__instance.Item);

    [HarmonyPrefix, HarmonyPatch(typeof(Turret), nameof(Turret.ReceiveSignal))]
    private static bool AllowHeadSignal(Turret __instance, Connection connection) =>
        connection.Name is not ("toggle_light" or "set_light") || !AutomaticSwitch(__instance.Item);

    // Item updates still run while the light component itself is off.
    [HarmonyPrefix, HarmonyPatch(typeof(Item), nameof(Item.Update))]
    private static void BeforeItemUpdate(Item __instance)
    {
        if (ActiveBoat(__instance) is { } main)
            Step(__instance, main, Character.CharacterList);
    }

    internal static void Step(Item lamp, Submarine main, IEnumerable<Character> crew)
    {
        if (DiverHead(lamp, main) is not { } head ||
            lamp.GetComponent<LightComponent>() is not { } light) return;
        var direction = FindDiver(lamp, main, crew, head, light.Range, out bool manual);

        // Use the stock switch for power consumption and network state changes.
        // Periscope users can steer, but looking through it never turns the beam on.
        if (light.IsOn != direction.HasValue) light.IsOn = direction.HasValue;
        if (manual || direction is not float angle) return;
        if (lamp.Connections?.Find(pin => pin.Name == "position_in") is not { } input) return;
        var bearing = new Signal { value = angle.ToString("0.###", CultureInfo.InvariantCulture), strength = 1f };
        head.ReceiveSignal(bearing, input);
    }

    private static float? FindDiver(Item lamp, Submarine main, IEnumerable<Character> crew,
        Turret head, float range, out bool manual)
    {
        manual = head.User?.ViewTarget == lamp;
        if (!(lamp.Condition > 0 && range > 0) || !float.IsFinite(range)) return null;
        var limits = head.RotationLimits;
        float span = limits.Y - limits.X;
        if (!(span > 0) || !float.IsFinite(span)) return null;
        float middle = (limits.X + limits.Y) * 0.5f;
        var origin = head.GetTransformedBarrelWorldPosition();
        float nearestSquared = range * range;
        float? direction = null;
        int selectedId = int.MaxValue;
        foreach (var diver in crew)
        {
            if (diver.Removed || diver.IsDead) continue;
            if (diver.ViewTarget == lamp) manual = true;
            if (!diver.IsPlayer || !diver.IsHuman ||
                diver.TeamID != main.TeamID || diver.CurrentHull != null || !diver.InWater)
                continue;
            Vector2 offset = diver.WorldPosition - origin;
            float distance = offset.LengthSquared();
            if (!float.IsFinite(distance) || distance < 1f || distance > nearestSquared ||
                (distance == nearestSquared && diver.ID >= selectedId)) continue;

            // position_in uses clockwise degrees. World Y increases upwards.
            float degrees = MathHelper.ToDegrees(MathF.Atan2(-offset.Y, offset.X));
            if (degrees < 0) degrees += 360f;
            float difference = MathF.IEEERemainder(degrees - middle, 360f);
            if (MathF.Abs(difference) > span * 0.5f + 0.001f) continue;

            direction = degrees;
            selectedId = diver.ID;
            nearestSquared = distance;
        }

        return direction;
    }
}
