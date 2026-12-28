# Map Export

Save a PNG of the entire loaded level as a terrain chart or a rendered view with separate images of ruin interiors. This mod runs on Windows.

## Install

For a manual installation, place the built `Kartenexport` folder in `Barotrauma\LocalMods`. Check that `LocalMods\Kartenexport\filelist.xml` exists. Enable **Map Export** under **Mods → Installed Mods**, apply the change and approve the plugin when prompted.

## Export a map

During a dive, wait for the level to load. Press **F3**, enter a command and press **Enter**. Each export goes to a new file or folder under `Pictures\Barotrauma`. The console prints the full path.

| Command | Output |
| --- | --- |
| `exportmap` | A terrain chart named `DiveMap_….png`. |
| `exportmap photo` | A new `DivePhoto_…` folder with `Overview.png` and an image of each loaded ruin the game can render, named `Ruin_01.png`, `Ruin_02.png` and so on. |
| `exportmap photo 8192` | A smaller render with a long edge of up to 8,192 pixels. |
| `exportmap photo 64000` | The highest available resolution limit. |

The terrain chart shows a side view of the level at the time of export. The legend explains each marker. When markers overlap, a line connects each displaced marker to its actual position. Bright turquoise indicates destructible walls. The chart omits individual vehicle interiors and inventories.

Photo mode uses the game's terrain, structures and equipment graphics. Interiors have even lighting. Characters, vision cones, particles and the HUD are hidden. The mod includes distant ruins if their parts can be rendered. A level without ruins still produces the overview.

## Choose a resolution

The overview preserves the level's aspect ratio. By default, one world unit is about one pixel. Small levels may be enlarged. The default long edge is capped at 32,768 pixels.

Choose a maximum long edge between 2,048 and 64,000 pixels. Ruin details and manually sized overviews use at most two pixels per world unit. The game renders tiles and combines them into one PNG per view. The display may pause while it works.

## Build from source

With the .NET 8 SDK or newer, run `dotnet build -c Release` in the mod's `Source` directory when the mod is installed under `Barotrauma\LocalMods`. To point the build at a separate game installation, use `dotnet build -c Release "-p:GameDir=D:\SteamLibrary\steamapps\common\Barotrauma"`.
