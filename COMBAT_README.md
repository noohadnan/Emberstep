# Emberstep combat handoff

Open the Emberstep folder in VS Code. Read AGENTS.md before changing the game. Use Unity 6000.7.1f1 and Assets/GameDev.unity. Keep the generated scene intact.

## Sunfall camera and lightning audio

| Commit | Scope |
|---|---|
| 2c7fe2d, 9858a40, 969e5e0 | Element effects, waves, queued strikes and prompts |
| 9c1eee9 | Stuns, town interactions, free casts and twin cuts |
| 6566c23 | Sunfall shoulder passes and flame trails |
| 20f0371 | Wider fire camera and downward lead for the slam |
| 8bf2724 | Lightning timing, reflections and overlapping sound levels |

In CameraTargetProxy3D, Sunfall eases to a 61 degree field of view and a 5.8 m base aerial radius. The camera tracks the pair and leads the fall. Keep wall checks enabled. The plaza Play Mode run kept the hero and post within the viewport for all 446 measured airborne frames across the four weapons with queued returns. Check close walls and low roofs separately.

In AudioSynthManager.PlayLightning, Stormstep uses the long clap on passes one and eight. The last pass plays at 0.84 pitch. Discharge avoids stacking another long roll over a live one. ElementAudio reserves two voices for the tails. StoneStorm shapes the crack and low-pass reflections. All sounds run locally. Play Mode registered all eight passes with E active. The final levels were checked offline against the captured cue timing.

## Review the branch

The local branch `combat-flow` starts at `b014a2c` on main. Nothing has been pushed. The first four commits capture the earlier work. Compare against `3f52cbf` to isolate the newer movement and contact changes. Read in order because the runtime uses the preceding assets and inputs.

| Commit | Files | Lines added / removed | What to review |
|---|---:|---:|---|
| ddea601 | 7 | +126 / -1 | Steel reflections, fire shader, sky and courtyard lighting |
| b767278 | 4 | +100 / -2 | Prop reactions and townsfolk flinches |
| e186ef6 | 4 | +29 / -2 | Sunfall binding, event and registry |
| 3f52cbf | 23 | +2103 / -159 | Shared combat runtime, parry, blade sweep and airborne Sunfall choreography |
| 35de30b | 3 | +112 / -22 | Reversals, footwork, lock-on movement and dodge transitions |
| 4342d73 | 2 | +43 / -10 | Moving opponent, committed attacks and visible guard |
| 02cf2d8 | 1 | +78 / -6 | Full-body cursor swings, lean, foot planting and hand placement |
| a48c88f | 2 | +30 / -9 | Limb and torso contacts, impact recoil |
| 8fd4257 | 2 | +28 / -11 | Camera response and narrower curved trails |
| 7dd33e8 | 2 | +30 / -3 | Rebound when a cursor attack meets a guard or wall |

Run these from Emberstep to inspect the branch.

```bash
git status --short --branch
git log --reverse --oneline b014a2c..HEAD
git diff --stat 3f52cbf..HEAD
git show 35de30b
git diff --check b014a2c..HEAD
```

The local TMP font and Project Auditor settings changes were outside this work. Keep them out of combat commits. When ready, check that origin points to your intended fork with `git remote -v`. Publish the branch with `git push -u origin combat-flow` if that is the correct destination.

## Elemental extension

The elemental work starts after `1eeb656`. Inspect just this extension with `git diff --stat 1eeb656..HEAD`.

| Commit | Review |
|---|---|
| 4e3b8ff | V and E bindings, combat events, registry and telemetry subscriber |
| 9d66811 | ElementVeil and Sunfall shader changes |
| 18738ad | Cast and collision logic, effects, audio, Stormstep chain and interactive air cuts |
| fa859a4 | HUD prompts, cooldowns and dash camera |

### Element combos

Review this pass with `git diff --stat 22e97e5..HEAD`. See the [controls guide](README.md#elemental-combat) for input and timing.

| Commit | Review |
|---|---|
| c8ddc0b | Freeze notification, registry and subscriber |
| 8619aa3 | Faceted ice, shale and dust shaders |
| a0fd111 | Riptide, Ice Bloom, Rift Crush, Pyre Coil and Sunfall synergy |
| 3b492fe | Camera tracking, move names and second-input prompts |

**Inputs and damage.** The action named Sunfall is the shared R binding. `ElementCombat.cs` handles E, recasts, binding and Stormstep. `ElementRitual.cs` owns the two sword-free casts. It moves the hero and duelist through their controllers while the practice post returns to its anchor. The shelf under the player has a temporary collider. The cracks, perimeter stones and orbiting fragments are visual effects. Reset and disable must release every held target and restore both weapon pivots. Water and earth also cast into open ground. TownImpact tracks civilian and loose prop damage separately from duel locks and scoring.

**Animation and rendering.** Gather and CastHand in HeroPose use the same clock as CameraTargetProxy3D and ElementSurfaces. The latter shares the mesh with ElementEffects. Keep the two shader assets in Resources. SunfallCombo handles only fire. Its launcher checks the target of Pyre Coil and passes the result to SunfallFire on landing. The fire ring and damage share a radius. Keep the Flash exclusion in BladeSweep to avoid double damage.

**Play Mode checks.** Temporary greatsword tests in GameDev confirmed the following. The test component was removed afterward.

| Input | Observed |
|---|---|
| Water E twice | 18 + 13 damage. The duelist stopped, thawed and resumed moving. A second press during travel worked. |
| Water R on frozen dummy | 104 automatic or 118 with J during the prompt, before adding E damage |
| Earth E, then E | Solid wall blocked the path. Push dealt 36. |
| Earth R | The hero rose 1.13 m, the duelist rose about 5.4 m and the slam dealt 96 per target. |
| Earth E, R, timed R | The raised wall was consumed. The duelist and dummy each took 130. Reset during another cast restored the weapon, position and control. |
| Fire E, R and extra cuts | 46 from E, 85 base plus two 12-point cuts, then five ticks totalling 34. Combined damage was 189. |
| Lightning E and chained R | Eight passes with an attack follow-up. |

**Remaining checks.** Repeat with dual blades, katana and naginata, especially in tight alleys. Check camera clearance near rooftops and low frame rates. The editor logged a pre-existing Live Content service error. The Unity CLI executable was inaccessible for console and telemetry validation. Registry JSON parsed and all ten ability identifiers appeared in the editor log.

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
| Keep R intact | SunfallCombo, SunfallFire and SunfallFx | A full unguarded combo deals 85 base damage. Five pulses add up to 19 over a 3.2 s ground effect. |

## Verification and next playtest

The C# scripts compiled against the project references. Temporary offline checks covered 100 gesture scenarios across four weapons at 15, 30, 60, 120 and 240 FPS. They used simulated mouse and clock input. Baked attack paths passed 1,200 near-contact cases against a stationary approximation of a fighter, including 400 at close range. The distant controls produced no hits. All 15 selected attack clip names have two takes in moves.bytes. The temporary harnesses are outside Git.

The batch editor exited with code 199 when it could not connect to Unity Licensing. Check hand placement, blocked strokes, moving targets and tight spaces in Play Mode. Use the regular licensed Editor. Run these checks with each weapon and exit Play Mode afterward.

1. Tap left for the normal chain. Hold left, drag across, then reverse late. Check for one impact per blade and no snap to idle. With twins, click right during the hold and compare single and crossed paths.
2. Lock on, circle in both directions and cut. Check feet, elbow bends, the camera at close range and the ability to back away without an automatic step inward.
3. Sidestep into a light attack. Double-tap dodge into a roll, then attack near the end. Check that the new attack has no leftover invulnerability.
4. Draw a guard and wait for the opening. Strike a wall, a loose prop and the dummy. A wall should stop the cursor cut, a prop should rock and the dummy should score. Freeze a civilian with E twice, check that score stays unchanged and reset to release them.
5. Swipe into a pale glint. Check that the blades meet, the parry scores once and a red attack still requires a dodge. Repeat while strafing.
6. Use R on a clean opening and a raised guard. Check launch, chase, slam, fire damage, stepping out of the fire and resetting mid-burn. Watch for camera clipping near a wall.
7. Inspect the Console without clearing existing entries. With Unity CLI connected, check the telemetry registry and the last session using the commands in AGENTS.md.

For follow-up work in VS Code Codex, start with this prompt.

> Read AGENTS.md and COMBAT_README.md. Compare combat-flow to 3f52cbf. Run the pending combat checks in the regular Unity Editor. Record which weapon, input and phase cause any remaining slide, snap or missed contact. Tune that phase, preserve R and the other controls, and make one local commit per verified fix. Leave pushing to me.
