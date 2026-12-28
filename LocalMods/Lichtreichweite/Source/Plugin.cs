using Barotrauma;
using Barotrauma.Items.Components;
using Barotrauma.Lights;
using Barotrauma.Plugins;
using HarmonyLib;

namespace Lichtreichweite;

public sealed class Plugin : IBarotraumaPlugin
{
    public void Init() => PluginServiceProvider.GetService<IHarmonyProvider>().PatchAll();
    public void OnContentLoaded() { }
    public void Dispose() { } // The game's Harmony provider removes the patches on unload.
}

[HarmonyPatch(typeof(SerializableEntityEditor), nameof(SerializableEntityEditor.CreateFloatField))]
internal static class LightRangeField
{
    private const float OriginalMax = 2048f;
    private const float NewMax = 3072f;

    // The editor copies the limits before setting the initial value.
    // Keep the original property object so undo and multi-selection still use it.
    [HarmonyPrefix]
    private static void SetLimit(SerializableProperty property, out Editable? __state)
    {
        __state = null;
        if (property.Name != nameof(LightComponent.Range)) return;
        var owner = property.PropertyInfo.DeclaringType;
        if (owner != typeof(LightComponent) && owner != typeof(LightSourceParams)) return;

        if (property.GetAttribute<Editable>() is { MaxValueFloat: OriginalMax } limits)
        {
            __state = limits;
            limits.MaxValueFloat = NewMax;
        }
    }

    // The attribute is shared in the game cache. Restore it even on an editor error.
    [HarmonyFinalizer]
    private static void RestoreLimit(Editable? __state)
    {
        if (__state is { MaxValueFloat: NewMax }) __state.MaxValueFloat = OriginalMax;
    }
}
