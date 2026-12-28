using System;
using Barotrauma;
using Barotrauma.Plugins;
using HarmonyLib;
using Microsoft.Xna.Framework;

namespace Crewliste20;

public sealed class Plugin : IBarotraumaPlugin
{
    public void Init() => PluginServiceProvider.GetService<IHarmonyProvider>().PatchAll();
    public void OnContentLoaded() { }
    public void Dispose() { } // Barotrauma removes this plugin's Harmony patches on unload.
}

[HarmonyPatch(typeof(CrewManager), "InitProjectSpecific")]
internal static class CrewListLayout
{
    // The game's 16 crew slots already include the controlled character.
    private const int VisibleRows = CrewManager.MaxCrewSize;

    // Runs before Barotrauma creates the rows, including after resolution or HUD scale changes.
    [HarmonyPostfix]
    private static void FitRows(CrewManager __instance, GUIListBox ___crewList,
        GUILayoutGroup ___crewArea, ref Point ___crewListEntrySize)
    {
        int height = ___crewList.Content.Rect.Height;
        // The game can show a team heading after multiplayer initialization.
        if (!__instance.IsSinglePlayer &&
            ___crewArea.GetChildByUserData(CharacterTeamType.Team1) is { } heading)
        {
            height = Math.Min(height, ___crewArea.Rect.Height - heading.Rect.Height);
        }

        // GUIListBox counts spacing after every row, including the last one.
        int pitch = height / VisibleRows;
        if (pitch < 2 || pitch >= ___crewListEntrySize.Y + ___crewList.Spacing) return;

        ___crewList.Spacing = Math.Max(1, pitch / 16);
        ___crewListEntrySize.Y = pitch - ___crewList.Spacing;
    }
}
