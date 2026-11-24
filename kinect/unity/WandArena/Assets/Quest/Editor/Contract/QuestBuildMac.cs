using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEditor.SceneManagement;
using UnityEngine;

/// <summary>
/// A macOS player for test runs on the Mac (QUEST-SPEC-ACTS-2-3.md section 10; Tools/mac-run.sh runs it):
///   QuestBuildMac.BuildMac      only the player
///   QuestBuildMac.SceneAndMac   quest assets + quest scene + the player
///   QuestBuildMac.CheckScenes   opens the player's scenes and fails if a component's script is missing; logs where
///                               the receiver scripts are and their GUIDs (the arena must keep WandInput and ArduinoLink)
/// It holds the same scenes as the Windows player (ArenaBuild.PlayerScenes: the quest first, the arena as the
/// practice room) and goes to &lt;Unity project&gt;/BuildMac/WandArena.app (git-ignored). The Windows player is not
/// touched: QuestBuild.Scene and ArenaBuild still build WandArena.exe as before. Only the Mac editor has the
/// macOS build module, so call these on the Mac. In batch mode Unity exits with code 1 if a step fails.
/// </summary>
public static class QuestBuildMac
{
    /// <summary>Where the player goes, relative to the Unity project folder.</summary>
    public const string AppPath = "BuildMac/WandArena.app";

    public static void BuildMac()
    {
        ArenaBuild.Steps(BuildOrThrow);
    }

    public static void SceneAndMac()
    {
        ArenaBuild.Steps(QuestSceneBuilder.Run, BuildOrThrow);
    }

    public static void CheckScenes()
    {
        ArenaBuild.Steps(CheckScenesOrThrow);
    }

    public static void CheckScenesOrThrow()
    {
        foreach (string path in ArenaBuild.PlayerScenes())
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            int missing = 0;
            var found = new List<string>();
            bool wandInput = false, arduinoLink = false;
            foreach (GameObject root in scene.GetRootGameObjects())
            {
                foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
                {
                    int count = GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject);
                    if (count > 0) Debug.LogError("[ArenaBuild] " + path + ": " + count + " missing script(s) on " + t.name);
                    missing += count;
                    foreach (MonoBehaviour behaviour in t.GetComponents<MonoBehaviour>())
                    {
                        if (behaviour == null || behaviour.GetType().Namespace != "KinectWand") continue;
                        wandInput |= behaviour is KinectWand.WandInput;
                        arduinoLink |= behaviour is KinectWand.ArduinoLink;
                        string script = AssetDatabase.GetAssetPath(MonoScript.FromMonoBehaviour(behaviour));
                        found.Add(behaviour.GetType().Name + " on " + t.name + " (" + AssetDatabase.AssetPathToGUID(script) + ")");
                    }
                }
            }
            Debug.Log("[ArenaBuild] " + path + ": " + missing + " missing script(s); " + string.Join(", ", found));
            if (missing > 0 || !wandInput || !arduinoLink)
                throw new InvalidOperationException(path + (missing > 0 ? " has " + missing + " missing script(s)" : " lacks WandInput or ArduinoLink"));
        }
    }

    public static void BuildOrThrow()
    {
        string project = Path.GetDirectoryName(Application.dataPath) ?? ".";
        string path = Path.Combine(project, AppPath).Replace('\\', '/');
        if (!File.Exists(ArenaSceneBuilder.ScenePath))
            throw new InvalidOperationException(ArenaSceneBuilder.ScenePath + " does not exist: build the arena first.");

        var options = new BuildPlayerOptions
        {
            scenes = ArenaBuild.PlayerScenes(),
            locationPathName = path,
            target = BuildTarget.StandaloneOSX,
            options = BuildOptions.None,
        };
        ArenaBuild.ApplyBuildSettings();
        Debug.Log("[ArenaBuild] Building " + path + " with " + string.Join(", ", options.scenes) + " ...");
        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;
        if (summary.result != BuildResult.Succeeded)
            throw new InvalidOperationException("The Mac player build " + summary.result + " with " + summary.totalErrors + " error(s).");
        Debug.Log(string.Format(CultureInfo.InvariantCulture,
            "[ArenaBuild] Build succeeded: {0} ({1:0.0} MB, {2:0} s, {3} warning(s)).",
            path, summary.totalSize / (1024.0 * 1024.0), summary.totalTime.TotalSeconds, summary.totalWarnings));
    }
}
