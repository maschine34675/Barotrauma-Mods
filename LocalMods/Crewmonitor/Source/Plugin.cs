using Barotrauma;
using Barotrauma.Plugins;

namespace Crewmonitor;

public sealed class Plugin : IBarotraumaPlugin
{
    private IDebugConsole console = null!;
    private ISettingsService settings = null!;
    internal static readonly BooleanSetting InjuredOnly = new("injuredonly".ToIdentifier(), false,
        "Only show health bars for injured bots or active alerts") { ShowInUI = true, SyncMode = SettingSyncMode.NoSync };
    internal static readonly BooleanSetting Sound = new("criticalalert".ToIdentifier(), true,
        "Play a sound for critical alerts") { ShowInUI = true, SyncMode = SettingSyncMode.NoSync };

    public void Init()
    {
        console = PluginServiceProvider.GetService<IDebugConsole>();
        settings = PluginServiceProvider.GetService<ISettingsService>();
        settings.RegisterSetting(InjuredOnly);
        settings.RegisterSetting(Sound);
        try
        {
            LegacySettings.Folder(settings, "Crewmonitor");
            settings.Load();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or System.Xml.XmlException)
        {
            console.AddWarning("Crew Monitor could not load settings. " + ex.Message);
        }
        console.RegisterCommand("crewmonitor", "Configure bot health alerts. Use crewmonitor [all | injured | sound on | sound off].",
            CommandFlags.DoNotRelayToServer, Configure);
        PluginServiceProvider.GetService<IHarmonyProvider>().PatchAll();
    }

    private void Configure(string[] args)
    {
        switch (string.Join(" ", args).Trim().ToLowerInvariant())
        {
            case "all": case "alle": InjuredOnly.Value = false; break;
            case "injured": case "verletzt": InjuredOnly.Value = true; break;
            case "sound on": case "ton an": Sound.Value = true; break;
            case "sound off": case "ton aus": Sound.Value = false; break;
            case "": ShowSettings(); return;
            default:
                console.NewMessage("crewmonitor all | crewmonitor injured | crewmonitor sound on | crewmonitor sound off");
                return;
        }
        try { settings.Save(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            console.AddWarning("Crew Monitor could only apply this change for the current session. " + ex.Message);
        }
        ShowSettings();
    }

    private void ShowSettings() =>
        console.NewMessage($"Crew Monitor · {(InjuredOnly.Value ? "Injuries and alerts only" : "All bots")} · Sound {(Sound.Value ? "on" : "off")}");

    public void OnContentLoaded() { }

    public void Dispose()
    {
        Monitor.Clear();
        console?.DeregisterCommand("crewmonitor");
    }
}
