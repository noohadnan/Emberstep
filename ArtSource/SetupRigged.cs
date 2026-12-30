using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;

/// <summary>Import settings for the skinned characters and their motion clips. Never touches the game scene.
/// unity command script run --file ArtSource/SetupRigged.cs --entry SetupRigged.All</summary>
public static class SetupRigged
{
    const string Dir = "Assets/Art/Characters/Rigged/", Mats = "Assets/Art/Characters/Materials/", Clips = Dir + "Clips";

    public static string All()
    {
        AssetDatabase.Refresh();
        var log = new List<string>();
        foreach (var who in new[] { "Hero", "Duelist" }) log.Add(Character(who));
        var avatar = AssetDatabase.LoadAllAssetsAtPath(Dir + "Hero_Rigged.fbx").OfType<Avatar>().First();
        if (AssetDatabase.IsValidFolder(Clips))
            foreach (var guid in AssetDatabase.FindAssets("t:Model", new[] { Clips })) log.Add(Clip(AssetDatabase.GUIDToAssetPath(guid), avatar));
        return string.Join(" | ", log);
    }

    /// <summary>Just the clips: quick, for when only new motion was added.</summary>
    public static string ClipsOnly()
    {
        AssetDatabase.Refresh(); var avatar = AssetDatabase.LoadAllAssetsAtPath(Dir + "Hero_Rigged.fbx").OfType<Avatar>().First();
        return string.Join(" | ", AssetDatabase.FindAssets("t:Model", new[] { Clips }).Select(g => Clip(AssetDatabase.GUIDToAssetPath(g), avatar)));
    }

    static string Character(string who)
    {
        string path = Dir + who + "_Rigged.fbx"; var mi = (ModelImporter)AssetImporter.GetAtPath(path);
        mi.bakeAxisConversion = false; mi.importAnimation = false; mi.importCameras = false; mi.importLights = false; mi.importTangents = ModelImporterTangents.None; mi.importNormals = ModelImporterNormals.Import;
        // Generic, not Humanoid: clips made for this skeleton keep every finger, spine and cloth bone exactly as authored
        mi.animationType = ModelImporterAnimationType.Generic; mi.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel; mi.optimizeGameObjects = false; mi.maxBonesPerVertex = 4; mi.skinWeights = ModelImporterSkinWeights.Standard;
        mi.materialImportMode = ModelImporterMaterialImportMode.ImportStandard; mi.SaveAndReimport();
        int linked = 0;
        foreach (var name in AssetDatabase.LoadAllAssetsAtPath(path).OfType<Material>().Select(m => m.name).Concat(mi.GetExternalObjectMap().Keys.Where(k => k.type == typeof(Material)).Select(k => k.name)).Distinct().ToArray())
        {
            Material mat = null;
            if (who == "Duelist") mat = AssetDatabase.LoadAssetAtPath<Material>(Mats + name.Replace("Hero_", "Duelist_") + ".mat");
            if (!mat) mat = AssetDatabase.LoadAssetAtPath<Material>(Mats + name + ".mat");
            if (mat) { mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material), name), mat); linked++; } else Debug.LogWarning("No material for " + name);
        }
        mi.SaveAndReimport();
        var go = AssetDatabase.LoadAssetAtPath<GameObject>(path); var smr = go.GetComponentsInChildren<SkinnedMeshRenderer>(true); var lod = go.GetComponentInChildren<LODGroup>(true);
        return $"{who}: {smr[0].bones.Length} bones, LOD tris {string.Join("/", smr.Select(s => s.sharedMesh.triangles.Length / 3))}, LODGroup {(lod ? lod.lodCount : 0)} levels, {linked} materials linked, height {smr[0].bounds.size.y:F2}";
    }

    static string Clip(string path, Avatar avatar)
    {
        var mi = (ModelImporter)AssetImporter.GetAtPath(path); mi.animationType = ModelImporterAnimationType.Generic; mi.avatarSetup = ModelImporterAvatarSetup.CopyFromOther; mi.sourceAvatar = avatar; mi.importAnimation = true; mi.preserveHierarchy = true; mi.materialImportMode = ModelImporterMaterialImportMode.None; mi.animationCompression = ModelImporterAnimationCompression.Optimal; mi.SaveAndReimport();
        // preserveHierarchy: a clip file holds only the skeleton, and Unity would otherwise drop its top node and break every bone path
        var clip = AssetDatabase.LoadAllAssetsAtPath(path).OfType<AnimationClip>().First(c => !c.name.StartsWith("__")); var rigs = new[] { "Hero", "Duelist" }.Select(w => AssetDatabase.LoadAssetAtPath<GameObject>(Dir + w + "_Rigged.fbx")).ToArray(); return $"{Path.GetFileName(path)}: {clip.length:F2}s, {AnimationUtility.GetCurveBindings(clip).Length} curves, {AnimationUtility.GetCurveBindings(clip).Count(b => b.path != "" && rigs.Any(r => !r.transform.Find(b.path)))} unmatched";
    }
}
