using System.Runtime.CompilerServices;
using Barotrauma;
using Barotrauma.Items.Components;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Reanimationsserum;

[HarmonyPatch]
internal static class Injector
{
    private static readonly Identifier Serum = new("reanimationsserum");
    private static readonly ConditionalWeakTable<Character, object> UsedThisPress = new();
    private static readonly object Used = new();

    // Control calls Use each frame while Shoot is down. A mouse "hit" occurs only
    // on release, when Use no longer runs. Reset here even if the dose is gone.
    [HarmonyPrefix, HarmonyPatch(typeof(Character), nameof(Character.Control))]
    private static void ResetOnRelease(Character __instance)
    {
        if (UsedThisPress.TryGetValue(__instance, out _) && !__instance.IsKeyDown(InputType.Shoot))
        {
            UsedThisPress.Remove(__instance);
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(Holdable), nameof(Holdable.Use))]
    private static void Use(Holdable __instance, Character? character, ref bool __result)
    {
        if (!__result || __instance.Item.Prefab.Identifier != Serum) { return; }
        __result = false;
#if !SERVER
        // Multiplayer clients only send normal use input. The server applies the dose.
        if (GameMain.NetworkMember != null) { return; }
#endif
        if (character is not { IsPlayer: true, CanInteract: true, IsDead: false } ||
            !character.IsKeyDown(InputType.Aim) || !character.IsKeyDown(InputType.Shoot) ||
            UsedThisPress.TryGetValue(character, out _)) { return; }
        var item = __instance.Item;
        if (item.Removed || item.Condition <= 0 || !character.HeldItems.Contains(item) ||
            Entity.Spawner is not { } spawner || spawner.IsInRemoveQueue(item) ||
            GameMain.GameSession is not { } session) { return; }

        UsedThisPress.Add(character, Used);
        var target = FindTarget(session, character);
        if (target == null)
        {
#if !SERVER
            GUI.AddMessage("Stand within 2 m of a fallen crew bot and aim at the body.",
                new Color(255, 195, 115), 2f);
#endif
            return;
        }

        // Reviving changes the session's casualty set. Finish selecting before calling it.
        target.Revive(removeAllInjuries: true, createNetworkEvent: true);
        if (target.IsDead || target.Removed) { return; }
        spawner.AddItemToRemoveQueue(item);
        __result = true;
        Recovery.SetRecoveryHealth(target);
#if !SERVER
        GUI.AddMessage($"{target.Name} revived · Treat blood loss",
            new Color(122, 245, 196), 4f);
#endif
    }

    private static Character? FindTarget(GameSession session, Character user)
    {
        if (session.CrewManager is not { } crew) { return null; }
        Character? best = null;
        float score = float.PositiveInfinity;
        foreach (var bot in session.Casualties)
        {
            if (bot.Removed || !Casualties.IsCrewBot(bot, user) || Entity.Spawner.IsInRemoveQueue(bot) ||
                !crew.GetCharacterInfos(false).Contains(bot.Info)) { continue; }
            // Use world coordinates on both sides of an airlock. Keep the game's
            // visibility and selection checks, including walls and closed doors.
            Vector2 torso = bot.AnimController.MainLimb?.WorldPosition ?? bot.WorldPosition;
            if (Vector2.DistanceSquared(torso, user.WorldPosition) > 200f * 200f ||
                !user.CanInteractWith(bot, 200f, checkVisibility: true, skipDistanceCheck: true)) { continue; }
#if SERVER
            // Remote input sends an angle, not the mouse distance.
            Vector2 origin = user.AimRefPosition + (user.Submarine?.Position ?? Vector2.Zero);
            Vector2 axis = user.CursorWorldPosition - origin;
            if (axis.LengthSquared() < 1f) { continue; }
            axis.Normalize();
            Vector2 offset = torso - origin;
            float along = Vector2.Dot(axis, offset);
            if (along < 0) { continue; }
            float distance = (offset - axis * along).LengthSquared();
            if (distance > 60f * 60f) { continue; }
            distance += along * 0.1f;
#else
            Vector2 cursor = user.CursorWorldPosition;
            float distance = Vector2.DistanceSquared(torso, cursor);
            // A prone character's head or feet may be well away from its collider.
            if (bot.AnimController.Limbs is { } limbs)
            {
                foreach (var limb in limbs)
                {
                    if (limb.IsSevered || limb.Disabled) { continue; }
                    distance = Math.Min(distance, Vector2.DistanceSquared(limb.WorldPosition, cursor));
                }
            }
            if (distance > 90f * 90f) { continue; }
#endif
            if (distance < score) { best = bot; score = distance; }
        }
        return best;
    }
}
