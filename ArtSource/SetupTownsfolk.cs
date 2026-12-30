using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Import settings, dyes and materials for the townsfolk (build_townsfolk.py). Never touches the scene.
/// unity command script run --file ArtSource/SetupTownsfolk.cs --entry SetupTownsfolk.All</summary>
public static class SetupTownsfolk
{
    const string Dir = "Assets/Art/Characters/Townsfolk/", Mats = Dir + "Materials/", Hero = "Assets/Art/Characters/Materials/";
    // Dyes of the town: muted beside the hero's crimson and teal, so he still stands out in a crowd
    static readonly string[] Main = { "#5E7E8C", "#8A4A42", "#6F7A4E", "#4A5478", "#A8763E", "#6E5270", "#8C8070", "#3F5E58" };
    static readonly string[] Accent = { "#D0A050", "#C9BFA8", "#A8443C", "#4E6C80", "#7C8C5C", "#D08A5C" };
    static readonly string[] Under = { "#E8DEC8", "#6A6258", "#4C4C5C", "#A89C88" };

    public static string All()
    {
        AssetDatabase.Refresh(); Directory.CreateDirectory(Mats); AssetDatabase.Refresh();
        for (int i = 0; i < Main.Length; i++) Dye("Folk_Main_" + i, "Hero_Tunic", Main[i], 2.5f);
        for (int i = 0; i < Accent.Length; i++) Dye("Folk_Accent_" + i, "Hero_Wrap", Accent[i], 4f);
        for (int i = 0; i < Under.Length; i++) Dye("Folk_Under_" + i, "Hero_Wrap", Under[i], 4f);
        Dye("Folk_HairGrey", "Hero_Wrap", "#C4C2CA", 3f);
        var straw = Dye("Folk_Straw", "Hero_Wrap", "#E8C98A", 2f); straw.SetTexture("_BaseMap", AssetDatabase.LoadAssetAtPath<Texture2D>("Assets/Art/Environment/Textures/T_Bark.png")); EditorUtility.SetDirty(straw);
        AssetDatabase.SaveAssets();
        var log = new List<string>();
        foreach (var path in Directory.GetFiles(Dir, "*.fbx"))
        {
            var mi = (ModelImporter)AssetImporter.GetAtPath(path);
            mi.bakeAxisConversion = false; mi.importAnimation = false; mi.animationType = ModelImporterAnimationType.Generic; mi.avatarSetup = ModelImporterAvatarSetup.NoAvatar; mi.optimizeGameObjects = false; mi.importCameras = false; mi.importLights = false; mi.importTangents = ModelImporterTangents.None; mi.importNormals = ModelImporterNormals.Import; mi.skinWeights = ModelImporterSkinWeights.Standard; mi.isReadable = false;
            mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; mi.SaveAndReimport();
            foreach (var name in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => m.name).Concat(mi.GetExternalObjectMap().Keys.Where(k => k.type == typeof(Material)).Select(k => k.name)).Distinct().ToArray())
            {
                var mat = AssetDatabase.LoadAssetAtPath<Material>(Mats + name + ".mat") ?? AssetDatabase.LoadAssetAtPath<Material>(Mats + name + "_0.mat") ?? AssetDatabase.LoadAssetAtPath<Material>(Hero + name + ".mat");
                if (mat) mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), mat); else Debug.LogWarning("No material for " + name);
            }
            mi.SaveAndReimport();
            var go = AssetDatabase.LoadAssetAtPath<GameObject>(path); var lod = go.GetComponentInChildren<LODGroup>(true); var smr = go.GetComponentsInChildren<SkinnedMeshRenderer>(true);
            log.Add($"{go.name}: LODs {(lod ? lod.lodCount : 0)}, tris {string.Join("/", smr.Select(s => s.sharedMesh.triangles.Length / 3))}, bones {smr[0].bones.Length}, height {smr[0].bounds.size.y:F2}, top {go.transform.GetChild(0).name}");
        }
        return string.Join("\n", log);
    }

    static Material Dye(string name, string from, string hex, float tiling)
    {
        string path = Mats + name + ".mat"; var src = AssetDatabase.LoadAssetAtPath<Material>(Hero + from + ".mat"); var m = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (!m) { m = new Material(src); AssetDatabase.CreateAsset(m, path); } else m.CopyPropertiesFromMaterial(src);
        ColorUtility.TryParseHtmlString(hex, out var c); m.SetColor("_BaseColor", c); m.SetTextureScale("_BaseMap", Vector2.one * tiling); m.SetFloat("_Cull", 0); m.SetFloat("_WindStrength", 0); EditorUtility.SetDirty(m); return m;
    }
}
