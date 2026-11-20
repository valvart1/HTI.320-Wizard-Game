using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Step 7 of the build: the Windows player. Menu "Wand Arena/7 Build Windows Player" or
///   Unity.exe -batchmode -quit -nographics -projectPath &lt;project&gt; -executeMethod ArenaBuild.BuildWindows
/// Other entry points for the command line:
///   ArenaBuild.All       every step from project setup to the player (a fresh checkout needs only this)
///   ArenaBuild.Content   textures, imports, meshes, materials, scene, player (settings unchanged)
///   ArenaBuild.Scene     meshes, materials, scene, player (after changing a builder or a script)
/// The player holds the Wizard Quest scene first (the game starts there) when it has been built, then the
/// arena (the practice room, F2): see PlayerScenes. The quest's own entry points are in QuestBuild.
/// Output: when this Unity project is &lt;course project&gt;/kinect/unity/WandArena, the player goes to
/// &lt;course project&gt;/builds/WandArena/WandArena.exe (on the Kinect laptop:
/// C:/Users/Magnus/Desktop/wizard_game/builds/WandArena/WandArena.exe), anywhere else to Build/WandArena.exe
/// in the Unity project folder. In batch mode Unity exits with code 1 if a step fails.
/// </summary>
public static class ArenaBuild
{
    /// <summary>The Wizard Quest scene (built by QuestSceneBuilder). Only the path is known here: no code dependency.</summary>
    public const string QuestScenePath = "Assets/Quest/Scenes/Quest.unity";

    /// <summary>
    /// The player's scenes in build order. The first one is loaded at start: the quest if its scene exists,
    /// otherwise the arena. Whichever scene builder or build method runs, the player always gets this list.
    /// </summary>
    public static string[] PlayerScenes()
    {
        return File.Exists(QuestScenePath)
            ? new[] { QuestScenePath, ArenaSceneBuilder.ScenePath }
            : new[] { ArenaSceneBuilder.ScenePath };
    }

    /// <summary>Writes PlayerScenes into the editor's build settings (File > Build Profiles shows the same list).</summary>
    public static void ApplyBuildSettings()
    {
        string[] paths = PlayerScenes();
        var scenes = new EditorBuildSettingsScene[paths.Length];
        for (int i = 0; i < paths.Length; i++) scenes[i] = new EditorBuildSettingsScene(paths[i], true);
        EditorBuildSettings.scenes = scenes;
    }

    [MenuItem("Wand Arena/7 Build Windows Player")]
    private static void BuildFromMenu()
    {
        if (BuildPlayer(out string path)) EditorUtility.RevealInFinder(path);
    }

    [MenuItem("Wand Arena/Run All Steps (1-7)")]
    public static void All()
    {
        Steps(ArenaProjectSetup.Run, ArenaTextureGen.Run, ArenaAssetImport.Run, ArenaMeshGen.Run, ArenaMaterialGen.Run,
              ArenaSceneBuilder.Run, BuildOrThrow);
    }

    public static void Content()
    {
        Steps(ArenaTextureGen.Run, ArenaAssetImport.Run, ArenaMeshGen.Run, ArenaMaterialGen.Run, ArenaSceneBuilder.Run, BuildOrThrow);
    }

    public static void Scene()
    {
        Steps(ArenaMeshGen.Run, ArenaMaterialGen.Run, ArenaSceneBuilder.Run, BuildOrThrow);
    }

    public static void BuildWindows()
    {
        Steps(BuildOrThrow);
    }

    /// <summary>Runs the steps in order, logs how long each took; a failure is logged and, in batch mode, exits with code 1.</summary>
    public static void Steps(params Action[] steps)
    {
        try
        {
            foreach (Action step in steps)
            {
                var watch = System.Diagnostics.Stopwatch.StartNew();
                step();
                Debug.Log("[ArenaBuild] " + step.Method.DeclaringType.Name + "." + step.Method.Name + " took " +
                          watch.Elapsed.TotalSeconds.ToString("0.0", System.Globalization.CultureInfo.InvariantCulture) + " s");
            }
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            Debug.LogError("[ArenaBuild] FAILED: " + e.Message);
            if (Application.isBatchMode) EditorApplication.Exit(1);
        }
    }

    public static void BuildOrThrow()
    {
        if (!BuildPlayer(out _)) throw new InvalidOperationException("The player build failed.");
    }

    private static bool BuildPlayer(out string path)
    {
        path = DefaultBuildPath();
        if (!File.Exists(ArenaSceneBuilder.ScenePath))
        {
            Debug.LogError("[ArenaBuild] " + ArenaSceneBuilder.ScenePath + " does not exist. Run Wand Arena/6 Build Scene first.");
            return false;
        }

        var options = new BuildPlayerOptions
        {
            scenes = PlayerScenes(),
            locationPathName = path,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        };
        ApplyBuildSettings();
        Debug.Log("[ArenaBuild] Building " + path + " with " + string.Join(", ", options.scenes) + " ...");
        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;
        if (summary.result != BuildResult.Succeeded)
        {
            Debug.LogError("[ArenaBuild] Build " + summary.result + " with " + summary.totalErrors + " error(s).");
            return false;
        }
        Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "[ArenaBuild] Build succeeded: {0} ({1:0.0} MB, {2:0} s, {3} warning(s)).",
            path, summary.totalSize / (1024.0 * 1024.0), summary.totalTime.TotalSeconds, summary.totalWarnings));
        return true;
    }

    private static string DefaultBuildPath()
    {
        string project = Path.GetDirectoryName(Application.dataPath)?.Replace('\\', '/') ?? ".";
        // <course project>/kinect/unity/WandArena -> <course project>/builds/WandArena/WandArena.exe
        const string placeInCourseProject = "/kinect/unity/WandArena";
        if (project.EndsWith(placeInCourseProject, StringComparison.OrdinalIgnoreCase))
            return project.Substring(0, project.Length - placeInCourseProject.Length) + "/builds/WandArena/WandArena.exe";
        return project + "/Build/WandArena.exe";
    }
}
