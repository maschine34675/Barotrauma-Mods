# Group Orders

Give several bots the same movement order in single-player, then restore their previous jobs. Press **Ctrl + F9** to have all reachable bots follow your current character. Use **Ctrl + F10** to put them back to work. Both shortcuts work with the crew list closed.

## Select bots

| Shortcut | Action |
| --- | --- |
| Ctrl + A | Select all your bots and open the panel |
| Ctrl + left-click | Toggle a bot in the open crew list |
| Ctrl + Backspace | Clear the selection and close the panel |
| Ctrl + F9 | Select all bots and issue Follow |
| Ctrl + F10 | Restore previous orders for all reachable bots with saved orders |

Hold Ctrl until you release the mouse button. A teal stripe marks each selected row. Your current character is excluded. Switching characters clears the selection. Existing orders continue, and bots following someone stay with the original order giver.

## Give an order

**All** selects your bots. **Close** clears the selection and leaves current orders in effect. The other buttons act on the selected bots.

| Button | Action |
| --- | --- |
| Follow | Follow your current character |
| Wait | Wait at each bot’s current position |
| Rally | Left-click a meeting point in the game world. Right-click or press Escape to cancel. |
| Return | Go back to the submarine |
| Expedition | Gather equipment for an expedition |
| Restore orders | Resume the orders saved before the first group order |

You can also middle-click a selected name to open the order wheel. Follow, Wait, Return and Prepare for expedition apply to the entire selection. Other orders still go to one bot. Use **Close** to return to individual movement orders.

## Save a group

1. Ctrl + left-click two or more bots in the crew list.
2. Hold Ctrl and click **Away team** at the bottom of the panel. This replaces any group saved in that slot.
3. Later, press **Ctrl + A** and click **Away team** without Ctrl. Only available group members will be selected.
4. Click **Follow** to start the outing. Use **Restore orders** when you return.

The default group names are **Away team**, **Security** and **Engineering**. You can rename them in plugin settings. The number beside a group name counts saved entries. Groups are saved per local profile. The mod matches bots by original name and job, so check the selection when changing campaigns.

## Restoring orders and reaching bots

The first group order saves each bot’s manual orders, targets and priorities. Further group orders keep that first snapshot. **Restore orders** replaces the current queue, including individual orders issued since then. Bots with an empty original queue resume normal AI behavior. The mod skips invalid targets and stations taken by other crew members.

Saved orders last until restored, the round ends or the mod reloads. Saved groups persist.

Speech, radio and hearing range follow the usual game rules. The message counts bots that received the order. Reaching the destination is up to the AI. Unconscious and unreachable bots are skipped. Move closer or restore radio contact and press **Ctrl + F10** again to retry.

## Installation

This standalone Windows plugin is inactive in multiplayer. It works independently of Crew Monitor. For a local installation, close Barotrauma and place the built package in `LocalMods/Gruppenbefehle`. Check that `filelist.xml` is directly inside that folder. Enable **Group Orders** in the Mods menu and apply the change. To uninstall, disable the plugin and remove the folder after closing Barotrauma.
