# Turret Statistics

Compare turrets on your main submarine during a fight or across multiple rounds. The mod combines shots fired by bots and players. Each turret gets its own row, even when two turrets share a periscope or loader.

Available in single-player on Windows. Multiplayer clients lack reliable damage data.

## Controls

| Key | Action |
| --- | --- |
| F7 | Open the round view or close either view. |
| F6 | Open lifetime statistics or switch between round and lifetime views. |
| F8 | Cycle through pages when the list spans multiple pages. |

Both sets of counters keep running while the panel is closed. Press **F3** to use the following console commands. No cheats are required.

| Command | Action |
| --- | --- |
| `turretstats` | Print round statistics with turret IDs. |
| `turretstats overall` | Print lifetime totals for the current main submarine. |
| `turretstats on` | Open the round view. |
| `turretstats off` | Hide the panel. |
| `turretstats reset` | Reset only the round counters. |

## Compare weapons

Run `turretstats reset` just before a fight, then press **F7** afterward. **Avg / shot** divides direct damage by all shots fired, including misses. **Accuracy** shows how often a shot hit a target. A handful of shots can give a misleading result, so check the shot count as well.

Each shot can score at most one hit against a living hostile target. Damage from additional fragments and explosions still adds to the damage total. The counters exclude crew, friendly NPCs, pets and dead targets. Searchlights, handheld weapons and depth charge tubes are outside the scope of this mod.

For the **Sarissa Cutting Laser**, the Shots and Hits columns show seconds fired and seconds on target. Accuracy is the share of firing time spent on target. The average is damage per second fired.

Damage measures direct vitality loss. A kill counts when a hit kills the target immediately. Later deaths from blood loss and damage to items or hulls are excluded.

## Lifetime statistics

Totals include the current round. A round counts once the first shot or laser pulse fires. Lifetime accuracy uses total hits divided by total shots. Laser times add up across rounds.

Submarines with the same name share a record, even across campaigns. The mod identifies each turret by weapon type and mounting position. Moving or replacing a weapon leaves the old entry marked **(previous)**. Installing the same type at the old location resumes its counters.

Changes are saved about every 15 seconds of game time, at round transitions and on normal exit. The mod stores `Gesamtstatistik.xml` in its own mod data folder, separate from your campaign save. Reloading a previous save keeps shots already counted, so repeat attempts contribute to the totals.
