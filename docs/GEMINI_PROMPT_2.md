You are adding four more independent modules to Emberstep, a third-person sword-fighting game in Unity 6000.7.1f1 (URP, C#). Your first five modules (`TownPaths`, `SpawnPicker`, `TownCurfew`, `SiegeSave`, `SiegeAudio`) are merged and working. Another agent, Claude, is building new monsters and a city that burns down over seven nights at the same time. Claude will call your new modules after merging your branch. You don't need anything from Claude, and you should finish without waiting for it.

## Set up

1. Keep using your own copy at /Users/noohadnan/GameDev/Emberstep-gemini, on the branch `siege-support`. Claude works in /Users/noohadnan/GameDev/Emberstep, so never edit, switch branches or run Unity commands there.
2. Read AGENTS.md in your copy again and follow it.
3. Pass `--project-path /Users/noohadnan/GameDev/Emberstep-gemini` to every `unity command`, because two Editors may be open.
4. Two files there were changed by Unity itself (`.vscode/settings.json` and `Assets/Settings/UniversalRenderPipelineGlobalSettings.asset`). Leave them out of your commits.

## Boundaries

- Put all new files, shaders included, in `Assets/Scripts/SiegeSupport/`, namespace `Emberstep`. Commit the `.meta` files.
- Don't edit any existing file, your own first five modules included. Claude has already changed two of them.
- Don't create `Assets/Scripts/Siege/`, `Assets/Resources/Demons/` or `Assets/Art/Characters/Demons/`. Those are Claude's.
- If something seems impossible without editing an existing file, do the rest and describe the problem in your report.
- Leave the duelist alone (`Duelist3D.cs`, the "Ashen Ronin"). Don't use, mention or hint at him.
- Don't build monsters, waves, burning houses, lighting or UI. Claude is making those.
- Add no packages and no downloaded assets.

## The modules

Keep these class names and public signatures exactly, because Claude is writing code against them. Private details are up to you. Components must work when added from code to an empty GameObject, with no Inspector setup, and must do nothing until they are called.

A swing is always described the same way: where the fighter stands, the way they face, how far the blade reaches in metres, and the half-angle of its arc in degrees.

### 1. SwordMarks.cs

    public class SwordMarks : MonoBehaviour
    {
        public static SwordMarks Instance { get; }
        public void Cut(Vector3 origin, Vector3 forward, float range, float arc, bool heavy);
        public void Clear();
    }

Leaves a cut on whatever the blade touched, the way bullets leave marks in Valorant: it is there at once, readable, and gone a little later.

- Find walls, props and ground with physics casts across the arc. The obstacles are the BoxColliders under `Arena_CircularCourtyard/Environment/Colliders` and the floor collider. Ignore characters. A swing that touches nothing leaves nothing.
- The visible walls don't sit exactly on their colliders, so a flat quad on the collider would float or sink. Project the mark onto the visible surface instead, for example with a box drawn by your own shader that reads the camera depth texture. Project settings must not change, so turn that texture on for the main camera from code.
- A mark is a long, thin, slightly curved gash, tapered at both ends, with a splintered edge. It starts with a hot orange glow that cools within a second, then stays as a dark cut and fades out after about 12 seconds. Heavy cuts are longer and wider and add short cracks. Vary the angle and shape so two cuts never look the same.
- It has to be readable by day and also at night, when the town is almost black.
- Add a small burst of splinters or dust at the point of contact.
- Use a fixed pool of 48 marks and reuse the oldest. Allocate nothing once running.

### 2. BreakableProps.cs

    public class BreakableProps : MonoBehaviour
    {
        public static BreakableProps Instance { get; }
        public event Action<Vector3, float> Broke;    // where, and how big in metres
        public int Strike(Vector3 origin, Vector3 forward, float range, float arc, float force); // how many broke
        public void RestoreAll();
    }

- The props are the children of `Arena_CircularCourtyard/Environment/Props`, named by model with a number, such as `Fire_Buckets_12`. Only light, loose things break: names starting with `Goods_`, `Clutter_`, `Potted_Plants`, `Fire_Buckets`, `Street_Clutter_Pack`, `Rice_Bales`, `Broken_Cart`, `Handcart`, `Rest_Bench`, `Cafe_Table`, `Bamboo_Fence`, `Laundry_Frame`, `Nobori_Banner`, `Market_Stall`, `Tea_Stall`, `Weapon_Rack`, `Training_Props`, `Signpost`, `Washing_Spot`, `Stone_Planter_Cluster` and `Notice_Board`. Never lamps, stone lanterns, shrines, bridges, trees, wells, animals or anything fixed to a house.
- Index them once by place, so a swing doesn't search 1,270 objects.
- A broken prop disappears and bursts into pieces that fly away from the blow, tumble, land and sink after a few seconds. The models' meshes can't be read at runtime, so build a few shard shapes in code (planks, splinters, pot pieces, cloth scraps), choose them by the kind of prop, and draw them with the prop's own materials so the colours match.
- Pieces never collide with fighters or push them. Use a fixed pool of at most 160 pieces.
- Some props have a matching box in `Environment/Colliders`, a separate object at about the same place. Switch that box off while the prop is broken. Match carefully, and never switch off a house wall, a bridge edge or a canal edge.
- After about 40 seconds a prop comes back, but only while the camera can't see it and nobody stands in its place. `RestoreAll` brings everything back at once.

### 3. VillagerReactions.cs

    public class VillagerReactions : MonoBehaviour
    {
        public static VillagerReactions Instance { get; }
        public void Alarm(Vector3 origin, Vector3 forward, float range, bool heavy); // a sword was swung here
        public void Calm();                                                         // everyone back to normal at once
    }

People notice when the hero swings a sword near them. They are never hit, hurt or knocked down.

- Within about 2.5 m, or in front of the blade: a sharp flinch with the arms up, a step or two back, then cowering for a moment.
- Up to about 6 m: turn to the hero, lean away and back off. Some hurry a short way off.
- Up to about 11 m: stop, look and draw back a little.
- Repeated swings within a few seconds make people more afraid: they run up to 8 m away and stay longer. One swing far off should barely matter.
- Vary it by who they are, from the start of the object's name. `Guard` stands firm and lifts his spear, `Child` runs first, `Elder` is slow and shields the face, and people who sit or carry a crate react only with the upper body. Give each person a slightly different delay, so a crowd ripples instead of moving as one.
- When it's quiet again, everyone walks back to their place and carries on as before, facing the same way.
- `TownLife` moves the walkers and turns some of the others, and `Townsfolk` poses the bones in `LateUpdate`, at a lower rate for people far off. Read both before you start. You may set public fields such as `waitTimer`, switch a person's `Townsfolk` off while you pose them, or adjust the bones after it. `TownLife` must stay enabled.
- `MotionLibrary` holds usable clips, among them `walk_back`, `run`, `stagger`, `hurt`, `guard_tb`, `town_walk` and `town_look`. Blend into and out of them, with no popping.
- Nobody walks through a house or into the canal: check `TownPaths.IsWalkable`, and create `TownPaths` in your own tests.
- `TownCurfew` can switch a villager's object off at any moment. Such a person must come back later in their own place and calm.
- Keep it under 0.3 ms a frame with 40 people reacting, and allocate nothing once running.

### 4. MobVoices.cs

    public enum MobVoice { Wolf, Oni, Tengu, Spider, Ghost, King }
    public enum TownSound { WoodBreak, PotBreak, ClothTear, HouseCollapse, SwordOnWood, SwordOnStone }

    public class MobVoices : MonoBehaviour
    {
        public static MobVoices Instance { get; }
        public void Cry(MobVoice who, DemonCry cry, Vector3 position, float size = 1f);
        public void Play(TownSound sound, Vector3 position, float size = 1f);
        public void SetFires(IReadOnlyList<Vector3> fires); // burning places; an empty list or null puts them out
    }

- Synthesize everything in code, the way your `SiegeAudio.cs` does, with the same volume settings, pause behaviour and limits. Spread the work over frames.
- Each voice covers every `DemonCry` with at least two variations. Wolf: growl, snarl, yelp and a long howl. Oni: a deep chesty roar. Tengu: a harsh crow caw. Spider: chittering clicks and a hiss. Ghost: a breathy, wavering wail. King: the oni's voice, much larger, with an echo.
- Fires: a loop of low roar and random crackle on at most three sources, placed at the nearest fires as the listener moves, with no clicks when they change place.
- Use a fixed pool of 12 sources for voices and 8 for the town's sounds.

## Style

Match the existing code: plain English names and comments, a `<summary>` on each class saying what it is for, metres, Y up. Reset static state with `RuntimeInitializeOnLoadMethod(SubsystemRegistration)`, because Play Mode starts without reloading scripts.

## Checks

Put test scripts in a temporary folder outside the repository. In Play Mode, create the components from code and don't save the scene. Look at your own screenshots for everything visible. Check that:

1. The project recompiles with no errors, and the Console shows no new errors in Play Mode.
2. Marks lie on the visible surface of at least ten walls of different houses, on the ground and on a prop, by day. For night, call `Shader.SetGlobalFloat("_Night", 1)`, dim the sun, and put both back afterwards.
3. 100 swings in open space leave no marks. 100 swings along a wall reuse the pool without allocating.
4. Each breakable kind breaks and comes back. List every collider you switch off, with its prop, and confirm that none belongs to a house, bridge or canal.
5. In the busiest street and in the plaza, one swing and then ten quick ones cause the reactions above. Everyone is back in place, facing the right way, within a minute. Report the largest leftover distance and angle.
6. Villagers sent home by `TownCurfew` in the middle of a reaction come back normal.
7. Every sound plays without errors. You may not be able to judge how they sound, so say so and tell the user how to listen to each one.
8. Report the average and worst time per frame, and the memory allocated, for each module while it is busy.

## Finishing

The user approves local commits on the `siege-support` branch. Make one commit for each module. Don't push, merge or open a pull request.

End with a short report: what works, the numbers from the checks above, what you could not check, and anything Claude should know when connecting the modules.
