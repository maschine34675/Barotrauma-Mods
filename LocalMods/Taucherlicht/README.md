# Diver Light

A tagged searchlight on the main submarine switches on when a crew member controlled by a player swims within its range and arc. It tracks the nearest eligible diver, including stationary divers, and switches off when the last one leaves. The search continues while the light is off.

## Set up a searchlight

1. Enable **Diver Light** and open the submarine editor.
2. Add `diverlight` to an existing searchlight's comma-separated **Tags** without removing its other tags. For a new light, find **Diver Light** under **Item Assembly**. The template already contains the tag.
3. Mount the light on the main submarine and connect `power_in` to the power grid.
4. Leave **Auto Operate** off. Set **Rotation Limits** to match the mounting position. Try 180–360 degrees for the top of the boat or 0–180 degrees for the bottom.
5. Save the submarine. A running campaign may still use an older copy of the boat.

Existing lights tagged `taucherlicht` keep working.

## At sea

The light follows living human players from your own team in open water. It ignores bots, other teams and characters inside hulls. Terrain and walls can block the beam. The targeting system does not check line of sight.

A periscope operator controls the direction. Power still depends on detecting a diver. The automatic switch ignores `toggle`, `set_state`, `toggle_light` and `set_light` signals. Normal power requirements and rotation speed still apply.

Install the Windows plugin on the server and every client. Each computer evaluates player positions locally, so two divers at similar distances can briefly appear to be targeted differently.

To restore manual control, remove the diver light tag and set the switch to the desired state.
