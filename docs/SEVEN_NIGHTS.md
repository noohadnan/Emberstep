# Seven Nights

A survival mode for Emberstep. By day the hero walks the normal town. Every night demons attack. Survive seven nights to win; fall once and the run is over.

## The game

| Part | Rule |
|---|---|
| Start | A second choice on the title screen. The current sandbox stays as it is |
| Day | About 2 minutes. Normal town and villagers, no enemies. Press N to bring the night early. The last day is longer, with three offerings to gather before the final fight |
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

## Where it lives in the code

`Assets/Scripts/Siege/` holds the rules, demons and looks:

| File | Job |
|---|---|
| `SiegeDirector` | Day, dusk, night and dawn, and the table of waves |
| `DemonKind`, `Demon` | What sets each kind apart, and how all of them fight |
| `DemonBody`, `WolfBody`, `DemonLimbs` | How they move |
| `FoxDragon`, `FoxBody`, `FoxFire` | The last boss: her decisions, her movement, and her fire and whom it hurts |
| `Offerings` | The three gifts of day 7, left in places where she fights. They last one night and are not saved, so a continued day 7 sets them out again |
| `Blessing` | The nine gifts to choose from. `PlayerController3D` applies them |
| `TownRuin`, `TownGlow`, `NightSky` | What burns, the light from houses, the stars and moon |

`Assets/Scripts/SiegeSupport/` holds what they rely on:

| File | Job |
|---|---|
| `TownPaths`, `SpawnPicker` | The way to the hero from anywhere, and places for demons to appear |
| `TownCurfew`, `VillagerReactions` | Villagers going home at dusk, and reacting to a swung sword |
| `SiegeSave` | Saves, loads and clears a run on this device |
| `SwordMarks`, `BreakableProps` | Cuts that glow and fade, and props that smash and come back |
| `SiegeAudio`, `MobVoices` | Night sounds, each demon's voice, fire and breaking |

The demons are built by `ArtSource/build_demons.py` in Blender, then set up in Unity with `ArtSource/SetupDemons.cs`.
