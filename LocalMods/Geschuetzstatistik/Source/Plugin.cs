using Barotrauma;
using Barotrauma.Plugins;
using Microsoft.Xna.Framework;

namespace Geschuetzstatistik;

public sealed class Plugin : IBarotraumaPlugin
{
    private IDebugConsole console = null!;

    public void Init()
    {
        console = PluginServiceProvider.GetService<IDebugConsole>();
        History.Open(() => LegacySettings.Folder(PluginServiceProvider.GetService<ISettingsService>(),
                "Geschützstatistik", "Gesamtstatistik.xml"),
            message => console.AddWarning(message));
        var provider = PluginServiceProvider.GetService<IHarmonyProvider>();
        try
        {
            provider.PatchAll();
            console.RegisterCommand("turretstats|turmstats",
                "turretstats [overall|on|off|reset] – F7 opens round stats. F6 opens lifetime stats.",
                CommandFlags.DoNotRelayToServer, Command);
        }
        catch
        {
            provider.GetHarmony().UnpatchSelf();
            throw;
        }
    }

    public void OnContentLoaded() { }

    public void Dispose()
    {
        console?.DeregisterCommand("turretstats");
        Overview.NewRound();
    }

    private void Command(string[] args)
    {
        if (!GameMain.IsSingleplayer)
        {
            console.NewMessage("Turret Statistics only tracks single-player rounds.");
            return;
        }
        if (GameMain.GameSession == null || Submarine.MainSub == null)
        {
            console.NewMessage("Run this command during a round.");
            return;
        }
        bool overall = false;
        switch (string.Join(" ", args).Trim().ToLowerInvariant())
        {
            case "on":
            case "an": Overview.Show(true); return;
            case "off":
            case "aus": Overview.Show(false); return;
            case "reset":
                Overview.Restart();
                console.NewMessage("Round counters reset. Lifetime totals are unchanged.");
                return;
            case "overall":
            case "gesamt": overall = true; break;
            case "": break;
            default:
                console.NewMessage("turretstats [overall|on|off|reset]");
                return;
        }
        var guns = Tracker.Report(overall);
        if (overall)
        {
            console.NewMessage($"Lifetime statistics · {Submarine.MainSub.Info.Name} · Rounds with shots fired: {History.ForCurrentBoat()?.Rounds ?? 0}");
        }
        if (guns.Count == 0) { console.NewMessage("No turrets found on the main submarine."); }
        foreach (var row in guns)
        {
            var g = row.Values;
            string hit = g.Beam ? "On target" : "Hits";
            string avg = g.Beam ? "second" : "shot";
            string id = row.Id.HasValue && !row.Position.Contains('#') ? $", #{row.Id}" : "";
            console.NewMessage($"{row.Name} ({row.Position}{id}) · {hit} {g.Count(g.Hits)} of {g.Count(g.Fired)}" +
                $" ({g.Ratio}) · Damage {g.DamageText} · Avg. per {avg} {g.AverageText} · Kills {g.Kills}",
                g.Fired == 0 ? Color.LightGray : new Color(147, 226, 205));
        }
    }
}
