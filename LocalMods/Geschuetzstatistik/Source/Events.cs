using System.Reflection;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;

namespace Geschuetzstatistik;

// Each damage callback must be inside a launch, collision or explosion.
// The game's LastDamageSource can persist across unrelated damage events.
[HarmonyPatch(typeof(Turret), "Launch")]
internal static class LaunchEvent
{
    [HarmonyPrefix]
    private static void Begin(Turret __instance, Item? projectile, out Shot? __state)
    {
        __state = Tracker.Current;
        // Hitscan and cutting lasers can hit before Launch returns.
        Tracker.Current = Tracker.Launch(__instance.Item, projectile);
    }

    [HarmonyFinalizer]
    private static void End(Shot? __state) => Tracker.Current = __state;
}

[HarmonyPatch(typeof(Projectile), "HandleProjectileCollision")]
internal static class ImpactEvent
{
    [HarmonyPrefix]
    private static void Begin(Projectile __instance, out Shot? __state)
    {
        __state = Tracker.Current;
        Tracker.Current = Tracker.Resolve(__instance.Item);
    }

    [HarmonyFinalizer]
    private static void End(Shot? __state) => Tracker.Current = __state;
}

[HarmonyPatch(typeof(Explosion), "DamageCharacters")]
internal static class BlastEvent
{
    [HarmonyPrefix]
    private static void Begin(Entity? damageSource, out Shot? __state)
    {
        __state = Tracker.Current;
        Tracker.Current = Tracker.Resolve(damageSource as Item);
    }

    [HarmonyFinalizer]
    private static void End(Shot? __state) => Tracker.Current = __state;
}

// Flak fragments are created asynchronously. The spawn callback still owns a
// reference to their parent when the original projectile has already expired.
[HarmonyPatch]
internal static class FragmentEvent
{
    [HarmonyTargetMethods]
    private static IEnumerable<MethodBase> Callbacks()
    {
        foreach (Type t in typeof(StatusEffect).GetNestedTypes(BindingFlags.NonPublic))
        {
            if (AccessTools.Field(t, "parentItem")?.FieldType != typeof(Item)) { continue; }
            foreach (var m in AccessTools.GetDeclaredMethods(t))
            {
                if (m.Name.StartsWith("<SpawnItem>b__", StringComparison.Ordinal) &&
                    m.GetParameters() is [{ ParameterType: var type }] && type == typeof(Item))
                { yield return m; }
            }
        }
    }

    [HarmonyPrefix]
    private static void Link(Item? ___parentItem, Item __0) => Tracker.Link(___parentItem, __0);
}

[HarmonyPatch(typeof(RepairTool), "ApplyStatusEffectsOnTarget")]
internal static class LaserContact
{
    [HarmonyPrefix]
    private static void Contact(RepairTool __instance, ActionType actionType, Character? character)
    {
        // Some beam modules only inflict damage at intervals while in contact.
        if (Tracker.Current is { Gun.Beam: true } shot && actionType == ActionType.OnUse &&
            __instance.Item == shot.Gun.Weapon && Tracker.IsTarget(character)) { shot.Hit(); }
    }
}

[HarmonyPatch(typeof(Character), nameof(Character.DamageLimb))]
internal static class DamageEvent
{
    private readonly record struct Before(Shot? Shot, float Health);

    [HarmonyPrefix]
    private static void Begin(Character __instance, out Before __state) =>
        __state = Tracker.Current is { } shot && Tracker.IsTarget(__instance)
            ? new Before(shot, __instance.Vitality) : default;

    [HarmonyPostfix]
    private static void End(Character __instance, Before __state)
    {
        if (__state.Shot is { } shot)
        {
            shot.Record(__state.Health - __instance.Vitality, __instance.IsDead);
        }
    }
}
