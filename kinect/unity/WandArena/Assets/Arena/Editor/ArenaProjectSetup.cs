using System.Collections.Generic;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WandArena;

/// <summary>
/// Step 1 of the build: project-wide settings. Menu "Wand Arena/1 Project Setup" or
///   Unity.exe -batchmode -quit -nographics -projectPath &lt;project&gt; -executeMethod ArenaProjectSetup.Run
/// It creates the layers, the player settings, the URP pipeline asset + renderer (Forward+, HDR, MSAA 4x,
/// one shadowed main light with a cookie), the single quality level, the graphics settings and the
/// post-processing volume profiles (the base grade plus one small profile per spell beat).
/// Everything is written in place, so running it again only updates values.
/// </summary>
public static class ArenaProjectSetup
{
    public const string SettingsFolder = ArenaEditorUtil.Root + "/Settings";
    public const string PostFolder = SettingsFolder + "/Post";
    public const string UrpAssetPath = SettingsFolder + "/ArenaURP.asset";
    public const string RendererPath = SettingsFolder + "/ArenaRenderer.asset";
    public const string BaseProfilePath = PostFolder + "/ArenaPost.asset";

    [MenuItem("Wand Arena/1 Project Setup")]
    public static void Run()
    {
        ArenaEditorUtil.EnsureFolder(SettingsFolder);
        ConfigureLayers();
        ConfigurePlayer();
        UniversalRenderPipelineAsset urp = CreateOrUpdatePipeline();
        ConfigureQuality();
        ConfigureGraphics(urp);
        AssetDatabase.SaveAssets();
        Debug.Log("[ArenaProjectSetup] Layers, player, URP (" + UrpAssetPath + "), quality and graphics settings are set.");
    }

    // ------------------------------------------------------------------ layers

    private static void ConfigureLayers()
    {
        var tagManager = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/TagManager.asset")[0]);
        SerializedProperty layers = tagManager.FindProperty("layers");
        for (int i = 0; i < ArenaLayers.Names.Length; i++)
            layers.GetArrayElementAtIndex(ArenaLayers.Floor + i).stringValue = ArenaLayers.Names[i];
        tagManager.ApplyModifiedPropertiesWithoutUndo();
    }

    // ------------------------------------------------------------------ player

    private static void ConfigurePlayer()
    {
        PlayerSettings.companyName = "KinectWand";
        PlayerSettings.productName = "Wand Arena";
        PlayerSettings.colorSpace = ColorSpace.Linear;              // HDR lighting and bloom need linear
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.StandaloneWindows64, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.StandaloneWindows64, new[] { GraphicsDeviceType.Direct3D11 });
        PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);
        // .NET Framework instead of .NET Standard: ArduinoLink needs System.IO.Ports for the LED/buzzer Arduino.
        PlayerSettings.SetApiCompatibilityLevel(NamedBuildTarget.Standalone, ApiCompatibilityLevel.NET_Unity_4_8);
        PlayerSettings.gcIncremental = true;
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultIsNativeResolution = false;
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.runInBackground = true;      // keep receiving UDP while another window has focus
        PlayerSettings.visibleInBackground = true;
        PlayerSettings.usePlayerLog = true;
        PlayerSettings.SplashScreen.show = false;
        // One clean line per Debug.Log in Player.log (no stack trace); warnings and errors keep theirs.
        PlayerSettings.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);

        // Active Input Handling = Both (KinectWand works with either; 2 = Both). Unity only picks this up
        // after an editor restart, which batch mode gives us anyway.
        var settings = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset")[0]);
        SerializedProperty input = settings.FindProperty("activeInputHandler");
        if (input != null && input.intValue != 2)
        {
            input.intValue = 2;
            settings.ApplyModifiedPropertiesWithoutUndo();
            Debug.Log("[ArenaProjectSetup] Active Input Handling set to Both; restart the editor once.");
        }
    }

    // ------------------------------------------------------------------ URP

    private static UniversalRenderPipelineAsset CreateOrUpdatePipeline()
    {
        var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
        if (renderer == null)
        {
            renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
            AssetDatabase.CreateAsset(renderer, RendererPath);
            // Fills the references to URP's own shaders and post-processing data.
            ResourceReloader.ReloadAllNullIn(renderer, UniversalRenderPipelineAsset.packagePath);
        }
        renderer.rendererFeatures.Clear();          // no SSAO or other features
        var r = new SerializedObject(renderer);
        ArenaEditorUtil.SetProperty(r, "m_RenderingMode", (int)RenderingMode.ForwardPlus);  // many small lights
        ArenaEditorUtil.SetProperty(r, "m_DepthPrimingMode", (int)DepthPrimingMode.Disabled);
        ArenaEditorUtil.SetProperty(r, "m_CopyDepthMode", (int)CopyDepthMode.AfterOpaques);  // soft particles read it
        ArenaEditorUtil.SetProperty(r, "m_ShadowTransparentReceive", 0);
        r.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(renderer);

        var urp = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(UrpAssetPath);
        if (urp == null)
        {
            urp = UniversalRenderPipelineAsset.Create(renderer);
            AssetDatabase.CreateAsset(urp, UrpAssetPath);
        }
        var a = new SerializedObject(urp);
        ArenaEditorUtil.SetProperty(a, "m_RequireDepthTexture", 1);
        ArenaEditorUtil.SetProperty(a, "m_RequireOpaqueTexture", 0);
        ArenaEditorUtil.SetProperty(a, "m_SupportsTerrainHoles", 0);
        ArenaEditorUtil.SetProperty(a, "m_SupportsHDR", 1);
        ArenaEditorUtil.SetProperty(a, "m_HDRColorBufferPrecision", (int)HDRColorBufferPrecision._32Bits);
        ArenaEditorUtil.SetProperty(a, "m_MSAA", 4);
        ArenaEditorUtil.SetProperty(a, "m_RenderScale", 1f);
        ArenaEditorUtil.SetProperty(a, "m_EnableLODCrossFade", 0);
        ArenaEditorUtil.SetProperty(a, "m_MainLightRenderingMode", (int)LightRenderingMode.PerPixel);
        ArenaEditorUtil.SetProperty(a, "m_MainLightShadowsSupported", 1);
        ArenaEditorUtil.SetProperty(a, "m_MainLightShadowmapResolution", 2048);
        ArenaEditorUtil.SetProperty(a, "m_AdditionalLightsRenderingMode", (int)LightRenderingMode.PerPixel);
        ArenaEditorUtil.SetProperty(a, "m_AdditionalLightsPerObjectLimit", 8);
        ArenaEditorUtil.SetProperty(a, "m_AdditionalLightShadowsSupported", 0);   // only the moon casts shadows
        ArenaEditorUtil.SetProperty(a, "m_ReflectionProbeBlending", 0);
        ArenaEditorUtil.SetProperty(a, "m_ReflectionProbeBoxProjection", 0);
        ArenaEditorUtil.SetProperty(a, "m_ShadowDistance", 18f);
        ArenaEditorUtil.SetProperty(a, "m_ShadowCascadeCount", 1);
        ArenaEditorUtil.SetProperty(a, "m_ShadowDepthBias", 1f);
        ArenaEditorUtil.SetProperty(a, "m_ShadowNormalBias", 1f);
        ArenaEditorUtil.SetProperty(a, "m_SoftShadowsSupported", 1);
        ArenaEditorUtil.SetProperty(a, "m_SoftShadowQuality", (int)SoftShadowQuality.Low);
        ArenaEditorUtil.SetProperty(a, "m_SupportsLightCookies", 1);              // the moon's window cookie
        ArenaEditorUtil.SetProperty(a, "m_UseSRPBatcher", 1);
        ArenaEditorUtil.SetProperty(a, "m_SupportsDynamicBatching", 0);
        ArenaEditorUtil.SetProperty(a, "m_MixedLightingSupported", 0);            // nothing is baked
        ArenaEditorUtil.SetProperty(a, "m_SupportsLightLayers", 0);
        ArenaEditorUtil.SetProperty(a, "m_ColorGradingMode", (int)ColorGradingMode.HighDynamicRange);
        ArenaEditorUtil.SetProperty(a, "m_ColorGradingLutSize", 32);
        ArenaEditorUtil.SetProperty(a, "m_SupportDataDrivenLensFlare", 0);
        ArenaEditorUtil.SetProperty(a, "m_SupportScreenSpaceLensFlare", 0);
        a.ApplyModifiedPropertiesWithoutUndo();
        EditorUtility.SetDirty(urp);
        return urp;
    }

    // ------------------------------------------------------------------ quality + graphics

    /// <summary>One quality level only: the look is tuned for one machine; QualityLadder trades at runtime.</summary>
    private static void ConfigureQuality()
    {
        var quality = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset")[0]);
        SerializedProperty levels = quality.FindProperty("m_QualitySettings");
        while (levels.arraySize > 1) levels.DeleteArrayElementAtIndex(0);
        SerializedProperty level = levels.GetArrayElementAtIndex(0);
        level.FindPropertyRelative("name").stringValue = "Arena";
        level.FindPropertyRelative("vSyncCount").intValue = 0;            // ArenaBootstrap caps the frame rate
        level.FindPropertyRelative("anisotropicTextures").intValue = 1;   // per texture (the floor asks for 8x)
        level.FindPropertyRelative("customRenderPipeline").objectReferenceValue = null;  // use the default below
        quality.FindProperty("m_CurrentQuality").intValue = 0;
        SerializedProperty perPlatform = quality.FindProperty("m_PerPlatformDefaultQuality");
        if (perPlatform != null && perPlatform.isArray)
            for (int i = 0; i < perPlatform.arraySize; i++)
            {
                SerializedProperty second = perPlatform.GetArrayElementAtIndex(i).FindPropertyRelative("second");
                if (second != null) second.intValue = 0;
            }
        quality.ApplyModifiedPropertiesWithoutUndo();
    }

    private static void ConfigureGraphics(UniversalRenderPipelineAsset urp)
    {
        GraphicsSettings.defaultRenderPipeline = urp;

        var graphics = new SerializedObject(AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset")[0]);
        // Keep only the shader variants the scene uses: exponential-squared fog, no lightmaps.
        ArenaEditorUtil.SetProperty(graphics, "m_FogStripping", 1);
        ArenaEditorUtil.SetProperty(graphics, "m_FogKeepLinear", 0);
        ArenaEditorUtil.SetProperty(graphics, "m_FogKeepExp", 0);
        ArenaEditorUtil.SetProperty(graphics, "m_FogKeepExp2", 1);
        ArenaEditorUtil.SetProperty(graphics, "m_LightmapStripping", 1);
        foreach (string keep in new[] { "m_LightmapKeepPlain", "m_LightmapKeepDirCombined", "m_LightmapKeepDynamicPlain",
                                        "m_LightmapKeepDynamicDirCombined", "m_LightmapKeepShadowMask", "m_LightmapKeepSubtractive" })
            ArenaEditorUtil.SetProperty(graphics, keep, 0);
        graphics.ApplyModifiedPropertiesWithoutUndo();

        // URP's own stripping: drop variants of features that are switched off and of unused post effects.
        try
        {
            var strip = GraphicsSettings.GetRenderPipelineSettings<URPShaderStrippingSetting>();
            if (strip != null)
            {
                strip.stripUnusedVariants = true;
                strip.stripUnusedPostProcessingVariants = true;
                strip.stripScreenCoordOverrideVariants = true;
            }
            var core = GraphicsSettings.GetRenderPipelineSettings<ShaderStrippingSetting>();
            if (core != null) core.stripRuntimeDebugShaders = true;
            Object global = GraphicsSettings.GetSettingsForRenderPipeline<UniversalRenderPipeline>();
            if (global != null) EditorUtility.SetDirty(global);
        }
        catch (System.Exception e)
        {
            Debug.LogWarning("[ArenaProjectSetup] Could not set URP shader stripping: " + e.Message);
        }
    }

    // ------------------------------------------------------------------ post-processing profiles

    /// <summary>
    /// Creates the volume profiles. Called by ArenaSceneBuilder (it needs the lens dirt texture).
    /// Returns the profiles by name: "ArenaPost" (the base grade) and one per spell beat.
    /// </summary>
    public static Dictionary<string, VolumeProfile> CreatePostProfiles(Texture lensDirt)
    {
        ArenaEditorUtil.EnsureFolder(PostFolder);
        var profiles = new Dictionary<string, VolumeProfile>();

        // ---- base grade: every parameter is set, so nothing depends on URP's defaults.
        VolumeProfile basic = NewProfile("ArenaPost");
        var tonemapping = Add<Tonemapping>(basic, true);
        tonemapping.mode.value = TonemappingMode.ACES;
        var bloom = Add<Bloom>(basic, true);
        bloom.threshold.value = 0.95f;
        bloom.intensity.value = 0.9f;
        bloom.scatter.value = 0.70f;
        bloom.tint.value = ArenaEditorUtil.Hex(0xDCE8FF);
        bloom.clamp.value = 30f;
        bloom.highQualityFiltering.value = false;
        bloom.downscale.value = BloomDownscaleMode.Half;
        bloom.maxIterations.value = 5;
        bloom.dirtTexture.value = lensDirt;
        bloom.dirtIntensity.value = 1.0f;
        var color = Add<ColorAdjustments>(basic, true);
        color.postExposure.value = 0.3f;
        color.contrast.value = 12f;
        color.saturation.value = 8f;
        var white = Add<WhiteBalance>(basic, true);
        white.temperature.value = -6f;
        white.tint.value = 2f;
        var split = Add<SplitToning>(basic, true);
        split.shadows.value = ArenaEditorUtil.Hex(0x2A4E73);
        split.highlights.value = ArenaEditorUtil.Hex(0xFFB36B);
        split.balance.value = -15f;
        var vignette = Add<Vignette>(basic, true);
        vignette.color.value = ArenaEditorUtil.Hex(0x05080F);
        vignette.intensity.value = 0.30f;
        vignette.smoothness.value = 0.42f;
        var grain = Add<FilmGrain>(basic, true);
        grain.type.value = FilmGrainLookup.Thin1;
        grain.intensity.value = 0.18f;
        Add<ChromaticAberration>(basic, true).intensity.value = 0f;
        Add<LensDistortion>(basic, true).intensity.value = 0f;
        profiles["ArenaPost"] = Finish(basic);

        // ---- one profile per spell beat: only the parameters it changes. PostPulse.cs drives the weights.
        VolumeProfile p = NewProfile("Charge");
        Add<Vignette>(p, false).intensity.Override(0.35f);
        var c = Add<ColorAdjustments>(p, false);
        c.contrast.Override(18f);
        c.postExposure.Override(0.2f);
        profiles["Charge"] = Finish(p);

        p = NewProfile("BoltImpact");
        Add<ChromaticAberration>(p, false).intensity.Override(0.5f);
        Add<LensDistortion>(p, false).intensity.Override(-0.15f);
        Add<Bloom>(p, false).intensity.Override(1.2f);
        profiles["BoltImpact"] = Finish(p);

        p = NewProfile("Shield");
        var v = Add<Vignette>(p, false);
        v.color.Override(ArenaEditorUtil.Hex(0x0A1F5C));
        v.intensity.Override(0.42f);
        Add<ColorAdjustments>(p, false).saturation.Override(0f);
        profiles["Shield"] = Finish(p);

        p = NewProfile("ShieldForm");
        Add<LensDistortion>(p, false).intensity.Override(-0.2f);
        profiles["ShieldForm"] = Finish(p);

        p = NewProfile("LightningDim");
        Add<ColorAdjustments>(p, false).postExposure.Override(-0.2f);
        profiles["LightningDim"] = Finish(p);

        p = NewProfile("LightningFlash");
        Add<ColorAdjustments>(p, false).postExposure.Override(0.85f);
        var b = Add<Bloom>(p, false);
        b.intensity.Override(1.5f);
        b.dirtIntensity.Override(3f);
        Add<ChromaticAberration>(p, false).intensity.Override(0.8f);
        Add<LensDistortion>(p, false).intensity.Override(-0.25f);
        profiles["LightningFlash"] = Finish(p);

        p = NewProfile("LightningAfter");
        c = Add<ColorAdjustments>(p, false);
        c.postExposure.Override(-0.05f);
        c.saturation.Override(-12f);
        profiles["LightningAfter"] = Finish(p);

        p = NewProfile("Levitate");
        var tone = Add<SplitToning>(p, false);
        tone.highlights.Override(ArenaEditorUtil.Hex(0xFF9BE0));
        tone.shadows.Override(ArenaEditorUtil.Hex(0x4A2A7A));
        Add<Bloom>(p, false).scatter.Override(0.78f);
        v = Add<Vignette>(p, false);
        v.color.Override(ArenaEditorUtil.Hex(0x2A0A33));
        v.intensity.Override(0.4f);
        profiles["Levitate"] = Finish(p);

        p = NewProfile("Fail");
        Add<ColorAdjustments>(p, false).saturation.Override(-17f);
        Add<Vignette>(p, false).intensity.Override(0.38f);
        profiles["Fail"] = Finish(p);

        AssetDatabase.SaveAssets();
        return profiles;
    }

    private static VolumeProfile NewProfile(string name)
    {
        string path = PostFolder + "/" + name + ".asset";
        var profile = AssetDatabase.LoadAssetAtPath<VolumeProfile>(path);
        if (profile == null)
        {
            profile = ScriptableObject.CreateInstance<VolumeProfile>();
            AssetDatabase.CreateAsset(profile, path);
        }
        // Start from an empty profile: remove the components of an earlier run.
        foreach (VolumeComponent old in profile.components.ToArray())
            if (old != null) Object.DestroyImmediate(old, true);
        profile.components.Clear();
        return profile;
    }

    private static T Add<T>(VolumeProfile profile, bool overrideAll) where T : VolumeComponent
    {
        T component = profile.Add<T>(overrideAll);
        component.name = typeof(T).Name;
        component.hideFlags = HideFlags.HideInInspector | HideFlags.HideInHierarchy;
        AssetDatabase.AddObjectToAsset(component, profile);   // components live inside the profile asset
        return component;
    }

    private static VolumeProfile Finish(VolumeProfile profile)
    {
        profile.isDirty = true;
        EditorUtility.SetDirty(profile);
        return profile;
    }
}
