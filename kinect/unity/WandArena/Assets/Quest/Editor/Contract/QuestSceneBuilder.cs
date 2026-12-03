using System;
using System.Collections.Generic;
using KinectWand;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using WandArena;
using WandQuest;
using Object = UnityEngine.Object;

/// <summary>What the parts of the quest's scene builder hand to each other.</summary>
public class QuestBuildContext
{
    /// <summary>
    /// The objects the arena's shared build steps made: cameraRig, shakePivot, mainCamera, shoulderAnchor, world,
    /// lights, fx, systems, assets, palette, wandInput, wandRig, wandTip, ribbon, fxLibrary, prewarm (add your
    /// IPrewarm components here), hudCanvas (the gameplay part sets it).
    /// </summary>
    public ArenaSceneBuilder.Context arena;

    public QuestSpellTable spells;      // Assets/Quest/Settings/QuestSpells.asset
    public QuestEvents events;          // on the "Quest" object
    public QuestLevel level;            // on the "Quest" object; the level part fills it

    public Transform levelRoot;         // "Level" under World: rooms, props, lights, stations
    public Transform gameplayRoot;      // "Gameplay" under Systems: director, aim, plank, camera mover, autopilot
    public Transform fxRoot;            // "QuestFx" under FX: the quest's effects and sounds
}

/// <summary>
/// Creates Assets/Quest/Scenes/Quest.unity from nothing. Menu "Wizard Quest/Build Scene" or
/// -executeMethod QuestSceneBuilder.Run. Like the arena, the scene is regenerated on every run: make lasting
/// changes in the builders, not in the saved scene.
///
/// This file is the frame. It builds what the quest shares with the arena (camera rig, wand, effect toolbox,
/// post-processing, audio, start-up) by calling ArenaSceneBuilder's steps, and then calls the three parts,
/// each in its own file of this partial class:
///   Editor/Level/QuestSceneBuilder.Level.cs        LevelAssets, LevelScene      the temple
///   Editor/Gameplay/QuestSceneBuilder.Gameplay.cs  GameplayAssets, GameplayScene  the rules, camera moves, HUD
///   Editor/Fx/QuestSceneBuilder.Fx.cs              FxAssets, FxScene            effects and sounds
/// A part that is missing is simply skipped (these are C# partial methods), so each part can be compiled and
/// run alone. Without a level part the grey-box level of QuestGreybox stands in.
/// </summary>
public static partial class QuestSceneBuilder
{
    public const string ScenePath = ArenaBuild.QuestScenePath;

    // ---- the three parts. "Assets" runs before the scene exists (make meshes, materials, textures and save
    //      them as assets); "Scene" adds objects to the open scene.
    static partial void LevelAssets();
    static partial void LevelScene(QuestBuildContext q);
    static partial void GameplayAssets();
    static partial void GameplayScene(QuestBuildContext q);
    static partial void FxAssets();
    static partial void FxScene(QuestBuildContext q);
    // ---- FX's checks of the dragon (QuestDragonCheck, Editor/Fx): after FxScene on the scene's dragons, and for
    //      the self test on the grey-box dragon and Dragon.fbx. Without an FX part they are skipped.
    static partial void FxSceneCheck(QuestBuildContext q, List<string> problems);
    static partial void FxDragonCheck(List<string> problems, List<string> notes);

    /// <summary>
    /// The dragon checks of QUEST-SPEC-ACTS-2-3.md 6.5 (clips, sockets, plates, budgets, facing, size, the 7 m rule,
    /// the corridor, the portcullis) on the grey-box dragon and, if it exists, Dragon.fbx; empty without an FX part.
    /// The self test calls this. 'notes' gets what passed and what was not checked.
    /// </summary>
    public static List<string> DragonProblems(List<string> notes)
    {
        var problems = new List<string>();
        FxDragonCheck(problems, notes ?? new List<string>());
        return problems;
    }

    [MenuItem("Wizard Quest/Build Scene")]
    public static void Run()
    {
        // ---- assets first: they must be saved before a scene object can refer to them
        QuestSpellTable spells = SpellTable();
        LevelAssets();
        GameplayAssets();
        FxAssets();
        AssetDatabase.SaveAssets();

        // ---- an empty scene with the arena's shared rig
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var c = new ArenaSceneBuilder.Context
        {
            assets = ArenaEditorUtil.Load<ArenaAssets>(ArenaMaterialGen.AssetsPath),
            palette = ArenaEditorUtil.Load<SpellPalette>(ArenaMaterialGen.PalettePath),
            world = new GameObject("World").transform,
            lights = new GameObject("Lights").transform,
            fx = new GameObject("FX").transform,
            systems = new GameObject("Systems").transform,
            targets = new ArenaTarget[0],
        };
        SceneLighting(scene);

        ArenaSceneBuilder.Cameras(c);               // CameraRig > IdleSway > ShakePivot > Main Camera > ShoulderAnchor
        Object.DestroyImmediate(c.reflectionCamera.gameObject);   // no mirror floor here: one camera less to render
        c.reflectionCamera = null;
        Dictionary<string, byte[]> post = ArenaPostBefore();
        ArenaSceneBuilder.Post(c);                  // the base grade and the spell beats (PostPulse)
        KeepArenaPost(post);                        // only new IDs: the arena's files stay as they were (.ArenaPost.cs)
        ArenaSceneBuilder.InputAndDiagnostics(c);   // KinectWand (WandInput) and Systems/ArduinoLink
        // The game decides what the Arduino shows: only a successful spell on the right target sends a command.
        c.systems.GetComponentInChildren<ArduinoLink>().followWandInput = false;
        ArenaSceneBuilder.Feedback(c);              // CameraFeedback, HitStop, PostPulse
        ArenaSceneBuilder.Effects(c);               // FxLibrary, CardPool, LightPool, ScorchPool
        ArenaSceneBuilder.Wand(c);                  // WandRig, WandTip, GestureRibbon
        // The arena's aim picks one of its three dummies; the quest aims with its own script.
        Object.DestroyImmediate(c.aim.gameObject);
        Object.DestroyImmediate(c.fx.Find("AimGlint").gameObject);
        c.aim = null;

        // ---- the quest's own roots
        var root = new GameObject(QuestNames.QuestRoot);
        var q = new QuestBuildContext
        {
            arena = c,
            spells = spells,
            events = root.AddComponent<QuestEvents>(),
            level = root.AddComponent<QuestLevel>(),
            levelRoot = ArenaSceneBuilder.Child(QuestNames.LevelRoot, c.world).transform,
            gameplayRoot = ArenaSceneBuilder.Child(QuestNames.GameplayRoot, c.systems).transform,
            fxRoot = ArenaSceneBuilder.Child(QuestNames.FxRoot, c.fx).transform,
        };
        q.events.spells = spells;

        // ---- the three parts
        LevelScene(q);
        if (q.level.stations.Length == 0)
        {
            Debug.LogWarning("[QuestSceneBuilder] No level part in this project: building the grey-box level instead.");
            QuestGreybox.Build(q);
        }
        // An asset import in a part's asset step lets Unity unload the table (it then reads as null): load it again.
        if (q.spells == null) q.spells = SpellTable();
        if (q.events.spells == null) q.events.spells = q.spells;
        // The dragon storyline's rooms, stations, paths, targets, anchors and the grey-box dragon, where the level
        // part does not provide them yet (QuestGreybox.Fill): they are checked with the rest.
        QuestGreybox.Fill(q);
        List<string> problems = q.level.Problems(q.spells);
        if (problems.Count > 0)
            throw new InvalidOperationException("[QuestSceneBuilder] The level does not meet the contract (QuestLevel):\n  " + string.Join("\n  ", problems));
        // The player starts at the first station, in the dark.
        c.cameraRig.SetPositionAndRotation(q.level.stations[0].position, q.level.stations[0].rotation);
        q.level.ApplyLighting(0f, 0f);

        GameplayScene(q);
        FxScene(q);
        var fxProblems = new List<string>();
        FxSceneCheck(q, fxProblems);
        if (fxProblems.Count > 0)
            throw new InvalidOperationException("[QuestSceneBuilder] The dragon does not meet the contract (QuestDragonCheck):\n  " + string.Join("\n  ", fxProblems));

        // ---- the shared tail: sound, diagnostics, hotkeys (F1, H, [ ], hold Esc), the start fade
        ArenaSceneBuilder.Audio(c);
        ArenaSceneBuilder.Bootstrap(c);
        var bootstrap = c.systems.GetComponentInChildren<ArenaBootstrap>();
        bootstrap.room = null;                      // the arena lights its candles at the start; the quest's lantern waits for Ignite
        bootstrap.ambientSky = q.level.ambientDark.sky;
        bootstrap.ambientEquator = q.level.ambientDark.equator;
        bootstrap.ambientGround = q.level.ambientDark.ground;

        ArenaEditorUtil.EnsureFolder(QuestPaths.Scenes);
        if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new System.IO.IOException("Could not save " + ScenePath);
        ArenaBuild.ApplyBuildSettings();            // the quest first, then the arena
        AssetDatabase.SaveAssets();
        Debug.Log("[QuestSceneBuilder] Built " + ScenePath + " (" + CountObjects(scene) + " objects)");
    }

    /// <summary>
    /// The quest's table. Created once; the spells (code-owned since 23 Nov, decision 48: one gesture, one spell), the
    /// stage rows, the enemy rows, the lengths and the table-level values are written from the code defaults
    /// (QuestStageRows.cs) on every build: tuning is an edit there and a rebuild.
    /// </summary>
    public static QuestSpellTable SpellTable()
    {
        var table = AssetDatabase.LoadAssetAtPath<QuestSpellTable>(QuestPaths.SpellTable);
        if (table == null)
        {
            ArenaEditorUtil.EnsureFolder(QuestPaths.Settings);
            table = ScriptableObject.CreateInstance<QuestSpellTable>();
            AssetDatabase.CreateAsset(table, QuestPaths.SpellTable);
        }
        QuestStageRows.ApplyTo(table);
        EditorUtility.SetDirty(table);
        AssetDatabase.SaveAssetIfDirty(table);
        return table;
    }

    /// <summary>Nothing is baked. Fog is saved in the scene (exponential squared: the only fog variant the build keeps).</summary>
    private static void SceneLighting(Scene scene)
    {
        var settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(QuestPaths.Lighting);
        if (settings == null)
        {
            ArenaEditorUtil.EnsureFolder(QuestPaths.Settings);
            settings = new LightingSettings { name = "QuestLighting" };
            AssetDatabase.CreateAsset(settings, QuestPaths.Lighting);
        }
        settings.bakedGI = false;
        settings.realtimeGI = false;
        EditorUtility.SetDirty(settings);
        Lightmapping.SetLightingSettingsForScene(scene, settings);

        RenderSettings.skybox = null;
        RenderSettings.sun = null;                  // the level part may set its moon here
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        // Reflections: the arena's generated cubemap (a cold lobe and warm lobes); good enough for stone and wood.
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.customReflectionTexture = ArenaEditorUtil.Load<Cubemap>(ArenaTextureGen.Folder + "/EnvCube.exr");
        RenderSettings.reflectionIntensity = 0.6f;
    }

    private static int CountObjects(Scene scene)
    {
        int count = 0;
        foreach (GameObject root in scene.GetRootGameObjects()) count += root.GetComponentsInChildren<Transform>(true).Length;
        return count;
    }
}
