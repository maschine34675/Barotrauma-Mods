# Crew Monitor

Hover over a bot’s name in the crew list to see vitality, location, the most urgent warning and available injury details. **Outside** means the bot is outside a room.

## Reading the display

The bar below a name shows remaining vitality. Green means stable, yellow means warning and red means critical. A pulsing bar indicates a rapid drop in vitality or oxygen. More than one icon can appear at once.

| Icon | Meaning |
| --- | --- |
| Red drop | Active bleeding |
| Blue bubbles | Low or rapidly falling oxygen |
| Green flask | Poisoning |
| White cross | Unconscious |

New warnings appear in the upper right for eight seconds. Critical alerts stay visible even when the crew list is closed. If several bots are in critical condition, the display rotates every four seconds. A plus sign and number show how many other bots have the same alert level.

A short tone plays when a bot enters critical condition. An ongoing emergency does not repeat the tone. The cooldown is twelve seconds per bot and two seconds across the crew.

## Controls

Press **F3**, type a command and press **Enter**. You can also change the filter and sound in the plugin settings.

| Command | Action |
| --- | --- |
| `crewmonitor` | Show current settings |
| `crewmonitor injured` | Only show bars and icons for injuries or alerts |
| `crewmonitor all` | Show bars for all your bots |
| `crewmonitor sound off` | Mute critical alerts |
| `crewmonitor sound on` | Enable the alert tone |

All bars and sound are enabled by default. Filtering leaves every crew member’s name and orders accessible.

## Alert thresholds

The monitor checks living human bots on your team every quarter second. A drop of at least 10 vitality points or 15 oxygen points within five seconds triggers an early warning. The monitor measures oxygen in the character’s body, independently of how much oxygen is left in the tank.

| Reading | Warning at or below | Critical at or below |
| --- | --- | --- |
| Vitality | 80% | 35% |
| Oxygen | 75% | 30% |

A reading must recover five points above its threshold to clear that level. Severe bleeding, blood loss, poisoning and unconsciousness can also trigger critical alerts.

The monitored crew updates when you switch characters. Multiplayer readings reflect the latest data received by your client.

## Installation

Crew Monitor is a standalone Windows client plugin. It works with existing saves and Navigation Display, with no extra submarine components.

For a local installation, close Barotrauma and place the built package in `LocalMods/Crewmonitor` so that `filelist.xml` sits directly inside it. Enable **Crew Monitor** in the Mods menu, apply the change and review the plugin prompt. When building from `Source`, set the MSBuild property `GameDir` to your Barotrauma folder.
