# Emberstep combat handoff

Open the repository root in VS Code. Start with [AGENTS.md](AGENTS.md) and the [player controls](README.md#controls). Use Unity 6000.7.1f1 and open `Assets/GameDev.unity`. Keep the generated scene intact.

## Review the branch

`combat-flow` starts at `b014a2c`. The branch covers cursor swordplay, evasion, duelist reactions, the four elements, town damage, sound, shaders, camera, HUD and telemetry. For the five gameplay commits covering town damage, status effects and sound, compare `adc69ec` to `5c75ac7`.

```bash
git status --short --branch
git log --reverse --oneline b014a2c..HEAD
git diff --stat adc69ec..5c75ac7
git show --stat 5ef3eb9
git diff --check b014a2c..HEAD
```

### Staging follow-up changes

Use the file map below to find the feature you are changing. Several commits share files, particularly `ElementCombat.cs`. Use `git add -p` to separate unrelated edits in those files. Stage new Unity assets with their matching `.meta` files. Review the staged diff before each commit. Leave generated font and Project Auditor changes out of gameplay commits.

For example, with a change to the two fire scripts, run the following from the repository root. Choose only the fire hunks, check them in Unity, then commit. Existing commits in the map already contain their changes.

```bash
git add -p -- Assets/Scripts/SunfallFire.cs Assets/Scripts/SunfallFx.cs
git diff --cached --check
git diff --cached
git commit -m "Align Sunfall damage with the visible fire edge"
```

Run `git branch --show-current` and `git remote -v` before pushing. Publish `combat-flow` to [AliAlya/Emberstep](https://github.com/AliAlya/Emberstep). Use the command that matches your clone.

| Remote pointing to the fork | Command |
|---|---|
| `fork` when `origin` still points to `noohadnan/Emberstep` | `git push -u fork combat-flow` |
| `origin` after cloning the fork from the README | `git push -u origin combat-flow` |

See [CONTRIBUTING.md](CONTRIBUTING.md#make-a-change) for the checks before submitting a pull request.

## Commit and file map

Read top to bottom. Bare C# filenames are under `Assets/Scripts/`. Other paths start at the repository root. A `+ .meta` suffix includes the adjacent Unity metadata file in that commit. The fork instructions in this update change `README.md` and `COMBAT_README.md`.

### Weapons, input and contact

| Commit | Change | Files |
|---|---|---|
| `ddea601` | Shade moving steel and light the courtyard with Sunfall | `Assets/Art/Characters/Materials/Hero_Blade.mat`, `Assets/Art/Characters/Materials/Hero_Edge.mat`, `Assets/Art/Characters/Materials/Hero_Steel.mat`, `Assets/Resources/Sunfall.shader` + .meta, `Assets/Shaders/CourtyardToon.shader`, `Assets/Shaders/VibrancySkybox.shader` |
| `b767278` | Prepare market props and townsfolk to react to nearby sword swings | `StrikeProp.cs` + .meta, `TownLife.cs`, `Townsfolk.cs` |
| `e186ef6` | Register Sunfall input and combat telemetry | `Assets/Resources/Telemetry/telemetry_registry.ugtr`, `GameLoop.cs`, `TelemetrySubscriber.cs`, `Assets/Settings/InputSystem_Actions.inputactions` |
| `3f52cbf` | Connect cursor cuts, blade parries and weapon-specific Sunfall sequences | `AudioSynthManager.cs`, `BladeGesture.cs` + .meta, `BladeSweep.cs` + .meta, `CameraTargetProxy3D.cs`, `Duelist3D.cs`, `FeelAndVfxManager.cs`, `Fighter.cs`, `GameShellUI.cs`, `HeroPose.cs`, `PlayerController3D.cs`, `SlashRibbon.cs` + .meta, `SunfallCombo.cs` + .meta, `SunfallFire.cs` + .meta, `SunfallFx.cs` + .meta, `TrainingDummy3D.cs`, `Weapons.cs`, `README.md` |
| `35de30b` | Link reversing strokes, circle locked targets and attack out of evasions | `BladeGesture.cs`, `Fighter.cs`, `PlayerController3D.cs` |
| `4342d73` | Give the duelist moving windups, visible guards and punishable recoveries | `Duelist3D.cs`, `HeroPose.cs` |
| `02cf2d8` | Drive cursor cuts with the equipped weapon’s full-body motion and planted feet | `HeroPose.cs` |
| `a48c88f` | Trace the posed limbs and torso and feed contact back into the swing | `BladeSweep.cs`, `HeroPose.cs` |
| `8fd4257` | Taper blade trails and steady the camera through close strafes | `CameraTargetProxy3D.cs`, `SlashRibbon.cs` |
| `7dd33e8` | Rebound cursor strokes off guards and walls without repeat hits | `BladeGesture.cs`, `BladeSweep.cs` |
| `1eeb656` | Document the combat branch, tuning and Play Mode checks | `COMBAT_README.md`, `README.md` |

### Element controls and abilities

| Commit | Change | Files |
|---|---|---|
| `4e3b8ff` | Register elemental actions and ability use events | `Assets/Resources/Telemetry/telemetry_registry.ugtr`, `GameLoop.cs`, `TelemetrySubscriber.cs`, `Assets/Settings/InputSystem_Actions.inputactions` |
| `9d66811` | Add elemental surface shaders for arcs, breaking waves and fractured basalt | `Assets/Resources/ElementVeil.shader` + .meta, `Assets/Resources/Sunfall.shader` |
| `18738ad` | Connect support casts, eight lightning passes and player-triggered aerial strikes | `AudioSynthManager.cs`, `BladeSweep.cs`, `Duelist3D.cs`, `ElementCombat.cs` + .meta, `ElementEffects.cs` + .meta, `FeelAndVfxManager.cs`, `HeroPose.cs`, `PlayerController3D.cs`, `SunfallCombo.cs`, `SunfallFx.cs`, `Weapons.cs` |
| `fa859a4` | Show elemental cooldowns and frame lightning chains and follow-ups | `CameraTargetProxy3D.cs`, `GameShellUI.cs` |
| `22e97e5` | Document elemental controls, timing and Play Mode results | `COMBAT_README.md`, `README.md` |

### Freeze, terrain and combo timing

| Commit | Change | Files |
|---|---|---|
| `c8ddc0b` | Register the freeze follow-up in combat telemetry | `Assets/Resources/Telemetry/telemetry_registry.ugtr`, `GameLoop.cs`, `TelemetrySubscriber.cs` |
| `8619aa3` | Shade faceted ice, rift stone and drifting ground dust | `Assets/Resources/ElementVeil.shader` |
| `a0fd111` | Separate water and earth casts from Sunfall and give each element an E to R combo | `Assets/Resources/Sunfall.shader`, `AudioSynthManager.cs`, `Duelist3D.cs`, `ElementCombat.cs`, `ElementEffects.cs`, `ElementRitual.cs` + .meta, `ElementSurfaces.cs` + .meta, `FeelAndVfxManager.cs`, `HeroPose.cs`, `PlayerController3D.cs`, `SunfallCombo.cs`, `SunfallFire.cs`, `SunfallFx.cs` |
| `3b492fe` | Frame each lift and impact and show freeze and finisher prompts | `CameraTargetProxy3D.cs`, `GameShellUI.cs` |
| `30cb86e` | Document elemental combos and measured Play Mode results | `COMBAT_README.md`, `README.md` |

### Waves, aerial strikes, camera and sound

| Commit | Change | Files |
|---|---|---|
| `2c7fe2d` | Layer rock fractures, surf and thunder around combat timing | `AudioSynthManager.cs`, `ElementAudio.cs` + .meta, `StoneStorm.cs` + .meta |
| `9858a40` | Sweep Tidal Break across the arena, enclose Rift Crush and buffer Sunfall cuts | `Assets/Resources/ElementVeil.shader`, `ElementCombat.cs`, `ElementEffects.cs`, `ElementRitual.cs`, `ElementSurfaces.cs`, `HeroPose.cs`, `PlayerController3D.cs`, `SunfallCombo.cs`, `TidalEffects.cs` + .meta |
| `969e5e0` | Follow the wave and show queued strikes on the HUD | `CameraTargetProxy3D.cs`, `GameShellUI.cs` |
| `9c1eee9` | Add elemental stuns, town damage, free casting and directional twin cuts | `Assets/Resources/Telemetry/telemetry_registry.ugtr`, `BladeGesture.cs`, `BladeSweep.cs`, `Duelist3D.cs`, `ElementCombat.cs`, `ElementEffects.cs`, `ElementRitual.cs`, `GameShellUI.cs`, `HeroPose.cs`, `PlayerController3D.cs`, `StrikeProp.cs`, `SunfallFire.cs`, `TownImpact.cs` + .meta, `TownLife.cs`, `Townsfolk.cs` |
| `6566c23` | Carry each Sunfall strike through the target and trace the dash in flame | `CameraTargetProxy3D.cs`, `SunfallCombo.cs`, `SunfallFx.cs` |
| `20f0371` | Keep Sunfall wide through the draw, aerial passes and landing | `CameraTargetProxy3D.cs` |
| `8bf2724` | Shape lightning into a sharp clap with rolling reflections and mix chained dashes | `AudioSynthManager.cs`, `ElementAudio.cs`, `ElementCombat.cs`, `StoneStorm.cs` |
| `adc69ec` | Record Sunfall camera checks, thunder mix and updated combat controls | `COMBAT_README.md`, `README.md` |

### Persistent damage, status effects and sound

| Commit | Change | Files |
|---|---|---|
| `7a9c1d5` | Track town health, downed civilians and breakable scenery across a run | `Assets/Resources/Telemetry/telemetry_registry.ugtr`, `Duelist3D.cs`, `Fighter.cs`, `GameShellUI.cs`, `StrikeProp.cs`, `TownImpact.cs`, `TownLife.cs`, `TownStructure.cs` + .meta, `Townsfolk.cs`, `TrainingDummy3D.cs`, `Weapons.cs`, `Assets/Shaders/CourtyardToon.shader` |
| `02a36ee` | Give Pyre Coil and Sunfall lingering burns and a directional fire field | `Assets/Resources/Sunfall.shader`, `ElementCombat.cs`, `ElementEffects.cs`, `ElementSurfaces.cs`, `PlayerController3D.cs`, `SunfallCombo.cs`, `SunfallFire.cs`, `SunfallFx.cs` |
| `5ef3eb9` | Sweep Rampart through props and compress Rift Crush before the terrain impact | `CameraTargetProxy3D.cs`, `ElementCombat.cs`, `ElementEffects.cs`, `ElementRitual.cs`, `ElementSurfaces.cs`, `FeelAndVfxManager.cs`, `PlayerController3D.cs` |
| `1136f5a` | Slow soaked targets before a second cast freezes them and show combat statuses | `Duelist3D.cs`, `ElementCombat.cs`, `ElementRitual.cs`, `GameShellUI.cs`, `TidalEffects.cs`, `TownLife.cs` |
| `5c75ac7` | Separate Discharge from Stormstep thunder, stun on each pass and voice forming ice | `AudioSynthManager.cs`, `ElementAudio.cs`, `ElementCombat.cs`, `StoneStorm.cs` |

### Documentation and HUD colours

| Commit | Change | Files |
|---|---|---|
| `7dbd6a0` | Document combat controls, verification and the files in each branch commit | `COMBAT_README.md`, `README.md` |
| `41a0e4d` | Use the shared palette for combat prompts and town health | `GameShellUI.cs`, `Palette.cs` |
| `50bdf31` | Match the combat guide to the project layout and branch workflow | `AGENTS.md`, `COMBAT_README.md`, `README.md` |

## Where to tune

All scripts below live in Assets/Scripts. Preserve the order of input, motor, pose, then contact. BladeSweep uses both fighters' final hand positions. Moving hit detection into Update can put the sword a frame behind the rendered pose.

| Goal | Starting point | Current behavior |
|---|---|---|
| Adjust reversal timing | BladeGesture.Sample and Advance | A reversal past 40% queues a cut. At 93% the returning blade can start without passing through idle. |
| Change step-in distance | PlayerController3D.HandleBlade and BladeStep | Up to 0.54 m, or 0.66 m with twins. Retreat and counters suppress the step. |
| Adjust dodge timing | PlayerController3D.EvadeExit, Sidestep and Roll | Follow-up attacks open at 76%. Invulnerability ends earlier. |
| Change guard pressure | Duelist3D.Update, Defend and OnDefended | A close threat can draw a 0.40 s guard. Another read takes 1.24 s scaled by bout haste. |
| Tune weight and reach | HeroPose.CutClip, SteeredCut, GuidedCut and Balance | The chosen baked take supplies the body motion. Cursor input steers the grip and edge. Movement takes over the legs as stride speed rises. |
| Check physical hits | HeroPose.TouchesBody and BladeSweep.Trace | Trace both blades after hand IK. Resolve interceptions before a body hit. Covered arms stay out of the way of the guard check. |
| Tune the view | CameraTargetProxy3D.LateUpdate and SlashRibbon.Draw | Lock-on follows travel and limits rapid yaw. The trail smooths interior samples and keeps its tip on the weapon. |
| Tune Sunfall | SunfallCombo, SunfallFire and SunfallFx | A full unguarded combo deals 85 base damage. The ground pulses deal 19 total or 34 empowered. A personal burn can continue after leaving the area. |
| Fire | SunfallFire.Reach, ApplyBurn and TickBurns | Five fissures use the same edge for visuals and damage. A new hit refreshes one burn per target. Four ticks of 3 damage occur 0.6 s apart. |
| Water | ElementCombat.Soak, Fighter.Motor, Duelist3D and TownLife | Riptide deals 18 and scales movement to 45% for 2.5 s. The second E freezes and deals 13. Tidal Break deals 84 plus 20 on frozen targets and slows for 3.5 s. |
| Earth | ElementCombat.WallReach and DamageScenery, ElementRitual, ElementSurfaces | Rampart travels up to 9 m and deals 36 to fighters or 56 to scenery. Rift Crush gathers within 4.65 m, closes over 0.22 s and starts falling after 0.39 s. Damage is 96 or 116 with a wall. Stuns last 1.38 s on push and 1.96 s on slam. |
| Lightning | ElementCombat, AudioSynthManager.PlayStormstep, ElementAudio and StoneStorm | Five 7-damage E pulses share a continuous electrical sound. Opening and closing stuns last 0.59 and 0.92 s. R deals 17 per pass or 36 on the eighth, plus 5 while energized. Clean hits stun for 0.72 s, 0.94 s while energized or 1.56 s on the eighth. |
| Town | TownStructure, TownImpact, StrikeProp, GameShellUI and CourtyardToon.shader | Civilian health starts at 80 and loose props at 42. The shader deforms struck buildings while collision stays solid. Reset restores props, civilians and surfaces. |

**Timing and rendering.** The action named `Sunfall` is the shared R binding. `ElementCombat.cs` handles E, recasts and Stormstep. Keep the Flash exclusion in `BladeSweep` to prevent double hits. `ElementRitual.cs` owns the two sword-free casts. A temporary shelf supports the earth lift. The hero pose, surfaces and camera follow the same cast clock. Water and earth gain 14 damage on a timed finish. Keep `Sunfall.shader` and `ElementVeil.shader` in `Assets/Resources/`.

**Camera and audio.** Sunfall uses a 61-degree field of view and 5.8 m base aerial radius. Keep wall checks enabled. `PlayStormstep` plays thunder on passes one and eight, with a lower pitch on eight. Passes four and six use shorter bolts. Discharge has a dedicated stream voice and Ice Bloom uses a rising formation sound. All cues are synthesized locally.

## Verification and next playtest

The five gameplay commits after `adc69ec` and the HUD palette change each compiled from their staged C# sources against the local Unity references. This check does not run Unity or compile the shaders. The latest gameplay and audio changes still need an in-editor pass.

### Earlier results

These results predate the latest status, scenery and sound changes. The old fire total excludes the new personal burn. Temporary test components were removed.

The C# scripts compiled against the project references. Temporary offline checks covered 100 gesture scenarios across four weapons at 15, 30, 60, 120 and 240 FPS. They used simulated mouse and clock input. Baked attack paths passed 1,200 near-contact cases against a stationary approximation of a fighter, including 400 at close range. The distant controls produced no hits. All 15 selected attack clip names have two takes in moves.bytes. The temporary harnesses are outside Git.

The plaza Play Mode run kept the hero and post within the viewport for all 446 measured airborne frames across the four weapons with queued returns. Stormstep reached eight chained passes with E active.

| Input | Observed |
|---|---|
| Water E twice | 18 + 13 damage. The duelist stopped, thawed and resumed moving. A second press during travel worked. |
| Water R on frozen dummy | 104 automatic or 118 with J during the prompt, before adding E damage |
| Earth E, then E | Solid wall blocked the path. Push dealt 36. |
| Earth R | The hero rose 1.13 m, the duelist rose about 5.4 m and the slam dealt 96 per target. |
| Earth E, R, timed R | The raised wall was consumed. The duelist and dummy each took 130. Reset during another cast restored the weapon, position and control. |
| Fire E, R and extra cuts | 46 from E, 85 base plus two 12-point cuts, then five ticks totalling 34. Combined damage was 189. |
| Lightning E and chained R | Eight passes with an attack follow-up. |

### Play Mode checklist

Run the checks in the regular Editor and exit Play Mode afterward. Repeat melee and airborne tests with all four weapons.

1. Tap left for the normal chain. Hold left, drag across, then reverse late. Check for one impact per blade and no snap to idle. With twins, click right during the hold and compare single and crossed paths.
2. Lock on, circle in both directions and cut. Check feet, elbow bends, the camera at close range and the ability to back away without an automatic step inward.
3. Sidestep into a light attack. Double-tap dodge into a roll, then attack near the end. Check that the new attack has no leftover invulnerability.
4. Draw a guard and wait for the opening. Strike a wall, a loose prop and the dummy. A wall should stop the cursor cut, a prop should rock and the dummy should score. Freeze a civilian with E twice, check that score stays unchanged and reset to release them.
5. Swipe into a pale glint. Check that the blades meet, the parry scores once and a red attack still requires a dodge. Repeat while strafing.
6. Try Fire R against a guard, in open space and on a marked opponent. Queue aerial cuts. Check both fighters remain visible near walls and roofs, then leave the fire and watch the burn finish. Reset mid-burn.
7. Hit a moving duelist and a walking civilian with Water E. Check the slow, recast during travel, freeze, rising ice sound and thaw. Time R on a frozen target. Check that the status clears on thaw or recovery and that the damage labels stay legible against the scenery.
8. Push Earth E through a prop into a building. Check debris, surface deformation and solid collision. Repeat with E then R to see the jaws close before the slam. Verify stuns, civilian HP, disappearance on defeat and restoration on reset. Check the Console for material or shader errors.
9. Use Lightning E alone and listen for continuous electricity. Chain eight R passes with and without E. Check stun recovery between passes, thunder on one and eight, and whether the tails mask other hits.
10. Inspect the Console without clearing earlier entries. Follow the [telemetry checks](AGENTS.md) with Unity CLI connected. Check all ten ability identifiers and confirm town damage earns no duel score.
