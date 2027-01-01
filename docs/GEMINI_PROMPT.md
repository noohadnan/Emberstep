You are adding five independent support modules to Emberstep, a third-person sword-fighting game in Unity 6000.7.1f1 (URP, C#). Another agent, Claude, is building a new mode at the same time: by day the hero walks a town, and each night demons attack for seven nights. Claude will call your modules after merging your branch. You don't need anything from Claude, and you should finish without waiting for it.

## Set up

1. The repository is at /Users/noohadnan/GameDev/Emberstep. Claude works in that folder, so never edit, switch branches or run Unity commands there. Make your own copy from it:

   git -C /Users/noohadnan/GameDev/Emberstep worktree add ../Emberstep-gemini -b siege-support main

2. Work only in /Users/noohadnan/GameDev/Emberstep-gemini. Read AGENTS.md there first and follow it.
3. Open that folder in its own Unity Editor. If you can't, ask the user to. The first import takes a while.
4. Pass `--project-path /Users/noohadnan/GameDev/Emberstep-gemini` to every `unity command`, because two Editors will be open.

## Boundaries

- Put all code in `Assets/Scripts/SiegeSupport/`, namespace `Emberstep`. Commit the `.meta` files, including the folder's.
- Don't edit any existing file. That includes scripts, the scene, the telemetry registry, input actions, project settings, packages and docs. If Unity changes one by itself, leave it out of your commit.
- Don't create `Assets/Scripts/Siege/`. That folder is Claude's.
- If something seems impossible without editing an existing file, do the rest and describe the problem in your report.
- Leave the duelist alone (`Duelist3D.cs`, the "Ashen Ronin"). He is being saved for the story, so don't use, mention or hint at him.
- Don't build demons, waves, a day/night cycle, lighting or UI. Claude is making those.
- Add no packages and no downloaded assets.

## The modules

Keep these class names and public signatures exactly, because Claude is writing code against them. Private details are up to you. Components must work when added from code to an empty GameObject, with no Inspector setup.

### 1. TownPaths.cs

Tells many demons how to walk to one goal, the hero.

    public class TownPaths : MonoBehaviour
    {
        public static TownPaths Instance { get; }
        public bool Ready { get; }
        public void SetGoal(Vector3 position);            // may be called every frame
        public Vector3 DirectionFrom(Vector3 position);   // flat unit vector, or zero if there is no route
        public float DistanceFrom(Vector3 position);      // metres along the route, or infinity
        public bool IsWalkable(Vector3 position);
    }

- Use one shared flow field over a grid, not a path for each demon.
- The town is flat and lies within 96 m of the origin. Its obstacles are the roughly 900 BoxColliders, many of them rotated, under `Arena_CircularCourtyard/Environment/Colliders`. Read those. Ignore characters, who also have colliders.
- Allow for a walker with a 0.45 m radius. Never cut diagonally between two blocked cells.
- The canal near z = -43.5 can only be crossed on its five bridges, at x = -45.3, -23.7, 0, 23.7 and 45.3. Make sure all five stay open in your grid.
- If the goal or a walker stands in a blocked cell, use the nearest open one.
- Recalculate only when the goal enters another cell, and spread the work over frames. Aim for under 1 ms a frame, with no memory allocated once running. Keep answering from the last finished field meanwhile.

### 2. SpawnPicker.cs

    public static class SpawnPicker
    {
        public static bool TryPick(Vector3 hero, Camera camera, float minDistance, float maxDistance, out Vector3 point);
    }

- Returns an open point whose straight-line distance from the hero is in the range, and which `TownPaths` can route from.
- Prefer points the camera can't see, either outside its view or behind a building. If there are none, accept a visible point in the farther half of the range.
- Avoid returning nearly the same point twice in a row. Return false if nothing fits, and never loop without a limit.

### 3. TownCurfew.cs

    public class TownCurfew : MonoBehaviour
    {
        public static TownCurfew Instance { get; }
        public bool StreetsEmpty { get; }
        public void SendHome(float seconds);        // everyone is gone by the end of this time
        public void ReturnToStreets(float seconds); // everyone is back by the end of this time
        public void SetImmediately(bool home);      // for loading a saved run
    }

- Get the villagers from the public `Walkers` and `StationaryNpcs` of the scene's `TownLife`. There are about 430.
- Hide each one by deactivating its root object, and spread the changes over the given time. Take people the camera can't see first, so few vanish in view. Bring them back the same way.
- `TownLife` must stay enabled, because it also runs the birds and leaves. After a return, everyone must stand and walk as before.
- A call made while another is still running takes over cleanly.

### 4. SiegeSave.cs

    [Serializable]
    public class SiegeProgress
    {
        public int version = 1;
        public int day = 1;              // the morning to continue from, 1 to 7
        public float health = 100f;
        public int flasks = 3;
        public float ember;
        public int weapon;               // index in Armory.All
        public int demonsSlain;
        public float secondsPlayed;
        public string[] blessings = Array.Empty<string>();
    }

    public static class SiegeSave
    {
        public static bool HasRun { get; }
        public static int BestNight { get; }             // survives Clear
        public static void Save(SiegeProgress progress);
        public static bool TryLoad(out SiegeProgress progress);
        public static void Clear();
        public static void RecordNight(int nightsSurvived);
    }

- Save JSON in `Application.persistentDataPath`. Write a temporary file first and then swap it in, so a crash can't ruin the save.
- A missing, damaged or newer-version file returns false and never throws. Bring out-of-range values back into range.
- Keep it on this device. Don't use `LiveOpsManager`, `PlayerSave` or any network service, and store nothing that identifies the player.

### 5. SiegeAudio.cs

    public enum DemonCry { Rise, Growl, Attack, Hurt, Death, Howl }

    public class SiegeAudio : MonoBehaviour
    {
        public static SiegeAudio Instance { get; }
        public void SetNight(float amount);       // 0 is day and silent, 1 is full night ambience
        public void SetIntensity(float amount);   // 0 is calm, 1 is a desperate fight
        public void PlayNightHorn();
        public void PlayDawnBell();
        public void PlayCry(DemonCry cry, Vector3 position, float size = 1f); // larger is deeper
    }

- Synthesize every sound in code, as `AudioSynthManager.cs` does. Use no audio files.
- Night ambience: a low wind and drone in a quiet Japanese castle town. Intensity adds a slow taiko pulse that becomes faster and fuller. Loops must not click.
- The horn is a distant conch shell (horagai). The dawn bell is a large bronze temple bell with a long decay.
- Demon cries should sound throaty and unnatural, not like electronic beeps. Give each kind at least three variations.
- Cries are 3D sounds from a fixed pool of 12 sources. When all are busy, replace the quietest or oldest. Limit how many of the same cry can start at once.
- Follow `AudioSynthManager.MusicVolume` and `SfxVolume` as they change, and lower the ambience while the game is paused.
- Creating the clips must not cause a visible freeze, so spread the work over frames if needed.

## Style

Match the existing code: plain English names and comments, a `<summary>` on each class saying what it is for, metres, Y up. Reset static state with `RuntimeInitializeOnLoadMethod(SubsystemRegistration)`, because Play Mode starts without reloading scripts.

## Checks

Put test scripts in a temporary folder outside the repository. In Play Mode, create the components from code and don't save the scene. Check that:

1. The project recompiles with no errors, and the Console shows no new errors in Play Mode.
2. From 200 random open points across all wards, following `DirectionFrom` reaches the plaza (0, 0, 0) without entering a blocked cell. List any that fail.
3. Routes from south of the canal cross at a bridge, and all five bridges are open.
4. 200 `TryPick` calls from different places return valid, reachable points. Report how many were in view.
5. Villagers are all hidden and all return, including when `SendHome` is interrupted by `ReturnToStreets`.
6. A save survives a round trip, and a damaged file returns false.
7. With 12 walkers asking for directions while the goal moves, report the average and worst time per frame and the memory allocated.
8. Every sound plays without errors. You may not be able to judge how they sound, so say so and tell the user how to listen to each one.

## Finishing

The user approves local commits on the `siege-support` branch. Make one commit for each module. Don't push, merge or open a pull request.

End with a short report: what works, the results and numbers from the checks above, what you could not check, and anything Claude should know when connecting the modules.
