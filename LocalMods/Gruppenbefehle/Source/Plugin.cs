using Barotrauma;
using Barotrauma.Plugins;

namespace Gruppenbefehle;

public sealed class Plugin : IBarotraumaPlugin
{
    internal static readonly string[] Defaults = ["Away team", "Security", "Engineering"];
    private static readonly StringSetting[] Names = Defaults.Select((name, i) =>
        new StringSetting(("gruppenname" + i).ToIdentifier(), name, "Name of group " + (i + 1))
        { ShowInUI = true, MaxSize = 16, SyncMode = SettingSyncMode.NoSync }).ToArray();
    private static readonly StringSetting[] Slots = Defaults.Select((name, i) =>
        new StringSetting(("mitglieder" + i).ToIdentifier(), "", name)
        { ShowInUI = false, MaxSize = 8192, SyncMode = SettingSyncMode.NoSync }).ToArray();
    private static IDebugConsole? console;
    private static ISettingsService? settings;
    private static readonly HashSet<string> reported = new();

    public void Init()
    {
        console = PluginServiceProvider.GetService<IDebugConsole>();
        settings = PluginServiceProvider.GetService<ISettingsService>();
        foreach (var setting in Names.Concat(Slots)) settings.RegisterSetting(setting);
        try
        {
            LegacySettings.Folder(settings, "Gruppenbefehle");
            settings.Load();
        }
        catch (Exception ex) { Warn("Could not load groups", ex); }
        PluginServiceProvider.GetService<IHarmonyProvider>().PatchAll();
    }

    public void OnContentLoaded() { }

    internal static string Name(int i) => string.IsNullOrWhiteSpace(Names[i].Value) ? Defaults[i] : Names[i].Value.Trim();
    internal static HashSet<string> Members(int i) => new(Slots[i].Value.Split(',', StringSplitOptions.RemoveEmptyEntries));
    internal static bool Save(int i, IEnumerable<string> members)
    {
        Slots[i].Value = string.Join(",", members.Distinct().OrderBy(x => x, StringComparer.Ordinal));
        try { settings!.Save(); return true; }
        catch (Exception ex) { Warn("Could not save group", ex); return false; }
    }

    internal static void Warn(string where, Exception ex)
    {
        if (reported.Add(where)) console?.AddWarning($"Group Orders – {where}. {ex.GetType().Name} – {ex.Message}");
    }

    public void Dispose()
    {
        Groups.Reset();
        reported.Clear();
        settings = null;
        console = null;
    }
}
