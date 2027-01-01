using System.Linq;
using UnityEditor;
using UnityEngine;

/// <summary>Says how easily each material of the town burns (CourtyardToon's _BurnAway). People and demons keep 0, which never burns.
/// unity command script run --file ArtSource/SetupBurning.cs --entry SetupBurning.All</summary>
public static class SetupBurning
{
    public static string All()
    {
        int n = 0;
        foreach (var guid in AssetDatabase.FindAssets("t:Material Env_", new[] { "Assets/Art/Environment" }))
        {
            var m = AssetDatabase.LoadAssetAtPath<Material>(AssetDatabase.GUIDToAssetPath(guid));
            if (!m || !m.HasProperty("_BurnAway")) continue;
            m.SetFloat("_BurnAway", Burn(m.name)); EditorUtility.SetDirty(m); n++;
        }
        AssetDatabase.SaveAssets();
        return n + " materials";
    }

    static float Burn(string name)
    {
        bool Is(params string[] parts) => parts.Any(p => name.StartsWith("Env_" + p));
        if (Is("Shoji", "Paper", "Cloth", "Straw", "Burlap", "Lantern", "Maple", "Shrub", "Bloom", "Rope")) return 1.5f;
        if (Is("Roof")) return 1.1f;
        if (Is("Plaster")) return 1f;
        if (Is("WoodRed", "WoodNatural", "Trim")) return 0.9f;
        if (Is("WoodDark")) return 0.72f; // the frame is the last to go
        if (Is("Bark")) return 0.35f;
        if (Is("Masonry")) return 0.4f;
        return 0.01f;                     // stone, metal, water and ground: soot only
    }
}
