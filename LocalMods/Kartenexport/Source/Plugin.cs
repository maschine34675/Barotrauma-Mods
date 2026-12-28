using Barotrauma;
using Barotrauma.Plugins;
using System.Globalization;

namespace Kartenexport;

public sealed class Plugin : IBarotraumaPlugin
{
    private IDebugConsole console = null!;

    public void Init()
    {
        console = PluginServiceProvider.GetService<IDebugConsole>();
        console.RegisterCommand("exportmap|exportkarte", "Use exportmap for a terrain chart or exportmap photo [pixels] for a rendered overview and ruin interiors. The optional long edge is 2048–64000 pixels.",
            CommandFlags.DoNotRelayToServer, Export);
    }

    public void OnContentLoaded() { }
    public void Dispose() => console.DeregisterCommand("exportmap");

    private void Export(string[] args)
    {
        bool photo = args.Length > 0 && (string.Equals(args[0], "photo", StringComparison.OrdinalIgnoreCase)
            || string.Equals(args[0], "foto", StringComparison.OrdinalIgnoreCase));
        int? longEdge = null;
        if (args.Length == 2 && int.TryParse(args[1], NumberStyles.None, CultureInfo.InvariantCulture, out int pixels)
            && pixels is >= 2048 and <= LevelPhoto.MaximumLongEdge)
            longEdge = pixels;
        if ((args.Length > 0 && !photo) || args.Length > 2 || (args.Length == 2 && longEdge == null))
        {
            console.NewMessage("Use exportmap or exportmap photo [2048–64000]. For example, try exportmap photo 64000.");
            return;
        }
        if (Level.Loaded is not { Generating: false } level || level.Size.X <= 0 || level.Size.Y <= 0)
        {
            console.NewMessage("Start a dive and wait for the level to load before exporting the map.");
            return;
        }

        try
        {
            var map = Survey.Capture(level);
            var pictures = Environment.GetFolderPath(Environment.SpecialFolder.MyPictures);
            if (string.IsNullOrWhiteSpace(pictures))
                pictures = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), "Pictures");
            string directory = Directory.CreateDirectory(Path.Combine(pictures, "Barotrauma")).FullName;
            string stamp = DateTime.Now.ToString("yyyy-MM-dd_HH-mm-ss-fff", CultureInfo.InvariantCulture);
            string id = $"{stamp}_{Guid.NewGuid().ToString("N")[..6]}";
            if (photo)
            {
                string path = Path.Combine(directory, "DivePhoto_" + id);
                console.NewMessage("Rendering the level. The game may pause during the export.");
                int count = LevelPhoto.Save(level, map, path, longEdge);
                console.NewMessage($"Saved the overview to {path} · Ruin images: {count}");
                return;
            }
            string name = $"DiveMap_{id}.png";
            string destination = Path.Combine(directory, name);
            string temporary = destination + ".part";
            var output = new FileStream(temporary, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
            try
            {
                using (output) Chart.Write(map, output);
                File.Move(temporary, destination);
            }
            finally { File.Delete(temporary); }
            console.NewMessage("Map saved to " + destination);
        }
        catch (Exception error)
        {
            console.ThrowError("Map export failed. " + error.Message, error);
        }
    }
}
