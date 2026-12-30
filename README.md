# Emberstep

A third-person sword-fighting game set in a walled, maple-red castle town. Fight a masked duelist with four weapons, then wander the streets around the plaza. The title screen calls it *Crimson Courtyard*.

![The hero standing in the duel plaza, with the shrine gate, market stalls and townsfolk ahead](docs/plaza.jpg)

**Made with:** Unity 6000.7.1f1, URP 17.7, C#, Blender and Python.

## What's in it

- **Duels:** parry, guard, dodge, break the duelist's guard and finish. A pale glint before a blow means you can parry it. A red one means dodge.
- **Four weapons:** greatsword, katana, twin blades and naginata, each with its own moves and weapon art. You can switch in the middle of a string.
- **A town:** seven wards on a street grid, with a market, dojo and craftsmen, shrine, canal, teahouse garden and homes around the duel plaza.
- **Townsfolk:** eleven kinds of people who work, chat, play board games and walk the streets.
- **Generated movement and live cloth:** body movement is generated once, offline, and saved in the project. Coats and scarves are simulated as you play.

It is a combat sandbox, not a finished game: there is one opponent, one training dummy and no story yet.

## Play it from source

There is no download yet, so you run it from the Unity Editor.

1. Install [Unity Hub](https://docs.unity3d.com/hub/manual/InstallHub.html) and Unity **6000.7.1f1**.
2. Clone the repository:

   ```bash
   git clone https://github.com/noohadnan/Emberstep.git
   ```

3. In Unity Hub, choose **Add project from disk** and pick the `Emberstep` folder. The first import takes a while.
4. Open `Assets/GameDev.unity` and press **Play**.

You don't need Blender, Python or any AI model to play or to change the game's code. To make an app, use **File > Build Profiles**. So far it has only been built and run on an Apple Silicon Mac.

## Controls

| Action | Keyboard and mouse | Gamepad (Xbox names) |
|---|---|---|
| Move / look | WASD or arrows / mouse | Left stick / right stick |
| Jump, and start the game | Space | A |
| Light attack | Left click or J | X |
| Heavy attack | K | Y |
| Guard (press just in time to parry) | Right click or L | LB |
| Dodge (press again to roll) | Left Shift or C | B or left stick press |
| Lock on | Tab or middle click | Right stick press |
| Weapon art | F | RB |
| Heal | H | D-pad up |
| Next weapon | Q | D-pad right |
| Pick a weapon | 1–4 | |
| Pause | Esc | |

## Where things are

| Path | What it holds |
|---|---|
| `Assets/GameDev.unity` | The game's one scene |
| `Assets/Scripts/` | Game code |
| `Assets/Art/`, `Assets/Shaders/` | Models, textures, materials and the toon shader |
| `Assets/Resources/Motion/` | Finished movement clips |
| `Assets/Resources/Telemetry/` | The list of what telemetry may record |
| `ArtSource/` | Scripts that build the models, plan the town and make the movement |

[AGENTS.md](AGENTS.md) explains how the code and art tools fit together.

## Online services and data

The project uses Unity Gaming Services. When the game runs online it signs the player in anonymously, can save progress and leaderboard scores, and sends gameplay telemetry such as weapon choices, duels and wards visited. It still plays offline. What telemetry may record is declared in `Assets/Resources/Telemetry/telemetry_registry.ugtr`.

If you work in a fork, link it to your own Unity Cloud project if you want to test these services.

## Contributing

Bug reports, reviews and additions are welcome. Start with [CONTRIBUTING.md](CONTRIBUTING.md).

## Credits

- The hero's head and body start from "Body Male - Realistic" by Dan Ulrich, from Blender's [Human Base Meshes](https://download.blender.org/demo/asset-bundles/human-base-meshes/) bundle (CC0).
- Movement was generated with NVIDIA Kimodo on the 77-joint SOMA skeleton. More in [ArtSource/base/README.md](ArtSource/base/README.md).
- Text uses Liberation Sans, under the [SIL Open Font License](Assets/TextMesh%20Pro/Fonts/LiberationSans%20-%20OFL.txt).

## License

Emberstep is open source under the [GNU General Public License v3](LICENSE). You may use, change, share and even sell it, but if you distribute it or a version of it, you must do so under the same license and provide your source.

[NOTICE.md](NOTICE.md) adds permission to combine it with Unity and lists the third-party material, which keeps its own licenses. The owner may also release Emberstep under other terms.
