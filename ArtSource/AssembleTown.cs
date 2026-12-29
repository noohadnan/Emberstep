using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Builds the town in Assets/GameDev.unity from ArtSource/town_plan.json (town_plan.py). Replaces AssembleCourtyard.Place.
/// unity command script run --file ArtSource/AssembleTown.cs --entry AssembleTown.Models|Place
/// Models: materials and import settings, only needed when a model changed. Place: rebuilds Environment and saves the scene.</summary>
public static class AssembleTown
{
    const string Root = "Assets/Art/Environment/", Folk = "Assets/Art/Characters/Townsfolk/";
    [System.Serializable] public class Piece { public string model, ward; public float x, y, z, yaw, scale; }
    [System.Serializable] public class Block { public float x, z, w, d, yaw, h; }
    [System.Serializable] public class Person { public string who, act, holds; public float x, y, z, yaw, size; public bool still; }
    [System.Serializable] public class Point { public float x, z; }
    [System.Serializable] public class Walker { public string who, walk; public float speed, x, z; public int next; public Point[] route; }
    [System.Serializable] public class Ward { public string name, roof, plaster; }
    [System.Serializable] public class Plan { public Piece[] buildings, props; public Block[] solids; public Person[] people; public Walker[] walkers; public Ward[] wards; }
    static Plan Read() => Newtonsoft.Json.JsonConvert.DeserializeObject<Plan>(File.ReadAllText("ArtSource/town_plan.json"));
    static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }
    static T At<T>(string path) where T : Object => AssetDatabase.LoadAssetAtPath<T>(path);

    static Material Tint(string name, string from, string hex)
    {
        string path = Root + "Materials/" + name + ".mat"; var src = At<Material>(Root + "Materials/" + from + ".mat"); var m = At<Material>(path);
        if (!m) { m = new Material(src); AssetDatabase.CreateAsset(m, path); } else m.CopyPropertiesFromMaterial(src);
        m.SetColor("_BaseColor", Hex(hex)); EditorUtility.SetDirty(m); return m;
    }

    public static string Models()
    {
        AssetDatabase.Refresh(); var plan = Read();
        foreach (var w in plan.wards) { Tint("Env_Roof_" + w.name, "Env_Roof", w.roof); Tint("Env_Plaster_" + w.name, "Env_Plaster", w.plaster); }
        var water = Tint("Env_Water", "Env_Cloth", "#6FB2BE"); water.SetTexture("_BaseMap", At<Texture2D>(Root + "Textures/T_Plaster.png")); water.SetFloat("_WindStrength", 0); water.SetFloat("_Translucency", 0); EditorUtility.SetDirty(water); AssetDatabase.SaveAssets();
        var used = plan.buildings.Concat(plan.props).Select(p => p.model).Append("City_Floor").Append("Fallen_Leaves").Distinct(); int done = 0;
        foreach (var name in used)
        {
            var mi = AssetImporter.GetAtPath(Root + "Models/" + name + ".fbx") as ModelImporter; if (!mi) { Debug.LogError("No model " + name); continue; }
            bool heavy = new FileInfo(mi.assetPath).Length > 220000 && name != "City_Floor"; bool ready = mi.animationType == ModelImporterAnimationType.None && mi.importNormals == ModelImporterNormals.Import && mi.GetExternalObjectMap().Count > 0 && mi.generateMeshLods == heavy;
            if (ready) continue; done++;
            mi.bakeAxisConversion = false; mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.None; mi.importCameras = false; mi.importLights = false; mi.importNormals = ModelImporterNormals.Import; mi.importTangents = ModelImporterTangents.None; mi.isReadable = false; mi.generateMeshLods = heavy; mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; mi.SaveAndReimport();
            foreach (var slot in AssetDatabase.LoadAllAssetsAtPath(mi.assetPath).OfType<Material>().Select(m => m.name).Distinct().ToArray()) { var mat = At<Material>(Root + "Materials/" + slot + ".mat"); if (mat) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), slot), mat); else Debug.LogError("No material " + slot + " for " + name); }
            mi.SaveAndReimport();
        }
        return $"{done} models imported";
    }

    static Transform Group(Transform p, string n) { var g = new GameObject(n).transform; g.SetParent(p, false); return g; }
    static readonly HashSet<string> Flat = new HashSet<string> { "City_Floor", "Fallen_Leaves", "Fallen_Leaves_Patch", "Canal_Bank", "Canal_Dock", "Street_Flags", "Alley_Clothesline", "Toys", "Backdrop_Mountains_Large", "Backdrop_Clouds_Large" };
    static Transform Put(Transform parent, string model, Vector3 pos, float yaw, float scale = 1, string name = null)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(At<GameObject>(Root + "Models/" + model + ".fbx"), parent); go.name = name ?? model;
        go.transform.localPosition = pos; go.transform.localRotation = Quaternion.Euler(0, yaw, 0); go.transform.localScale = Vector3.one * scale;
        foreach (var r in go.GetComponentsInChildren<MeshRenderer>()) r.shadowCastingMode = Flat.Contains(model) ? ShadowCastingMode.Off : ShadowCastingMode.On;
        return go.transform;
    }

    public static string Place()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != "Assets/GameDev.unity" || EditorApplication.isPlaying) return "Open Assets/GameDev.unity in Edit Mode first";
        var plan = Read(); var arena = scene.GetRootGameObjects().First(g => g.name == "Arena_CircularCourtyard").transform; var old = arena.Find("Environment");
        var env = new GameObject("Environment").transform; env.SetParent(arena, false); var lights = Group(env, "LanternLights");
        if (old) { foreach (var l in old.GetComponentsInChildren<Light>(true)) l.transform.SetParent(lights, true); Object.DestroyImmediate(old.gameObject); }

        var ground = Group(env, "Courtyard"); Put(ground, "City_Floor", Vector3.zero, 0); Put(ground, "Fallen_Leaves", Vector3.zero, 0);
        var houses = Group(env, "Buildings"); var props = Group(env, "Props"); var trees = Group(env, "Trees"); var number = new Dictionary<string, int>();
        string Next(string n) { number.TryGetValue(n, out int k); number[n] = k + 1; return n + "_" + (k + 1); }
        foreach (var p in plan.buildings)
        {
            var t = Put(houses, p.model, new Vector3(p.x, p.y, p.z), p.yaw, p.scale, p.model == "Forge_Stall" ? "Forge_Stall_East" : Next(p.model)); // TownLife finds the forge by this name
            if (string.IsNullOrEmpty(p.ward)) continue;
            Material roof = At<Material>(Root + "Materials/Env_Roof_" + p.ward + ".mat"), wall = At<Material>(Root + "Materials/Env_Plaster_" + p.ward + ".mat");
            foreach (var r in t.GetComponentsInChildren<MeshRenderer>()) r.sharedMaterials = r.sharedMaterials.Select(m => m.name == "Env_Roof" ? roof : m.name == "Env_Plaster" ? wall : m).ToArray();
        }
        foreach (var p in plan.props)
        {
            bool tree = p.model.StartsWith("Maple") || p.model.StartsWith("Tree"); var t = Put(tree ? trees : props, p.model, new Vector3(p.x, p.y, p.z), p.yaw, p.scale, Next(p.model));
            if (tree || p.model.StartsWith("Canal") || p.model.StartsWith("Bridge") || p.model == "Dye_Racks") continue;
            var lod = t.gameObject.AddComponent<LODGroup>(); lod.SetLODs(new[] { new LOD(.022f, t.GetComponentsInChildren<Renderer>()) }); lod.RecalculateBounds(); // small things vanish when they are a few pixels tall
        }
        var walls = Group(env, "Colliders");
        foreach (var s in plan.solids) { var g = Group(walls, "Solid"); g.localPosition = new Vector3(s.x, s.h / 2, s.z); g.localRotation = Quaternion.Euler(0, s.yaw, 0); g.gameObject.AddComponent<BoxCollider>().size = new Vector3(s.w, s.h, s.d); }
        var back = Group(env, "Backdrop"); Put(back, "Backdrop_Mountains_Large", Vector3.zero, 0); Put(back, "Backdrop_Clouds_Large", Vector3.zero, 0);
        string people = People(plan, env);
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        return $"buildings {plan.buildings.Length} props {plan.props.Length} colliders {plan.solids.Length} lights {lights.childCount} {people}";
    }

    // ---------- people ----------
    static readonly Dictionary<string, float> Height = new Dictionary<string, float> { { "Woman", .93f }, { "Elder", .92f }, { "Child", .66f }, { "Merchant", .97f }, { "Worker", .98f }, { "Sweeper", .96f }, { "Guard", 1.02f }, { "Smith", 1.02f } };
    static readonly Dictionary<string, int[]> Wears = new Dictionary<string, int[]> { { "Guard", new[] { 3 } }, { "Elder", new[] { 2, 5, 6, 3 } }, { "Worker", new[] { 0, 3, 4, 6 } }, { "Smith", new[] { 6, 3 } }, { "Sweeper", new[] { 6, 7 } } };
    static string People(Plan plan, Transform env)
    {
        var group = Group(env, "NPCs"); var rnd = new System.Random(7); var life = env.gameObject.AddComponent<Emberstep.TownLife>(); var so = new SerializedObject(life);
        Material Dye(string slot, int i) => At<Material>(Folk + "Materials/" + slot + "_" + i + ".mat");
        Transform Make(string who, string act, string walk, string holds, Vector3 pos, float yaw, bool moves, bool curious)
        {
            var go = (GameObject)PrefabUtility.InstantiatePrefab(At<GameObject>(Folk + who + ".fbx"), group); go.name = who + "_" + group.childCount; Height.TryGetValue(who, out float h);
            go.transform.localPosition = pos; go.transform.localRotation = Quaternion.Euler(0, yaw, 0); go.transform.localScale = Vector3.one * (h > 0 ? h : 1) * (.97f + .06f * (float)rnd.NextDouble());
            int main = Wears.TryGetValue(who, out var some) ? some[rnd.Next(some.Length)] : rnd.Next(8), accent = rnd.Next(6), under = rnd.Next(4);
            foreach (var r in go.GetComponentsInChildren<Renderer>()) r.sharedMaterials = r.sharedMaterials.Select(m => m.name.StartsWith("Folk_Main") ? Dye("Folk_Main", main) : m.name.StartsWith("Folk_Accent") ? Dye("Folk_Accent", accent) : m.name.StartsWith("Folk_Under") ? Dye("Folk_Under", under) : m).ToArray();
            var lod = go.GetComponent<LODGroup>(); var l = lod.GetLODs(); l[0].screenRelativeTransitionHeight = .42f; l[1].screenRelativeTransitionHeight = .13f; l[2].screenRelativeTransitionHeight = .022f; lod.SetLODs(l);
            foreach (var r in l[2].renderers) r.shadowCastingMode = ShadowCastingMode.Off;
            var body = new SerializedObject(go.AddComponent<Emberstep.Townsfolk>()); body.FindProperty("act").stringValue = act; body.FindProperty("walk").stringValue = walk; body.FindProperty("curious").boolValue = curious; body.FindProperty("holds").enumValueIndex = System.Array.IndexOf(System.Enum.GetNames(typeof(Emberstep.Townsfolk.Prop)), who == "Porter" ? "Crate" : holds); body.ApplyModifiedPropertiesWithoutUndo();
            var cap = go.AddComponent<CapsuleCollider>(); cap.radius = .27f; cap.height = 1.75f; cap.center = new Vector3(0, .9f, 0);
            if (moves) { var rb = go.AddComponent<Rigidbody>(); rb.isKinematic = true; rb.useGravity = false; }
            return go.transform;
        }
        var list = so.FindProperty("stationaryNpcs"); list.arraySize = plan.people.Length;
        for (int i = 0; i < plan.people.Length; i++)
        {
            var p = plan.people[i]; var t = Make(p.who, p.act, "town_walk", p.holds, new Vector3(p.x, p.y, p.z), p.yaw, false, p.act != "town_pray" && p.act != "town_hammer");
            var e = list.GetArrayElementAtIndex(i); e.FindPropertyRelative("root").objectReferenceValue = t; e.FindPropertyRelative("baseRotation").quaternionValue = Quaternion.Euler(0, p.yaw, 0); e.FindPropertyRelative("phase").floatValue = i * 1.17f; e.FindPropertyRelative("lookAtHero").boolValue = p.act == "town_sell" || p.act == "town_guard";
        }
        var move = so.FindProperty("walkers"); move.arraySize = plan.walkers.Length;
        for (int i = 0; i < plan.walkers.Length; i++)
        {
            var w = plan.walkers[i]; var to = w.route[w.next]; var t = Make(w.who, w.who == "Guard" ? "town_guard" : "town_look", w.walk, w.who == "Guard" ? "Staff" : "None", new Vector3(w.x, 0, w.z), Mathf.Atan2(to.x - w.x, to.z - w.z) * Mathf.Rad2Deg, true, true);
            var e = move.GetArrayElementAtIndex(i); e.FindPropertyRelative("root").objectReferenceValue = t; e.FindPropertyRelative("body").objectReferenceValue = t.GetComponent<Emberstep.Townsfolk>(); e.FindPropertyRelative("speed").floatValue = w.speed; e.FindPropertyRelative("index").intValue = w.next; e.FindPropertyRelative("phase").floatValue = i * 1.73f;
            var r = e.FindPropertyRelative("route"); r.arraySize = w.route.Length; for (int j = 0; j < w.route.Length; j++) r.GetArrayElementAtIndex(j).vector3Value = new Vector3(w.route[j].x, 0, w.route[j].z);
        }
        so.FindProperty("leafMaterial").objectReferenceValue = At<Material>(Root + "Materials/Env_FallenLeaf.mat"); so.ApplyModifiedPropertiesWithoutUndo();
        return $"standing {plan.people.Length} walking {plan.walkers.Length}";
    }
}
