using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using WandQuest;

/// <summary>
/// The import settings of ART's dragon (QUEST-SPEC-ACTS-2-3.md 6.5, kinect/art/dragon/UNITY-IMPORT.md): an
/// AssetPostprocessor for everything in Assets/Quest/Art/Dragon/, so any re-import, on the Mac or the laptop, gives
/// the same result whatever the .meta files said before.
///  - Dragon.fbx: Generic rig with its avatar from this model, the root node Dragon/Root, Optimize Game Objects off
///    (the sockets and plates stay transforms), no imported materials (FX makes the game's own,
///    QuestDragonAssets), 4 bone weights, animation compression with an error of 0.02 (the default 0.5 drifts the
///    wing and tail tips by up to 13 cm and puts the prone pose under the floor). The clips are named, cut and
///    looped from Dragon.clips.json: a take per clip (a Blender prefix such as "Dragon|" stripped), or, if an export
///    ever gives one baked take, that take cut by the file's frame ranges. Root motion is baked into the pose.
///    The clips animate the armour plates with constant values (UNITY-IMPORT.md); those curves are taken out, so
///    the Animator never pins the plates and the game may hide or move them (the plates shatter in Build 2).
///  - the textures: the normal maps as normal maps, the mask linear (sRGB off), the colour maps sRGB, the wing's
///    base colour with its alpha as the cut-out; at most 2048.
/// The folder and its files are ART's; only their .meta files (the import settings) are written here.
/// <see cref="Ensure"/> (run by QuestDragonAssets before the scene build) re-imports the files once if their
/// settings are not yet these, so the .meta files on disk show them.
/// </summary>
public class QuestDragonImport : AssetPostprocessor
{
    public const string Folder = "Assets/Quest/Art/Dragon/";
    public const string FbxPath = QuestDragonCheck.FbxPath;
    public const string ClipsJsonPath = QuestDragonCheck.ClipsJsonPath;
    /// <summary>The rig's root node: the FBX root carries the axis conversion, the bone Root is the skeleton's root.</summary>
    public const string RootNode = "Dragon/Root";
    public const float CompressionError = 0.02f;
    /// <summary>The clips that loop whatever the file says (6.2, 6.5).</summary>
    public static readonly string[] Loops = { "Idle", "Hover", "Stunned", "Dive", "Downed", "Fly", "Glide" };

    // Raise when the settings below change: Unity then imports the dragon's files again.
    // 4: the polish clips (Fly and Glide loop; GetHitB and FireBreathB do not).
    public override uint GetVersion() => 4;

    private static bool IsDragon(string path) => path.StartsWith(Folder, StringComparison.Ordinal);

    // ------------------------------------------------------------------ the model

    private void OnPreprocessModel()
    {
        if (!IsDragon(assetPath) || !(assetImporter is ModelImporter importer)) return;
        // A changed clip file must cut and loop the clips again.
        if (File.Exists(ClipsJsonPath)) context.DependsOnSourceAsset(ClipsJsonPath);
        ApplyModel(importer);
    }

    /// <summary>The model's import settings (not the clips: those need the takes, see OnPreprocessAnimation).</summary>
    public static void ApplyModel(ModelImporter importer)
    {
        importer.globalScale = 1f;
        importer.useFileScale = true;
        importer.bakeAxisConversion = false;     // the FBX root keeps the axis conversion (the brief: "the FBX root carries it")
        importer.importBlendShapes = false;
        importer.importCameras = false;
        importer.importLights = false;
        importer.importVisibility = false;
        importer.materialImportMode = ModelImporterMaterialImportMode.None;
        importer.skinWeights = ModelImporterSkinWeights.Standard;     // 4 bone weights
        importer.animationType = ModelImporterAnimationType.Generic;
        importer.avatarSetup = ModelImporterAvatarSetup.CreateFromThisModel;
        importer.optimizeGameObjects = false;
        importer.motionNodeName = RootNode;
        importer.importAnimation = true;
        importer.animationCompression = ModelImporterAnimationCompression.KeyframeReduction;
        importer.animationRotationError = CompressionError;
        importer.animationPositionError = CompressionError;
        importer.animationScaleError = CompressionError;
        importer.resampleCurves = true;
    }

    private void OnPreprocessAnimation()
    {
        if (!IsDragon(assetPath) || !(assetImporter is ModelImporter importer)) return;
        ModelImporterClipAnimation[] clips = Clips(importer.defaultClipAnimations, ReadClips(), out string report);
        if (clips.Length > 0) importer.clipAnimations = clips;
        if (report.Length > 0) Debug.LogWarning("[QuestDragonImport] " + assetPath + ": " + report);
    }

    /// <summary>A clip of Dragon.clips.json: its name, frames and loop flag.</summary>
    public struct ClipSpec
    {
        public string name;
        public int firstFrame, lastFrame;
        public bool loop;
    }

    /// <summary>Dragon.clips.json's clips in its order (empty if there is no file).</summary>
    public static List<ClipSpec> ReadClips()
    {
        var list = new List<ClipSpec>();
        if (!File.Exists(ClipsJsonPath)) return list;
        string text = File.ReadAllText(ClipsJsonPath);
        // The file's flat shape: one object per clip with name, firstFrame, lastFrame and loop (QuestDragonCheck reads the key times).
        foreach (System.Text.RegularExpressions.Match m in System.Text.RegularExpressions.Regex.Matches(text, "\\{[^{}]*\"name\"\\s*:\\s*\"(?<name>[^\"]+)\"[^{}]*\"firstFrame\"[^{}]*\"keyTimes\"\\s*:\\s*\\{[^{}]*\\}[^{}]*\\}"))
        {
            string body = m.Value;
            list.Add(new ClipSpec
            {
                name = m.Groups["name"].Value,
                firstFrame = Int(body, "firstFrame"),
                lastFrame = Int(body, "lastFrame"),
                loop = System.Text.RegularExpressions.Regex.IsMatch(body, "\"loop\"\\s*:\\s*true"),
            });
        }
        return list;
    }

    private static int Int(string body, string key)
    {
        var m = System.Text.RegularExpressions.Regex.Match(body, "\"" + key + "\"\\s*:\\s*(?<v>-?[0-9.]+)");
        return m.Success ? Mathf.RoundToInt(float.Parse(m.Groups["v"].Value, CultureInfo.InvariantCulture)) : 0;
    }

    /// <summary>The take's clip name without an exporter's prefix ("Dragon|Idle" -> "Idle").</summary>
    public static string Plain(string take)
    {
        int bar = take.LastIndexOf('|');
        return bar >= 0 ? take.Substring(bar + 1) : take;
    }

    /// <summary>
    /// The clips to import: one per clip of the file, named as the file says, from the take of that name (or, with a
    /// single take only, from the file's frame range of that take). Without a file: every take, its prefix stripped.
    /// A plain function of the importer's default clips and the file.
    /// </summary>
    public static ModelImporterClipAnimation[] Clips(ModelImporterClipAnimation[] takes, List<ClipSpec> file, out string report)
    {
        var result = new List<ModelImporterClipAnimation>();
        var notes = new List<string>();
        if (takes == null || takes.Length == 0)
        {
            report = "the model has no takes";
            return result.ToArray();
        }
        if (file.Count == 0)
        {
            notes.Add("no " + ClipsJsonPath + ": the takes are imported by their own names");
            foreach (ModelImporterClipAnimation take in takes)
            {
                ModelImporterClipAnimation clip = Copy(take);
                clip.name = Plain(take.takeName);
                Settle(clip, Array.IndexOf(Loops, clip.name) >= 0);
                result.Add(clip);
            }
        }
        else
        {
            bool oneTake = takes.Length == 1;
            foreach (ClipSpec spec in file)
            {
                ModelImporterClipAnimation take = null;
                foreach (ModelImporterClipAnimation t in takes)
                    if (Plain(t.takeName) == spec.name || Plain(t.name) == spec.name) { take = t; break; }
                ModelImporterClipAnimation clip;
                if (take != null) clip = Copy(take);
                else if (oneTake)
                {
                    // One baked take: cut it by the file's frame ranges.
                    clip = Copy(takes[0]);
                    clip.firstFrame = spec.firstFrame;
                    clip.lastFrame = spec.lastFrame;
                }
                else
                {
                    notes.Add("no take for the clip " + spec.name);
                    continue;
                }
                clip.name = spec.name;
                Settle(clip, spec.loop || Array.IndexOf(Loops, spec.name) >= 0);
                result.Add(clip);
            }
        }
        report = string.Join("; ", notes);
        return result.ToArray();
    }

    private static ModelImporterClipAnimation Copy(ModelImporterClipAnimation take)
    {
        return new ModelImporterClipAnimation
        {
            name = take.name, takeName = take.takeName, firstFrame = take.firstFrame, lastFrame = take.lastFrame,
        };
    }

    /// <summary>Loop flag and root motion: every clip plays in place, its root pose baked in as authored.</summary>
    private static void Settle(ModelImporterClipAnimation clip, bool loop)
    {
        clip.loopTime = loop;
        clip.loopPose = false;           // the file's loops already end where they start
        clip.wrapMode = loop ? WrapMode.Loop : WrapMode.ClampForever;
        clip.lockRootRotation = true;
        clip.lockRootHeightY = true;
        clip.lockRootPositionXZ = true;
        clip.keepOriginalOrientation = true;
        clip.keepOriginalPositionY = true;
        clip.keepOriginalPositionXZ = true;
        clip.heightFromFeet = false;
    }

    /// <summary>Takes the armour plates' constant curves out of every clip, so the Animator leaves the plates alone.</summary>
    private void OnPostprocessAnimation(GameObject root, AnimationClip clip)
    {
        if (!IsDragon(assetPath)) return;
        foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
            if (IsPlatePath(binding.path)) AnimationUtility.SetEditorCurve(clip, binding, null);
    }

    /// <summary>True for a transform path that ends in an armour plate (ArmourPlate_01 ..).</summary>
    public static bool IsPlatePath(string path)
    {
        int slash = path.LastIndexOf('/');
        string last = slash >= 0 ? path.Substring(slash + 1) : path;
        return last.StartsWith(QuestNames.ArmourPlatePrefix, StringComparison.Ordinal);
    }

    private void OnPostprocessModel(GameObject root)
    {
        if (!IsDragon(assetPath)) return;
        if (root.transform.Find(RootNode) == null)
            Debug.LogWarning("[QuestDragonImport] " + assetPath + " has no transform " + RootNode + " (the rig's root node)");
    }

    // ------------------------------------------------------------------ the textures

    private void OnPreprocessTexture()
    {
        if (!IsDragon(assetPath) || !(assetImporter is TextureImporter importer)) return;
        ApplyTexture(importer, Path.GetFileNameWithoutExtension(assetPath));
    }

    /// <summary>A dragon texture's settings by its name (DESIGN.md 7.2).</summary>
    public static void ApplyTexture(TextureImporter importer, string name)
    {
        bool normal = name.EndsWith("_Normal", StringComparison.Ordinal);
        bool mask = name.EndsWith("_Mask", StringComparison.Ordinal);
        importer.textureType = normal ? TextureImporterType.NormalMap : TextureImporterType.Default;
        importer.sRGBTexture = !normal && !mask;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = name == "Dragon_Wing_BaseColor";      // its alpha is the cut-out
        importer.mipmapEnabled = true;
        importer.maxTextureSize = 2048;
        importer.wrapMode = TextureWrapMode.Clamp;
        importer.anisoLevel = 4;
    }

    // ------------------------------------------------------------------ check and persist

    /// <summary>
    /// Re-imports the dragon's files whose settings are not yet this postprocessor's (an import from before it
    /// existed), so the .meta files show them and the scene build uses them. Returns what it did, for the log.
    /// </summary>
    public static string Ensure()
    {
        if (!File.Exists(FbxPath)) return "no " + FbxPath;
        var done = new List<string>();
        foreach (string guid in AssetDatabase.FindAssets("t:Texture2D", new[] { Folder.TrimEnd('/') }))
        {
            string path = AssetDatabase.GUIDToAssetPath(guid);
            if (!(AssetImporter.GetAtPath(path) is TextureImporter ti)) continue;
            string name = Path.GetFileNameWithoutExtension(path);
            bool normal = name.EndsWith("_Normal", StringComparison.Ordinal), mask = name.EndsWith("_Mask", StringComparison.Ordinal);
            bool right = ti.textureType == (normal ? TextureImporterType.NormalMap : TextureImporterType.Default) && ti.sRGBTexture == (!normal && !mask)
                         && ti.maxTextureSize == 2048 && ti.mipmapEnabled;
            if (right) continue;
            ApplyTexture(ti, name);
            ti.SaveAndReimport();
            done.Add(name);
        }
        var mi = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
        if (mi != null)
        {
            bool right = mi.animationType == ModelImporterAnimationType.Generic && !mi.optimizeGameObjects
                         && mi.materialImportMode == ModelImporterMaterialImportMode.None && mi.motionNodeName == RootNode
                         && Mathf.Approximately(mi.animationRotationError, CompressionError)
                         && mi.animationCompression == ModelImporterAnimationCompression.KeyframeReduction
                         && mi.clipAnimations.Length > 0 && ClipsMatch(mi);
            if (!right)
            {
                ApplyModel(mi);
                ModelImporterClipAnimation[] clips = Clips(mi.defaultClipAnimations, ReadClips(), out string report);
                if (clips.Length > 0) mi.clipAnimations = clips;
                if (report.Length > 0) Debug.LogWarning("[QuestDragonImport] " + report);
                mi.SaveAndReimport();
                done.Add("Dragon.fbx");
            }
        }
        return done.Count == 0 ? "settings in place" : "re-imported " + string.Join(", ", done);
    }

    // The clip list as the file asks for it (names and loop flags).
    private static bool ClipsMatch(ModelImporter mi)
    {
        List<ClipSpec> file = ReadClips();
        if (file.Count == 0) return true;
        ModelImporterClipAnimation[] clips = mi.clipAnimations;
        if (clips.Length != file.Count) return false;
        for (int i = 0; i < clips.Length; i++)
        {
            bool loop = file[i].loop || Array.IndexOf(Loops, file[i].name) >= 0;
            if (clips[i].name != file[i].name || clips[i].loopTime != loop || !clips[i].lockRootRotation) return false;
        }
        return true;
    }
}
