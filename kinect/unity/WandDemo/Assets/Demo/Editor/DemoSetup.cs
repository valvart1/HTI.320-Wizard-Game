using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using WandDemo;

/// <summary>
/// Creates the demo scene and sets up the project. Run it from the menu (Wand Demo > Create Demo Scene)
/// or from the command line:
///   Unity.exe -batchmode -quit -nographics -projectPath &lt;project&gt; -executeMethod DemoSetup.CreateScene
///
/// It (re)creates Assets/Demo/WandDemo.unity with just a camera and the DemoBootstrap object (which builds
/// everything else at runtime), the four template materials the bootstrap references, the build scene list,
/// the player settings and the graphics settings the effects need in a build.
/// </summary>
public static class DemoSetup
{
    public const string ScenePath = "Assets/Demo/WandDemo.unity";
    private const string MaterialFolder = "Assets/Demo/Materials";

    [MenuItem("Wand Demo/Create Demo Scene")]
    private static void CreateSceneFromMenu()
    {
        if (!EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo()) return;
        CreateScene();
        EditorSceneManager.OpenScene(ScenePath);
    }

    public static void CreateScene()
    {
        ConfigurePlayerSettings();
        ConfigureGraphicsSettings();

        // Template materials. Referenced from the scene, so their shaders (and the shader variants they use)
        // are included in the build.
        Material lit = SaveMaterial("DemoLit", "Standard", m =>
        {
            m.SetFloat("_Glossiness", 0.2f);
            m.DisableKeyword("_EMISSION");
        });
        Material glow = SaveMaterial("DemoGlow", "Standard", m =>
        {
            m.SetFloat("_Glossiness", 0.5f);
            m.SetColor("_EmissionColor", new Color(0.1f, 0.1f, 0.1f));
            m.EnableKeyword("_EMISSION");
            m.globalIlluminationFlags = MaterialGlobalIlluminationFlags.None;
        });
        Material additive = SaveMaterial("DemoAdditive", "Legacy Shaders/Particles/Additive", m =>
        {
            m.SetColor("_TintColor", new Color(0.5f, 0.5f, 0.5f, 0.5f));
        });
        Material alpha = SaveMaterial("DemoAlpha", "Sprites/Default", m => { });

        Scene scene = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);

        var cameraObject = new GameObject("Main Camera") { tag = "MainCamera" };
        cameraObject.transform.SetPositionAndRotation(new Vector3(0f, 1.6f, 0f), Quaternion.Euler(4f, 0f, 0f));
        var cam = cameraObject.AddComponent<Camera>();
        cam.clearFlags = CameraClearFlags.SolidColor;
        cam.backgroundColor = DemoBootstrap.BackgroundColor;
        cam.fieldOfView = 60f;
        cam.nearClipPlane = 0.05f;
        cam.farClipPlane = 80f;
        cameraObject.AddComponent<AudioListener>();

        var bootstrapObject = new GameObject("Demo Bootstrap");
        var bootstrap = bootstrapObject.AddComponent<DemoBootstrap>();
        bootstrap.litMaterial = lit;
        bootstrap.glowMaterial = glow;
        bootstrap.additiveMaterial = additive;
        bootstrap.alphaMaterial = alpha;

        // The scene's lighting settings match what DemoBootstrap sets at runtime (no skybox, flat ambient, fog),
        // so the editor view and the build agree.
        RenderSettings.skybox = null;
        RenderSettings.ambientMode = AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.17f, 0.18f, 0.27f);
        RenderSettings.fog = true;
        RenderSettings.fogMode = FogMode.ExponentialSquared;
        RenderSettings.fogColor = DemoBootstrap.BackgroundColor;
        RenderSettings.fogDensity = 0.055f;

        if (!EditorSceneManager.SaveScene(scene, ScenePath))
            throw new IOException("Could not save " + ScenePath);
        EditorBuildSettings.scenes = new[] { new EditorBuildSettingsScene(ScenePath, true) };
        AssetDatabase.SaveAssets();
        Debug.Log("[DemoSetup] Created " + ScenePath + ", set it as the only build scene, and configured the player " +
                  "and graphics settings.");
    }

    private static void ConfigurePlayerSettings()
    {
        PlayerSettings.companyName = "KinectWand";
        PlayerSettings.productName = "Kinect Wand Demo";
        PlayerSettings.fullScreenMode = FullScreenMode.Windowed;
        PlayerSettings.defaultIsNativeResolution = false;
        PlayerSettings.defaultScreenWidth = 1280;
        PlayerSettings.defaultScreenHeight = 720;
        PlayerSettings.resizableWindow = true;
        PlayerSettings.runInBackground = true;   // keep receiving UDP while another window has focus
        PlayerSettings.visibleInBackground = true;
        PlayerSettings.usePlayerLog = true;
        PlayerSettings.SplashScreen.show = false;
        // One clean line per Debug.Log in Player.log (no stack trace); warnings and errors keep theirs.
        PlayerSettings.SetStackTraceLogType(LogType.Log, StackTraceLogType.None);
    }

    private static void ConfigureGraphicsSettings()
    {
        Object graphicsSettings = AssetDatabase.LoadAssetAtPath<Object>("ProjectSettings/GraphicsSettings.asset");
        if (graphicsSettings == null)
        {
            Debug.LogWarning("[DemoSetup] ProjectSettings/GraphicsSettings.asset not found; graphics settings unchanged.");
            return;
        }
        var so = new SerializedObject(graphicsSettings);

        // Always include the shaders the scripts look up by name (fallbacks, WandDebugView's lines).
        SerializedProperty included = so.FindProperty("m_AlwaysIncludedShaders");
        foreach (string shaderName in new[] { "Legacy Shaders/Particles/Additive", "Sprites/Default" })
        {
            Shader shader = Shader.Find(shaderName);
            if (shader == null)
            {
                Debug.LogWarning("[DemoSetup] Shader not found: " + shaderName);
                continue;
            }
            bool present = false;
            for (int i = 0; i < included.arraySize; i++)
                if (included.GetArrayElementAtIndex(i).objectReferenceValue == shader) present = true;
            if (present) continue;
            included.InsertArrayElementAtIndex(included.arraySize);
            included.GetArrayElementAtIndex(included.arraySize - 1).objectReferenceValue = shader;
        }

        // Keep the fog shader variants: the fog is switched on from code, which automatic stripping cannot see.
        SetBool(so, "m_FogStripping", true);
        SetBool(so, "m_FogKeepLinear", true);
        SetBool(so, "m_FogKeepExp", true);
        SetBool(so, "m_FogKeepExp2", true);
        so.ApplyModifiedPropertiesWithoutUndo();
    }

    // m_FogStripping is an enum (0 = automatic, 1 = custom); the keep flags are bools. Both are ints underneath.
    private static void SetBool(SerializedObject so, string property, bool value)
    {
        SerializedProperty p = so.FindProperty(property);
        if (p == null)
        {
            Debug.LogWarning("[DemoSetup] GraphicsSettings has no property " + property);
            return;
        }
        if (p.propertyType == SerializedPropertyType.Boolean) p.boolValue = value;
        else p.intValue = value ? 1 : 0;
    }

    private static Material SaveMaterial(string name, string shaderName, System.Action<Material> configure)
    {
        if (!AssetDatabase.IsValidFolder(MaterialFolder)) AssetDatabase.CreateFolder("Assets/Demo", "Materials");
        string path = MaterialFolder + "/" + name + ".mat";
        Shader shader = Shader.Find(shaderName);
        if (shader == null) throw new System.InvalidOperationException("Shader not found: " + shaderName);

        // Update an existing material instead of replacing it, so references to it stay valid.
        Material material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material == null)
        {
            material = new Material(shader) { name = name };
            AssetDatabase.CreateAsset(material, path);
        }
        material.shader = shader;
        if (material.HasProperty("_Color")) material.color = Color.white;
        configure(material);
        EditorUtility.SetDirty(material);
        return material;
    }
}
