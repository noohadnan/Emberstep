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
2. Clone the combat branch from the [Emberstep fork](https://github.com/AliAlya/Emberstep). If you already have a clone of this fork, run `git fetch origin` and `git switch combat-flow` there.

   ```bash
   git clone --branch combat-flow https://github.com/AliAlya/Emberstep.git
   ```

3. In Unity Hub, choose **Add project from disk** and pick the `Emberstep` folder. The first import takes a while.
4. Open `Assets/GameDev.unity` and press **Play**.

You don't need Blender, Python or any AI model to play or to change the game's code. To make an app, use **File > Build Profiles**. The game has been built on Apple Silicon. The combat branch has also been tested in the Windows Editor.

## Controls

| Action | Keyboard and mouse | Gamepad (Xbox names) |
|---|---|---|
| Move / look | WASD or arrows / mouse | Left stick / right stick |
| Jump, and start the game | Space | A |
| Light attack | Tap left mouse or press J | X |
| Steer the blade | Hold left mouse and drag | |
| Twin blades, toggle single / cross-cut | Click right while holding left | |
| Heavy attack | K | Y |
| Guard (press just in time to parry) | Right click or L | LB |
| Dodge (press again to roll) | Left Shift or C | B or left stick press |
| Lock on | Tab or middle click | Right stick press |
| Weapon art | F | RB |
| Cycle fire, water, earth and lightning | V | |
| Elemental support | E | |
| Elemental ultimate | R | |
| Attack follow-up during an ultimate | Left click or J | X |
| Queue another Sunfall cut or Stormstep pass, or time a water or earth finish | R | |
| Heal | H | D-pad up |
| Next weapon | Q | D-pad right |
| Pick a weapon | 1–4 | |
| Pause | Esc | |

### Fighting with the mouse

With lock-on active, A and D circle your target. W closes the distance and S backs off. Shift sidesteps while locked on. Press it twice to roll. You can start a light, heavy or cursor cut in the last quarter of an evade.

Hold left to take control of the weapon. The camera stays steady while you drag. Tab keeps you facing your opponent. Swipe to start a cut. Curve the mouse path to steer the edge through contact. Reverse during the follow-through to queue another cut, or pause to settle back into stance. Each stroke spends guard. The greatsword takes longer to turn, the katana changes direction quickly, and the naginata pivots around a wider grip.

A short step carries the edge into reach. Back away to give up the step. A raised guard or solid wall knocks a steered cut back. Try drawing out the duelist's guard with one stroke, then changing direction as it drops.

Twin blades use one hand per swipe while the other stays in guard. Swipe left to cut with the right blade or right to cut with the left. Vertical swipes alternate hands. Click right while holding left to switch between single and crossed cuts. In crossed mode, drag left to cross the blades and right to open them. Releasing left resets the mode. A parry can use both blades. Right-click alone still guards.

Swipe toward a pale glint to counter. The weapon moves into the path of the incoming blade for a brief catch. Holding still gives no protection. Dodge red attacks with Shift. You can strafe, back away or dodge during normal swings. Armored moves and plunges still commit you to the attack.

### Elemental combat

Press **V** to cycle elements independently of your weapon. The top-left HUD shows your element and the moves bound to **E** and **R**. Switching elements keeps the remaining cooldowns. **F** still spends Ember on your weapon art.

| Element | E support | R ultimate |
|---|---|---|
| Fire | **Pyre Coil** sends two streams into an explosion. Clean hits ignite the target. | **Sunfall** launches the target, cuts through them in the air and slams them into five branching trails of fire. |
| Water | **Riptide** slows the first person it catches by 55% for 2.5 seconds. Tap **E** again to freeze for 1.95 seconds. You can queue the freeze while the water travels. | **Tidal Break** sweeps forward and crashes down in ice. It slows for 3.5 seconds, deals 20 extra damage to frozen targets and restores up to 22 health on a combat hit. |
| Earth | **Rampart** raises a wall for 4.5 seconds. Leave room for it to rise. Tap **E** again to push it through loose objects and stun enemies. Solid walls stop it. | **Rift Crush** lifts nearby targets, squeezes them between stone jaws and slams them down. It stuns, refills guard and absorbs a nearby raised wall for 20 extra damage. |
| Lightning | **Discharge** surrounds you with five pulses over 2.1 seconds. Stay within 3.65 m. The first and last pulses stun. | **Stormstep** dashes through a target. Tap **R** for up to eight passes. Each clean hit stuns and the eighth hits hardest. |

**Free aim.** Release lock-on and face down a street to cast outside a duel. Civilians have 80 HP and show damage above their heads. Loose props have 42 HP. Neither awards score or Ember. Earth impacts can fracture building surfaces while the buildings still block movement. Reset the sandbox to restore the town.

**Water and earth.** Aim within 11 m or cast into open space from the ground. Try **E, E, R** to freeze and then sweep a target away. Riptide restores up to 16 guard on a combat hit. For earth, choose **E, E** to push the wall or **E, R** to feed it to Rift Crush. Tap **R**, **left mouse** or **J** at the finisher prompt for 14 bonus damage. Both moves finish automatically if you wait.

**Lightning.** Use **E**, then tap **R**. Each pass started during Discharge gains 5 damage. Queue another pass during the dash or within 0.92 seconds afterward. Hold A or D to pick a side. Click to follow with a light attack. Switching elements ends the chain. Listen for a continuous electric arc on E and thunder on the first and last R passes.

**Fire.** Press **R** on the ground to rush up to 8 m. A clean opening launches the target. A guard stops the launch and a miss leaves fire where the dash ends. Tap **R**, **left mouse** or **J** once per extra aerial cut. Each adds 12 damage to the base 85. The greatsword has two openings and the other weapons have three. The combo finishes on its own if you wait.

Launch a target within 2.5 seconds of Pyre Coil marking them for **SUNFALL +**. The ground fire lasts 3.2 seconds. All five pulses together deal 19 damage, or 34 when empowered. A separate burn follows the target out of the flames for up to four 3-damage ticks. Fresh hits refresh that burn.

| Weapon | Aerial follow-up |
|---|---|
| Greatsword | Rising cleave, return dash and overhead strike |
| Katana | Draw cut past the shoulder, reverse cut and diagonal dive |
| Twin blades | Four alternating passes through the target and a crossing finish |
| Naginata | Spinning sweep, straight thrust and downward plunge |

See the [commit and file map](COMBAT_README.md#commit-and-file-map), [tuning notes](COMBAT_README.md#where-to-tune) and [playtest checklist](COMBAT_README.md#verification-and-next-playtest).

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
