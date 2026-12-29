// Imports the painted textures and Blender models, creates the materials and places everything in Assets/GameDev.unity.
// Run with the project open in Unity:
//   unity command script run --file ArtSource/AssembleCourtyard.cs --entry AssembleCourtyard.All
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

public static class AssembleCourtyard
{
    const string Root = "Assets/Art/Environment/";
    static readonly string[] Cutouts = { "T_Foliage", "T_Leaf", "T_GrassTuft" };

    public static string All() { Import(); Materials(); Remap(); return Place(); }

    public static string Import()
    {
        AssetDatabase.Refresh();
        foreach (var path in Directory.GetFiles(Root + "Textures", "*.png"))
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            string n = Path.GetFileNameWithoutExtension(path);
            bool alpha = Cutouts.Contains(n) || n.StartsWith("T_Cloud");
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = true;
            ti.mipmapEnabled = true;
            ti.maxTextureSize = 2048;
            ti.npotScale = TextureImporterNPOTScale.None;
            ti.filterMode = FilterMode.Trilinear;
            ti.anisoLevel = 8;
            ti.textureCompression = TextureImporterCompression.CompressedHQ;
            ti.alphaSource = alpha ? TextureImporterAlphaSource.FromInput : TextureImporterAlphaSource.None;
            ti.alphaIsTransparency = alpha;
            ti.mipMapsPreserveCoverage = Cutouts.Contains(n);
            ti.alphaTestReferenceValue = 0.45f;
            ti.wrapMode = alpha || n == "T_Medallion" || n == "T_Banner" ? TextureWrapMode.Clamp : TextureWrapMode.Repeat;
            ti.SaveAndReimport();
        }
        return "ok";
    }

    static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }

    static Material Mat(string name, string tex, string tint, float band = 0.35f, bool cutout = false, float wind = 0, float translucency = 0,
        string emission = null, float emissionPower = 0, string shadow = "#8F7DB4", float tiling = 1, bool twoSided = false)
    {
        string path = Root + "Materials/" + name + ".mat";
        Directory.CreateDirectory(Root + "Materials");
        var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        var shader = Shader.Find(name.StartsWith("Env_Cloud") ? "Emberstep/PaintedCard" : "Emberstep/CourtyardToon");
        if (m == null) { m = new Material(shader); AssetDatabase.CreateAsset(m, path); }
        m.shader = shader;
        if (tex != null) m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Textures/" + tex + ".png"));
        m.SetTextureScale("_BaseMap", Vector2.one * tiling);
        m.SetColor("_BaseColor", Hex(tint));
        if (!name.StartsWith("Env_Cloud"))
        {
            m.SetColor("_ShadowTint", Hex(shadow));
            m.SetFloat("_RimStrength", 0f);
            m.SetFloat("_BandPaint", band);
            m.SetFloat("_VertexTint", 1f);
            m.SetFloat("_AlphaClip", cutout ? 1 : 0);
            if (cutout) m.EnableKeyword("_ALPHATEST_ON"); else m.DisableKeyword("_ALPHATEST_ON");
            m.renderQueue = cutout ? (int)RenderQueue.AlphaTest : -1;
            m.SetFloat("_Cull", cutout || twoSided ? 0 : 2);
            m.SetFloat("_WindStrength", wind);
            m.SetFloat("_Translucency", translucency);
            m.SetColor("_EmissionColor", emission == null ? Color.black : Hex(emission).linear * emissionPower);
            m.SetFloat("_EmissionFromMap", emission != null && tex != null ? 1 : 0);
        }
        EditorUtility.SetDirty(m);
        return m;
    }

    public static string Materials()
    {
        Mat("Env_Flagstone", "T_Flagstone", "#DCDAE6");
        Mat("Env_Slab", "T_Slab", "#F0E8E4");
        Mat("Env_Medallion", "T_Medallion", "#FFFFFF");
        Mat("Env_Masonry", "T_Masonry", "#E9E2F0");
        Mat("Env_Granite", "T_Granite", "#F4ECF0");
        Mat("Env_Trim", "T_Granite", "#FFEFD8");
        Mat("Env_Moss", "T_Grass", "#D8E6B8");
        Mat("Env_Rock", "T_Rock", "#F0E8F4");
        Mat("Env_Plaster", "T_Plaster", "#FFF6E6");
        Mat("Env_WoodRed", "T_Wood", "#A5483F");
        Mat("Env_Vermilion", "T_Wood", "#DB4A38");
        Mat("Env_WoodDark", "T_Wood", "#6B3A48");
        Mat("Env_WoodNatural", "T_Wood", "#C4905F");
        Mat("Env_Black", "T_Wood", "#3A3048");
        Mat("Env_Bronze", "T_Granite", "#F2B552");
        Mat("Env_Steel", "T_Granite", "#DDE6F4");
        Mat("Env_RoofTeal", "T_RoofTile", "#35A79C");
        Mat("Env_RoofBlue", "T_RoofTile", "#4286D2");
        Mat("Env_RoofRed", "T_RoofTile", "#C4414F");
        Mat("Env_RoofGold", "T_RoofTile", "#DD9E40");
        Mat("Env_Bark", "T_Bark", "#EFE4E4");
        Mat("Env_Maple", "T_Foliage", "#FFFFFF", 0.4f, true, 0.09f, 0.15f, shadow: "#A070B0");
        Mat("Env_Maple2", "T_Plaster", "#C8283C");
        Mat("Env_Shrub", "T_Foliage", "#8CB872", 0.5f, true, 0.05f, 0.2f, shadow: "#6F86A8");
        Mat("Env_FallenLeaf", "T_Leaf", "#EC4650", 0.2f, true, translucency: 0.4f);
        Mat("Env_Leaf", "T_Leaf", "#F6C566", 0.2f, true, translucency: 0.5f);
        Mat("Env_GrassTuft", "T_GrassTuft", "#F2F6E0", 0.2f, true, 0.12f, 0.4f, shadow: "#6F86A8");
        Mat("Env_Grass", "T_Grass", "#E4ECDC");
        Mat("Env_Forest", "T_Grass", "#B9C4CE", 0.6f);
        Mat("Env_Mountain", "T_Rock", "#C9BEDC", 0.6f);
        Mat("Env_Snow", "T_Plaster", "#F6F2FF", 0.5f, shadow: "#A9A4DA");
        Mat("Env_Shoji", "T_Shoji", "#FFF2DC", 0.1f, emission: "#FFC98A", emissionPower: 0.55f);
        Mat("Env_Lantern", "T_Lantern", "#FFE4D4", 0.1f, emission: "#FFB48A", emissionPower: 1.5f);
        Mat("Env_Glow", null, "#FFDE9C", 0, emission: "#FFD48A", emissionPower: 1.6f);
        Mat("Env_Banner", "T_Banner", "#FFFFFF", 0.1f, wind: 0.35f, translucency: 0.45f, twoSided: true);
        Mat("Env_Paper", "T_Plaster", "#FFFFFF", 0.1f, wind: 0.25f, translucency: 0.5f, twoSided: true);
        Mat("Env_Rope", "T_Bark", "#F0CF92", tiling: 2);
        Mat("Env_CloudA", "T_CloudA", "#FFFFFF");
        Mat("Env_CloudB", "T_CloudB", "#FFFFFF");
        AssetDatabase.SaveAssets();
        return "ok";
    }

    public static string Remap()
    {
        foreach (var path in Directory.GetFiles(Root + "Models", "*.fbx"))
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            mi.bakeAxisConversion = false; // Blender already bakes Y-up
            mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.None;
            mi.importCameras = false; mi.importLights = false;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.None;
            mi.isReadable = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard;
            mi.SaveAndReimport();
            foreach (var sub in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(x => x.name).Distinct().ToArray())
                Link(mi, sub);
            foreach (var id in mi.GetExternalObjectMap().Keys.Where(k => k.type == typeof(Material)).ToArray()) Link(mi, id.name);
            mi.SaveAndReimport();
        }
        return "ok";
    }
    static void Link(ModelImporter mi, string name)
    {
        var m = AssetDatabase.LoadAssetAtPath<Material>(Root + "Materials/" + name + ".mat");
        if (m != null) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), m);
        else Debug.LogError("No environment material for slot " + name);
    }

    static Transform Put(Transform parent, string model, Vector3 pos, float yaw = 0, float scale = 1, bool shadows = true, string name = null)
    {
        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Root + "Models/" + model + ".fbx"), parent);
        go.name = name ?? model;
        go.transform.localPosition = pos; go.transform.localRotation = Quaternion.Euler(0, yaw, 0); go.transform.localScale = Vector3.one * scale;
        foreach (var r in go.GetComponentsInChildren<MeshRenderer>())
            r.shadowCastingMode = shadows ? ShadowCastingMode.On : ShadowCastingMode.Off;
        return go.transform;
    }
    static Transform Group(Transform p, string n) { var g = new GameObject(n).transform; g.SetParent(p, false); return g; }
    static Vector3 Polar(float r, float deg, float y = 0) => new Vector3(r * Mathf.Sin(deg * Mathf.Deg2Rad), y, r * Mathf.Cos(deg * Mathf.Deg2Rad));

    public static string Place()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != "Assets/GameDev.unity" || EditorApplication.isPlaying) return "Open Assets/GameDev.unity in Edit Mode first";
        var arena = scene.GetRootGameObjects().First(g => g.name == "Arena_CircularCourtyard").transform;

        var old = arena.Find("Environment"); 
        var env = new GameObject("Environment").transform; env.SetParent(arena, false);
        var lights = Group(env, "LanternLights");
        foreach (var l in arena.GetComponentsInChildren<Light>(true)) { l.transform.SetParent(lights, true); l.transform.localScale = Vector3.one; l.color = Hex("#FFB36B"); l.intensity = 3.2f; l.range = 8f; }
        if (old) Object.DestroyImmediate(old.gameObject);

        // Primitive scenery goes; the wall and floor colliders the hero relies on stay exactly where they were.
        foreach (var r in arena.GetComponentsInChildren<MeshRenderer>(true).Where(r => r && !r.transform.IsChildOf(env)).ToArray())
        {
            if (r.GetComponent<Collider>()) { Object.DestroyImmediate(r.GetComponent<MeshFilter>()); Object.DestroyImmediate(r); }
            else if (r) Object.DestroyImmediate(r.gameObject);
        }
        bool removed = true;
        while (removed)
        {
            removed = false;
            foreach (var t in arena.GetComponentsInChildren<Transform>(true).Where(t => t != arena && !t.IsChildOf(env)).ToArray())
                if (t && t.childCount == 0 && t.GetComponents<Component>().Length == 1) { Object.DestroyImmediate(t.gameObject); removed = true; }
        }

        var c = Group(env, "Courtyard");
        Put(c, "Courtyard_Floor", Vector3.zero, shadows: false);
        Put(c, "Courtyard_Wall", Vector3.zero);
        Put(c, "Torii_Gate", Vector3.zero);
        Put(c, "Wall_Planting", Vector3.zero);
        Put(c, "Fallen_Leaves", Vector3.zero, shadows: false);

        var b = Group(env, "Buildings");
        Put(b, "Pagoda_North", new Vector3(0, 0, 22.6f));
        Put(b, "Pavilion_West", new Vector3(-21.6f, 0, 0), 270);
        Put(b, "Dojo_East", new Vector3(21.6f, 0, 0), 90);
        Put(b, "Teahouse_South", new Vector3(0, 0, -21.4f), 180);

        var p = Group(env, "Props");
        foreach (var a in new[] { 0, 90, 180, 270 })
            foreach (var s in new[] { -1, 1 })
            {
                Put(p, "Stone_Lantern", Quaternion.Euler(0, a, 0) * new Vector3(s * 3.2f, 0, 12.6f), a, name: "Stone_Lantern_" + a + (s < 0 ? "L" : "R"));
                if (a != 180) Put(p, "Nobori_Banner", Quaternion.Euler(0, a, 0) * new Vector3(s * 4.7f, 0, 13.9f), a, name: "Nobori_Banner_" + a + (s < 0 ? "L" : "R"));
            }
        Put(p, "Weapon_Rack", Polar(14.5f, 62), 62);
        Put(p, "Weapon_Rack", Polar(14.5f, 246), 246, name: "Weapon_Rack_2");
        Put(p, "Training_Props", Polar(14.0f, 300), 300);
        Put(p, "Training_Props", Polar(14.0f, 118), 118 + 180, name: "Training_Props_2");

        var t2 = Group(env, "Trees");
        Put(t2, "Maple_A", new Vector3(9.1f, 0, 10.1f), 20, 1f, name: "Maple_NE");
        Put(t2, "Maple_B", new Vector3(-9.1f, 0, 10.1f), 200, 1f, name: "Maple_NW");
        Put(t2, "Maple_B", new Vector3(9.1f, 0, -10.1f), 75, 1f, name: "Maple_SE");
        Put(t2, "Maple_A", new Vector3(-9.1f, 0, -10.1f), 140, 1f, name: "Maple_SW");
        var rnd = new System.Random(5);
        for (int i = 0; i < 20; i++)
        {
            float a = 18 * i + 9 + (float)rnd.NextDouble() * 8 - 4; float near = Mathf.Min(Mathf.Abs(Mathf.DeltaAngle(a, 0)), Mathf.Min(Mathf.Abs(Mathf.DeltaAngle(a, 90)), Mathf.Min(Mathf.Abs(Mathf.DeltaAngle(a, 180)), Mathf.Abs(Mathf.DeltaAngle(a, 270)))));
            float r = (near < 22 ? 31 : 22.5f) + (float)rnd.NextDouble() * 6;
            Put(t2, "Maple_Wild", Polar(r, a, -.15f), (float)rnd.NextDouble() * 360, 1.05f + (float)rnd.NextDouble() * .5f, name: "Maple_Wild_" + i);
        }

        var d = Group(env, "Backdrop");
        Put(d, "Backdrop_Mountains", Vector3.zero, shadows: false);
        Put(d, "Backdrop_Clouds", Vector3.zero, shadows: false);

        EditorSceneManager.MarkSceneDirty(scene);
        return "placed; renderers=" + arena.GetComponentsInChildren<MeshRenderer>().Length + " colliders=" + arena.GetComponentsInChildren<Collider>().Length + " lights=" + arena.GetComponentsInChildren<Light>().Length;
    }
}
