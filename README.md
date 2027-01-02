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
| Follow-up during an ultimate | Left click or J | X |
| Heal | H | D-pad up |
| Next weapon | Q | D-pad right |
| Pick a weapon | 1–4 | |
| Pause | Esc | |

### Fighting with the mouse

With lock-on active, A and D circle your target. W closes the distance and S backs off. Shift sidesteps while locked on. Press it twice to roll. You can start a light, heavy or cursor cut in the last quarter of an evade.

Hold left to take control of the weapon. The camera stays steady while you drag. Tab keeps you facing your opponent. Swipe to start a cut. Curve the mouse path to steer the edge through contact. Reverse during the follow-through to queue another cut, or pause to settle back into stance. Each stroke spends guard. The greatsword takes longer to turn, the katana changes direction quickly, and the naginata pivots around a wider grip.

A short step carries the edge into reach. Back away to give up the step. A raised guard or solid wall knocks a steered cut back. Try drawing out the duelist's guard with one stroke, then changing direction as it drops.

Twin blades use one hand per swipe while the other stays in guard. Swipe left to cut with the right blade or right to cut with the left. Vertical swipes alternate hands. Click right while holding left to toggle a two-blade cross-cut for the next swipe. Releasing left resets the mode. A parry can use both blades. Right-click alone still guards.

Swipe toward a pale glint to counter. The weapon moves into the path of the incoming blade for a brief catch. Holding still gives no protection. Dodge red attacks with Shift. You can strafe, back away or dodge during normal swings. Armored moves and plunges still commit you to the attack.

### Elemental combat

Press **V** to cycle elements independently of your weapon. The top-left HUD shows your element and the moves bound to **E** and **R**. Switching elements keeps the remaining cooldowns. **F** still spends Ember on your weapon art.

| Element | E support | R ultimate |
|---|---|---|
| Fire | **Pyre Coil** winds two flames toward the target. The streams hit on the way in and explode where they meet. | **Sunfall** leaves a shrinking fire zone for 3.2 seconds. Staying inside for all five pulses adds 19 damage. Hit a smouldering target with the launcher within 2.5 seconds of Pyre Coil detonating to widen the flames and raise that total to 34. Look for **SUNFALL +**. |
| Water | **Riptide** wraps the first person or practice post it reaches. Combat targets restore 16 guard. Tap **E** again to freeze them for 1.95 seconds. You can queue this while the water travels. | **Tidal Break** sweeps a breaking wave forward and crashes down in ice. Catching a combat target restores up to 22 health. A frozen target takes 20 extra damage. |
| Earth | **Rampart** raises a solid wall for 4.5 seconds. Press **E** again to drive it forward. Leave room between you and the opponent for it to rise. | **Rift Crush** raises the ground beneath you and draws nearby enemies and debris into a falling mass of rock. Absorbs a nearby raised wall for 20 extra damage. Refills guard. |
| Lightning | **Discharge** surrounds you with five pulses over 2.1 seconds. Stay within 3.65 m to hit. | **Stormstep** dashes past a target. Press **R** again for up to eight passes. The eighth strike hits harder. |

**Free aim.** Release Tab lock and face down a street to cast without a duel. Civilians can take damage, freeze and fall. Loose market goods and practice props can break. Both recover after five seconds or on reset. They give no score or Ember. Buildings and shared scenery colliders stay in place.

**Water and earth.** Cast **R** from the ground. Aim at a target within 11 m or cast into open space. At the on-screen prompt, tap **R**, **left mouse** or **J** to finish early for 14 bonus damage. The move finishes automatically if you wait. Try **E → E → R** for water or **E → R** for earth. A second earth **E** launches the wall, so choose between pushing it and feeding it into the ultimate.

**Fire.** Use R on the ground to rush up to eight metres toward a locked target or an enemy ahead. A clean opening hit launches them into the weapon combo below. A guard stops the launch. Tap **R**, **left mouse** or **J** to queue another pass through the target at the next airborne hit. A missed launcher leaves fire where the dash ends. Each connected return adds 12 damage to the base 85. The greatsword has two opportunities, the other weapons allow up to three. A single tap queues one cut. The original combo still plays if you leave the mouse alone.

**Lightning.** Lock on, use **E**, then tap **R**. Each dash started during Discharge gains 5 damage. Press R during a dash to queue the next, or within 0.92 seconds of the pass ending. Hold A or D to pick a side. Click during a dash to follow with your weapon's light attack. The ultimate cooldown runs for six seconds from the most recent cast. Switching elements ends the lightning chain.

| Weapon | Aerial follow-up |
|---|---|
| Greatsword | Rising cleave, return dash and overhead strike |
| Katana | Draw cut past the shoulder, reverse cut and diagonal dive |
| Twin blades | Four alternating passes through the target and a crossing finish |
| Naginata | Spinning sweep, straight thrust and downward plunge |

See the [combat handoff](COMBAT_README.md) for the commit map, tuning notes and playtest checklist.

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
