# Railgun Launch Impulse

Let the launch impulse in the submarine editor increase railgun shell speed above the stock cap. The physics limit stays at 120 game units per second.

## Set the impulse

Select a railgun in the submarine editor, change **Launch Impulse** and save the boat. Existing settings apply automatically. A running campaign may contain an older copy of the submarine.

The standard behavior applies up to an impulse of 80. Higher values scale the launch speed relative to that setting. For a standard railgun shell, the following values apply.

| Launch impulse | Initial speed |
| ---: | ---: |
| 40 | 40 |
| 80 | 60.8 |
| 100 | 76 |
| 120 | 91.2 |
| 158 | 120 |
| 800 | 120 |

The plugin applies to the stock `railgun` and physics-based projectiles tagged `railgunammo`. Damage and water resistance stay unchanged. Multiplayer uses a wider range for transmitted velocities while keeping the same packet size.

## Multiplayer and removal

Install the same Windows version on the server and all clients. Disable the mod to restore stock behavior. The saved editor settings and original game files stay intact.
