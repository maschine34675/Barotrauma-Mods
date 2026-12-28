using Barotrauma;
using HarmonyLib;
using Microsoft.Xna.Framework;
using Microsoft.Xna.Framework.Graphics;

namespace Crewmonitor;

[HarmonyPatch]
internal static class Monitor
{
    private sealed class Entry
    {
        public readonly CrewVitals History = new();
        public Vitals? Current;
        public double WarnUntil;
        public double SoundAllowedAt;
    }

    private static readonly Dictionary<Character, Entry> Crew = new();
    private static readonly List<Vitals> Alerts = new();
    private static CrewManager? manager;
    private static GUIListBox? list;
    private static Character? player;
    private static double nextSample;
    private static double nextSound;
    private static Vitals? hovered;
    private static Rectangle hoveredRow;

    internal static void Clear()
    {
        manager = null;
        list = null;
        player = null;
        hovered = null;
        Crew.Clear();
        Alerts.Clear();
        nextSample = nextSound = 0;
    }

    private static bool InGame => GameMain.GameScreen != null && Screen.Selected == GameMain.GameScreen
        && !GUI.DisableHUD && !GUI.DisableUpperHUD && !GUI.PauseMenuOpen && !GUI.SettingsMenuOpen;

    [HarmonyPostfix, HarmonyPatch(typeof(CrewManager), nameof(CrewManager.AddToGUIUpdateList))]
    private static void Update(CrewManager __instance, GUIListBox ___crewList)
    {
        hovered = null;
        if (GameMain.GameSession?.CrewManager != __instance || !InGame) return;
        if (manager != __instance) Clear();
        manager = __instance;
        list = ___crewList;
        var controlled = Character.Controlled;
        if (controlled == null || controlled.Removed || controlled.IsDead)
        {
            Clear();
            return;
        }
        double now = Timing.TotalTimeUnpaused;
        if (player == controlled && now < nextSample) return;
        player = controlled;
        nextSample = now + 0.25;
        var present = new HashSet<Character>();
        Alerts.Clear();
        bool playSound = false;
        foreach (var character in __instance.GetCharacters())
        {
            // An unconscious crew member can have a temporarily disabled AI controller.
            if (character == controlled || character.Removed || character.IsDead || character.IsPlayer
                || character.TeamID != controlled.TeamID || !character.IsHuman
                || character.AIController is not HumanAIController) continue;
            if (!present.Add(character)) continue;
            if (!Crew.TryGetValue(character, out var entry)) Crew[character] = entry = new Entry();
            var old = entry.Current;
            var bot = entry.History.Sample(character, now);
            entry.Current = bot;
            if (bot.Severity == Severity.Critical)
            {
                if (old?.Severity != Severity.Critical && now >= entry.SoundAllowedAt)
                {
                    playSound = true;
                    entry.SoundAllowedAt = now + 12;
                }
                Alerts.Add(bot);
            }
            else if (bot.Severity == Severity.Warning)
            {
                if (old == null || old.Severity == Severity.Stable || (bot.RapidLoss && !old.RapidLoss)
                    || (bot.OxygenLow && !old.OxygenLow) || (bot.Bleeding && !old.Bleeding)
                    || (bot.Poisoned && !old.Poisoned))
                    entry.WarnUntil = now + 8;
                if (entry.WarnUntil > now) Alerts.Add(bot);
            }
        }
        foreach (var previous in Crew.Keys.Where(c => !present.Contains(c)).ToArray()) Crew.Remove(previous);
        if (playSound && Plugin.Sound.Value && now >= nextSound)
        {
            nextSound = now + 2;
            SoundPlayer.PlayUISound(GUISoundType.UIMessage);
        }
    }

    [HarmonyPostfix, HarmonyPatch(typeof(GUIListBox), "Draw")]
    private static void Rows(GUIListBox __instance, SpriteBatch spriteBatch)
    {
        if (__instance != list || manager?.IsCrewMenuOpen != true || !__instance.Visible || !InGame) return;
        var clip = __instance.Content.Rect;
        var mouse = PlayerInput.MousePosition.ToPoint();
        foreach (var row in __instance.Content.Children)
        {
            if (!row.Visible || row.UserData is not Character character || !Crew.TryGetValue(character, out var entry)
                || entry.Current is not { } bot || !row.Rect.Intersects(clip)) continue;
            var name = row.FindChild("name", recursive: true);
            if (name == null || !name.Visible) continue;
            if (!Plugin.InjuredOnly.Value || bot.Severity != Severity.Stable)
                CrewPanel.DrawRow(spriteBatch, name.Rect, clip, bot, Timing.TotalTimeUnpaused);
            if (name.Rect.Contains(mouse) && clip.Contains(mouse) && !CrewManager.IsCommandInterfaceOpen)
            {
                hovered = bot;
                hoveredRow = row.Rect;
            }
        }
    }

    [HarmonyPrefix, HarmonyPatch(typeof(GUI), "DrawCursor")]
    private static void Overlay(SpriteBatch spriteBatch)
    {
        if (manager == null) return;
        if (GameMain.GameSession?.CrewManager != manager)
        {
            Clear();
            return;
        }
        if (!InGame || player == null || player != Character.Controlled || GUIStyle.SmallFont == null) return;
        int w = GameMain.GraphicsWidth, h = GameMain.GraphicsHeight;
        int pad = Math.Max(4, GUI.IntScale(8));
        int line = (int)Math.Ceiling(GUIStyle.SmallFont.LineHeight);
        if (w < 8 * pad || h < 5 * line + 4 * pad) return;
        if (Alerts.Count > 0)
        {
            int critical = Alerts.Count(a => a.Severity == Severity.Critical);
            int index = (int)(Timing.TotalTimeUnpaused / 4) % (critical > 0 ? critical : Alerts.Count);
            var alert = critical > 0 ? Alerts.Where(a => a.Severity == Severity.Critical).ElementAt(index) : Alerts[index];
            int width = Math.Min(w - 2 * pad, Math.Max(GUI.IntScale(320), 19 * line));
            int y = Math.Max(pad, HUDLayoutSettings.ButtonAreaTop.Bottom + pad);
            int height = 2 * line + 2 * pad;
            var area = new Rectangle(w - width - pad, Math.Min(h - height - pad, y), width, height);
            CrewPanel.DrawWarning(spriteBatch, area, alert, (critical > 0 ? critical : Alerts.Count) - 1);
        }
        if (hovered != null && manager.IsCrewMenuOpen)
        {
            int width = Math.Min(w - 2 * pad, Math.Max(GUI.IntScale(320), 19 * line));
            int height = (hovered.Details.Length == 0 ? 2 : 5) * line + 2 * pad;
            int left = Math.Clamp(hoveredRow.Right + pad, pad, w - width - pad);
            int top = Math.Clamp(hoveredRow.Center.Y - height / 2, pad, h - height - pad);
            CrewPanel.DrawDetails(spriteBatch, new Rectangle(left, top, width, height), hovered);
            hovered = null;
        }
    }
}
