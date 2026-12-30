# Barotrauma Mods

Fifteen independent Windows mods for Barotrauma. Build the ones you want and enable them separately. Each package has its own version, instructions and source code.

## Find a mod

| Mod | What it does |
| --- | --- |
| [Bot Camera](LocalMods/Botkamera/) | Watch a crew bot work without equipping a camera. |
| [Crew List 16](LocalMods/Crewliste20/) | Show up to 16 crew members at once. |
| [Crew Monitor](LocalMods/Crewmonitor/) | Check bot health, location and warnings in the crew list. |
| [Group Orders](LocalMods/Gruppenbefehle/) | Coordinate bots as a group and restore their previous jobs in single-player. |
| [Linked Windows](LocalMods/Fensterueberlappung/) | Overlap linked panels and resize individual container windows with Ctrl and the mouse wheel. |
| [Large Cabinets 11x9](LocalMods/Stahlschraenke80/) | Fit 99 regular slots and five crate slots in large steel and medical cabinets. |
| [Navigation Display](LocalMods/Navigationsanzeige/) | Show readings from wired devices at the navigation terminal. |
| [Map Export](LocalMods/Kartenexport/) | Export the loaded level as a terrain chart or a rendered image. |
| [Turret Statistics](LocalMods/Geschuetzstatistik/) | Compare turret performance during a round and across rounds. |
| [Diver Light](LocalMods/Taucherlicht/) | Track nearby divers with searchlights on the main submarine. |
| [Light Range 3072](LocalMods/Lichtreichweite/) | Set longer light ranges in the submarine editor. |
| [Railgun Launch Impulse](LocalMods/RailgunStartimpuls/) | Apply higher launch impulses up to the game's physics limit. |
| [Faster Swarm Torpedoes](LocalMods/Schwarmtorpedos/) | Increase speed and tracking for all four **Home & Harbor** swarm torpedoes. |
| [Revival Serum](LocalMods/Reanimationsserum/) | Locate fallen crew bots and revive them with a craftable injection. |
| [Outpost Shipyard](LocalMods/Modulwerft/) | Rearrange outpost modules in **Home & Harbor** single-player campaigns. [Subscribe on Steam Workshop](https://steamcommunity.com/sharedfiles/filedetails/?id=3866396445) |

## Build on Windows

Use PowerShell, the .NET 8 SDK or a compatible newer SDK, and a local Barotrauma installation. The current projects target Barotrauma **1.15.41.0**. The build references the game's own assemblies and does not distribute them.

From the repository root, pass the folder that contains `Barotrauma.dll`. The two commands below build all mods or just Linked Windows, respectively.

```powershell
.\Build.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Barotrauma'
.\Build.ps1 -GameDir 'D:\SteamLibrary\steamapps\common\Barotrauma' -Mod Fensterueberlappung
```

If this repository is directly inside your Barotrauma installation, you can omit `-GameDir`. The script reads each plugin manifest, builds its Windows client and any required server assembly, checks the package version and prints the output folder. Each run creates a new folder under `artifacts`. No Steam account or Workshop upload is involved.

## Install

1. Close the game. Back up your campaign before installing mods that change stored items or outpost layouts.
2. Open the **built** `LocalMods` folder printed by the script. Copy the individual mod folders you want into the game's `LocalMods` directory. The folders in the source tree do not contain compiled plugins.
3. Start Barotrauma, enable the packages under **Mods → Installed Mods** and apply the changes. Review any plugin warnings before enabling code.
4. Check each mod's README for its controls, multiplayer requirements and removal instructions. Empty extra slots before removing Large Cabinets. Outpost Shipyard changes can persist in campaign saves.

## Upgrading from earlier versions

The interface and guides are in English. Names supplied by Barotrauma still follow the game language. Existing folder names, item identifiers, previous package names and console aliases remain compatible with older installations. Mods with saved preferences or turret statistics copy their own previous data into the new settings folder on first use if there is no newer file.

| English console command | Purpose |
| --- | --- |
| `crewmonitor` | Show or change health monitor options. |
| `turretstats` | Print turret statistics. Add `overall` for lifetime totals. |
| `exportmap` | Export a chart. Add `photo` for a rendered map. |
| `fallenbots` | List fallen bots and show location markers. |
| `outpostshipyard diagnostics` | Inspect an outpost layout and recent operations. |
