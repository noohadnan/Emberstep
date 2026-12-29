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
    const string CharacterRoot = "Assets/Art/Characters/";
    static readonly string[] Cutouts = { "T_Foliage", "T_Leaf", "T_GrassTuft", "T_StrawTuft" };
    static string MaterialPath(string name) => (name.StartsWith("Hero_") ? CharacterRoot : Root) + "Materials/" + name + ".mat";

    public static string All() { Import(); Materials(); Remap(); ContactShading(); Atmosphere(); Place(); Characters(); return Duel(); }

    public static string Import()
    {
        AssetDatabase.Refresh();
        foreach (var path in Directory.GetFiles(Root + "Textures", "*.png"))
        {
            var ti = (TextureImporter)AssetImporter.GetAtPath(path);
            string n = Path.GetFileNameWithoutExtension(path);
            bool alpha = Cutouts.Contains(n) || n.StartsWith("T_Cloud");
            ti.textureType = TextureImporterType.Default;
            ti.sRGBTexture = n != "T_Breakup";
            ti.mipmapEnabled = true;
            ti.maxTextureSize = n == "T_HeroHaori" ? 4096 : 2048;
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
        string emission = null, float emissionPower = 0, string shadow = "#858292", float tiling = 1, bool twoSided = false)
    {
        string path = MaterialPath(name);
        Directory.CreateDirectory(Path.GetDirectoryName(path));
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

    /// <summary>Turns on the shared weathering for a material.</summary>
    static void Age(Material m, float scale = 1, float grime = 0, float drips = 0, float moss = 0, float edge = 0,
        string layer = null, float layerScale = 1, float coverage = 0, float vertexBoost = 0)
    {
        m.EnableKeyword("_WEATHERED"); m.SetFloat("_Weathered", 1);
        m.SetTexture("_BreakupMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Textures/T_Breakup.png"));
        m.SetFloat("_BreakupScale", .33f * scale);
        m.SetFloat("_GroundGrime", grime); m.SetFloat("_Drips", drips); m.SetFloat("_TopMoss", moss); m.SetFloat("_EdgeWear", edge);
        m.SetTexture("_LayerMap", layer == null ? null : AssetDatabase.LoadAssetAtPath<Texture2D>(Root + "Textures/" + layer + ".png"));
        m.SetFloat("_LayerScale", layerScale); m.SetFloat("_LayerAmount", coverage); m.SetFloat("_LayerVertex", vertexBoost);
        EditorUtility.SetDirty(m);
    }

    public static string Materials()
    {
        // Everything solid is weathered by the same rules; only the amounts differ.
        Age(Mat("Env_Paving", "T_Paving", "#F2EEE4"), moss: 0, layer: "T_Grass", layerScale: 1.6f, coverage: .16f, vertexBoost: 1f);
        Age(Mat("Env_Slab", "T_Slab", "#FFFAF0"), layer: "T_Grass", layerScale: 1.4f, coverage: .12f, vertexBoost: .8f);
        Age(Mat("Env_Medallion", "T_Medallion", "#FFFAF0"), scale: 2f, layer: "T_Grass", layerScale: 5f, coverage: .04f, vertexBoost: .7f);
        Age(Mat("Env_Masonry", "T_Masonry", "#EDE8DE"), grime: .8f, drips: .7f, moss: .45f);
        Age(Mat("Env_Granite", "T_Granite", "#F2ECE0"), grime: .7f, drips: .5f, moss: .3f, edge: .7f);
        Age(Mat("Env_Trim", "T_Granite", "#FFF4E0"), grime: .7f, drips: .7f, moss: .25f, edge: .7f);
        Age(Mat("Env_Moss", "T_Grass", "#EEF0D4"));
        Age(Mat("Env_Rock", "T_Rock", "#F0ECE4"), grime: .5f, moss: .5f, edge: .5f);
        Age(Mat("Env_Plaster", "T_Plaster", "#FFF8EA"), grime: .9f, drips: .9f, layer: "T_Brick", layerScale: 1f, coverage: .16f);
        Age(Mat("Env_WoodRed", "T_Wood", "#8E4238"), grime: .7f, drips: .6f, edge: .8f);
        Age(Mat("Env_Vermilion", "T_Wood", "#B24A38"), grime: .7f, drips: .6f, edge: .9f);
        Age(Mat("Env_WoodDark", "T_Wood", "#6A4E3C"), grime: .6f, drips: .5f, edge: .8f);
        Age(Mat("Env_WoodNatural", "T_Wood", "#A8825C"), grime: .7f, drips: .5f, edge: .7f);
        Mat("Env_Black", "T_Wood", "#3B3530");
        Age(Mat("Env_Bronze", "T_Granite", "#D9A450"), drips: .6f, edge: .8f);
        Age(Mat("Env_Steel", "T_Granite", "#C6CCD0"), edge: .8f);
        Age(Mat("Env_Roof", "T_RoofTile", "#6F7F82"), drips: .4f, moss: .34f, edge: .5f);
        Age(Mat("Env_RoofRidge", "T_Granite", "#77827F"), drips: .4f, moss: .3f, edge: .7f);
        Age(Mat("Env_Bark", "T_Bark", "#F4EADC"), grime: .4f, moss: .4f);
        Age(Mat("Env_Clay", "T_Granite", "#D9A277"), grime: .6f, drips: .6f, edge: .6f);
        Age(Mat("Env_Burlap", "T_Plaster", "#A8967A"), grime: .7f);
        Age(Mat("Env_Straw", "T_Bark", "#FFE0A0", tiling: 2), grime: .5f);
        Mat("Env_Maple", "T_Foliage", "#FFFFFF", 0.4f, true, 0.09f, 0.15f);
        Mat("Env_Maple2", "T_Plaster", "#A83A34");
        Mat("Env_Shrub", "T_Foliage", "#8C9C5C", 0.5f, true, 0.05f, 0.2f);
        Mat("Env_Bloom", "T_Foliage", "#C97A9E", 0.5f, true, 0.05f, 0.2f);
        Mat("Env_FallenLeaf", "T_Leaf", "#C24A3C", 0.2f, true, translucency: 0.4f);
        Mat("Env_Leaf", "T_Leaf", "#D9A560", 0.2f, true, translucency: 0.5f);
        Mat("Env_GrassTuft", "T_GrassTuft", "#F4F2DC", 0.2f, true, 0.12f, 0.4f);
        Mat("Env_Grass", "T_Grass", "#F4F2E0");
        Mat("Env_Forest", "T_Grass", "#A9B8A8", 0.6f);
        Mat("Env_Mountain", "T_Rock", "#B4C2D2", 0.6f);
        Mat("Env_Shoji", "T_Shoji", "#FFF4E0", 0.1f, emission: "#FFC98A", emissionPower: 0.35f);
        Mat("Env_Lantern", "T_Lantern", "#FFE4D4", 0.1f, emission: "#FFB48A", emissionPower: 1.1f);
        Mat("Env_Glow", "T_Plaster", "#FFC98A", 0, emission: "#FFA24E", emissionPower: 1.0f);
        Mat("Env_Banner", "T_Banner", "#FFFFFF", 0.1f, wind: 0.35f, translucency: 0.45f, twoSided: true);
        Mat("Env_Cloth", "T_Plaster", "#FFFFFF", 0.1f, wind: 0.25f, translucency: 0.4f, twoSided: true);
        Mat("Env_Paper", "T_Plaster", "#FFFFFF", 0.1f, wind: 0.05f, translucency: 0.3f, twoSided: true);
        Mat("Env_Rope", "T_Bark", "#F0D8A4", tiling: 2);
        Mat("Env_StrawCard", "T_StrawTuft", "#FFF0D0", 0.3f, true, 0.03f, 0.3f);
        // Characters share the brushwork but skip weathering, and get a rim so they stay readable against the set.
        foreach (var h in new[] {
            Mat("Hero_Haori", "T_HeroHaori", "#FFFFFF", .15f, wind: .02f), Mat("Hero_Lining", "T_HeroSilk", "#A8323A", tiling: 2f, wind: .02f), Mat("Hero_Face", "T_HeroFace", "#EFE4E0", 0, shadow: "#B08C90"), Mat("Hero_Eyeball", "T_HeroEyeball", "#FFFFFF", 0, shadow: "#C4B0B4"), Mat("Hero_Blade", "T_HeroBlade", "#FFFFFF", .1f),
            Mat("Hero_Tunic", "T_HeroWool", "#34303E", tiling: 3f, wind: .02f, twoSided: true), Mat("Hero_Scarf", "T_HeroKnit", "#C4303A", tiling: 3f, twoSided: true),
            Mat("Hero_Hair", "T_HeroHair", "#FFFFFF", .1f), Mat("Hero_Skin", "T_Fabric", "#F2BE9C", shadow: "#A8808A"),
            Mat("Hero_Pants", "T_HeroWool", "#4A4458", tiling: 2.5f), Mat("Hero_Leather", "T_HeroLeather", "#74472F", tiling: 3f), Mat("Hero_Wrap", "T_HeroLinen", "#E2D5BC", tiling: 5f),
            Mat("Hero_Steel", "T_HeroMetal", "#5C6474", tiling: 2f, twoSided: true), Mat("Hero_Bronze", "T_HeroMetal", "#D0A050", tiling: 3f, wind: .02f) })
        { h.SetFloat("_RimStrength", h.name == "Hero_Hair" ? 0.06f : h.name == "Hero_Eyeball" ? 0f : h.name == "Hero_Face" ? 0.10f : h.name == "Hero_Pants" ? 0.05f : 0.22f); EditorUtility.SetDirty(h); }
        Mat("Hero_Rune", null, "#FF9A5C", 0, emission: "#FF784F", emissionPower: 1.3f);
        Mat("Env_CloudA", "T_CloudA", "#FFFFFF");
        Mat("Env_CloudB", "T_CloudB", "#FFFFFF");
        AssetDatabase.SaveAssets();
        return "ok";
    }

    public static string Remap(string only = "")
    {
        AssetDatabase.Refresh();
        foreach (var path in Directory.GetFiles(Root + "Models", "*.fbx").Concat(Directory.GetFiles(CharacterRoot + "Models", "*.fbx")).Where(f => only == "" || only.Split(',').Any(f.Contains)))
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            mi.bakeAxisConversion = false; // Blender already bakes Y-up
            mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.None;
            mi.importCameras = false; mi.importLights = false;
            mi.importNormals = ModelImporterNormals.Import;
            mi.importTangents = ModelImporterTangents.None;
            mi.isReadable = false;
            if (path.Contains("Hero_")) mi.generateMeshLods = true; // the hero is dense up close; the game camera uses a lighter level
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
        var m = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(name));
        if (m != null) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), m);
        else Debug.LogError("No environment material for slot " + name);
    }

    /// <summary>Adds screen-space ambient occlusion to the 3D renderer once, tuned as soft contact shading.</summary>
    public static string ContactShading()
    {
        var data = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRendererData>("Assets/Settings/Renderer3D.asset");
        var type = typeof(UnityEngine.Rendering.Universal.UniversalRendererData).Assembly.GetType("UnityEngine.Rendering.Universal.ScreenSpaceAmbientOcclusion");
        var f = data.rendererFeatures.FirstOrDefault(x => x && x.GetType() == type);
        if (f == null)
        {
            f = (UnityEngine.Rendering.Universal.ScriptableRendererFeature)ScriptableObject.CreateInstance(type);
            f.name = "ContactShading";
            AssetDatabase.AddObjectToAsset(f, data);
            AssetDatabase.TryGetGUIDAndLocalFileIdentifier(f, out string _, out long id);
            var so = new SerializedObject(data);
            var list = so.FindProperty("m_RendererFeatures"); list.arraySize++; list.GetArrayElementAtIndex(list.arraySize - 1).objectReferenceValue = f;
            var map = so.FindProperty("m_RendererFeatureMap"); map.arraySize++; map.GetArrayElementAtIndex(map.arraySize - 1).longValue = id;
            so.ApplyModifiedPropertiesWithoutUndo();
        }
        var s = new SerializedObject(f);
        s.FindProperty("m_Settings.Intensity").floatValue = 1.6f;
        s.FindProperty("m_Settings.Radius").floatValue = 0.45f;
        s.FindProperty("m_Settings.Falloff").floatValue = 60f;
        s.FindProperty("m_Settings.Downsample").boolValue = true;
        s.ApplyModifiedPropertiesWithoutUndo();
        f.Create();
        EditorUtility.SetDirty(f); EditorUtility.SetDirty(data); AssetDatabase.SaveAssets();
        return "ok";
    }

    /// <summary>Daylight blue sky and haze, so the warm stone and timber sit against a cool distance.</summary>
    public static string Atmosphere()
    {
        var sky = RenderSettings.skybox;
        sky.SetColor("_ZenithColor", Hex("#6E9BD0")); sky.SetColor("_MidSkyColor", Hex("#A6C4E4")); sky.SetColor("_HorizonColor", Hex("#DCE7EE"));
        EditorUtility.SetDirty(sky);
        RenderSettings.fogColor = Hex("#BACCDF");
        RenderSettings.fogStartDistance = 38; RenderSettings.fogEndDistance = 170;
        RenderSettings.ambientSkyColor = Hex("#9FB4CC"); RenderSettings.ambientEquatorColor = Hex("#B3AA9E"); RenderSettings.ambientGroundColor = Hex("#7D7060");
        EditorSceneManager.MarkSceneDirty(EditorSceneManager.GetActiveScene());
        AssetDatabase.SaveAssets();
        return "ok";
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
    /// <summary>Simple collision for everything the hero can reach. Shapes are a little generous so nothing snags.</summary>
    static void Solidify(Transform env)
    {
        foreach (var t in env.GetComponentsInChildren<Transform>())
        {
            var src = PrefabUtility.GetCorrespondingObjectFromSource(t.gameObject);
            if (!src || !PrefabUtility.IsAnyPrefabInstanceRoot(t.gameObject)) continue;
            switch (src.name)
            {
                case "Stone_Lantern": Post(t, 0, 0, .52f, 2.8f); break;
                case "Nobori_Banner": Post(t, 0, 0, .2f, 4.2f); break;
                case "Weapon_Rack": Box(t, 0, .8f, 0, 2.35f, 1.6f, .8f); break;
                case "Training_Props": Box(t, .45f, .43f, -.2f, 1.75f, .86f, 1.4f); Box(t, -1.25f, .43f, 0, 1.7f, .86f, 1.15f); Box(t, -.95f, 1.15f, .12f, .75f, .62f, .75f); break;
                case "Tea_Stall": Box(t, 0, 1.05f, .05f, 3.2f, 2.1f, 1.9f); Box(t, -1.8f, .32f, -.1f, .75f, .64f, .9f); Post(t, -.7f, -1.35f, .2f, .46f); Post(t, .35f, -1.45f, .2f, .46f); Post(t, 1.05f, -1.25f, .2f, .42f); break;
                case "Clutter_Firewood": Box(t, 0, .6f, 0, 2.35f, 1.2f, 1f); Box(t, 1.78f, .25f, -.25f, .7f, .5f, .6f); break;
                case "Clutter_Sacks": Box(t, .33f, .4f, -.12f, 1.65f, .8f, .9f); Box(t, -1f, .17f, 0, 1.0f, .34f, .8f); Box(t, 1.75f, .6f, 0, 1.3f, 1.2f, .9f); break;
                case "Notice_Board": Box(t, 0, 1.05f, 0, 2.15f, 2.1f, .4f); break;
                case "Rest_Bench": Box(t, 0, .25f, 0, 1.9f, .5f, .5f); break;
                case "Potted_Plants_A": Post(t, 0, 0, .46f, 1.5f); Box(t, .05f, .25f, -.2f, 1.6f, .5f, .55f); break;
                case "Potted_Plants_B": Post(t, 0, 0, .46f, 1.0f); Box(t, -.08f, .25f, .05f, 1.6f, .5f, .45f); break;
                case "Side_Gate": Box(t, 0, .07f, 15f, 3.5f, .2f, .8f); break;
                case "Torii_Gate": Box(t, 0, .13f, 15.15f, 6.6f, .32f, 1.1f); break;
                case "Maple_A": case "Maple_B":
                    for (int i = 0; i < 4; i++) Box(t, 0, .245f, 0, 3.2f, .49f, 1.3f, i * 45);      // round stone planter
                    Post(t, .05f, .02f, .42f, 3.5f); break;
            }
        }
    }
    static void Box(Transform t, float x, float y, float z, float sx, float sy, float sz, float yaw = 0)
    {
        var g = Group(t, "Collider"); g.localPosition = new Vector3(x, y, z); g.localRotation = Quaternion.Euler(0, yaw, 0);
        g.gameObject.AddComponent<BoxCollider>().size = new Vector3(sx, sy, sz);
    }
    static void Post(Transform t, float x, float z, float radius, float height)
    {
        var g = Group(t, "Collider"); g.localPosition = new Vector3(x, height / 2, z);
        var c = g.gameObject.AddComponent<CapsuleCollider>(); c.radius = radius; c.height = height + radius;   // rounded cap sits above the prop
    }

    /// <summary>Swaps the primitive shapes on the hero and dummy for modelled parts. Pivots, scripts, colliders and the sword trail stay.</summary>
    public static string Characters()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != "Assets/GameDev.unity" || EditorApplication.isPlaying) return "Open Assets/GameDev.unity in Edit Mode first";
        var hero = scene.GetRootGameObjects().First(g => g.name == "Hero3D").transform;
        var dummy = scene.GetRootGameObjects().First(g => g.name == "TrainingDummy3D").transform;
        var rig = new (Transform root, string pivot, string model)[] {
            (hero, "SwordPivot", "Hero_Sword"), (dummy, "WobblePivot", "Dummy_Body"), (dummy, "TrainingDummy3D", "Dummy_Base") };
        var cleared = new System.Collections.Generic.HashSet<Transform>();
        foreach (var (root, pivot, model) in rig)
        {
            var p = root.GetComponentsInChildren<Transform>(true).First(t => t.name == pivot);
            if (cleared.Add(p)) foreach (var old in p.Cast<Transform>().Where(t => t.GetComponent<MeshRenderer>()).ToArray()) Object.DestroyImmediate(old.gameObject);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CharacterRoot + "Models/" + model + ".fbx"), p);
            go.name = model; go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
        }
        if (!hero.GetComponent<Emberstep.HeroPose>()) hero.gameObject.AddComponent<Emberstep.HeroPose>();
        Body(hero, "Hero");
        EditorSceneManager.MarkSceneDirty(scene);
        return "characters placed";
    }

    /// <summary>Puts the skinned character under VisualRoot, in place of any body already there. HeroPose drives its bones.</summary>
    static void Body(Transform fighter, string who)
    {
        var root = fighter.Find("VisualRoot");
        foreach (var part in new[] { "Torso", "LeftLeg", "RightLeg", "Body" }) { var old = root.Find(part); if (old) Object.DestroyImmediate(old.gameObject); }
        var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CharacterRoot + "Rigged/" + who + "_Rigged.fbx"), root);
        go.name = "Body"; go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one; go.transform.SetSiblingIndex(0);
        foreach (var t in go.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = fighter.gameObject.layer;
        go.GetComponent<Animator>().enabled = false; // for playing clips; the game poses the bones itself
    }

    /// <summary>Only changes the two fighters' bodies in the open game scene, and saves it.</summary>
    public static string SwapBodies()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != "Assets/GameDev.unity" || EditorApplication.isPlaying) return "Open Assets/GameDev.unity in Edit Mode first";
        foreach (var (fighter, who) in new[] { ("Hero3D", "Hero"), ("Duelist3D", "Duelist") }) Body(scene.GetRootGameObjects().First(g => g.name == fighter).transform, who);
        EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        return "bodies swapped";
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
        Put(p, "Weapon_Rack", Polar(14.5f, 63), 63);
        Put(p, "Weapon_Rack", Polar(14.5f, 246), 246, name: "Weapon_Rack_2");
        Put(p, "Training_Props", Polar(14.0f, 332), 332);
        Put(p, "Training_Props", Polar(14.0f, 203), 203 + 180, name: "Training_Props_2");

        // Side paths end at timber gates; clutter gathers against the wall and leaves the fighting floor clear.
        foreach (var a in new[] { 90, 180, 270 }) Put(b, "Side_Gate", Vector3.zero, a, name: "Side_Gate_" + a);
        Put(p, "Flag_Strings", Vector3.zero);
        Put(p, "Ground_Scatter", Vector3.zero, shadows: false);
        Put(p, "Tea_Stall", Polar(13.6f, 301), 301);
        Put(p, "Clutter_Firewood", Polar(14.6f, 156), 156);
        Put(p, "Clutter_Sacks", Polar(14.6f, 120), 120);
        Put(p, "Notice_Board", Polar(14.6f, 27), 27);
        Put(p, "Rest_Bench", Polar(14.5f, 53), 53);
        Put(p, "Rest_Bench", Polar(14.5f, 235), 235, name: "Rest_Bench_2");
        int pots = 0;
        foreach (var a in new[] { 80f, 100, 171, 189, 260, 280, 346, 14, 146 })
            Put(p, pots++ % 2 == 0 ? "Potted_Plants_A" : "Potted_Plants_B", Polar(14.75f, a), a, name: "Potted_Plants_" + pots);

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
            Put(t2, i % 3 == 0 ? "Maple_Wild" : "Tree_Green", Polar(r, a, -.15f), (float)rnd.NextDouble() * 360, 1.05f + (float)rnd.NextDouble() * .5f, name: "Outer_Tree_" + i);
        }

        var d = Group(env, "Backdrop");
        Put(d, "Backdrop_Mountains", Vector3.zero, shadows: false);
        Put(d, "Backdrop_Clouds", Vector3.zero, shadows: false);

        Solidify(env);
        EditorSceneManager.MarkSceneDirty(scene);
        return "placed; renderers=" + arena.GetComponentsInChildren<MeshRenderer>().Length + " colliders=" + arena.GetComponentsInChildren<Collider>().Length + " lights=" + arena.GetComponentsInChildren<Light>().Length;
    }

    /// <summary>Hangs every weapon on the hero, then builds the masked duelist as a recoloured, re-dressed copy of the finished hero.</summary>
    public static string Duel()
    {
        var scene = EditorSceneManager.GetActiveScene();
        GameObject Find(string n) => scene.GetRootGameObjects().FirstOrDefault(g => g.name == n);
        GameObject Model(string model, Transform parent)
        {
            var old = parent.Find(model); if (old) Object.DestroyImmediate(old.gameObject);
            var go = (GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(CharacterRoot + "Models/" + model + ".fbx"), parent);
            go.name = model; go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
            return go;
        }
        void Link(Component c, params (string field, Object value)[] links)
        {
            var so = new SerializedObject(c);
            foreach (var (field, value) in links) so.FindProperty(field).objectReferenceValue = value;
            so.ApplyModifiedPropertiesWithoutUndo();
        }

        var hero = Find("Hero3D"); var root = hero.transform.Find("VisualRoot"); var pivot = root.Find("SwordPivot");
        foreach (var w in new[] { "Hero_Katana", "Hero_TwinBlade", "Hero_Naginata" }) Model(w, pivot).SetActive(false);
        var off = root.Find("OffhandPivot"); if (off) Object.DestroyImmediate(off.gameObject);
        off = new GameObject("OffhandPivot").transform; off.SetParent(root, false); Model("Hero_TwinBlade", off);
        var tip = Object.Instantiate(pivot.Find("BladeTrailTip").gameObject, off); tip.name = "BladeTrailTip";
        Link(hero.GetComponent<Emberstep.PlayerController3D>(), ("offhandPivot", off), ("offhandTrail", tip.GetComponent<TrailRenderer>()));
        off.gameObject.SetActive(false);
        // Human pace: a real run, a low jump, a roll with weight in it
        foreach (var (field, value) in new[] { ("moveSpeed", 4.4f), ("lockedSpeed", 2.9f), ("jumpSpeed", 5.8f), ("gravity", -19f), ("turnSpeed", 9f), ("acceleration", 15f), ("rollSpeed", 5.8f), ("rollDuration", .66f), ("rollCooldown", .30f), ("stepSpeed", 6f), ("stepDuration", .36f), ("bobAmp", .05f), ("arenaRadius", 12f) })
        { var so = new SerializedObject(hero.GetComponent<Emberstep.PlayerController3D>()); so.FindProperty(field).floatValue = value; so.ApplyModifiedPropertiesWithoutUndo(); }

        var foe = Find("Duelist3D"); if (foe) Object.DestroyImmediate(foe);
        foe = Object.Instantiate(hero); foe.name = "Duelist3D"; foe.transform.SetPositionAndRotation(new Vector3(0f, 0.05f, 9f), Quaternion.Euler(0f, 180f, 0f));
        Object.DestroyImmediate(foe.GetComponent<Emberstep.HeroPose>()); Object.DestroyImmediate(foe.GetComponent<Emberstep.PlayerController3D>());
        var duelist = foe.AddComponent<Emberstep.Duelist3D>(); foe.AddComponent<Emberstep.HeroPose>();
        var r = foe.transform.Find("VisualRoot"); Body(foe.transform, "Duelist"); var fp = r.Find("SwordPivot"); var fo = r.Find("OffhandPivot");
        Link(duelist, ("visualRoot", r), ("swordPivot", fp), ("offhandPivot", fo),
            ("swordTrail", fp.Find("BladeTrailTip").GetComponent<TrailRenderer>()), ("offhandTrail", fo.Find("BladeTrailTip").GetComponent<TrailRenderer>()));
        var so2 = new SerializedObject(duelist); so2.FindProperty("maxHealth").floatValue = 340f; so2.FindProperty("maxGuard").floatValue = 100f; so2.FindProperty("guardRegen").floatValue = 13f; so2.FindProperty("guardRegenDelay").floatValue = 2.2f; so2.ApplyModifiedPropertiesWithoutUndo();

        var tints = new Dictionary<string, string> { { "Hero_Haori", "#5B6C9C" }, { "Hero_Lining", "#2C5E6A" }, { "Hero_Tunic", "#1C1C28" }, { "Hero_Scarf", "#CFC6B4" }, { "Hero_Pants", "#23222E" }, { "Hero_Hair", "#B9BCD0" }, { "Hero_Leather", "#3A2C38" }, { "Hero_Wrap", "#8E8798" }, { "Hero_Steel", "#4A3038" } };
        foreach (var pair in tints)
        {
            var from = AssetDatabase.LoadAssetAtPath<Material>(MaterialPath(pair.Key)); string path = CharacterRoot + "Materials/" + pair.Key.Replace("Hero_", "Duelist_") + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(path); if (!m) { m = new Material(from); AssetDatabase.CreateAsset(m, path); } else m.CopyPropertiesFromMaterial(from);
            ColorUtility.TryParseHtmlString(pair.Value, out var c); m.SetColor("_BaseColor", c); EditorUtility.SetDirty(m);
        }

        var cam = Object.FindAnyObjectByType<Unity.Cinemachine.CinemachineOrbitalFollow>();
        cam.Radius = 4.7f; cam.TargetOffset = new Vector3(.45f, .30f, 0f); cam.VerticalAxis.Value = 13f; cam.VerticalAxis.Center = 13f; EditorUtility.SetDirty(cam);
        var aim = cam.GetComponent<Unity.Cinemachine.CinemachineRotationComposer>(); aim.TargetOffset = new Vector3(.40f, -.05f, 1.0f); EditorUtility.SetDirty(aim);
        var clear = cam.GetComponent<Unity.Cinemachine.CinemachineDeoccluder>(); if (clear) Object.DestroyImmediate(clear); hero.tag = foe.tag = "Untagged";
        Link(Find("CameraTargetProxy3D").GetComponent<Emberstep.CameraTargetProxy3D>(), ("orbit", cam));
        // Gate roofs reach in to 14.4 m at head height; the camera stays inside them
        var view = new SerializedObject(Find("CameraTargetProxy3D").GetComponent<Emberstep.CameraTargetProxy3D>()); view.FindProperty("courtyardRadius").floatValue = 14f; view.FindProperty("cameraRadius").floatValue = 4.7f; view.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        return "duelist at " + foe.transform.position + ", weapons " + string.Join(",", pivot.Cast<Transform>().Select(x => x.name));
    }
}
