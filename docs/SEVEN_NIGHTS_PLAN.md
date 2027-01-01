# Seven Nights: shared plan

A survival mode for Emberstep. By day the hero walks the normal town. Every night demons attack. Survive seven nights to win; fall once and the run is over.

Work is split between two agents, Claude and Gemini. Each has its own folder, branch and files. Gemini's first instructions are in [GEMINI_PROMPT.md](GEMINI_PROMPT.md) (done and merged) and its second in [GEMINI_PROMPT_2.md](GEMINI_PROMPT_2.md). They need nothing from this file.

## The game

| Part | Rule |
|---|---|
| Start | A second choice on the title screen. The current sandbox stays as it is |
| Day | About 2 minutes. Normal town and villagers, no enemies. Ring the shrine bell to bring the night early |
| Dusk | Villagers go indoors, the light drops, a horn sounds |
| Night | Demons arrive in waves. The moon crosses the sky as waves fall, and dawn comes when the last demon dies, so running away does not win |
| Dawn | Health and flasks refill. The hero picks one of three blessings, such as a longer parry window or a fourth flask |
| Death | The run ends and shows the night reached. A new run starts from day 1 |
| Quitting | The run is saved at each dawn and continues from that morning |
| Victory | Dawn after night 7 |

**The brother.** The current duelist does not appear in Seven Nights at all: no fight, cameo, dialogue or hint. `Duelist3D.cs`, his model and the sandbox duel are not changed.

### Demons

One new kind joins every night, and the earlier kinds keep coming, so the nights stack.

| Night | New | What it does | How the hero answers |
|---|---|---|---|
| 1 | Gaki, the hungry ghost | Slow, comes in numbers, claws | Wide swings, parries |
| 2 | Okami, the wolf | Fast and frail. Circles, then leaps from outside sword range | Dodge or parry the leap |
| 3 | Oni, the ogre | Huge, with an iron club. Its slam cannot be blocked | Dodge the red warning, then punish |
| 4 | Tengu, the crow demon | Jumps in from far off, cuts twice, hops away | Parry the pair, or catch the landing |
| 4, last wave | Shuten-doji, the oni king | The mid-week boss: a great demon with a health bar who calls gaki to help | Dodge the red slam, clear his helpers, then punish |
| 5 | Jorogumo, the spider woman | Low and wide, stabs with her front legs in quick strings | Get beside her |
| 6 | Yurei, the ghost | Fades out and appears behind the hero | Turn when she vanishes |
| 7 | Tamamo, the nine-tailed dragon | Comes alone. Claws and bites, pounces, sweeping and chasing beams, pillars from the sky, a wheel of nine beams. Three stages in three parts of the town | Keep moving, use houses as cover, jump the shockwaves, and strike while she catches her breath |

At most 12 demons are alive at once, and only 2 attack at the same time. The others circle. This keeps a crowd readable with the existing parry and dodge timing.

### The city falls

- **Every night more of it burns.** Each night picks more houses. They catch fire during the night, and by morning they are charred, holed and sagging. Damage stays for the rest of the run and depends only on the night number, so a continued run looks the same and nothing extra is saved.
- **Walls keep their colliders,** so streets and routes stay the same however bad it looks.
- **The hero's sword marks the town for a while.** Cuts on walls and ground glow, darken and fade. Light props smash and are whole again later. None of it is permanent.
- **Villagers react to a swung sword** by flinching, backing away, cowering or running, and then go back to what they were doing. They are never hurt.

## Who owns what

| | Claude | Gemini |
|---|---|---|
| Folder | `Emberstep`, branch `seven-nights` | `../Emberstep-gemini`, branch `siege-support` |
| New code | `Assets/Scripts/Siege/` | `Assets/Scripts/SiegeSupport/` |
| Job | Rules, demons, combat, art, night lighting, HUD, balance, telemetry, merging | Pathfinding, spawn points, villager curfew, saving, night audio |
| Existing files | The only one who edits them | Edits none |
| Scene, settings, packages | The only one who edits the scene. Nobody changes packages | Edits none |

Gemini's code never refers to Claude's. Claude calls Gemini's after the merge. So neither waits for the other, and the merge adds only new files.

## Gemini's modules

First round, merged:

| Module | What Claude gets from it |
|---|---|
| `TownPaths` | Which way to walk from any point to reach the hero |
| `SpawnPicker` | A reachable place for a demon to appear, out of the camera's view |
| `TownCurfew` | Sends all villagers indoors and brings them back |
| `SiegeSave` | Saves, loads and clears a run on this device |
| `SiegeAudio` | Night ambience, horn, dawn bell and demon voices |

Second round:

| Module | What Claude gets from it |
|---|---|
| `SwordMarks` | Glowing cuts on walls and ground that fade |
| `BreakableProps` | Light props that smash when struck and come back |
| `VillagerReactions` | People who react to a swung sword |
| `MobVoices` | A voice for each new kind, and the sounds of fire and breaking |

## Claude's stages

1. **One playable night.** Done.
2. **Merge Gemini's first five modules.** Done.
3. **The mobs.** Done: `DemonKind` holds what sets each apart, and the wave table is in `SiegeDirector`.
4. **The city falls.** Done: `TownRuin` decides what burns and `CourtyardToon` draws it.
5. **Merge Gemini's second round** and connect it to the hero's swings and the demons' blows. Done.
6. **Night counter and the blessing choice.** Done: `Blessing` lists the nine gifts, `PlayerController3D` applies them and `GameShellUI` draws the moons and the choice.
7. **Telemetry, balance and speed.** Done. Waves are balanced in `SiegeDirector`, and each demon's numbers in `DemonKind`.
8. **The last boss.** Done: `FoxDragon` decides, `FoxBody` moves her and `FoxFire` draws her fire and decides whom it hurts. On day 7 `Offerings` leaves three gifts in the places where she fights: one more flask, a full ember and a ward against her fire. They last one night and are not saved, so a continued day 7 sets them out again.

Each stage ends with a playable game, so work can stop at any of them if usage runs short.

## What the current code needs (Claude)

| File | Why |
|---|---|
| `PlayerController3D.cs` | `Fall()` brings a dead hero back at full health. In this mode it must end the run |
| `GameLoop.cs` | Knows one mode and one opponent. Its Won and Lost states exist but are never used |
| `GameShellUI.cs` | Has no screen for Won or Lost, so both would leave the screen empty |
| `Fighter.cs` | `Equip()` needs a `swordPivot`, so demons need one even with bare claws |
| `FeelAndVfxManager.cs` | Shows practice damage numbers whenever there is no duel, which would include demon fights |
| `CameraTargetProxy3D.cs` | The battle camera sits close behind the hero for a duel. A crowd needs more distance |
| `AudioSynthManager.cs` | The daytime ambience has to fade at night |
| `TelemetrySubscriber.cs` | Always reports `mode_sandbox` |

`Fighter.Land()` already hits everyone inside a swing's arc, so the hero can fight crowds without changes to it.

## Risks

- **Speed.** The scene already holds about 430 villagers and 1,270 props. Hiding villagers at night should free time for demons. The limit of 12 is a guess until measured.
- **Narrow streets.** Demons may jam in alleys and on the five canal bridges.
- **The scene file.** It cannot be merged by hand, which is why only Claude edits it.
