using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Import settings and materials for the demons (build_demons.py). Never touches the scene.
/// unity command script run --file ArtSource/SetupDemons.cs --entry SetupDemons.All</summary>
public static class SetupDemons
{
    const string Dir = "Assets/Resources/Demons/", Art = "Assets/Art/Characters/Demons/", Mats = Art + "Materials/", Hero = "Assets/Art/Characters/Materials/", Tex = "Assets/Art/Environment/Textures/";
    // Which hero material each part starts from, its texture, colour and tiling
    static readonly Dictionary<string, (string from, string tex, string hex, float tile)> Parts = new Dictionary<string, (string, string, string, float)>
    {
        { "Demon_Flesh", ("Hero_Tunic", "T_HeroLeather", "#7A4A44", 2f) }, { "Demon_Face", ("Hero_Face", null, "#7A4A44", 1f) }, { "Hero_Skin", ("Hero_Skin", null, "#7A4A44", 1f) }, { "Demon_Eye", ("Hero_Rune", null, "#FFB040", 1f) },
        { "Demon_Mane", ("Hero_Hair", null, "#5A5460", 1f) }, { "Demon_Horn", ("Hero_Wrap", "T_Bark", "#D8C8A8", 2f) }, { "Demon_Iron", ("Hero_Steel", null, "#4C4E5A", 2f) }, { "Demon_Gold", ("Hero_Bronze", null, "#D0A050", 3f) },
        { "Demon_Tiger", ("Hero_Wrap", null, "#D8A040", 3f) }, { "Demon_Rope", ("Hero_Wrap", null, "#D8C8A0", 5f) }, { "Demon_Cloth", ("Hero_Wrap", null, "#8C8480", 3f) }, { "Demon_Paper", ("Hero_Wrap", null, "#F0EADC", 3f) },
        { "Demon_Fur", ("Hero_Wrap", null, "#4A5064", 2f) }, { "Demon_Feather", ("Hero_Wrap", null, "#2A2C40", 2f) }, { "Demon_Shell", ("Hero_Tunic", "T_HeroLeather", "#3A3040", 2f) }, { "Demon_Mark", ("Hero_Wrap", null, "#C83A30", 3f) }, { "Demon_Flame", ("Hero_Rune", null, "#70D8FF", 1f) },
        { "Folk_Under", ("Hero_Wrap", null, "#C8C0B8", 4f) }, { "Folk_Accent", ("Hero_Wrap", null, "#B08A48", 4f) }, { "Folk_Straw", ("Hero_Wrap", "T_Bark", "#E8C98A", 2f) }
    };
    // Each kind keeps one colour of rim and eye, so it can be told apart in the dark
    static readonly Dictionary<string, (string rim, string eye, string skin, Dictionary<string, string> own)> Looks = new Dictionary<string, (string, string, string, Dictionary<string, string>)>
    {
        { "Gaki", ("#DB2445", "#FF7040", "#6E6A66", new Dictionary<string, string> { { "Demon_Cloth", "#5C4A44" } }) },
        { "Wolf", ("#5FA8FF", "#8FD0FF", "#4A5064", new Dictionary<string, string>()) },
        { "Oni", ("#FF7A3C", "#FFC040", "#A8382E", new Dictionary<string, string>()) },
        { "King", ("#FF4A20", "#FFE060", "#7C1C22", new Dictionary<string, string> { { "Demon_Mane", "#E8DCD0" }, { "Demon_Tiger", "#C88828" } }) },
        { "Tengu", ("#A070FF", "#FFE070", "#A03A34", new Dictionary<string, string> { { "Demon_Cloth", "#C8C0C8" }, { "Demon_Horn", "#4A4448" }, { "Demon_Iron", "#9AA4B8" } }) },
        { "Spider", ("#E8B03C", "#FFD040", "#D8C4BC", new Dictionary<string, string> { { "Demon_Cloth", "#54304C" } }) },
        { "Yurei", ("#90E8E0", "#B0FFF4", "#B8C8CC", new Dictionary<string, string> { { "Demon_Cloth", "#B8C4CC" }, { "Folk_Accent", "#A8B4C0" }, { "Demon_Mane", "#4A4658" } }) },
        { "Fox", ("#6FB8FF", "#FFB040", "#8088B0", new Dictionary<string, string> { { "Demon_Fur", "#8490BC" }, { "Demon_Mane", "#6A3A52" }, { "Demon_Shell", "#A04858" }, { "Demon_Gold", "#F0BC58" }, { "Demon_Mark", "#F03828" } }) }
    };

    public static string All()
    {
        AssetDatabase.Refresh(); Directory.CreateDirectory(Mats); AssetDatabase.Refresh();
        var log = new List<string>();
        foreach (var path in Directory.GetFiles(Dir, "*.fbx"))
        {
            string kind = Path.GetFileNameWithoutExtension(path); var look = Looks[kind];
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            mi.bakeAxisConversion = false; mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.Generic; mi.avatarSetup = ModelImporterAvatarSetup.NoAvatar; mi.optimizeGameObjects = false; mi.importCameras = false; mi.importLights = false; mi.importTangents = ModelImporterTangents.None; mi.importNormals = ModelImporterNormals.Import; mi.skinWeights = ModelImporterSkinWeights.Standard; mi.isReadable = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; mi.SaveAndReimport();
            foreach (var slot in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => m.name).Concat(mi.GetExternalObjectMap().Keys.Where(k => k.type == typeof(Material)).Select(k => k.name)).Select(n => n.StartsWith(kind + "_") ? n.Substring(kind.Length + 1) : n).Distinct().ToArray())
                mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), slot), Make(kind, slot, look));
            AssetDatabase.SaveAssets(); mi.SaveAndReimport();
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path); var lod = go.GetComponentInChildren<LODGroup>(true); var smr = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            log.Add($"{kind}: LODs {(lod ? lod.lodCount : 0)}, tris {string.Join("/", smr.Select(s => s.sharedMesh.triangles.Length / 3))}, bones {smr[0].bones.Length}, size {smr[0].bounds.size}, materials {string.Join(" ", smr[0].sharedMaterials.Select(m => m ? m.name : "none"))}");
        }
        return string.Join("\n", log);
    }

    static Color Hex(string h) { ColorUtility.TryParseHtmlString(h, out var c); return c; }
    static Material Make(string kind, string slot, (string rim, string eye, string skin, Dictionary<string, string> own) look)
    {
        var part = Parts.TryGetValue(slot, out var p) ? p : (slot.StartsWith("Hero_") ? slot : "Hero_Wrap", null, null, 0f);
        string path = Mats + kind + "_" + slot + ".mat"; var src = AssetDatabase.LoadAssetAtPath<Material>(Hero + part.Item1 + ".mat"); var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(src); AssetDatabase.CreateAsset(m, path); } else m.CopyPropertiesFromMaterial(src);
        if (part.Item2 != null) m.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>(Tex + part.Item2 + ".png"));
        bool skin = slot == "Demon_Flesh" || slot == "Demon_Face" || slot == "Hero_Skin";
        string hex = look.own.TryGetValue(slot, out var mine) ? mine : skin ? look.skin : part.Item3;
        if (hex != null) m.SetColor("_BaseColor", Hex(hex));
        if (part.Item4 > 0f) m.SetTextureScale("_BaseMap", Vector2.one * part.Item4);
        m.SetFloat("_Cull", 0); m.SetFloat("_WindStrength", 0);
        if (slot == "Demon_Flame") { m.SetColor("_BaseColor", Hex(part.Item3)); m.SetColor("_EmissionColor", Hex("#3A8CFF") * 2.2f); m.SetFloat("_EmissionFromMap", 0f); m.SetFloat("_RimStrength", 0f); }
        else if (slot == "Demon_Eye") { m.SetColor("_BaseColor", Hex(look.eye)); m.SetColor("_EmissionColor", Hex(look.eye) * 5f); m.SetFloat("_RimStrength", 0f); }
        else { m.SetColor("_RimColor", Hex(look.rim)); m.SetFloat("_RimStrength", 1.8f); m.SetColor("_EmissionColor", m.GetColor("_BaseColor").linear * 0.04f); m.SetFloat("_EmissionFromMap", 0f); } // never quite lost in the dark
        EditorUtility.SetDirty(m); return m;
    }
}
