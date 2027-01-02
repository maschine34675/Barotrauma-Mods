# Outpost Shipyard

Rearrange rooms in an outpost you own and preview the passages between them. Requires Barotrauma with **Home & Harbor** on Windows in single-player.

**Back up your campaign first.** Applying a layout queues it for the next save. Once the game saves the outpost, disabling the mod will leave the changes in place.

## Install

For a manual installation, close Barotrauma and copy the built `Modulwerft` folder into `Barotrauma/LocalMods`. Keep the folder name so existing game configurations can find the mod.

When updating from version 1.3.2 or earlier, replace the old `Windows` folder so it contains only `OutpostShipyard.dll`. Check that `LocalMods/Modulwerft/filelist.xml` and `LocalMods/Modulwerft/Windows/OutpostShipyard.dll` are present. Enable **Home & Harbor** and **Outpost Shipyard** in the Mods menu.

The plugin connects to Home & Harbor automatically when content loads and checks again at the start of each round. You can keep your existing mod order.

## Rearrange the outpost

1. Open **Outpost Management → Modules** at an outpost you own. Finish pending construction and removal orders, then click **Puzzle mode** at the top. You can open it without selecting a room.
2. Drag a room with the left mouse button to detach it. Its neighbors stay in place. The docking airlock is fixed.
3. Line up two facing doors or hatches. The preview shows whether they connect directly or need a straight passage. Release the mouse button to connect them.
4. Alternatively, click a turquoise connection point, then a green one. A detached group moves to meet the group connected to the airlock. If both groups are detached, the first one stays in place.
5. Check the room count at the bottom left. Every room needs a path to the docking airlock. Turquoise outlines indicate connected rooms, orange outlines indicate detached rooms and red outlines indicate conflicts. You can leave unused doors and hatches.
6. Once all rooms are connected and the conflicts are resolved, select **Apply layout**. This returns you to the normal module plan.
7. Review the layout before saving. Choose **Finish module construction** to save and reload the outpost. A regular campaign save can also commit an applied layout.

An unfinished draft stays separate from the outpost. Apply any changes you want to keep before leaving. The game does not save a separate copy of the draft.

## Read the connection markers

An upright icon with a handle marks a door. A flat icon with two bars marks a hatch. Hover over either icon to see its room and status at the bottom of the plan.

| Color | Meaning |
| --- | --- |
| Turquoise | Free connection point |
| Gray | In use. Drag a room away to free both ends. |
| Yellow | Selected connection point |
| Green | A matching point on another group. Check the clearance after joining. |

Even rooms that touch have separate markers. Zoom in to tell them apart. The plan shows connections between modules. Interior doors within a room and entrances to the submarine are outside its scope.

## Controls

| Control | Action |
| --- | --- |
| Shift + drag | Place a room without snapping |
| Ctrl + drag | Move a detached group together |
| Right-click or Esc | Clear a selection or cancel a drag |
| Mouse wheel | Zoom around the pointer |
| Hold the middle mouse button and drag | Pan |
| **Fit all** | Bring all rooms into view |
| **Detach all** | Disconnect every room in the draft |
| **Undo** or Ctrl + Z | Undo one draft step, including **Detach all** |
| **Close** | Leave puzzle mode. If you have changes, select **Discard?** within four seconds to confirm. |

After you apply a draft, **Ctrl + Z** in the normal module plan undoes one entire layout change at a time. This works until the outpost is saved or the plan changes in another way.

## Doors and passages

After **Apply layout**, the regular **Modules** tab lets you build at the connections you just freed. Undo restores the previous connections. A direct join uses one working door or hatch and reserves both endpoints. Leave space between the rooms for a corridor or shaft with a door or hatch at each end. Short shafts snap to a length that leaves space for a bot waypoint.

A door and a hatch near the same corner can both be used. For example, a basin module can have a corridor on the right and a shaft to a turret below. The planner still blocks passages that cross outside the room.

When you load an owned outpost, the mod checks the doors, hatches and linked parts against the saved layout. It uses each part's **Remove if linked outpost door is in use** setting. If a connection disappeared in an older version, back up your campaign and reload the outpost with the update enabled. The check can reactivate disabled parts if the original entities and module links still exist. It cannot recreate deleted parts.

## Layout limits and safety

The game builds straight corridors between facing doors and vertical shafts between matching hatches. The layout must form a single connected tree. Diagonal passages, loops and extra cross-links are unsupported. The preview checks for occupied connections, overlapping rooms, intersecting passages and required clearance above certain modules.

The plugin moves existing modules without issuing demolition orders. The game rebuilds affected passages, so check their entrances, items and wiring after reloading. For a quick check, reconnect a side corridor using a pair of hatches. Confirm that the old doors are available in **Modules**, then save and reload. Check that the old openings are covered and crew can use the new shaft. The automated checks use original module data and simulated passages. A full rebuild in a live campaign with furnishings and crew still needs testing.

## Troubleshooting

If **Puzzle mode** is missing or fails to open, go to **Modules** and try the button if it is visible. Press **F3** and run `outpostshipyard diagnostics`. The shorter `outpostshipyard` command shows a summary. Both commands leave the layout unchanged. Close the console before resuming play.

- Check the version next to **Outpost Shipyard**. If it is outdated, check the installation folder and restart Barotrauma.
- **Connected at** reports when the plugin found Home & Harbor. **Plugin startup**, **Content loaded** and **Round start** are automatic. **Console command** means the diagnostic command established the connection. If you see **Home & Harbor disconnected**, check that the expansion is enabled.
- **Layouts**, **Updates**, **Draws** and **Clicks** track the module views, input updates, rendered frames and button clicks.
- In puzzle mode, the report counts rooms, detached rooms, draft steps, doors, hatches and free connections. It also lists any layout conflict. In the normal plan it shows the module count, last input, any blocking condition and the last error.

The plugin preserves the last input state while the console is open. Include the full output of `outpostshipyard diagnostics` when reporting a problem.
