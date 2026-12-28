using System.IO;
using Barotrauma.Plugins;

// Barotrauma derives the settings directory and settings filename from the
// package's display name. Import only the file this plugin owns, once.
internal static class LegacySettings
{
    internal static string Folder(ISettingsService service, string previousName, string? dataFile = null)
    {
        string folder = service.SaveFolder;
        var current = new DirectoryInfo(folder);
        if (current.Parent is null) return folder;
        string target = Path.Combine(folder, dataFile ?? current.Name + "Settings.xml");
        if (File.Exists(target)) return folder;
        string original = Path.Combine(current.Parent.FullName, previousName, dataFile ?? previousName + "Settings.xml");
        if (File.Exists(original)) File.Copy(original, target, overwrite: false);
        return folder;
    }
}
