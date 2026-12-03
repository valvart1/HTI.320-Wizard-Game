using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using KinectWand;
using WandArena;

/// <summary>
/// Step 6 of the build: creates Assets/Arena/Scenes/Arena.unity from nothing. Menu "Wand Arena/6 Build Scene"
/// or -executeMethod ArenaSceneBuilder.Run. The scene is real GameObjects (open it in the editor and move
/// things around), but it is regenerated on every run, so make lasting changes here in the builder.
///
/// This file builds the room: architecture, lights, atmosphere, practicals and the cameras.
/// ArenaSceneBuilder.Systems.cs adds everything interactive: targets, wand, effects, spells, HUD.
///
/// The steps and helpers marked public are also used by the Wizard Quest's scene builder
/// (Assets/Quest/Editor/Contract/QuestSceneBuilder.cs), which builds its scene around the same camera rig,
/// wand, effect toolbox, post-processing, audio and start-up objects.
/// </summary>
public static partial class ArenaSceneBuilder
{
    public const string ScenePath = ArenaEditorUtil.Root + "/Scenes/Arena.unity";

    // Which way the downloaded statue and bust face after import (degrees around y so they face the player).
    private const float StatueYaw = 180f;
    private const float BustYaw = 180f;

    /// <summary>Things created by one part of the builder that later parts need.</summary>
    public class Context
    {
        public Transform world, lights, fx, systems;
        public Transform cameraRig, idleSway, shakePivot, shoulderAnchor;
        public Camera mainCamera, reflectionCamera;
        public Light moon;
        public MoonBeams moonBeams;
        public RoomReactions room;
        public ArenaAssets assets;
        public SpellPalette palette;
        public Renderer moonwellRunes, windowCard;
        public readonly List<Renderer> warmGlows = new List<Renderer>();
        public readonly List<MonoBehaviour> prewarm = new List<MonoBehaviour>();
        public Dictionary<string, VolumeProfile> profiles;
        public Renderer[] grimoireGlyphs;
        public Transform lectern, postParent;
        public Renderer floor;
        public readonly Dictionary<string, Volume> volumes = new Dictionary<string, Volume>();

        // Filled by ArenaSceneBuilder.Systems.cs
        public WandInput wandInput;
        public WandDebugView debugView;
        public FxLibrary fxLibrary;
        public ArenaTarget[] targets;
        public WandRig wandRig;
        public WandTip wandTip;
        public GestureRibbon ribbon;
        public AimService aim;
        public Grimoire grimoire;
        public SpellDirector director;
        public Canvas hudCanvas;
    }

    [MenuItem("Wand Arena/6 Build Scene")]
    public static void Run()
    {
        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        var c = new Context
        {
            assets = ArenaEditorUtil.Load<ArenaAssets>(ArenaMaterialGen.AssetsPath),
            palette = ArenaEditorUtil.Load<SpellPalette>(ArenaMaterialGen.PalettePath),
            world = new GameObject("World").transform,
            lights = new GameObject("Lights").transform,
            fx = new GameObject("FX").transform,
            systems = new GameObject("Systems").transform,
        };

        SceneLighting(scene);
        Cameras(c);
        Architecture(c);
        Lights(c);
        Atmosphere(c);
        Practicals(c);
        Post(c);
        Systems(c);   // ArenaSceneBuilder.Systems.cs

        ArenaEditorUtil.EnsureFolder(ArenaEditorUtil.Root + "/Scenes");
        if (!EditorSceneManager.SaveScene(scene, ScenePath)) throw new System.IO.IOException("Could not save " + ScenePath);
        ArenaBuild.ApplyBuildSettings();   // the scene list of the player: the quest first if it exists, then this scene
        AssetDatabase.SaveAssets();
        Debug.Log("[ArenaSceneBuilder] Built " + ScenePath);
    }

    // ------------------------------------------------------------------ helpers

    public static Material Mat(string name) => ArenaMaterialGen.Load(name);
    public static Mesh MeshAsset(string name) => ArenaMeshGen.Load(name);

    public static GameObject Child(string name, Transform parent, Vector3 position = default, int layer = 0)
    {
        var go = new GameObject(name) { layer = layer };
        go.transform.SetParent(parent, false);
        go.transform.localPosition = position;
        return go;
    }

    public static MeshRenderer MeshObject(string name, Transform parent, Mesh mesh, int layer, ShadowCastingMode shadows,
                                           params Material[] materials)
    {
        GameObject go = Child(name, parent, Vector3.zero, layer);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        var renderer = go.AddComponent<MeshRenderer>();
        renderer.sharedMaterials = materials;
        renderer.shadowCastingMode = shadows;
        renderer.receiveShadows = true;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Simple;
        return renderer;
    }

    /// <summary>A glow card (unit quad) at a world position, scaled to size, turned by rotation.</summary>
    public static MeshRenderer Card(string name, Transform parent, Vector3 position, Quaternion rotation, Vector2 size,
                                     Material material, int layer = ArenaLayers.FX, bool onFloor = false)
    {
        MeshRenderer renderer = MeshObject(name, parent, MeshAsset(onFloor ? "FloorQuad" : "Quad"), layer, ShadowCastingMode.Off, material);
        renderer.receiveShadows = false;
        renderer.transform.SetPositionAndRotation(position, rotation);
        renderer.transform.localScale = onFloor ? new Vector3(size.x, 1f, size.y) : new Vector3(size.x, size.y, 1f);
        return renderer;
    }

    /// <summary>Rotation that turns a card at 'position' to face the (fixed) camera.</summary>
    private static Quaternion FaceCamera(Vector3 position)
    {
        return Quaternion.LookRotation(position - new Vector3(0f, 1.62f, 0f));
    }

    public static Light PointLight(string name, Transform parent, Vector3 position, int color, float intensity, float range,
                                    float flicker = 0.18f, float jitter = 0.03f)
    {
        GameObject go = Child(name, parent, position);
        var light = go.AddComponent<Light>();
        light.type = LightType.Point;
        light.color = ArenaEditorUtil.Hex(color);
        light.intensity = intensity;
        light.range = range;
        light.shadows = LightShadows.None;
        if (flicker > 0f)
        {
            var f = go.AddComponent<FlickerLight>();
            f.baseIntensity = intensity;
            f.amount = flicker;
            f.jitter = jitter;
        }
        return light;
    }

    /// <summary>
    /// Instantiates a downloaded model under a new pivot object: scaled so it is targetHeight tall, standing
    /// on the pivot, centred on it. (FBX files come in any scale and with any pivot; never trust them.)
    /// </summary>
    public static GameObject Model(string id, Transform parent, Vector3 position, float yaw, float targetHeight,
                                    Material material, int layer, ShadowCastingMode shadows)
    {
        GameObject pivot = Child(id, parent, position, layer);
        var prefab = ArenaEditorUtil.Load<GameObject>(ArenaAssetImport.ModelFolder + "/" + id + "_1k.fbx");
        var model = (GameObject)PrefabUtility.InstantiatePrefab(prefab);
        model.transform.SetParent(pivot.transform, false);
        model.transform.localRotation = Quaternion.Euler(0f, yaw, 0f) * model.transform.localRotation;

        Renderer[] renderers = model.GetComponentsInChildren<Renderer>();
        Bounds bounds = renderers[0].bounds;
        foreach (Renderer r in renderers) bounds.Encapsulate(r.bounds);
        float scale = targetHeight / Mathf.Max(bounds.size.y, 1e-4f);
        model.transform.localScale *= scale;
        // Recompute after scaling and move the model so the bounds' bottom centre sits on the pivot.
        bounds = renderers[0].bounds;
        foreach (Renderer r in renderers) bounds.Encapsulate(r.bounds);
        model.transform.position += pivot.transform.position - new Vector3(bounds.center.x, bounds.min.y, bounds.center.z);

        foreach (Renderer r in renderers)
        {
            var materials = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < materials.Length; i++) materials[i] = material;
            r.sharedMaterials = materials;
            r.shadowCastingMode = shadows;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.gameObject.layer = layer;
        }
        return pivot;
    }

    // ------------------------------------------------------------------ lighting settings

    private static void SceneLighting(Scene scene)
    {
        // Nothing is baked: no lightmaps, no realtime GI.
        string path = ArenaProjectSetup.SettingsFolder + "/ArenaLighting.lighting";
        var settings = AssetDatabase.LoadAssetAtPath<LightingSettings>(path);
        if (settings == null)
        {
            settings = new LightingSettings { name = "ArenaLighting" };
            AssetDatabase.CreateAsset(settings, path);
        }
        settings.bakedGI = false;
        settings.realtimeGI = false;
        settings.autoGenerate = false;
        EditorUtility.SetDirty(settings);
        Lightmapping.SetLightingSettingsForScene(scene, settings);

        RenderSettings.skybox = null;
        RenderSettings.sun = null;
        RenderSettings.ambientMode = AmbientMode.Trilight;
        RenderSettings.ambientSkyColor = ArenaEditorUtil.Hex(0x111C33);
        RenderSettings.ambientEquatorColor = ArenaEditorUtil.Hex(0x0B1220);
        RenderSettings.ambientGroundColor = ArenaEditorUtil.Hex(0x0E0B09);
        // Fog is saved in the scene, so the fog shader variants survive stripping.
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = ArenaEditorUtil.Hex(0x0A1420);
        RenderSettings.fogDensity = 0.022f;
        // Reflections come from the generated cubemap (cold window lobe, warm candle lobes).
        RenderSettings.defaultReflectionMode = DefaultReflectionMode.Custom;
        RenderSettings.customReflectionTexture = ArenaEditorUtil.Load<Cubemap>(ArenaTextureGen.Folder + "/EnvCube.exr");
        RenderSettings.reflectionIntensity = 1f;
    }

    // ------------------------------------------------------------------ cameras

    public static void Cameras(Context c)
    {
        // CameraRig (fixed) > IdleSway > ShakePivot (CameraFeedback rotates it) > Main Camera > ShoulderAnchor (the wand's origin).
        c.cameraRig = Child("CameraRig", null, new Vector3(0f, 1.62f, 0f)).transform;
        c.cameraRig.localRotation = Quaternion.Euler(3f, 0f, 0f);
        c.idleSway = Child("IdleSway", c.cameraRig).transform;      // RoomReactions sways it while the room rests
        c.shakePivot = Child("ShakePivot", c.idleSway).transform;

        GameObject cameraObject = Child("Main Camera", c.shakePivot);
        cameraObject.tag = "MainCamera";
        c.mainCamera = cameraObject.AddComponent<Camera>();
        c.mainCamera.clearFlags = CameraClearFlags.SolidColor;
        c.mainCamera.backgroundColor = ArenaEditorUtil.Hex(0x05070C);
        c.mainCamera.fieldOfView = 58f;
        c.mainCamera.nearClipPlane = 0.05f;
        c.mainCamera.farClipPlane = 45f;
        c.mainCamera.allowHDR = true;
        c.mainCamera.allowMSAA = true;
        cameraObject.AddComponent<AudioListener>();
        UniversalAdditionalCameraData data = c.mainCamera.GetUniversalAdditionalCameraData();
        data.renderPostProcessing = true;
        data.dithering = true;                         // hides banding in the dark gradients
        data.antialiasing = AntialiasingMode.None;     // MSAA only
        data.renderShadows = true;

        c.shoulderAnchor = Child("ShoulderAnchor", cameraObject.transform, new Vector3(0.10f, -0.20f, 0.30f)).transform;

        // The mirrored camera for the floor reflection (PlanarReflection positions it and gives it a texture).
        GameObject mirror = Child("ReflectionCamera", null, new Vector3(0f, -1.62f, 0f));
        c.reflectionCamera = mirror.AddComponent<Camera>();
        c.reflectionCamera.enabled = false;
        c.reflectionCamera.clearFlags = CameraClearFlags.SolidColor;
        c.reflectionCamera.backgroundColor = ArenaEditorUtil.Hex(0x05070C);
        c.reflectionCamera.cullingMask = ArenaLayers.ReflectionMask;
        c.reflectionCamera.nearClipPlane = 0.1f;
        c.reflectionCamera.farClipPlane = 45f;
        c.reflectionCamera.depth = -10f;
        c.reflectionCamera.allowHDR = true;
        c.reflectionCamera.allowMSAA = false;
        UniversalAdditionalCameraData mirrorData = c.reflectionCamera.GetUniversalAdditionalCameraData();
        mirrorData.renderPostProcessing = false;
        mirrorData.renderShadows = false;
        mirrorData.requiresDepthOption = CameraOverrideOption.Off;
        mirrorData.requiresColorOption = CameraOverrideOption.Off;
        mirrorData.volumeLayerMask = 0;
        mirrorData.antialiasing = AntialiasingMode.None;
        var planar = mirror.AddComponent<PlanarReflection>();
        planar.mainCamera = c.mainCamera;
        planar.floorHeight = 0f;
    }

    // ------------------------------------------------------------------ architecture

    private static void Architecture(Context c)
    {
        Transform parent = Child("Architecture", c.world).transform;
        Material stone = Mat("M_Stone"), marble = Mat("M_Marble");

        c.floor = MeshObject("Floor", parent, MeshAsset("Floor"), ArenaLayers.Floor, ShadowCastingMode.Off, Mat("M_Floor"));
        MeshObject("Walls", parent, MeshAsset("Walls"), ArenaLayers.Architecture, ShadowCastingMode.Off, Mat("M_Slate"));
        // The moon only reaches the nave floor through the cookie, so the piers never shadow anything.
        MeshObject("Piers", parent, MeshAsset("Piers"), ArenaLayers.Architecture, ShadowCastingMode.Off, stone);
        MeshObject("Arcade", parent, MeshAsset("Arcade"), ArenaLayers.Architecture, ShadowCastingMode.Off, stone);
        // The end wall must not cast shadows: the moon shines "through" it (the cookie is the windows).
        MeshObject("EndWall", parent, MeshAsset("EndWall"), ArenaLayers.Architecture, ShadowCastingMode.Off, stone);
        c.windowCard = MeshObject("WindowGlass", parent, MeshAsset("WindowCard"), ArenaLayers.Architecture, ShadowCastingMode.Off, Mat("M_WindowGlass"));

        // The Moonwell: a marble medallion flush with the floor, a brass ring and a ring of runes.
        MeshRenderer disc = MeshObject("Moonwell", parent, MeshAsset("Moonwell"), ArenaLayers.Floor, ShadowCastingMode.Off, marble);
        disc.transform.position = ArenaLayout.Moonwell + Vector3.up * 0.004f;
        MeshRenderer ring = MeshObject("MoonwellBrassRing", parent, MeshAsset("BrassRing"), ArenaLayers.Floor, ShadowCastingMode.Off, Mat("M_Brass"));
        ring.transform.position = ArenaLayout.Moonwell + Vector3.up * 0.006f;
        c.moonwellRunes = Card("MoonwellRunes", parent, ArenaLayout.Moonwell + Vector3.up * 0.014f, Quaternion.identity,
                               new Vector2(6.5f, 6.5f), Mat("M_FxMoonwellRunes"), ArenaLayers.FloorDecal, true);

        // The statue under the rose, on three steps.
        MeshRenderer steps = MeshObject("Steps", parent, MeshAsset("Steps"), ArenaLayers.Architecture, ShadowCastingMode.Off, marble);
        steps.transform.position = ArenaLayout.Statue;
        Model("gothic_statue", parent, ArenaLayout.Statue + new Vector3(0f, 0.9f, 0.3f), StatueYaw, 4.2f, Mat("M_Statue"),
              ArenaLayers.Architecture, ShadowCastingMode.Off);
    }

    // ------------------------------------------------------------------ lights

    private static void Lights(Context c)
    {
        // The moon: the only shadow caster, with the window layout as its cookie. Its position matters for
        // the cookie (URP centres a directional cookie on the light): the middle of the window rectangle.
        GameObject moonObject = Child("Moon", c.lights, new Vector3(0f, ArenaTextureGen.WallY0 + ArenaTextureGen.WallSize * 0.5f, ArenaLayout.EndZ));
        moonObject.transform.rotation = Quaternion.Euler(ArenaLayout.MoonElevation, 180f, 0f);
        c.moon = moonObject.AddComponent<Light>();
        c.moon.type = LightType.Directional;
        c.moon.color = ArenaEditorUtil.Hex(0x9DB8FF);
        c.moon.intensity = 3.2f;
        c.moon.shadows = LightShadows.Soft;
        c.moon.shadowStrength = 0.92f;
        c.moon.cookie = ArenaMaterialGen.Generated("T_MoonCookie");
        UniversalAdditionalLightData moonData = c.moon.GetUniversalAdditionalLightData();
        // The cookie covers the 9 x 9 m wall rectangle; seen along the light that is 9 m wide and 9 * cos(30) high.
        moonData.lightCookieSize = new Vector2(ArenaTextureGen.WallSize, ArenaTextureGen.WallSize * Mathf.Cos(ArenaLayout.MoonElevation * Mathf.Deg2Rad));
        moonData.lightCookieOffset = Vector2.zero;
        RenderSettings.sun = c.moon;

        c.moonBeams = moonObject.AddComponent<MoonBeams>();
        c.moonBeams.moon = c.moon;
        c.moonBeams.assets = c.assets;
        c.moonBeams.moonIntensity = c.moon.intensity;
        c.moonBeams.moonColor = c.moon.color;
        c.moonBeams.windowRect = new Vector4(ArenaTextureGen.WallX0, ArenaTextureGen.WallY0, 1f / ArenaTextureGen.WallSize, 1f / ArenaTextureGen.WallSize);
        c.moonBeams.wallZ = ArenaLayout.EndZ;

        // A faint second moon without cookie: gives everything a cool edge from the window side.
        GameObject fillObject = Child("MoonFill", c.lights);
        fillObject.transform.rotation = moonObject.transform.rotation;
        var fill = fillObject.AddComponent<Light>();
        fill.type = LightType.Directional;
        fill.color = ArenaEditorUtil.Hex(0x6F8FD6);
        fill.intensity = 0.15f;
        fill.shadows = LightShadows.None;

        // Warm practicals (unshadowed point lights). Smaller clusters only get glow cards (see Practicals).
        foreach (Vector3 brazier in ArenaLayout.Braziers)
            PointLight("BrazierLight", c.lights, brazier + new Vector3(0f, 1.45f, 0f), 0xFF8A3C, 9f, 8f);
        for (int side = -1; side <= 1; side += 2)
            PointLight("PierCandleLight", c.lights, new Vector3(side * 4.4f, 0.95f, 7.0f), 0xFFA24D, 4f, 4.5f, 0.12f, 0.015f);
        PointLight("CandleRingLight", c.lights, ArenaLayout.CandleRing + new Vector3(0f, -0.2f, 0f), 0xFFA24D, 5f, 5.5f, 0.12f, 0.02f);
        PointLight("LecternLight", c.lights, ArenaLayout.LecternPoint(new Vector3(0f, 1.38f, -0.1f)), 0xFFA24D, 0.9f, 2.5f, 0.12f, 0.01f);
        PointLight("StatueVotiveLight", c.lights, new Vector3(0f, 1.5f, 17.5f), 0xFF9A45, 6f, 6.5f, 0.1f, 0.02f);
        // Moonlight bouncing off the pools: the moon itself only reaches the targets' backs (a cold rim),
        // this cool light from above the player's side of the Moonwell gives their fronts a pale face.
        PointLight("MoonBounce", c.lights, new Vector3(0f, 3.4f, 6.2f), 0x9DB8FF, 5f, 7.5f, 0f);
    }

    // ------------------------------------------------------------------ atmosphere

    private static void Atmosphere(Context c)
    {
        Transform parent = Child("Atmosphere", c.world).transform;

        // Light shafts: one mesh of depth slices (not mirrored in the floor: too soft to matter, saves fill).
        MeshRenderer shafts = MeshObject("LightShafts", parent, MeshAsset("LightShafts" + ArenaMeshGen.ShaftSlices), ArenaLayers.FXNoReflect, ShadowCastingMode.Off, Mat("M_LightShaft"));
        shafts.receiveShadows = false;

        // The floor's mirror overlay, a few millimetres above the floor and the Moonwell.
        MeshRenderer mirror = MeshObject("FloorReflection", parent, MeshAsset("Floor"), ArenaLayers.FloorDecal, ShadowCastingMode.Off, Mat("M_FloorReflection"));
        mirror.transform.position = new Vector3(0f, 0.008f, 0f);
        mirror.receiveShadows = false;

        // Every flame in one draw call.
        MeshRenderer flames = MeshObject("Flames", parent, MeshAsset("Flames"), ArenaLayers.FX, ShadowCastingMode.Off, Mat("M_Flame"));
        flames.receiveShadows = false;

        // Dust motes drifting through the nave; the shader shows them only inside the moonbeams.
        GameObject dust = Child("Dust", parent, new Vector3(0f, 2.5f, 8.5f), ArenaLayers.FXNoReflect);
        var ps = dust.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.loop = true;
        main.prewarm = true;
        main.duration = 10f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(12f, 20f);
        main.startSpeed = 0f;
        main.startSize = new ParticleSystem.MinMaxCurve(0.012f, 0.035f);
        main.startColor = Color.white;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = 320;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.rateOverTime = 19f;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(8f, 5f, 11f);
        ParticleSystem.NoiseModule noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.06f;
        noise.frequency = 0.25f;
        noise.scrollSpeed = 0.05f;
        ParticleSystem.VelocityOverLifetimeModule velocity = ps.velocityOverLifetime;
        velocity.enabled = true;
        velocity.space = ParticleSystemSimulationSpace.World;
        velocity.x = new ParticleSystem.MinMaxCurve(-0.02f, 0.03f);
        velocity.y = new ParticleSystem.MinMaxCurve(-0.015f, 0.01f);
        velocity.z = new ParticleSystem.MinMaxCurve(-0.02f, 0.02f);
        ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f, 0.85f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;
        var dustRenderer = dust.GetComponent<ParticleSystemRenderer>();
        dustRenderer.sharedMaterial = Mat("M_FxDust");
        dustRenderer.shadowCastingMode = ShadowCastingMode.Off;
        dustRenderer.receiveShadows = false;

        // Ground mist drifting between the Moonwell and the statue: a few big, faint, slowly turning puffs
        // that light up where the moonbeams pass (priority-B atmosphere; costs little, it is far away).
        GameObject mist = Child("Mist", parent, new Vector3(0f, 0.45f, 14f), ArenaLayers.FXNoReflect);
        var mistSystem = mist.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule mistMain = mistSystem.main;
        mistMain.loop = true;
        mistMain.prewarm = true;
        mistMain.duration = 20f;
        mistMain.startLifetime = new ParticleSystem.MinMaxCurve(18f, 26f);
        mistMain.startSpeed = 0f;
        mistMain.startSize = new ParticleSystem.MinMaxCurve(3.5f, 5.5f);
        mistMain.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        mistMain.simulationSpace = ParticleSystemSimulationSpace.World;
        mistMain.maxParticles = 12;
        ParticleSystem.EmissionModule mistEmission = mistSystem.emission;
        mistEmission.rateOverTime = 0.5f;
        ParticleSystem.ShapeModule mistShape = mistSystem.shape;
        mistShape.shapeType = ParticleSystemShapeType.Box;
        mistShape.scale = new Vector3(9f, 0.3f, 8f);
        ParticleSystem.VelocityOverLifetimeModule mistVelocity = mistSystem.velocityOverLifetime;
        mistVelocity.enabled = true;
        mistVelocity.space = ParticleSystemSimulationSpace.World;
        mistVelocity.x = new ParticleSystem.MinMaxCurve(-0.06f, 0.06f);
        mistVelocity.y = new ParticleSystem.MinMaxCurve(0f, 0f);
        mistVelocity.z = new ParticleSystem.MinMaxCurve(-0.05f, 0.02f);
        ParticleSystem.RotationOverLifetimeModule mistTurn = mistSystem.rotationOverLifetime;
        mistTurn.enabled = true;
        mistTurn.z = new ParticleSystem.MinMaxCurve(-0.03f, 0.03f);
        ParticleSystem.ColorOverLifetimeModule mistFade = mistSystem.colorOverLifetime;
        mistFade.enabled = true;
        var mistGradient = new Gradient();
        mistGradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.25f), new GradientAlphaKey(1f, 0.75f), new GradientAlphaKey(0f, 1f) });
        mistFade.color = mistGradient;
        ParticleSystem.TextureSheetAnimationModule mistSheet = mistSystem.textureSheetAnimation;
        mistSheet.enabled = true;
        mistSheet.numTilesX = 2;
        mistSheet.numTilesY = 2;
        mistSheet.animation = ParticleSystemAnimationType.WholeSheet;
        mistSheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);
        var mistRenderer = mist.GetComponent<ParticleSystemRenderer>();
        mistRenderer.sharedMaterial = Mat("M_FxMist");
        mistRenderer.shadowCastingMode = ShadowCastingMode.Off;
        mistRenderer.receiveShadows = false;

        // The quality ladder's hooks into the atmosphere (fewer shaft slices, less dust, floor without mirror).
        var quality = parent.gameObject.AddComponent<AtmosphereQuality>();
        quality.shafts = shafts.GetComponent<MeshFilter>();
        quality.shaftRenderer = shafts;
        quality.shaftsFull = MeshAsset("LightShafts" + ArenaMeshGen.ShaftSlices);
        quality.shaftsHalf = MeshAsset("LightShafts" + ArenaMeshGen.ShaftSlices / 2);
        quality.dust = ps;
        quality.floor = c.floor;

        // Soft dark blobs ground the heavy things on the floor (cheap stand-in for ambient occlusion).
        Transform blobs = Child("BlobShadows", parent).transform;
        Material blob = Mat("M_BlobShadow");
        void Blob(Vector3 at, float size) =>
            Card("Blob", blobs, new Vector3(at.x, 0.012f, at.z), Quaternion.identity, new Vector2(size, size), blob, ArenaLayers.FloorDecal, true);
        foreach (float z in ArenaLayout.PierZ)
            for (int side = -1; side <= 1; side += 2) Blob(new Vector3(side * ArenaLayout.PierX, 0f, z), 2.6f);
        Blob(ArenaLayout.TargetA, 1.3f);
        Blob(ArenaLayout.TargetB, 1.2f);
        Blob(ArenaLayout.TargetC, 1.3f);
        foreach (Vector3 brazier in ArenaLayout.Braziers) Blob(brazier, 1.5f);
        Blob(ArenaLayout.Lectern, 1.3f);
        Blob(ArenaLayout.Statue, 6.5f);
    }

    // ------------------------------------------------------------------ practicals (things that burn)

    private static void Practicals(Context c)
    {
        Transform parent = Child("Practicals", c.world).transform;
        Material iron = Mat("M_Iron"), wood = Mat("M_Wood");
        Material halo = Mat("M_FxHalo");

        // A warm glow card facing the camera. All halos share one material; a strong one stacks a small
        // bright core on top of the wide glow.
        void Halo(string name, Vector3 at, float size, bool strong)
        {
            c.warmGlows.Add(Card(name, parent, at, FaceCamera(at), new Vector2(size, size), halo));
            if (strong) c.warmGlows.Add(Card(name + "Core", parent, at, FaceCamera(at), new Vector2(size * 0.45f, size * 0.45f), halo));
        }

        foreach (Vector3 brazier in ArenaLayout.Braziers)
        {
            MeshRenderer r = MeshObject("Brazier", parent, MeshAsset("Brazier"), ArenaLayers.Props, ShadowCastingMode.Off, iron, Mat("M_Coals"));
            r.transform.position = brazier;
            Halo("BrazierHalo", brazier + new Vector3(0f, 1.3f, 0f), 2.2f, true);
        }

        MeshObject("CandleWax", parent, MeshAsset("CandleWax"), ArenaLayers.Props, ShadowCastingMode.Off, Mat("M_Wax")).receiveShadows = false;

        // Candlesticks under the candles that have one, and one halo per group of candles.
        var groupCentre = new Dictionary<int, Vector3>();
        var groupCount = new Dictionary<int, int>();
        int index = 0;
        foreach (ArenaLayout.Candle candle in ArenaLayout.Candles())
        {
            if (candle.stick > 0f)
                Model("wooden_candlestick", parent, candle.foot, index * 47f, candle.stick + 0.01f, Mat("M_Candlestick"),
                      ArenaLayers.Props, ShadowCastingMode.Off).name = "Candlestick";
            // Halo groups: clusters that are close together share one card.
            int key = candle.group * 1000 + Mathf.RoundToInt(candle.foot.x) * 10 + (candle.foot.z > 10f ? 1 : 0);
            groupCentre.TryGetValue(key, out Vector3 sum);
            groupCount.TryGetValue(key, out int count);
            groupCentre[key] = sum + candle.FlameBase;
            groupCount[key] = count + 1;
            index++;
        }
        foreach (KeyValuePair<int, Vector3> group in groupCentre)
        {
            int count = groupCount[group.Key];
            Vector3 centre = group.Value / count;
            Halo("CandleHalo", centre + Vector3.up * 0.05f, Mathf.Lerp(0.9f, 2.6f, Mathf.Clamp01(count / 16f)), count >= 8);
        }

        // Hanging candle ring.
        MeshRenderer ringRenderer = MeshObject("CandleRing", parent, MeshAsset("CandleRing"), ArenaLayers.Props, ShadowCastingMode.Off, iron);
        ringRenderer.transform.position = ArenaLayout.CandleRing;

        // Wall sconces with a warm wash on the wall behind them.
        MeshObject("Sconces", parent, MeshAsset("Sconces"), ArenaLayers.Props, ShadowCastingMode.Off, iron);
        Material wash = Mat("M_FxWash");
        for (int side = -1; side <= 1; side += 2)
            foreach (float z in ArenaLayout.SconceZ)
            {
                var at = new Vector3(side * (ArenaLayout.HalfWidth - 0.03f), ArenaLayout.SconceY + 0.5f, z);
                c.warmGlows.Add(Card("SconceWash", parent, at, Quaternion.LookRotation(Vector3.right * side), new Vector2(3.2f, 4.4f), wash));
            }
        // Niche washes on the end wall behind the votives, and a wash up the statue.
        for (int side = -1; side <= 1; side += 2)
        {
            var at = new Vector3(side * ArenaLayout.NicheX, ArenaLayout.NicheShelfY + 1.0f, ArenaLayout.EndZ - 0.04f);
            c.warmGlows.Add(Card("NicheWash", parent, at, Quaternion.LookRotation(Vector3.forward), new Vector2(3.6f, 4.6f), wash));
        }
        // Pier 3 has candles but no point light: fake the light on the shaft and the floor.
        for (int side = -1; side <= 1; side += 2)
        {
            var at = new Vector3(side * (ArenaLayout.PierX - 0.5f), 1.2f, ArenaLayout.PierZ[2] - 0.55f);
            c.warmGlows.Add(Card("PierWash", parent, at, FaceCamera(at), new Vector2(1.5f, 2.6f), wash));
            c.warmGlows.Add(Card("PierFloorGlow", parent, new Vector3(at.x, 0.016f, at.z - 0.2f), Quaternion.identity, new Vector2(3.2f, 3.2f), wash, ArenaLayers.FloorDecal, true));
        }

        // The lectern with the open grimoire, lower left of the frame.
        Transform lectern = Child("Lectern", parent, ArenaLayout.Lectern).transform;
        c.lectern = lectern;
        lectern.localRotation = Quaternion.Euler(0f, ArenaLayout.LecternYaw, 0f);
        MeshObject("LecternMesh", lectern, MeshAsset("Lectern"), ArenaLayers.Props, ShadowCastingMode.Off, wood, Mat("M_Parchment"));
        // The four gesture glyphs in glowing ink on the pages (Grimoire.cs flares the one that was cast).
        Transform page = Child("Glyphs", lectern, new Vector3(0f, 1.08f, 0.04f)).transform;
        page.localRotation = Quaternion.Euler(-30f, 0f, 0f);
        c.grimoireGlyphs = new Renderer[4];
        Vector2[] slots = { new Vector2(-0.128f, 0.085f), new Vector2(-0.128f, -0.085f), new Vector2(0.128f, 0.085f), new Vector2(0.128f, -0.085f) };
        for (int i = 0; i < 4; i++)
        {
            MeshRenderer glyph = MeshObject("Glyph" + i, page, MeshAsset("GlyphQuad" + i), ArenaLayers.Props, ShadowCastingMode.Off, Mat("M_FxInk"));
            glyph.receiveShadows = false;
            glyph.transform.localPosition = new Vector3(slots[i].x, 0.068f, slots[i].y);
            glyph.transform.localRotation = Quaternion.Euler(0f, 0f, i < 2 ? 4f : -4f);
            glyph.transform.localScale = Vector3.one * 0.13f;
            c.grimoireGlyphs[i] = glyph;
        }

        // Dressing: a crate with a vase, right foreground.
        GameObject crate = Model("wooden_crate_01", parent, new Vector3(3.5f, 0f, 4.3f), 20f, 0.55f, Mat("M_Crate"), ArenaLayers.Props, ShadowCastingMode.Off);
        Model("antique_ceramic_vase_01", crate.transform, new Vector3(-0.05f, 0.55f, 0f), 0f, 0.42f, Mat("M_Vase"), ArenaLayers.Props, ShadowCastingMode.Off);
    }

    // ------------------------------------------------------------------ post-processing

    public static void Post(Context c)
    {
        c.profiles = ArenaProjectSetup.CreatePostProfiles(ArenaMaterialGen.Generated("T_LensDirt"));
        Transform parent = Child("Post", null).transform;
        c.postParent = parent;
        foreach (KeyValuePair<string, VolumeProfile> pair in c.profiles)
        {
            bool isBase = pair.Key == "ArenaPost";
            var volume = Child(pair.Key, parent).AddComponent<Volume>();
            volume.isGlobal = true;
            volume.sharedProfile = pair.Value;
            volume.priority = isBase ? 0f : 10f;
            volume.weight = isBase ? 1f : 0f;     // PostPulse drives the per-spell volumes
            c.volumes[pair.Key] = volume;
        }
    }
}
