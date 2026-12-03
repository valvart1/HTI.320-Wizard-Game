using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEngine;

/// <summary>
/// The arena's post profiles (Assets/Arena/Settings/Post/*.asset, the arena's files). The quest scene shares them
/// through ArenaSceneBuilder.Post, which rebuilds every profile with the same settings but new random sub-asset IDs,
/// so after each quest build git showed all of them changed (about 400 lines of IDs). Run() takes the files' bytes
/// before that step and puts a file back as it was when nothing but those IDs changed. A real change of the arena's
/// grades (another value, another effect) is kept as the arena's code wrote it.
/// </summary>
public static partial class QuestSceneBuilder
{
    private static readonly Regex PostAnchor = new Regex(@"&-?\d+");
    private static readonly Regex PostLocalRef = new Regex(@"\{fileID: -?\d+\}");
    private static readonly Regex PostDocument = new Regex(@"(?m)^(?=--- !u!)");

    /// <summary>The post profiles' bytes before ArenaSceneBuilder.Post rebuilds them (path -> bytes).</summary>
    private static Dictionary<string, byte[]> ArenaPostBefore()
    {
        var before = new Dictionary<string, byte[]>();
        string folder = ArenaProjectSetup.PostFolder;
        if (!Directory.Exists(folder)) return before;
        foreach (string path in Directory.GetFiles(folder, "*.asset"))
            before[path.Replace('\\', '/')] = File.ReadAllBytes(path);
        return before;
    }

    /// <summary>Puts back each profile whose only change is its sub-asset IDs, and reimports it.</summary>
    private static void KeepArenaPost(Dictionary<string, byte[]> before)
    {
        if (before.Count == 0) return;
        AssetDatabase.SaveAssets();
        var kept = new List<string>();
        var changed = new List<string>();
        foreach (KeyValuePair<string, byte[]> pair in before)
        {
            if (!File.Exists(pair.Key)) continue;
            byte[] now = File.ReadAllBytes(pair.Key);
            if (now.SequenceEqual(pair.Value)) continue;
            if (PostShape(now) != PostShape(pair.Value))
            {
                changed.Add(Path.GetFileNameWithoutExtension(pair.Key));
                continue;
            }
            File.WriteAllBytes(pair.Key, pair.Value);
            kept.Add(pair.Key);
        }
        foreach (string path in kept) AssetDatabase.ImportAsset(path, ImportAssetOptions.ForceUpdate);
        Debug.Log("[QuestSceneBuilder] the arena's post profiles: " + kept.Count + " of " + before.Count +
                  " rebuilt with only new IDs, kept as they were" +
                  (changed.Count > 0 ? "; really changed by the arena's code: " + string.Join(", ", changed) : ""));
    }

    /// <summary>A profile file with its local IDs masked and its objects in a fixed order: equal = the same profile.</summary>
    private static string PostShape(byte[] bytes)
    {
        string yaml = Encoding.UTF8.GetString(bytes).Replace("\r\n", "\n");
        IEnumerable<string> objects = PostDocument.Split(yaml).Select(d =>
            PostLocalRef.Replace(PostAnchor.Replace(d, m => m.Value == "&11400000" ? m.Value : "&ID"),
                                 m => m.Value == "{fileID: 0}" || m.Value == "{fileID: 11400000}" ? m.Value : "{fileID: ID}"));
        return string.Join("\n", objects.OrderBy(d => d, StringComparer.Ordinal));
    }
}
