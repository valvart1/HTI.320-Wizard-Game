using System.IO;
using UnityEditor;
using UnityEngine;

/// <summary>Small helpers shared by the Arena editor scripts.</summary>
public static class ArenaEditorUtil
{
    public const string Root = "Assets/Arena";

    /// <summary>Creates the folder (and its parents) if it does not exist yet.</summary>
    public static void EnsureFolder(string folder)
    {
        if (AssetDatabase.IsValidFolder(folder)) return;
        string parent = Path.GetDirectoryName(folder).Replace('\\', '/');
        EnsureFolder(parent);
        AssetDatabase.CreateFolder(parent, Path.GetFileName(folder));
    }

    /// <summary>
    /// Saves obj as an asset at path. If an asset of the same type is already there it is overwritten in
    /// place, so its GUID (and every reference to it) stays valid. Returns the object that is the asset.
    /// </summary>
    public static T SaveAsset<T>(T obj, string path) where T : Object
    {
        EnsureFolder(Path.GetDirectoryName(path).Replace('\\', '/'));
        T existing = AssetDatabase.LoadAssetAtPath<T>(path);
        if (existing != null)
        {
            string name = existing.name;
            EditorUtility.CopySerialized(obj, existing);
            existing.name = name;
            EditorUtility.SetDirty(existing);
            if (!ReferenceEquals(obj, existing)) Object.DestroyImmediate(obj);
            return existing;
        }
        AssetDatabase.CreateAsset(obj, path);
        return obj;
    }

    public static T Load<T>(string path) where T : Object
    {
        T asset = AssetDatabase.LoadAssetAtPath<T>(path);
        if (asset == null) throw new FileNotFoundException("[Arena] Missing asset " + path + " (" + typeof(T).Name + ")");
        return asset;
    }

    /// <summary>sRGB hex colour (0xRRGGBB) as a Unity Color (still sRGB, as the Inspector shows it).</summary>
    public static Color Hex(int rgb, float alpha = 1f)
    {
        return new Color(((rgb >> 16) & 255) / 255f, ((rgb >> 8) & 255) / 255f, (rgb & 255) / 255f, alpha);
    }

    /// <summary>Linear colour x intensity from an sRGB hex colour, for [HDR] material properties.</summary>
    public static Color HexHdr(int rgb, float intensity)
    {
        Color c = Hex(rgb).linear * intensity;
        c.a = 1f;
        return c;
    }

    public static void SetProperty(SerializedObject so, string name, float value)
    {
        SerializedProperty p = so.FindProperty(name);
        if (p == null) { Debug.LogWarning("[Arena] " + so.targetObject.name + " has no property " + name); return; }
        switch (p.propertyType)
        {
            case SerializedPropertyType.Boolean: p.boolValue = value != 0f; break;
            case SerializedPropertyType.Float: p.floatValue = value; break;
            default: p.intValue = (int)value; break;   // integers and enums
        }
    }
}
