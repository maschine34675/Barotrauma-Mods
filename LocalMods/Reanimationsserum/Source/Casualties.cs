using Barotrauma;
using Barotrauma.Plugins;
using HarmonyLib;
using Microsoft.Xna.Framework;
#if !SERVER
using Microsoft.Xna.Framework.Graphics;
#endif

namespace Reanimationsserum;

internal static class Casualties
{
    // Called only for members of GameSession.Casualties. The AI can be inactive in death.
    internal static bool IsCrewBot(Character bot, Character? viewer) =>
        bot.IsDead && bot.Info != null && bot.IsHuman && bot.AIController is HumanAIController &&
        !bot.IsPlayer && bot.IsOnPlayerTeam && (viewer == null || bot.TeamID == viewer.TeamID);

#if !SERVER
    internal static IDebugConsole Console = null!;
    private static double hideAt;
    private static readonly Color Marker = new(255, 169, 97);

    internal static void Reset() => hideAt = 0;

    internal static void Show(string[] args)
    {
        Reset();
        if (args.Length != 0)
        {
            bool off = args[0].Equals("off", StringComparison.OrdinalIgnoreCase)
                || args[0].Equals("aus", StringComparison.OrdinalIgnoreCase);
            Console.NewMessage(off ? "Markers hidden." : "Use fallenbots or fallenbots off.");
            return;
        }

        var viewer = Character.Controlled;
        if (GameMain.GameSession is not { } session || (viewer == null && GameMain.NetworkMember != null))
        {
            Console.NewMessage("Run this command as a crew member during a round.");
            return;
        }

        int found = 0, visible = 0;
        foreach (var bot in session.Casualties.Where(b => IsCrewBot(b, viewer)).OrderBy(b => b.Name))
        {
            Console.NewMessage(Describe(bot, viewer), Marker);
            found++;
            if (!bot.Removed) { visible++; }
        }
        if (found == 0) { Console.NewMessage("No fallen crew bots recorded this round."); }
        if (visible == 0 || viewer == null) { return; }
        hideAt = Timing.TotalTimeUnpaused + 60;
        Console.NewMessage("Bodies marked for 60 seconds. Use fallenbots off to hide the markers.");
    }

    internal static string Describe(Character bot, Character? viewer)
    {
        if (bot.Removed) { return $"{bot.Name} · Body no longer present"; }
        var room = bot.CurrentHull?.DisplayName?.Value;
        var place = bot.CurrentHull == null ? "Outside" :
            string.IsNullOrWhiteSpace(room) ? "Inside" : room;
        if (bot.Submarine?.Info?.Name is { Length: > 0 } sub) { place = $"{sub} · {place}"; }
        if (viewer == null) { return $"{bot.Name} · {place}"; }
        Vector2 delta = (bot.WorldPosition - viewer.WorldPosition) * 0.01f;
        string direction = delta.LengthSquared() < 1f ? "next to you" : Direction(delta);
        return FormattableString.Invariant($"{bot.Name} · {place} · {delta.Length():0.#} m {direction}");
    }

    private static string Direction(Vector2 v) =>
        ((int)MathF.Round(MathF.Atan2(v.Y, v.X) * 4f / MathF.PI) & 7) switch
        {
            0 => "right", 1 => "up and right", 2 => "up", 3 => "up and left",
            4 => "left", 5 => "down and left", 6 => "down", _ => "down and right"
        };

    [HarmonyPatch(typeof(CharacterHUD), nameof(CharacterHUD.Draw))]
    private static class Markers
    {
        [HarmonyPostfix]
        private static void Draw(SpriteBatch spriteBatch, Character character, Camera cam)
        {
            if (Timing.TotalTimeUnpaused >= hideAt || character != Character.Controlled ||
                GameMain.GameSession is not { } session ||
                GUIStyle.CorpseIcon?.Value?.Sprite is not { } icon) { return; }
            foreach (var bot in session.Casualties)
            {
                if (bot.Removed || !IsCrewBot(bot, character)) { continue; }
                GUI.DrawIndicator(spriteBatch, bot.WorldPosition + new Vector2(0, 80), cam,
                    new Barotrauma.Range<float>(0, float.MaxValue), icon, Marker,
                    scaleMultiplier: 0.65f, overrideAlpha: 0.9f, label: bot.Name);
            }
        }
    }
#endif
}
