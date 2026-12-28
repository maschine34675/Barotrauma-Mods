using Barotrauma;
using Barotrauma.Plugins;

namespace Reanimationsserum;

public sealed class Plugin : IBarotraumaPlugin
{
    public void Init()
    {
        PluginServiceProvider.GetService<IHarmonyProvider>().PatchAll();
#if !SERVER
        Casualties.Console = PluginServiceProvider.GetService<IDebugConsole>();
        Casualties.Console.RegisterCommand("fallenbots|gefallene",
            "fallenbots [off] – List fallen crew bots and mark their bodies for 60 seconds.",
            CommandFlags.DoNotRelayToServer, Casualties.Show);
#endif
    }

    public void OnContentLoaded() { }

    public void Dispose()
    {
#if !SERVER
        Casualties.Reset();
        Casualties.Console?.DeregisterCommand("fallenbots");
#endif
    }
}
