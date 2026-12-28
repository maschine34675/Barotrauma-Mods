using Barotrauma;
using Microsoft.Xna.Framework;

namespace Gruppenbefehle;

internal static class Orders
{
    // CharacterInfo.CurrentOrders contains the manual orders, separate from transient AI objectives.
    private static readonly Dictionary<Character, Order[]> Before = new();
    internal static void Clear() => Before.Clear();
    internal static bool HasBackup(Character bot) => Before.ContainsKey(bot);
    internal static bool IsMovement(Order order) => order.Identifier == "follow" || order.Identifier == "wait"
        || order.Identifier == "return" || order.Identifier == "prepareforexpedition";

    internal static OrderTarget PointAtCursor(Character giver)
    {
        Vector2 world = GameMain.GameScreen.Cam.ScreenToWorld(PlayerInput.MousePosition);
        return new OrderTarget(world, Hull.FindHull(world, giver.CurrentHull, true, true), false);
    }

    internal static Order Make(string id, Character giver, OrderTarget? point = null)
    {
        var prefab = OrderPrefab.Prefabs[id];
        return point == null ? new Order(prefab, null, null, giver) : new Order(prefab, point, giver);
    }

    private static bool Valid(Order o) => o.TargetEntity is not { Removed: true }
        && o.TargetEntity is not Character { IsDead: true } && o.TargetPosition?.Hull is not { Removed: true }
        && (o.Identifier != "follow" || o.OrderGiver is { Removed: false, IsDead: false })
        && o.IsOptionValid(o.Option);

    // The game can revoke a matching station order from a different crew member.
    // Leave that crew member alone if the station was reassigned during the excursion.
    private static bool StationTaken(Character bot, Order o)
    {
        if (o.Category != OrderCategory.Operate || !o.AutoDismiss || o.TargetEntity == null) return false;
        if (GameMain.GameSession?.CrewManager is not { } crew) return true;
        return crew.GetCharacters().Any(other => other != bot && !other.Removed &&
            !other.IsDead && other.TeamID == bot.TeamID && other.CurrentOrders != null &&
            other.CurrentOrders.Any(active => active.TargetEntity == o.TargetEntity && active.Identifier == o.Identifier));
    }

    private static bool Same(Order a, Order b) => a.Identifier == b.Identifier && a.Option == b.Option
        && a.TargetEntity == b.TargetEntity && a.TargetItemComponent == b.TargetItemComponent
        && a.WallSectionIndex == b.WallSectionIndex && a.TargetPosition == b.TargetPosition;

    internal static bool Apply(Character bot, Order template)
    {
        var saved = bot.CurrentOrders.OrderByDescending(o => o.ManualPriority).Select(o => o.Clone()).ToArray();
        // Keep the first snapshot across follow -> wait -> return and across overlapping selections.
        Before.TryAdd(bot, saved);
        var order = template.WithManualPriority(CharacterInfo.HighestManualOrderPriority);
        bot.SetOrder(order, isNewOrder: true, speak: false, force: false);
        return bot.CurrentOrders.Any(o => Same(o, order) && o.OrderGiver == order.OrderGiver);
    }

    internal static bool Restore(Character bot, Character giver, out int skipped)
    {
        skipped = 0;
        if (!Before.TryGetValue(bot, out var saved)) return false;
        // A single dismissal clears both the visible queue and the AI order list. Reissue
        // in reverse so the original left-to-right priorities are preserved on insertion.
        var valid = saved.Where(o => Valid(o) && !StationTaken(bot, o)).ToArray();
        skipped = saved.Length - valid.Length;
        var dismiss = Make("dismissed", giver);
        bot.SetOrder(dismiss, isNewOrder: false, speak: false, force: true);
        foreach (var original in valid.Reverse())
        {
            var order = original.WithManualPriority(CharacterInfo.HighestManualOrderPriority);
            if (order.OrderGiver is { Removed: true } or { IsDead: true }) order = order.WithOrderGiver(giver);
            bot.SetOrder(order, isNewOrder: false, speak: false, force: true);
        }
        if (bot.CurrentOrders.Count != valid.Length || !bot.CurrentOrders.OrderByDescending(o => o.ManualPriority)
                .Zip(valid).All(pair => Same(pair.First, pair.Second))) return false;
        Before.Remove(bot);
        return true;
    }

    internal static void Send(Character[] targets, Order? template)
    {
        if (Character.Controlled is not { } giver || !Groups.InGame || !CrewManager.CanIssueOrders
            || giver.IsUnconscious || giver.IsDead)
        {
            Panel.Notify("Orders are unavailable right now.", true);
            return;
        }
        bool restore = template == null;
        int count = 0, failed = 0, skipped = 0, total = 0;
        foreach (var bot in targets)
        {
            if (restore && !HasBackup(bot)) continue;
            total++;
            try
            {
                if (!Groups.Eligible(bot) || bot.IsUnconscious || !bot.IsBot || !bot.CanHearCharacter(giver))
                { failed++; continue; }
                if (restore)
                {
                    if (Restore(bot, giver, out int lost)) count++; else failed++;
                    skipped += lost;
                }
                else if (Apply(bot, template!)) count++;
                else failed++;
            }
            catch (Exception ex) { failed++; Plugin.Warn("Order for " + bot.Name, ex); }
        }
        string action = restore ? "Orders restored" :
            template!.TargetPosition != null ? "Rally" :
            template.Identifier == "follow" ? "Follow" : template.Identifier == "wait" ? "Wait" :
            template.Identifier == "return" ? "Return to sub" : "Prepare for expedition";
        string info = total == 0 ? (restore ? "No previous orders saved for this selection." : "No bots selected.")
            : $"{action} · {count}/{total} bots";
        if (failed > 0) info += $" · {failed} unconfirmed";
        if (skipped > 0) info += $" · Orders unavailable · {skipped}";
        Panel.Notify(info, failed > 0 || skipped > 0 || total == 0);
    }
}
