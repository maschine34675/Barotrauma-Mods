# Navigation Display

Show up to six wired readings per module on a navigation terminal. The panel appears only on terminals connected to a module. It refreshes twice a second.

## Wire a module

1. In the submarine editor, find **Navigation Display Module** under Electrical and place it in the submarine. During a campaign, you can fabricate one from an FPGA Circuit and attach it to a wall.
2. Wire the terminal’s `current_position_x` output to the module’s **Terminal** input. This tells the module which terminal should show its readings.
3. Wire device outputs to **Value 1** through **Value 6**. Each input takes one wire. During play, use a screwdriver to open the wiring panel.
4. Open the navigation terminal. Connected channels appear in order.

| Device | Output | Module input |
| --- | --- | --- |
| Battery | `charge_%` | Value 1 |
| Reactor | `power_value_out` | Value 2 |
| Water detector | `water_%` | Value 3 |

Circuits, sensors and text signals also work. A dash appears until the first signal arrives. Pulse signals keep their last value visible. Sources must send again after loading a save. Disconnecting an input removes its reading.

You can wire more modules to the same terminal output while it has spare connections. Use **Page Up** and **Page Down** to browse more than six readings. Disconnecting the last module hides the panel on the next refresh.

## Move the panel

Drag anywhere on the panel with the left mouse button. Releasing it saves the position locally for all navigation terminals, including after a restart.

**Ctrl + left-click** restores automatic positioning. The panel aligns with the right edge of the instruments and appears below them, or above if space is limited.

## Customize labels and units

By default, the panel uses the device and output names. It adds units automatically for the three outputs shown above. To override them, edit the **Value** field of the module’s memory component.

```text
Battery|%;Reactor|kW;Aft water|%
```

Each entry corresponds to an input in order. Separate entries with semicolons and put a vertical bar between each label and its unit. The panel appends the unit to the signal text. Use a circuit for any numeric conversion.

- `Alarm|` displays the signal without a unit.
- `;;Bilge|%` customizes only the third input. Empty entries keep the automatic label.

## Installation and multiplayer

For a local installation, close Barotrauma and place the built package in `LocalMods/Navigationsanzeige`. Check that `filelist.xml` sits directly inside that folder. Replace the old package when updating. Enable **Navigation Display** in the Mods menu and apply the change.

Submarines with a module require the package on the server and on each client. The Windows plugin reads signals received locally. Signals generated only on the server may appear as a dash.

When building from `Source`, set the MSBuild property `GameDir` to your Barotrauma folder.
