# Emberstep: guide for coding agents

Third-person sword-fighting sandbox in a generated castle town. Unity 6000.7.1f1, URP 17.7, C#. People will find this useful too. Setup and controls are in [README.md](README.md), and the pull request steps are in [CONTRIBUTING.md](CONTRIBUTING.md).

## Project notes

- Telemetry: update the registry manifest (`Assets/Resources/Telemetry/telemetry_registry.ugtr`) first and the instrumentation (`Assets/Scripts/TelemetrySubscriber.cs`) second when content is added.

## Rules

- Do what was asked. Don't refactor, upgrade packages or change the Unity version along the way.
- Look at `git status` before you start. Uncommitted changes belong to someone, so never discard them.
- Commit or push only when asked.
- The project is under the GNU GPL v3, with an added permission for Unity in `NOTICE.md`. Don't change `LICENSE` or `NOTICE.md` unasked, and don't add third-party material without its source and a compatible license.
- Never edit `Assets/GameDev.unity` as text. Use the Editor or the scripts below.
- Never run `AssembleCourtyard.All`, `ExpandTown` or `Place` on the current scene: they put an older map over the town and save it. `AssembleTown.Place` is the current one.
- Commit `.meta` files with their assets. Don't commit `Builds/`, `Library/` or `__pycache__/`.
- Report what you checked and what you didn't. There are no tests or CI, so "it compiles" is not "it works".

## Code map (`Assets/Scripts`, namespace `Emberstep`)

| File | Job |
|---|---|
| `GameLoop.cs` | Owns the run state (Ready, Running, Paused...), combo, damage and duels. Raises the events others listen to |
| `Fighter.cs` | Shared by hero and duelist: attacks, health, guard, parries, staggers, movement |
| `PlayerController3D.cs` | The hero: turns input into actions |
| `BladeGesture.cs`, `BladeSweep.cs`, `SlashRibbon.cs` | Read mouse strokes, check blade contact after the pose and draw the trail |
| `ElementCombat.cs`, `ElementRitual.cs` | Parts of `PlayerController3D` that handle support casts, Stormstep, Tidal Break and Rift Crush |
| `SunfallCombo.cs`, `SunfallFire.cs`, `SunfallFx.cs` | Fire combo, lingering damage and effects |
| `ElementEffects.cs`, `ElementSurfaces.cs`, `TidalEffects.cs` | Draw the elemental attacks, surfaces and debris |
| `ElementAudio.cs`, `StoneStorm.cs` | Synthesize and play elemental sound effects |
| `Duelist3D.cs` | The opponent's decisions |
| `Weapons.cs` | `Move`, `Weapon` and `Armory.All`: every weapon's timing, reach and damage |
| `HeroPose.cs` | Plays movement clips on the 77-joint skeleton. Never changes timing, damage or movement |
| `MotionLibrary.cs` | Reads `Resources/Motion/moves.bytes` (fighters) and `town.bytes` (townsfolk) |
| `ClothChains.cs` | Coat, sleeve, scarf and cord physics |
| `TownLife.cs` | Walkers, workers, birds and leaves. `WardAt` says which ward a place is in |
| `Townsfolk.cs` | One villager's pose, with a lower update rate at a distance |
| `TownImpact.cs`, `StrikeProp.cs`, `TownStructure.cs` | Track civilian and prop damage, link scenery colliders and restore damaged surfaces on reset |
| `CameraTargetProxy3D.cs` | Exploring and battle camera |
| `GameShellUI.cs` | Title, HUD, pause and touch controls, all built in code |
| `FeelAndVfxManager.cs`, `AudioSynthManager.cs` | Effects, hit-stop, shake and synthesized sound |
| `LiveOpsManager.cs` | Cloud save, remote config, leaderboard. Must keep working offline |
| `TelemetrySubscriber.cs` | Turns game events into telemetry |
| `Palette.cs`, `Ease.cs`, `TrainingDummy3D.cs`, `SafeAreaFitter.cs` | Colours, easing, the dummy, notch-safe UI |

`PlayerController2D`, `CameraTargetProxy`, `ParallaxLayer` and `TrainingDummy` are left from the 2D version and aren't in the scene. Don't build on them.

Input lives in `Assets/Settings/InputSystem_Actions.inputactions`. Some names are Unity's defaults: `Interact` is the heavy attack, and `Sprint` and `Crouch` both dodge. `Element` cycles elements, `Support` casts E and `Sunfall` handles R for all four elements. See the [combat guide](COMBAT_README.md#where-to-tune) for timing and the playtest checklist.

## Conventions

- Match the file you are in. Comments and names are plain English, and a `<summary>` says what a class is for.
- Metres, Y up, north is +Z. Buildings and props face -Z at yaw 0; people face +Z.
- Models use `Assets/Shaders/CourtyardToon.shader`: vertex colour RGB is painted shade, alpha is how much it sways in the wind.
- UI colours come from `Palette`.
- Townsfolk are scenery. They never implement `IStrikeTarget`. A separate `TownImpact` component receives hits and keeps them out of duel targeting and scoring.
- Nothing downloads or runs an AI model in the game. Movement is baked beforehand.

## Working with the Editor

The project includes `com.unity.pipeline`, so an open Editor can be driven with the [Unity CLI](https://docs.unity.com/en-us/unity-cli). Run these from the project folder:

```bash
unity status --until-ready
unity command script recompile
unity command script recompile_status
unity command editor.playmode start
unity command editor.playmode stop
unity command console status
```

Repeat `recompile_status` until it says `completed`, and read any errors it lists. Don't use `console clear`, which also removes the user's own entries.

## Checking a change

1. Recompile with no errors.
2. Enter Play Mode, try the change, then stop Play Mode.
3. `console status` reports `consoleErrors: 0`.
4. If you touched telemetry, run both. The second one checks the last play session:

   ```bash
   unity command insights.events telemetry_validate_registry
   unity command insights.events telemetry_verify
   ```

5. `git status` shows only what you meant to change.

## The town

`ArtSource/town_plan.py` decides streets, wards, houses, props, people and walking routes, and writes `town_plan.json`. `AssembleTown.cs` puts that in the scene.

```bash
python3 ArtSource/town_plan.py
unity command script run --file ArtSource/AssembleTown.cs --entry AssembleTown.Models --timeout 60
unity command script run --file ArtSource/AssembleTown.cs --entry AssembleTown.Place --timeout 60
```

- The plan must list `none` under `PROBLEMS` before you place it.
- `Models` is only needed when a model changed.
- `Place` deletes and rebuilds the whole `Environment` object and saves the scene. It refuses to run in Play Mode.
- If streets moved, also rebuild the ground with `build_town_props.py -- City_Floor`.

## Building models

The scripts run in Blender without a window. This is the macOS path; use your own elsewhere.

```bash
/Applications/Blender.app/Contents/MacOS/Blender -b --factory-startup --python ArtSource/build_town_props.py -- Goods_Fish
```

| Script | Makes | Then run in Unity |
|---|---|---|
| `build_town_props.py` | Town props and the floor | `AssembleTown.Models`, `AssembleTown.Place` |
| `build_environment.py` | Buildings, trees and scenery | `AssembleTown.Models`, `AssembleTown.Place` |
| `build_townsfolk.py` | Villagers | `SetupTownsfolk.All` |
| `build_rigged_hero.py` | Hero and duelist bodies | `SetupRigged.All` |
| `build_characters.py` | Weapons, dummy and shared clothing code | |
| `paint_textures.py` | Textures | |

Names after `--` limit a build to those pieces. Without them, a script rebuilds everything.

## Movement

Making new clips needs NVIDIA Kimodo through a `kimodo-mlx` setup in `../Kimodo`, beside this repository. It isn't included, and you only need it to create clips. The steps are in [ArtSource/base/README.md](ArtSource/base/README.md). Townsfolk clips use `generate_motion.py --town`, then `bake_town.py`.

## Adding content

**A weapon**
1. Declare its duel phase, `phase_duel_<id>`, in the telemetry registry.
2. Model it in `build_characters.py`.
3. Describe its attacks in `ATTACKS` in `soma.py`, then generate and bake the clips. Reusing existing clips skips this step.
4. Add it to `Weapons.cs` and `Armory.All`.
5. Add a `Weapon5` input action, and check that the HUD's weapon slots still fit.

**A prop**
1. Add a function with `@piece(width, depth)` to `build_town_props.py`. The planner reads that size to keep the space clear.
2. Build it, place it in `town_plan.py`, then run `Models` and `Place`.

**A kind of villager**
1. Add it to `build_townsfolk.py`, build it and run `SetupTownsfolk.All`.
2. Use it in `town_plan.py`, then run `Place`.

**A ward**
1. Declare `phase_ward_<id>` in the telemetry registry.
2. Add it to `town_plan.py`.
3. Add it to `TownLife.WardAt`, which telemetry reads, and give it a name in `GameShellUI.GetDistrict`.

## Telemetry

- Registry first, code second. An id the registry doesn't declare is flagged as unregistered.
- Contexts open and close strictly last in, first out: session, play, attempt, screen, phase. A ward phase closes while a duel phase is open.
- Record nothing that identifies a player.
