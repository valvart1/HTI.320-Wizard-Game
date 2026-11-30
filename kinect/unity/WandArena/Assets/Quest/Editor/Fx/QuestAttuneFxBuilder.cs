using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using WandArena;
using WandQuest;

/// <summary>
/// Puts the wand attunement's visuals into the quest scene: one object, FX/QuestFx/Attune, with QuestAttuneFx (the
/// title menu's option and the attunement's overlay; it makes its own canvas and pictures when the game starts, so
/// the scene only holds its fonts and what it dims: the title, the first-person wand) and under it AttuneDemo with
/// QuestAttuneDemoFx (-quest-attune-fake: the look without a bridge).
///   Build(q)   from the scene builder's FX part (QuestSceneBuilder.Fx.cs, after QuestTitleBuilder.Build)
/// Until that call is there, the scene gets it by itself: when the quest scene is saved and has a title but no
/// QuestAttuneFx yet, it is built then (Build is safe to call twice: the second call finds it and does nothing).
/// </summary>
public static class QuestAttuneFxBuilder
{
    public const string ObjectName = "Attune";

    public static void Build(QuestBuildContext q)
    {
        if (q == null || q.fxRoot == null) return;
        Build(q.fxRoot, q.fxRoot.GetComponentInChildren<QuestTitleFx>(true), q.fxRoot.GetComponentInChildren<QuestTitleFxDemo>(true));
    }

    [InitializeOnLoadMethod]
    private static void BuildWhenTheSceneIsSaved()
    {
        EditorSceneManager.sceneSaving -= OnSceneSaving;
        EditorSceneManager.sceneSaving += OnSceneSaving;
    }

    private static void OnSceneSaving(Scene scene, string path)
    {
        if (path == null || path.Replace('\\', '/') != QuestSceneBuilder.ScenePath) return;
        QuestTitleFx title = null;
        QuestTitleFxDemo titleDemo = null;
        foreach (GameObject root in scene.GetRootGameObjects())
        {
            if (root.GetComponentInChildren<QuestAttuneFx>(true) != null) return;       // built already
            if (title == null) title = root.GetComponentInChildren<QuestTitleFx>(true);
            if (titleDemo == null) titleDemo = root.GetComponentInChildren<QuestTitleFxDemo>(true);
        }
        if (title == null) return;      // a scene without the title: nothing to attune from
        try
        {
            Build(title.transform.parent, title, titleDemo);
        }
        catch (System.Exception ex)
        {
            Debug.LogError("[QuestAttuneFxBuilder] could not add the attunement's visuals to the scene: " + ex);
        }
    }

    private static void Build(Transform fxRoot, QuestTitleFx title, QuestTitleFxDemo titleDemo)
    {
        if (fxRoot == null || fxRoot.GetComponentInChildren<QuestAttuneFx>(true) != null) return;
        GameObject go = ArenaSceneBuilder.Child(ObjectName, fxRoot);
        var fx = go.AddComponent<QuestAttuneFx>();
        // (a missing font is not worth a failed scene build: QuestAttuneFx then uses the built-in one)
        fx.smallCaps = AssetDatabase.LoadAssetAtPath<Font>(QuestTitleBuilder.TitleFontPath);
        fx.italic = AssetDatabase.LoadAssetAtPath<Font>(QuestTitleBuilder.ItalicFontPath);
        fx.sans = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
        fx.titleFx = title;
        if (title != null)
        {
            fx.wandTip = title.wandTip;
            fx.wandRibbon = title.wandRibbon;
        }

        GameObject demoObject = ArenaSceneBuilder.Child("AttuneDemo", go.transform);
        var demo = demoObject.AddComponent<QuestAttuneDemoFx>();
        demo.titleFx = title;
        if (titleDemo != null)
        {
            // the title's own reel has the same needs: the level, the camera rig, what to switch off
            demo.level = titleDemo.level;
            demo.cameraRig = titleDemo.cameraRig;
            demo.viewCamera = titleDemo.viewCamera;
            demo.gameplay = titleDemo.gameplay;
            demo.hud = titleDemo.hud;
        }
        demo.music = ArenaSceneBuilder.Source("Music", demoObject.transform, 0f);
        demo.music.loop = true;
        Debug.Log("[QuestAttuneFxBuilder] the attunement's visuals: " + ObjectName + " under " + fxRoot.name +
                  (fx.smallCaps != null && fx.italic != null ? "" : " (a font is missing: the built-in one stands in)") +
                  (title != null ? "" : " (no title in this scene)"));
    }
}
