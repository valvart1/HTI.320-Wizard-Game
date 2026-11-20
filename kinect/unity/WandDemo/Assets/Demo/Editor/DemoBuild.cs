using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>
/// Builds the Windows player. Run it from the menu (Wand Demo > Build Windows Player) or the command line:
///   Unity.exe -batchmode -quit -nographics -projectPath &lt;project&gt; -executeMethod DemoBuild.BuildWindows
///             [-demo-build-path &lt;folder/WandDemo.exe&gt;]
/// In batch mode Unity exits with code 1 if the build fails.
/// Output: when this Unity project is &lt;course project&gt;/kinect/unity/WandDemo, the player goes to
/// &lt;course project&gt;/builds/WandDemo/WandDemo.exe (on the Kinect laptop:
/// C:/Users/Magnus/Desktop/wizard_game/builds/WandDemo/WandDemo.exe), anywhere else to Build/WandDemo.exe
/// inside the Unity project folder.
/// </summary>
public static class DemoBuild
{
    private const string BuildPathArgument = "-demo-build-path";

    [MenuItem("Wand Demo/Build Windows Player")]
    private static void BuildFromMenu()
    {
        if (BuildWindowsPlayer(out string path)) EditorUtility.RevealInFinder(path);
    }

    /// <summary>Entry point for -executeMethod.</summary>
    public static void BuildWindows()
    {
        bool ok;
        try
        {
            ok = BuildWindowsPlayer(out _);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            ok = false;
        }
        if (!ok && Application.isBatchMode) EditorApplication.Exit(1);
    }

    private static bool BuildWindowsPlayer(out string path)
    {
        path = GetArgument(BuildPathArgument) ?? DefaultBuildPath();
        if (!File.Exists(DemoSetup.ScenePath))
        {
            Debug.LogError("[DemoBuild] " + DemoSetup.ScenePath + " does not exist. Run Wand Demo > Create Demo Scene " +
                           "(DemoSetup.CreateScene) first.");
            return false;
        }

        var options = new BuildPlayerOptions
        {
            scenes = new[] { DemoSetup.ScenePath },
            locationPathName = path,
            target = BuildTarget.StandaloneWindows64,
            options = BuildOptions.None,
        };
        Debug.Log("[DemoBuild] Building " + path + " ...");
        BuildReport report = BuildPipeline.BuildPlayer(options);
        BuildSummary summary = report.summary;
        if (summary.result != BuildResult.Succeeded)
        {
            Debug.LogError("[DemoBuild] Build " + summary.result + " with " + summary.totalErrors + " error(s). " +
                           "See the messages above.");
            return false;
        }

        Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "[DemoBuild] Build succeeded: {0} ({1:0.0} MB, {2:0} s, {3} warning(s)).",
            path, summary.totalSize / (1024.0 * 1024.0), summary.totalTime.TotalSeconds, summary.totalWarnings));
        return true;
    }

    private static string DefaultBuildPath()
    {
        string project = Path.GetDirectoryName(Application.dataPath)?.Replace('\\', '/') ?? ".";
        // <course project>/kinect/unity/WandDemo -> <course project>/builds/WandDemo/WandDemo.exe
        const string placeInCourseProject = "/kinect/unity/WandDemo";
        if (project.EndsWith(placeInCourseProject, StringComparison.OrdinalIgnoreCase))
            return project.Substring(0, project.Length - placeInCourseProject.Length) + "/builds/WandDemo/WandDemo.exe";
        return project + "/Build/WandDemo.exe";
    }

    private static string GetArgument(string name)
    {
        string[] args = Environment.GetCommandLineArgs();
        for (int i = 0; i < args.Length - 1; i++)
            if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
        return null;
    }
}
