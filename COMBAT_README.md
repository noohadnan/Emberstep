# Emberstep combat handoff

Open the Emberstep folder in VS Code. Read AGENTS.md before changing the game. Use Unity 6000.7.1f1 and Assets/GameDev.unity. Keep the generated scene intact.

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

The [controls guide](README.md#elemental-combat) lists the moves. The input action named Sunfall is still the shared R binding. `ElementCombat.cs` is the elemental part of PlayerController3D. `TickSupport` advances a wave independently of the player's next action. `Rush` sweeps the distance that the CharacterController actually moved. Keep the matching Flash exclusion in BladeSweep to avoid double damage. `SunfallCombo.QueueStrike` reserves one return cut. The pose and contact checks use the same clock while the original choreography waits at contact.

`ElementEffects.cs` renders the support fronts, lightning, stone and water landings. The stone pass writes depth. The arcs use a bright core and translucent halo. Keep both shader assets in Resources. Damage should continue to work with rendering disabled.

**Play Mode results.** Temporary keyboard tests on the greatsword registered 43 damage from Firefront, 26 from Breaker and 36 from a pushed Rampart. The standing wall blocked the test line. All three aerial ults registered two additional hits of 12 each. The lightning run reached eight passes, landed a manual sword follow-up and showed charged and uncharged hits. The probe was removed. A Unity Live Content service error was also present before these tests. Unity CLI was inaccessible for telemetry checks.

**Remaining checks.** Review the later rock shader, closer wall placement, water curvature, dash camera and input buffering on the next Play Mode restart. Repeat with the other weapons. Test moving behind cover, letting the chain expire, resetting while the wall is raised and changing elements during cooldown. Check that a ninth R cannot fire until cooldown ends.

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

The batch editor exited with code 199 when it could not connect to Unity Licensing. Live hand placement, blocked strokes, moving targets, camera motion and the final Sunfall tuning still need a Play Mode pass. Use the regular licensed Editor. Run these checks with each weapon and exit Play Mode afterward.

1. Tap left for the normal chain. Hold left, drag across, then reverse late. Check for one impact per blade and no snap to idle. With twins, click right during the hold and compare crossed and parallel paths.
2. Lock on, circle in both directions and cut. Check feet, elbow bends, the camera at close range and the ability to back away without an automatic step inward.
3. Sidestep into a light attack. Double-tap dodge into a roll, then attack near the end. Check that the new attack has no leftover invulnerability.
4. Draw a guard and wait for the opening. Strike a wall, a loose prop and the dummy. A wall should stop the cursor cut, a prop should rock and the dummy should score. Townsfolk remain scenery.
5. Swipe into a pale glint. Check that the blades meet, the parry scores once and a red attack still requires a dodge. Repeat while strafing.
6. Use R on a clean opening and a raised guard. Check launch, chase, slam, fire damage, stepping out of the fire and resetting mid-burn. Watch for camera clipping near a wall.
7. Inspect the Console without clearing existing entries. With Unity CLI connected, check the telemetry registry and the last session using the commands in AGENTS.md.

For follow-up work in VS Code Codex, start with this prompt.

> Read AGENTS.md and COMBAT_README.md. Compare combat-flow to 3f52cbf. Run the pending combat checks in the regular Unity Editor. Record which weapon, input and phase cause any remaining slide, snap or missed contact. Tune that phase, preserve R and the other controls, and make one local commit per verified fix. Leave pushing to me.
