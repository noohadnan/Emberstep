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

    /// <summary>Daylight blue sky and haze, tuned for the expanded Mondstadt-scale town and distant karst peaks.</summary>
    public static string Atmosphere()
    {
        var sky = RenderSettings.skybox;
        sky.SetColor("_ZenithColor", Hex("#6E9BD0")); sky.SetColor("_MidSkyColor", Hex("#A6C4E4")); sky.SetColor("_HorizonColor", Hex("#DCE7EE"));
        EditorUtility.SetDirty(sky);
        RenderSettings.fogColor = Hex("#BACCDF");
        RenderSettings.fogStartDistance = 85; RenderSettings.fogEndDistance = 330;
        RenderSettings.ambientSkyColor = Hex("#9FB4CC"); RenderSettings.ambientEquatorColor = Hex("#B3AA9E"); RenderSettings.ambientGroundColor = Hex("#7D7060");
        if (Camera.main != null) { Camera.main.farClipPlane = 650f; EditorUtility.SetDirty(Camera.main); }
        var cmCam = Object.FindAnyObjectByType<Unity.Cinemachine.CinemachineCamera>();
        if (cmCam != null) { var lens = cmCam.Lens; lens.FarClipPlane = 650f; cmCam.Lens = lens; EditorUtility.SetDirty(cmCam); }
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
                case "Torii_Gate": Post(t, -2.62f, 15.8f, .45f, 4.8f); Post(t, 2.62f, 15.8f, .45f, 4.8f); break;
                case "Pagoda_North": Box(t, 0, 3.5f, 0, 10.6f, 7f, 7.8f); break;
                case "Pavilion_West": Box(t, 0, 3f, 0, 9.8f, 6f, 7.2f); break;
                case "Dojo_East": Box(t, 0, 3f, 0, 9.6f, 6f, 7.0f); break;
                case "Teahouse_South": Box(t, 0, 2.6f, 0, 9.2f, 5.2f, 6.8f); break;
                case "Machiya_Shop": Box(t, 0, 3.2f, 0, 8.6f, 6.4f, 6.0f); break;
                case "Machiya_House": Box(t, 0, 2.5f, 0, 7.8f, 5.0f, 5.8f); break;
                case "Shrine_Hall": Box(t, 0, 3.2f, 0, 13.0f, 6.4f, 8.6f); break;
                case "Watchtower": Box(t, 0, 4.5f, 0, 5.8f, 9.0f, 5.8f); break;
                case "Town_Gate": Box(t, -4.1f, 2.2f, 0, 3.6f, 4.4f, 4.6f); Box(t, 4.1f, 2.2f, 0, 3.6f, 4.4f, 4.6f); break;
                case "Town_Wall_Segment": Box(t, 0, 2.5f, 0, 12.6f, 5.2f, 1.8f); break;
                case "Low_Wall": Box(t, 0, .85f, 0, 6.1f, 1.7f, .7f); break;
                case "Machiya_Tall": Box(t, 0, 4.5f, 0, 7.2f, 9.0f, 5.8f); break;
                case "Rowhouse_Strip": Box(t, 0, 3.8f, 0, 16.2f, 7.6f, 5.6f); break;
                case "Corner_Block": Box(t, 0, 3.5f, 0, 13.0f, 7.0f, 13.0f); break;
                case "Garden_Compound": Box(t, 0, 2.5f, 0, 11.6f, 5.0f, 9.8f); break;
                case "Bazaar_Canopy_Row": Box(t, 0, 1.2f, 2.15f, 12.0f, 2.4f, 1.9f); Box(t, 0, 1.2f, -2.15f, 12.0f, 2.4f, 1.9f); break;
                case "Street_Clutter_Pack": Box(t, 0, .55f, 0, 2.5f, 1.1f, 1.4f); break;
                case "Stone_Planter_Cluster": Box(t, 0, .35f, 0, 2.8f, .7f, 1.5f); break;
                case "Market_Stall_A": case "Market_Stall_B": Box(t, 0, 1.1f, .05f, 3.4f, 2.2f, 2.1f); break;
                case "Forge_Stall": Box(t, 0, 1.4f, .2f, 5.2f, 2.8f, 3.6f); break;
                case "Town_Well": Post(t, 0, 0, 1.3f, 2.6f); break;
                case "Chozuya":
                    Post(t, -1.75f, -1.25f, .25f, 3.2f); Post(t, 1.75f, -1.25f, .25f, 3.2f);
                    Post(t, -1.75f, 1.25f, .25f, 3.2f); Post(t, 1.75f, 1.25f, .25f, 3.2f);
                    Box(t, 0, .55f, 0, 1.8f, 1.1f, 1.1f); break;
                case "Signpost": Post(t, 0, 0, .25f, 2.8f); break;
                case "District_Arch": Post(t, -3.1f, 0, .45f, 4.2f); Post(t, 3.1f, 0, .45f, 4.2f); break;
                case "Handcart": Box(t, 0, .65f, 0, 1.3f, 1.3f, 2.2f); break;
                case "Cafe_Table": Post(t, 0, 0, .95f, 1.0f); break;
                case "Maple_A": case "Maple_B":
                    for (int i = 0; i < 4; i++) Box(t, 0, .245f, 0, 3.2f, .49f, 1.3f, i * 45);      // round stone planter
                    Post(t, .05f, .02f, .42f, 3.5f); break;
                case "Maple_Wild": case "Tree_Green":
                    Post(t, 0, 0, .45f, 3.6f); break;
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

        // Remove the old circular wall plinth colliders and expand the walkable floor collider to cover the whole town.
        foreach (var col in arena.GetComponentsInChildren<Collider>(true).Where(col => col && !col.transform.IsChildOf(env)).ToArray())
        {
            if (col.name.StartsWith("Plinth")) { Object.DestroyImmediate(col.gameObject); continue; }
            if (col.name == "CourtyardFloor" && col is BoxCollider floorBox)
            {
                floorBox.transform.localPosition = Vector3.zero;
                floorBox.transform.localScale = Vector3.one;
                floorBox.center = new Vector3(0f, -0.5f, 0f);
                floorBox.size = new Vector3(240f, 1f, 240f);
                EditorUtility.SetDirty(floorBox);
            }
        }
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

        // ---- Ground & Central Duel Plaza (now completely open — no enclosing wall!) ----
        var c = Group(env, "Courtyard");
        Put(c, "Town_Floor", Vector3.zero, shadows: false);
        Put(c, "Fallen_Leaves", Vector3.zero, shadows: false);
        Put(c, "Ground_Scatter", Vector3.zero, shadows: false);

        var b = Group(env, "Buildings");
        var p = Group(env, "Props");
        var t2 = Group(env, "Trees");
        var npcGroup = Group(env, "NPCs");
        var walkerList = new List<Emberstep.TownLife.Walker>();
        var stationaryList = new List<Emberstep.TownLife.StationaryNpc>();
        var rnd = new System.Random(17);

        // 1-meter 2D Occupancy Grid: 0 = Free, 1 = Walkable Road/Plaza, 2 = Occupied Building/Structure
        const int GridSize = 200;
        const int GridHalf = 100;
        byte[,] grid = new byte[GridSize, GridSize];
        int buildingCount = 0;
        int compoundCount = 0;
        int clutterCount = 0;
        int treeCount = 0;

        bool IsRoadPoint(float x, float z)
        {
            float r = Mathf.Sqrt(x * x + z * z);
            if (r < 12.8f) return true; // Central Duel Floor
            if (r < 93f && (Mathf.Abs(x) < 2.6f || Mathf.Abs(z) < 2.6f)) return true; // 4 Cardinal Streets
            if (r < 86f && Mathf.Min(Mathf.Abs(x - z), Mathf.Abs(x + z)) * 0.7071f < 1.85f) return true; // 4 Diagonal Alleys
            if (Mathf.Abs(r - 46f) < 2.1f || Mathf.Abs(r - 68f) < 1.9f) return true; // 2 Tight Ring Alleys
            // Compact District Plazas
            if (x > -57f && x < -43f && Mathf.Abs(z) < 7.5f) return true; // Bazaar Square
            if (Mathf.Abs(x) < 6.5f && z > 52f && z < 69f) return true; // North Shrine Forecourt
            if (x > 49f && x < 64f && Mathf.Abs(z) < 6.5f) return true; // East Dojo Yard
            // Small gatehouse aprons inside each Town_Gate
            if ((Mathf.Abs(x) < 4.6f && Mathf.Abs(z) > 85.5f && Mathf.Abs(z) < 92f) ||
                (Mathf.Abs(z) < 4.6f && Mathf.Abs(x) > 85.5f && Mathf.Abs(x) < 92f)) return true;
            return false;
        }
        for (int gx = 0; gx < GridSize; gx++)
        {
            float wx = gx - GridHalf + 0.5f;
            for (int gz = 0; gz < GridSize; gz++)
            {
                float wz = gz - GridHalf + 0.5f;
                float r = Mathf.Sqrt(wx * wx + wz * wz);
                if (r > 89.2f) grid[gx, gz] = 2; // Perimeter wall boundary (buildings hug cleanly right up to r=89m!)
                else if (IsRoadPoint(wx, wz)) grid[gx, gz] = 1;
            }
        }

        bool CanPlaceRect(Vector2 center, float halfW, float halfD, float yawDeg, bool allowRoad = false)
        {
            Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
            float step = 0.9f;
            for (float lx = -halfW; lx <= halfW + 0.01f; lx += step)
            {
                float cx = Mathf.Min(lx, halfW);
                for (float lz = -halfD; lz <= halfD + 0.01f; lz += step)
                {
                    float cz = Mathf.Min(lz, halfD);
                    Vector3 wp = rot * new Vector3(cx, 0f, cz);
                    int gx = Mathf.FloorToInt(center.x + wp.x + GridHalf);
                    int gz = Mathf.FloorToInt(center.y + wp.z + GridHalf);
                    if (gx < 0 || gx >= GridSize || gz < 0 || gz >= GridSize) return false;
                    byte cell = grid[gx, gz];
                    if (cell == 2 || (!allowRoad && cell == 1)) return false;
                }
            }
            return true;
        }
        void StampRect(Vector2 center, float halfW, float halfD, float yawDeg, byte val = 2)
        {
            Quaternion rot = Quaternion.Euler(0f, yawDeg, 0f);
            float step = 0.65f;
            for (float lx = -halfW; lx <= halfW + 0.01f; lx += step)
            {
                float cx = Mathf.Min(lx, halfW);
                for (float lz = -halfD; lz <= halfD + 0.01f; lz += step)
                {
                    float cz = Mathf.Min(lz, halfD);
                    Vector3 wp = rot * new Vector3(cx, 0f, cz);
                    int gx = Mathf.FloorToInt(center.x + wp.x + GridHalf);
                    int gz = Mathf.FloorToInt(center.y + wp.z + GridHalf);
                    if (gx >= 0 && gx < GridSize && gz >= 0 && gz < GridSize) grid[gx, gz] = val;
                }
            }
        }
        Transform PlaceStamp(Transform parent, string model, Vector3 pos, float yaw, float halfW, float halfD, string name = null, bool shadows = true)
        {
            StampRect(new Vector2(pos.x, pos.z), halfW, halfD, yaw, 2);
            if (parent == b) buildingCount++;
            return Put(parent, model, pos, yaw, shadows: shadows, name: name);
        }
        bool TryPlaceRect(string model, Vector3 pos, float yaw, float halfW, float halfD, string name, bool isCompound = false)
        {
            var q = new Vector2(pos.x, pos.z);
            if (!CanPlaceRect(q, halfW, halfD, yaw)) return false;
            PlaceStamp(b, model, pos, yaw, halfW, halfD, name);
            if (isCompound) compoundCount++;
            return true;
        }
        void AddKeeper(string model, Vector3 stallPos, float stallYaw, Vector3 localOffset, string name)
        {
            var rot = Quaternion.Euler(0, stallYaw, 0);
            Vector3 pos = stallPos + rot * localOffset;
            float faceYaw = stallYaw + 180f;
            var tr = Put(npcGroup, model, pos, faceYaw, name: name);
            stationaryList.Add(new Emberstep.TownLife.StationaryNpc { root = tr, baseRotation = Quaternion.Euler(0, faceYaw, 0), phase = stationaryList.Count * 1.17f, lookAtHero = true });
        }
        void AddGuard(Vector3 pos, float faceYaw, string name)
        {
            var tr = Put(npcGroup, "NPC_Guard", pos, faceYaw, name: name);
            stationaryList.Add(new Emberstep.TownLife.StationaryNpc { root = tr, baseRotation = Quaternion.Euler(0, faceYaw, 0), phase = stationaryList.Count * 0.93f, lookAtHero = true });
        }
        void AddWalker(string model, Vector3[] route, float speed, int startIndex, string name)
        {
            int si = ((startIndex % route.Length) + route.Length) % route.Length;
            int ni = (si + 1) % route.Length;
            Vector3 d = route[ni] - route[si]; d.y = 0;
            float yaw = d.sqrMagnitude > 0.01f ? Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg : 0f;
            var tr = Put(npcGroup, model, route[si], yaw, name: name);
            walkerList.Add(new Emberstep.TownLife.Walker { root = tr, route = route, speed = speed, index = ni, phase = walkerList.Count * 1.73f, waitTimer = 0f });
        }

        // ---- 1. Central Duel Plaza Rim (r < 12.8m clear for combat!) ----
        Put(t2, "Maple_A", new Vector3(9.1f, 0, 10.1f), 20, 1f, name: "Maple_NE");
        Put(t2, "Maple_B", new Vector3(-9.1f, 0, 10.1f), 200, 1f, name: "Maple_NW");
        Put(t2, "Maple_B", new Vector3(9.1f, 0, -10.1f), 75, 1f, name: "Maple_SE");
        Put(t2, "Maple_A", new Vector3(-9.1f, 0, -10.1f), 140, 1f, name: "Maple_SW");
        foreach (var a in new[] { 0, 90, 180, 270 })
            foreach (var s in new[] { -1, 1 })
            {
                Put(p, "Stone_Lantern", Quaternion.Euler(0, a, 0) * new Vector3(s * 3.3f, 0, 12.1f), a, name: "Stone_Lantern_" + a + (s < 0 ? "L" : "R"));
                if (a != 180) Put(p, "Nobori_Banner", Quaternion.Euler(0, a, 0) * new Vector3(s * 4.8f, 0, 13.4f), a, name: "Nobori_Banner_" + a + (s < 0 ? "L" : "R"));
            }
        // Tight walkable arches flanking the Central Plaza exits
        Put(b, "District_Arch", new Vector3(-15.2f, 0, 0), 90, name: "Arch_West_Bazaar");
        Put(b, "District_Arch", new Vector3(15.2f, 0, 0), 270, name: "Arch_East_Dojo");
        Put(b, "District_Arch", new Vector3(0, 0, -15.2f), 180, name: "Arch_South_Gardens");
        Put(p, "Signpost", new Vector3(-4.8f, 0, 13.8f), 15, name: "Signpost_North");
        Put(p, "Signpost", new Vector3(4.8f, 0, -13.8f), 195, name: "Signpost_South");
        Put(p, "Signpost", new Vector3(-13.8f, 0, 4.8f), 285, name: "Signpost_West");
        Put(p, "Signpost", new Vector3(13.8f, 0, -4.8f), 105, name: "Signpost_East");
        // Plaza edge vignettes
        Put(p, "Tea_Stall", new Vector3(-11.4f, 0, 7.0f), 308, name: "Tea_Stall_Center");
        AddKeeper("NPC_Merchant", new Vector3(-11.4f, 0, 7.0f), 308, new Vector3(0, 0, .12f), "Keeper_CenterTea");
        Put(p, "Market_Stall_A", new Vector3(11.4f, 0, 6.8f), 58, name: "Center_Stall_NE");
        AddKeeper("NPC_Merchant", new Vector3(11.4f, 0, 6.8f), 58, new Vector3(0, 0, .32f), "Keeper_CenterNE");
        Put(p, "Market_Stall_B", new Vector3(-11.4f, 0, -6.8f), 238, name: "Center_Stall_SW");
        AddKeeper("NPC_Merchant", new Vector3(-11.4f, 0, -6.8f), 238, new Vector3(0, 0, .32f), "Keeper_CenterSW");
        Put(p, "Market_Stall_A", new Vector3(11.4f, 0, -6.8f), 122, name: "Center_Stall_SE");
        AddKeeper("NPC_Merchant", new Vector3(11.4f, 0, -6.8f), 122, new Vector3(0, 0, .32f), "Keeper_CenterSE");
        Put(p, "Notice_Board", new Vector3(6.8f, 0, 13.5f), 24, name: "Notice_Board_Center");
        Put(p, "Street_Clutter_Pack", new Vector3(7.0f, 0, -13.0f), 205, name: "Clutter_CenterSE");
        Put(p, "Street_Clutter_Pack", new Vector3(-7.0f, 0, 13.0f), 25, name: "Clutter_CenterNW");
        Put(p, "Stone_Planter_Cluster", new Vector3(-6.2f, 0, -13.2f), 18, name: "Planter_CenterSW");
        Put(p, "Stone_Planter_Cluster", new Vector3(6.2f, 0, 13.2f), 198, name: "Planter_CenterNE");
        AddGuard(new Vector3(-3.8f, 0, 16.5f), 180, "Guard_Plaza_NW");
        AddGuard(new Vector3(3.8f, 0, 16.5f), 180, "Guard_Plaza_NE");
        // Wrap the plaza perimeter tightly with towering storefronts facing inward!
        foreach (var a in new[] { 24f, 66f, 114f, 156f, 204f, 246f, 294f, 336f })
            TryPlaceRect("Machiya_Tall", Polar(19.6f, a), a, 3.2f, 2.6f, "PlazaTower_" + a);

        // ---- 2. Hero Landmarks (Stamped First) ----
        // North Grand Shrine Precinct
        Put(b, "Torii_Gate", Vector3.zero, 0, name: "Torii_Gate_1");
        Put(b, "Torii_Gate", new Vector3(0, 0, 18f), 0, name: "Torii_Gate_2");
        Put(b, "Torii_Gate", new Vector3(0, 0, 36f), 0, name: "Torii_Gate_3");
        PlaceStamp(b, "Pagoda_North", new Vector3(0, 0, 74f), 0, 5.2f, 3.8f, "Pagoda_North");
        PlaceStamp(b, "Shrine_Hall", new Vector3(-19.5f, 0, 63f), 28, 6.2f, 4.0f, "Shrine_Hall_NW");
        PlaceStamp(b, "Shrine_Hall", new Vector3(19.5f, 0, 63f), -28, 6.2f, 4.0f, "Shrine_Hall_NE");
        PlaceStamp(b, "Chozuya", new Vector3(-10.5f, 0, 57f), 0, 2.3f, 1.8f, "Chozuya_North");
        PlaceStamp(b, "Watchtower", new Vector3(-35f, 0, 76f), 15, 2.9f, 2.9f, "Watchtower_ShrineW");
        PlaceStamp(b, "Watchtower", new Vector3(35f, 0, 76f), -15, 2.9f, 2.9f, "Watchtower_ShrineE");
        PlaceStamp(p, "Market_Stall_B", new Vector3(10.5f, 0, 57f), 90, 1.7f, 1.1f, "Shrine_Charm_Stall");
        AddKeeper("NPC_Merchant", new Vector3(10.5f, 0, 57f), 90, new Vector3(0, 0, .32f), "Keeper_ShrineCharm");
        PlaceStamp(p, "Tea_Stall", new Vector3(-10.5f, 0, 51f), 270, 1.7f, 1.1f, "Shrine_Tea_Stall");
        AddKeeper("NPC_Merchant", new Vector3(-10.5f, 0, 51f), 270, new Vector3(0, 0, .12f), "Keeper_ShrineTea");
        Put(p, "Signpost", new Vector3(-5.2f, 0, 49.5f), 0, name: "Signpost_Shrine");
        Put(c, "Fallen_Leaves_Patch", new Vector3(0, 0, 61f), 40, shadows: false, name: "Leaves_Shrine");

        // West Maple Grand Bazaar & Covered Market Arcades
        PlaceStamp(b, "Pavilion_West", new Vector3(-50f, 0, 16.5f), 0, 4.9f, 3.6f, "Pavilion_West");
        Put(b, "Town_Well", new Vector3(-50f, 0, 0f), 0, name: "Town_Well_Bazaar");
        // Covered walkable market arcades framing the Bazaar Square & side alleys!
        PlaceStamp(b, "Bazaar_Canopy_Row", new Vector3(-50f, 0, 10.2f), 0, 6.0f, 3.1f, "Bazaar_Arcade_N");
        PlaceStamp(b, "Bazaar_Canopy_Row", new Vector3(-50f, 0, -10.2f), 180, 6.0f, 3.1f, "Bazaar_Arcade_S");
        PlaceStamp(b, "Bazaar_Canopy_Row", new Vector3(-28f, 0, -12.0f), 0, 6.0f, 3.1f, "Bazaar_Arcade_SideS");
        PlaceStamp(b, "Bazaar_Canopy_Row", new Vector3(-72f, 0, 12.0f), 0, 6.0f, 3.1f, "Bazaar_Arcade_SideN");
        var bazaarStalls = new (string model, Vector3 pos, float yaw, Vector3 keeperOff, string name)[]
        {
            ("Market_Stall_A", new Vector3(-24.5f, 0, 4.0f), 0, new Vector3(0, 0, .32f), "Bazaar_Stall_HS_N1"),
            ("Market_Stall_B", new Vector3(-31.8f, 0, 4.0f), 0, new Vector3(0, 0, .32f), "Bazaar_Stall_HS_N2"),
            ("Tea_Stall", new Vector3(-24.5f, 0, -4.0f), 180, new Vector3(0, 0, .12f), "Bazaar_Tea_HS_S1"),
            ("Market_Stall_A", new Vector3(-32.0f, 0, -4.0f), 180, new Vector3(0, 0, .32f), "Bazaar_Stall_HS_S2"),
            ("Market_Stall_B", new Vector3(-69.5f, 0, 4.0f), 0, new Vector3(0, 0, .32f), "Bazaar_Stall_WestN"),
            ("Market_Stall_A", new Vector3(-69.5f, 0, -4.0f), 180, new Vector3(0, 0, .32f), "Bazaar_Stall_WestS"),
        };
        foreach (var (sModel, sPos, sYaw, kOff, sName) in bazaarStalls)
        {
            PlaceStamp(p, sModel, sPos, sYaw, 1.7f, 1.0f, sName);
            AddKeeper("NPC_Merchant", sPos, sYaw, kOff, "Keeper_" + sName);
        }
        // Keepers tending the covered Bazaar arcades
        AddKeeper("NPC_Merchant", new Vector3(-50f, 0, 10.2f), 0, new Vector3(-3.8f, 0, 2.5f), "Keeper_Arcade_N1");
        AddKeeper("NPC_Merchant", new Vector3(-50f, 0, 10.2f), 0, new Vector3(3.8f, 0, 2.5f), "Keeper_Arcade_N2");
        AddKeeper("NPC_Merchant", new Vector3(-50f, 0, -10.2f), 180, new Vector3(-3.8f, 0, 2.5f), "Keeper_Arcade_S1");
        AddKeeper("NPC_Merchant", new Vector3(-50f, 0, -10.2f), 180, new Vector3(3.8f, 0, 2.5f), "Keeper_Arcade_S2");
        Put(p, "Cafe_Table", new Vector3(-42.5f, 0, 4.5f), 15, name: "Cafe_Bazaar_NW");
        Put(p, "Cafe_Table", new Vector3(-57.5f, 0, -4.5f), 195, name: "Cafe_Bazaar_SE");
        Put(p, "Cafe_Table", new Vector3(-57.5f, 0, 4.5f), 40, name: "Cafe_Bazaar_NE");
        Put(p, "Cafe_Table", new Vector3(-42.5f, 0, -4.5f), 140, name: "Cafe_Bazaar_SW");
        Put(p, "Handcart", new Vector3(-20.2f, 0, -3.8f), 85, name: "Handcart_Bazaar_1");
        Put(p, "Handcart", new Vector3(-37.0f, 0, 3.8f), 265, name: "Handcart_Bazaar_2");
        Put(p, "Handcart", new Vector3(-63.5f, 0, -3.8f), 265, name: "Handcart_Bazaar_3");
        Put(p, "Street_Clutter_Pack", new Vector3(-28.0f, 0, 4.0f), 0, name: "Clutter_Bazaar_1");
        Put(p, "Street_Clutter_Pack", new Vector3(-28.2f, 0, -4.0f), 180, name: "Clutter_Bazaar_2");
        Put(p, "Street_Clutter_Pack", new Vector3(-64.0f, 0, 4.0f), 0, name: "Clutter_Bazaar_3");
        Put(c, "Fallen_Leaves_Patch", new Vector3(-50f, 0, 0), 15, shadows: false, name: "Leaves_West");

        // East Martial Guild, Blacksmith Forge & Dojo Yard
        PlaceStamp(b, "Forge_Stall", new Vector3(26.5f, 0, 7.6f), 0, 2.8f, 2.0f, "Forge_Stall_East");
        AddKeeper("NPC_Merchant", new Vector3(26.5f, 0, 7.6f), 0, new Vector3(0.35f, 0.34f, -0.25f), "Keeper_Blacksmith");
        PlaceStamp(b, "Dojo_East", new Vector3(69.5f, 0, 0), 90, 3.6f, 4.9f, "Dojo_East");
        PlaceStamp(b, "Shrine_Hall", new Vector3(52f, 0, 17.5f), 180, 6.2f, 4.0f, "Dojo_Hall_N");
        PlaceStamp(b, "Shrine_Hall", new Vector3(52f, 0, -17.5f), 0, 6.2f, 4.0f, "Dojo_Hall_S");
        Put(p, "Weapon_Rack", new Vector3(60f, 0, 7.8f), 180, name: "Weapon_Rack_E1");
        Put(p, "Weapon_Rack", new Vector3(60f, 0, -7.8f), 0, name: "Weapon_Rack_E2");
        Put(p, "Weapon_Rack", new Vector3(36.5f, 0, 4.8f), 0, name: "Weapon_Rack_E3");
        Put(p, "Training_Props", new Vector3(56f, 0, 9.8f), 160, name: "Training_Props_E1");
        Put(p, "Training_Props", new Vector3(56f, 0, -9.8f), 20, name: "Training_Props_E2");
        Put(p, "Handcart", new Vector3(21.2f, 0, 4.2f), 260, name: "Handcart_Forge");
        Put(p, "Street_Clutter_Pack", new Vector3(31.5f, 0, 4.2f), 0, name: "Clutter_East_N");
        AddGuard(new Vector3(63.2f, 0, 3.2f), 270, "Guard_Dojo_N");
        AddGuard(new Vector3(63.2f, 0, -3.2f), 270, "Guard_Dojo_S");

        // South Teahouse Gardens
        PlaceStamp(b, "Teahouse_South", new Vector3(14f, 0, -54f), 285, 4.5f, 3.5f, "Teahouse_South");
        PlaceStamp(b, "Town_Well", new Vector3(-9.5f, 0, -53f), 0, 1.5f, 1.5f, "Town_Well_South");
        PlaceStamp(p, "Tea_Stall", new Vector3(6.2f, 0, -49f), 90, 1.7f, 1.1f, "Tea_Stall_S1");
        AddKeeper("NPC_Merchant", new Vector3(6.2f, 0, -49f), 90, new Vector3(0, 0, .12f), "Keeper_SouthTea1");
        PlaceStamp(p, "Tea_Stall", new Vector3(-4.6f, 0, -36f), 270, 1.7f, 1.1f, "Tea_Stall_S2");
        AddKeeper("NPC_Merchant", new Vector3(-4.6f, 0, -36f), 270, new Vector3(0, 0, .12f), "Keeper_SouthTea2");
        Put(p, "Cafe_Table", new Vector3(6.0f, 0, -54.5f), 20, name: "Cafe_South_1");
        Put(p, "Cafe_Table", new Vector3(-5.8f, 0, -57.5f), 140, name: "Cafe_South_2");
        Put(p, "Cafe_Table", new Vector3(6.0f, 0, -60.5f), 260, name: "Cafe_South_3");
        Put(p, "Cafe_Table", new Vector3(-5.8f, 0, -48.0f), 70, name: "Cafe_South_4");
        Put(c, "Fallen_Leaves_Patch", new Vector3(0, 0, -52f), 205, shadows: false, name: "Leaves_South");

        // Perimeter Wall (r=93m), 4 Grand Town Gates & 4 Corner Bastion Watchtowers
        Put(b, "Town_Gate", new Vector3(0, 0, 92.8f), 0, name: "Town_Gate_North");
        Put(b, "Town_Gate", new Vector3(0, 0, -92.8f), 180, name: "Town_Gate_South");
        Put(b, "Town_Gate", new Vector3(92.8f, 0, 0), 90, name: "Town_Gate_East");
        Put(b, "Town_Gate", new Vector3(-92.8f, 0, 0), 270, name: "Town_Gate_West");
        AddGuard(new Vector3(-3.6f, 0, 88.2f), 180, "Guard_Gate_NW");
        AddGuard(new Vector3(3.6f, 0, 88.2f), 180, "Guard_Gate_NE");
        AddGuard(new Vector3(-3.6f, 0, -88.2f), 0, "Guard_Gate_SW");
        AddGuard(new Vector3(3.6f, 0, -88.2f), 0, "Guard_Gate_SE");
        AddGuard(new Vector3(88.2f, 0, 3.6f), 270, "Guard_Gate_EN");
        AddGuard(new Vector3(88.2f, 0, -3.6f), 270, "Guard_Gate_ES");
        AddGuard(new Vector3(-88.2f, 0, 3.6f), 90, "Guard_Gate_WN");
        AddGuard(new Vector3(-88.2f, 0, -3.6f), 90, "Guard_Gate_WS");

        Put(b, "Watchtower", Polar(92.0f, 45f), 45, name: "Watchtower_NE");
        Put(b, "Watchtower", Polar(92.0f, 315f), 315, name: "Watchtower_NW");
        Put(b, "Watchtower", Polar(92.0f, 135f), 135, name: "Watchtower_SE");
        Put(b, "Watchtower", Polar(92.0f, 225f), 225, name: "Watchtower_SW");

        for (int i = 0; i < 48; i++)
        {
            float a = i * 7.5f;
            float nearCard = Mathf.Min(Mathf.Abs(Mathf.DeltaAngle(a, 0)), Mathf.Min(Mathf.Abs(Mathf.DeltaAngle(a, 90)), Mathf.Min(Mathf.Abs(Mathf.DeltaAngle(a, 180)), Mathf.Abs(Mathf.DeltaAngle(a, 270)))));
            if (nearCard < 3.5f) continue;
            Put(b, "Town_Wall_Segment", Polar(93.0f, a), a, name: "Town_Wall_" + i);
        }

        // ---- 3. PASS 1: Tight Cardinal Streetwalls (Rowhouse_Strip + Machiya_Tall right up to ±6.2m!) ----
        int idx = 0;
        for (int q = 0; q < 4; q++)
        {
            float aveYaw = q * 90f; // 0=+Z, 90=+X, 180=-Z, 270=-X
            Vector3 fwd = Polar(1f, aveYaw);
            Vector3 right = Polar(1f, aveYaw + 90f);
            foreach (var along in new[] { 27f, 45f, 60f, 77f })
            {
                foreach (var side in new[] { -1f, 1f })
                {
                    Vector3 pos = fwd * along + right * (side * 6.2f);
                    float yaw = aveYaw + (side > 0 ? 90f : -90f); // front (-Z) faces street centerline!
                    if (!TryPlaceRect("Rowhouse_Strip", pos, yaw, 8.0f, 2.8f, "CardRow_" + (++idx), isCompound: true))
                        TryPlaceRect("Machiya_Tall", pos, yaw, 3.3f, 2.6f, "CardTall_" + (++idx));
                }
            }
            // Overhead street canopies & festival flags every ~7m along all 4 avenues
            foreach (var along in new[] { 19f, 26f, 33f, 40f, 52f, 59f, 74f, 81f })
            {
                string ov = (along % 2 == 0) ? "Street_Flags" : "Alley_Clothesline";
                Put(p, ov, fwd * along, aveYaw, shadows: false, name: "AveCanopy_" + q + "_" + along);
            }
            // Tight curb stone lanterns
            foreach (var along in new[] { 22f, 32f, 40f, 54f, 62f, 75f, 82f })
                foreach (var s in new[] { -1f, 1f })
                    Put(p, "Stone_Lantern", fwd * along + right * (s * 2.85f), aveYaw, name: "Lantern_Ave_" + q + "_" + along + (s < 0 ? "L" : "R"));
        }

        // ---- 4. PASS 2: Tight Diagonal Alley Streetwalls (Rowhouse_Strip + Machiya_Tall) ----
        foreach (var diagYaw in new[] { 45f, 135f, 225f, 315f })
        {
            Vector3 fwd = Polar(1f, diagYaw);
            Vector3 right = Polar(1f, diagYaw + 90f);
            foreach (var along in new[] { 24f, 34f, 55f, 76f })
            {
                foreach (var side in new[] { -1f, 1f })
                {
                    Vector3 pos = fwd * along + right * (side * 5.4f);
                    float yaw = diagYaw + (side > 0 ? 90f : -90f);
                    if (!TryPlaceRect("Rowhouse_Strip", pos, yaw, 8.0f, 2.8f, "DiagRow_" + (++idx), isCompound: true))
                        if (!TryPlaceRect("Machiya_Tall", pos, yaw, 3.3f, 2.6f, "DiagTall_" + (++idx)))
                            TryPlaceRect("Machiya_Shop", pos, yaw, 3.9f, 2.7f, "DiagShop_" + (++idx));
                }
            }
            Put(b, "District_Arch", fwd * 51f, diagYaw, name: "Arch_D_" + diagYaw);
            foreach (var along in new[] { 20f, 29f, 38f, 58f, 74f, 82f })
                Put(p, "Alley_Clothesline", fwd * along, diagYaw, shadows: false, name: "Line_D_" + diagYaw + "_" + along);
        }

        // ---- 5. PASS 3: Large Multi-Building Compound Fill (Corner_Block & Garden_Compound across entire interior!) ----
        for (int gx = -84; gx <= 84; gx += 4)
        {
            for (int gz = -84; gz <= 84; gz += 4)
            {
                float r = Mathf.Sqrt(gx * gx + gz * gz);
                if (r < 18f || r > 86f) continue;
                float faceYaw = Mathf.Atan2(gx, gz) * Mathf.Rad2Deg;
                // Snap cleanly to nearest 90 or 45 degree orientation for crisp urban blocks
                float snappedYaw = Mathf.Round(faceYaw / 45f) * 45f;
                Vector3 pos = new Vector3(gx, 0f, gz);
                if ((Mathf.Abs(gx * 7 + gz * 13) % 3) != 0)
                {
                    if (TryPlaceRect("Corner_Block", pos, snappedYaw, 6.5f, 6.5f, "Corner_" + (++idx), isCompound: true)) continue;
                }
                if (TryPlaceRect("Garden_Compound", pos, snappedYaw, 5.9f, 5.0f, "Compound_" + (++idx), isCompound: true)) continue;
            }
        }

        // ---- 6. PASS 4: Tight Greedy Infill (including wall-hugging ring r=74..87m right up to the city wall!) ----
        for (int gx = -87; gx <= 87; gx += 3)
        {
            for (int gz = -87; gz <= 87; gz += 3)
            {
                float r = Mathf.Sqrt(gx * gx + gz * gz);
                if (r < 15f || r > 88f) continue;
                float faceYaw = Mathf.Atan2(gx, gz) * Mathf.Rad2Deg;
                float snappedYaw = Mathf.Round(faceYaw / 45f) * 45f;
                Vector3 pos = new Vector3(gx, 0f, gz);
                int h = Mathf.Abs(gx * 31 + gz * 17);
                if (h % 5 == 0 && TryPlaceRect("Machiya_Tall", pos, snappedYaw, 3.3f, 2.6f, "InfillTall_" + (++idx))) continue;
                if (h % 3 == 0 && TryPlaceRect("Machiya_Shop", pos, snappedYaw, 3.9f, 2.7f, "InfillShop_" + (++idx))) continue;
                if (TryPlaceRect("Machiya_House", pos, snappedYaw, 3.5f, 2.5f, "InfillHouse_" + (++idx))) continue;
                TryPlaceRect("Machiya_Tall", pos, snappedYaw + 90f, 3.3f, 2.6f, "InfillTallR_" + (++idx));
            }
        }

        // ---- 7. PASS 5: Fill EVERY Remaining Small Pocket (3-6m gaps) with Clutter, Stalls, Planters & Trees! ----
        string[] pocketProps = { "Street_Clutter_Pack", "Stone_Planter_Cluster", "Cafe_Table", "Handcart", "Tea_Stall", "Market_Stall_A", "Market_Stall_B", "Clutter_Firewood", "Clutter_Sacks", "Training_Props", "Potted_Plants_A", "Potted_Plants_B", "Rest_Bench" };
        for (int gx = -86; gx <= 86; gx += 4)
        {
            for (int gz = -86; gz <= 86; gz += 4)
            {
                float r = Mathf.Sqrt(gx * gx + gz * gz);
                if (r < 14f || r > 88f) continue;
                var q = new Vector2(gx, gz);
                if (!CanPlaceRect(q, 1.5f, 1.5f, 0f)) continue;
                float yaw = Mathf.Round((Mathf.Atan2(gx, gz) * Mathf.Rad2Deg) / 45f) * 45f + (float)(rnd.NextDouble() * 30.0 - 15.0);
                // Place lush autumn trees only where extra canopy room exists so branches don't poke into roofs
                if (CanPlaceRect(q, 2.8f, 2.8f, 0f) && (Mathf.Abs(gx * 11 + gz * 19) % 4 == 0))
                {
                    PlaceStamp(t2, (treeCount % 2 == 0) ? "Maple_Wild" : "Tree_Green", new Vector3(gx, -0.06f, gz), yaw, 2.2f, 2.2f, "PocketTree_" + (++treeCount));
                    continue;
                }
                string model = pocketProps[(Mathf.Abs(gx * 5 + gz * 9) + clutterCount) % pocketProps.Length];
                PlaceStamp(p, model, new Vector3(gx, 0f, gz), yaw, 1.3f, 1.3f, "Pocket_" + (++clutterCount));
            }
        }
        // Overhead clotheslines & flags along the 2 ring alleys (46m & 68m)
        for (int i = 0; i < 16; i++)
        {
            float a = i * 22.5f + 11.25f;
            Put(p, i % 2 == 0 ? "Alley_Clothesline" : "Street_Flags", Polar(46f, a), a + 90f, shadows: false, name: "RingCanopy46_" + i);
            Put(p, i % 2 == 1 ? "Alley_Clothesline" : "Street_Flags", Polar(68f, a), a + 90f, shadows: false, name: "RingCanopy68_" + i);
        }

        // ---- 8. Strolling Townsfolk & Patrol Guards (STRICTLY on guaranteed ROAD routes!) ----
        var bazaarLoop = new[]
        {
            new Vector3(-45.5f, 0, 2.2f), new Vector3(-45.5f, 0, -2.5f),
            new Vector3(-54.5f, 0, -2.5f), new Vector3(-54.5f, 0, 2.2f),
        };
        AddWalker("NPC_Stroller_A", bazaarLoop, 1.25f, 0, "Walker_Bazaar_1");
        AddWalker("NPC_Stroller_B", bazaarLoop, 1.15f, 1, "Walker_Bazaar_2");
        AddWalker("NPC_Stroller_A", bazaarLoop, 1.30f, 2, "Walker_Bazaar_3");
        AddWalker("NPC_Stroller_B", bazaarLoop, 1.10f, 3, "Walker_Bazaar_4");

        var westAve = new[] { new Vector3(-18f, 0, 1.1f), new Vector3(-44f, 0, 1.1f), new Vector3(-44f, 0, -1.1f), new Vector3(-18f, 0, -1.1f) };
        AddWalker("NPC_Stroller_A", westAve, 1.35f, 0, "Walker_WestAve_1");
        AddWalker("NPC_Stroller_B", westAve, 1.20f, 2, "Walker_WestAve_2");

        var northAve = new[] { new Vector3(-1.1f, 0, 20f), new Vector3(-1.1f, 0, 58f), new Vector3(1.1f, 0, 58f), new Vector3(1.1f, 0, 20f) };
        AddWalker("NPC_Stroller_B", northAve, 1.10f, 0, "Walker_Shrine_1");
        AddWalker("NPC_Stroller_A", northAve, 1.20f, 1, "Walker_Shrine_2");
        AddWalker("NPC_Stroller_A", northAve, 1.15f, 2, "Walker_Shrine_3");

        var southAve = new[] { new Vector3(-1.1f, 0, -21f), new Vector3(-1.1f, 0, -56f), new Vector3(1.1f, 0, -56f), new Vector3(1.1f, 0, -21f) };
        AddWalker("NPC_Stroller_A", southAve, 1.15f, 0, "Walker_South_1");
        AddWalker("NPC_Stroller_B", southAve, 1.25f, 2, "Walker_South_2");

        var eastAve = new[] { new Vector3(18f, 0, 1.1f), new Vector3(58f, 0, 1.1f), new Vector3(58f, 0, -1.1f), new Vector3(18f, 0, -1.1f) };
        AddWalker("NPC_Guard", eastAve, 1.30f, 0, "Walker_East_Guard");
        AddWalker("NPC_Stroller_A", eastAve, 1.25f, 2, "Walker_East_1");

        // Diagonal alley walkers (strictly along paved alleys!)
        foreach (var dy in new[] { 45f, 135f, 225f, 315f })
        {
            Vector3 fwd = Polar(1f, dy);
            AddWalker(dy == 45f || dy == 225f ? "NPC_Stroller_A" : "NPC_Stroller_B", new[] { fwd * 20f, fwd * 76f }, 1.25f, dy == 135f ? 1 : 0, "Walker_Diag_" + dy);
        }

        // Inner Ring Alley (r = 46m)
        var innerRing = Enumerable.Range(0, 16).Select(k => Polar(46f, k * 22.5f)).ToArray();
        AddWalker("NPC_Stroller_A", innerRing, 1.40f, 0, "Walker_Ring_1");
        AddWalker("NPC_Stroller_B", innerRing, 1.35f, 4, "Walker_Ring_2");
        AddWalker("NPC_Stroller_A", innerRing, 1.30f, 8, "Walker_Ring_3");
        AddWalker("NPC_Stroller_B", innerRing, 1.45f, 12, "Walker_Ring_4");

        // Mid-Outer Ring Alley Patrol (r = 68m — guards moved here since r=74..89m is now packed with buildings!)
        var midRing = Enumerable.Range(0, 20).Select(k => Polar(68f, k * 18f)).ToArray();
        AddWalker("NPC_Guard", midRing, 1.50f, 0, "Patrol_Guard_1");
        AddWalker("NPC_Guard", midRing, 1.50f, 5, "Patrol_Guard_2");
        AddWalker("NPC_Guard", midRing, 1.50f, 10, "Patrol_Guard_3");
        AddWalker("NPC_Guard", midRing, 1.50f, 15, "Patrol_Guard_4");
        AddWalker("NPC_Stroller_A", midRing, 1.32f, 2, "Walker_MidRing_1");
        AddWalker("NPC_Stroller_B", midRing, 1.28f, 12, "Walker_MidRing_2");

        // Dense outer woodland ring (r = 96..114m) blending into the karst mountain valley
        for (int i = 0; i < 84; i++)
        {
            float a = i * (360f / 84f) + ((float)rnd.NextDouble() - 0.5f) * 3.5f;
            float nearCard = Mathf.Min(Mathf.Abs(Mathf.DeltaAngle(a, 0)), Mathf.Min(Mathf.Abs(Mathf.DeltaAngle(a, 90)), Mathf.Min(Mathf.Abs(Mathf.DeltaAngle(a, 180)), Mathf.Abs(Mathf.DeltaAngle(a, 270)))));
            float r = (nearCard < 7f ? 104f : 96f) + (float)rnd.NextDouble() * 14f;
            Put(t2, i % 3 == 0 ? "Maple_Wild" : "Tree_Green", Polar(r, a, -.15f), (float)rnd.NextDouble() * 360f, 1.15f + (float)rnd.NextDouble() * 0.55f, name: "Outer_Tree_" + i);
        }

        var d = Group(env, "Backdrop");
        Put(d, "Backdrop_Mountains_Large", Vector3.zero, shadows: false);
        Put(d, "Backdrop_Clouds_Large", Vector3.zero, shadows: false);

        // Wire TownLife runtime controller
        var life = env.gameObject.AddComponent<Emberstep.TownLife>();
        var lso = new SerializedObject(life);
        var wProp = lso.FindProperty("walkers");
        wProp.arraySize = walkerList.Count;
        for (int i = 0; i < walkerList.Count; i++)
        {
            var el = wProp.GetArrayElementAtIndex(i);
            var w = walkerList[i];
            el.FindPropertyRelative("root").objectReferenceValue = w.root;
            el.FindPropertyRelative("speed").floatValue = w.speed;
            el.FindPropertyRelative("index").intValue = w.index;
            el.FindPropertyRelative("phase").floatValue = w.phase;
            el.FindPropertyRelative("waitTimer").floatValue = 0f;
            var rp = el.FindPropertyRelative("route");
            rp.arraySize = w.route.Length;
            for (int j = 0; j < w.route.Length; j++) rp.GetArrayElementAtIndex(j).vector3Value = w.route[j];
        }
        var sProp = lso.FindProperty("stationaryNpcs");
        sProp.arraySize = stationaryList.Count;
        for (int i = 0; i < stationaryList.Count; i++)
        {
            var el = sProp.GetArrayElementAtIndex(i);
            var s = stationaryList[i];
            el.FindPropertyRelative("root").objectReferenceValue = s.root;
            el.FindPropertyRelative("baseRotation").quaternionValue = s.baseRotation;
            el.FindPropertyRelative("phase").floatValue = s.phase;
            el.FindPropertyRelative("lookAtHero").boolValue = s.lookAtHero;
        }
        lso.FindProperty("leafMaterial").objectReferenceValue = AssetDatabase.LoadAssetAtPath<Material>(Root + "Materials/Env_FallenLeaf.mat");
        lso.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(life);

        Solidify(env);
        EditorSceneManager.MarkSceneDirty(scene);
        int occupiedCells = 0;
        for (int gx = 0; gx < GridSize; gx++)
            for (int gz = 0; gz < GridSize; gz++)
                if ((gx - GridHalf) * (gx - GridHalf) + (gz - GridHalf) * (gz - GridHalf) <= 89 * 89 && grid[gx, gz] == 2) occupiedCells++;
        return $"packed; buildings={buildingCount} compounds={compoundCount} clutter={clutterCount} trees={treeCount} coverage={(occupiedCells / 24885f * 100f):F1}% walkers={walkerList.Count} stationary={stationaryList.Count} renderers={arena.GetComponentsInChildren<MeshRenderer>().Length}";
    }

    /// <summary>Updates hero, duelist, and camera bounds to match the expanded Mondstadt-scale town.</summary>
    public static string UpdateBounds()
    {
        var scene = EditorSceneManager.GetActiveScene();
        if (scene.path != "Assets/GameDev.unity" || EditorApplication.isPlaying) return "Open Assets/GameDev.unity in Edit Mode first";
        GameObject Find(string n) => scene.GetRootGameObjects().FirstOrDefault(g => g.name == n);
        var hero = Find("Hero3D")?.GetComponent<Emberstep.PlayerController3D>();
        if (hero != null) { var so = new SerializedObject(hero); so.FindProperty("arenaRadius").floatValue = 91f; so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(hero); }
        var duelist = Find("Duelist3D")?.GetComponent<Emberstep.Duelist3D>();
        if (duelist != null) { var so = new SerializedObject(duelist); so.FindProperty("arenaRadius").floatValue = 91f; so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(duelist); }
        var proxy = Find("CameraTargetProxy3D")?.GetComponent<Emberstep.CameraTargetProxy3D>();
        if (proxy != null) { var so = new SerializedObject(proxy); so.FindProperty("courtyardRadius").floatValue = 92f; so.ApplyModifiedPropertiesWithoutUndo(); EditorUtility.SetDirty(proxy); }
        EditorSceneManager.MarkSceneDirty(scene);
        EditorSceneManager.SaveScene(scene);
        return "bounds updated (arenaRadius=91, courtyardRadius=92)";
    }

    /// <summary>Reimports new environment models, updates atmosphere, places the open town, updates bounds, and saves.</summary>
    public static string ExpandTown()
    {
        Remap("Town_Floor,Rowhouse_Strip,Corner_Block,Garden_Compound,Bazaar_Canopy_Row,Machiya_Tall,Street_Clutter_Pack,Alley_Clothesline,Stone_Planter_Cluster,Market_Stall_,Forge_Stall,Town_Well,Chozuya,Signpost,District_Arch,Handcart,Cafe_Table,NPC_,Machiya_,Shrine_Hall,Watchtower,Town_Gate,Town_Wall_Segment,Low_Wall,Street_Flags,Fallen_Leaves_Patch,Backdrop_Mountains_Large,Backdrop_Clouds_Large");
        Atmosphere();
        var placed = Place();
        var bounds = UpdateBounds();
        return placed + " | " + bounds;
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
        foreach (var (field, value) in new[] { ("moveSpeed", 4.4f), ("lockedSpeed", 2.9f), ("jumpSpeed", 5.8f), ("gravity", -19f), ("turnSpeed", 9f), ("acceleration", 15f), ("rollSpeed", 5.8f), ("rollDuration", .66f), ("rollCooldown", .30f), ("stepSpeed", 6f), ("stepDuration", .36f), ("bobAmp", .05f), ("arenaRadius", 96f) })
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
        cam.Radius = 3.0f; cam.TargetOffset = new Vector3(0f, 0.12f, 0f); cam.VerticalAxis.Value = 11f; cam.VerticalAxis.Center = 11f; cam.VerticalAxis.Range = new Vector2(-10f, 52f); EditorUtility.SetDirty(cam);
        var aim = cam.GetComponent<Unity.Cinemachine.CinemachineRotationComposer>(); aim.TargetOffset = new Vector3(0f, -0.04f, 0.9f); EditorUtility.SetDirty(aim);
        var clear = cam.GetComponent<Unity.Cinemachine.CinemachineDeoccluder>(); if (clear) Object.DestroyImmediate(clear); hero.tag = foe.tag = "Untagged";
        Link(Find("CameraTargetProxy3D").GetComponent<Emberstep.CameraTargetProxy3D>(), ("orbit", cam));
        // Town boundary clamp matches the perimeter wall
        var view = new SerializedObject(Find("CameraTargetProxy3D").GetComponent<Emberstep.CameraTargetProxy3D>()); view.FindProperty("courtyardRadius").floatValue = 92f; view.ApplyModifiedPropertiesWithoutUndo();
        AssetDatabase.SaveAssets(); EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        return "duelist at " + foe.transform.position + ", weapons " + string.Join(",", pivot.Cast<Transform>().Select(x => x.name));
    }
}
