using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using UnityEngine.Rendering;
using WandArena;
using WandQuest;

/// <summary>
/// The grey-box dragon (QUEST-SPEC-ACTS-2-3.md 6.7, 8.1): what every stage can run with until FX builds the real
/// model from Dragon.fbx under QuestLevel.dragon and smallDragon, and what -quest-dragon placeholder shows after
/// that (it stays under each wrapper beside the real one: QuestDragonModel). It has the contract of the real one,
/// so QuestDragonCheck and QuestDragon treat both alike:
///  - the rest pose's size (9.1 m long, 14 m wingspan), the origin on the ground between the feet, facing +Z;
///  - the bones Root, Chest, Head and Tail8 named as in the brief, with the four sockets Mouth, Head, Chest and
///    TailTip (each socket a child of its bone; +Z out of the mouth, the breast, the tail), and six plate cubes
///    ArmourPlate_01 .. 06 on the bone Chest;
///  - an Animator with AC_GreyboxDragon: one state per contract clip and Downed, no transitions, each playing an
///    empty clip of the contract's length (QuestStageRows.ClipNames, ClipLengths, ClipLoops);
///  - two materials (the body's, the wings'). It is a static pose: in the prone pose its back is 2.15 m high
///    over the shoulders, so the portcullis' rail (2.2 m) rests on it;
///  - a QuestDragonModel (placeholder = true) with its sockets, plates and Animator filled in.
/// The controller and the clips are generated assets in Assets/Quest/Settings/Greybox (frame-owned).
/// </summary>
public static partial class QuestGreybox
{
    public const string GreyboxFolder = QuestPaths.Settings + "/Greybox";
    public const string GreyboxControllerPath = GreyboxFolder + "/AC_GreyboxDragon.controller";
    /// <summary>The empty child the clips' constant curve animates: an empty clip has length 0, this gives it the contract's.</summary>
    public const string ClipLengthChild = "ClipLength";

    /// <summary>Builds the grey-box dragon under a wrapper (its origin at the wrapper's) and returns the model's root.</summary>
    public static GameObject DragonModel(Transform wrapper)
    {
        // Two materials, as the real one has (the body, the wings); dark: FX keeps the stand-in a silhouette (6.7).
        Material body = GreyMaterial("M_QGreyDragonBody", 0x2A2624), wing = GreyMaterial("M_QGreyDragonWing", 0x3A2C2A);
        GameObject model = ArenaSceneBuilder.Child(QuestNames.GreyboxDragon, wrapper, Vector3.zero, ArenaLayers.Props);
        var animator = model.AddComponent<Animator>();
        animator.runtimeAnimatorController = GreyboxController();
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;      // an off-screen dragon keeps its timing
        animator.applyRootMotion = false;
        ArenaSceneBuilder.Child(ClipLengthChild, model.transform);

        Transform root = ArenaSceneBuilder.Child("Root", model.transform).transform;
        // The body: a capsule along z from the tail's end (-4.5) to the neck (3.7), 0.9 m round, its back at 2.15 m.
        Mesh capsule = Resources.GetBuiltinResource<Mesh>("Capsule.fbx");
        MeshRenderer trunk = ArenaSceneBuilder.MeshObject("Body", root, capsule, ArenaLayers.Props, ShadowCastingMode.On, body);
        trunk.transform.localPosition = new Vector3(0f, 1.25f, -0.4f);
        trunk.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
        Vector3 size = capsule.bounds.size;         // the built-in capsule's own size (its long axis is y)
        trunk.transform.localScale = new Vector3(1.8f / size.x, 8.2f / size.y, 1.8f / size.z);
        Part("LegL", root, new Vector3(-0.6f, 0.4f, 0.5f), new Vector3(0.4f, 0.8f, 0.4f), body);
        Part("LegR", root, new Vector3(0.6f, 0.4f, 0.5f), new Vector3(0.4f, 0.8f, 0.4f), body);
        // The wings, spread flat at the shoulders' height: 14 m from tip to tip.
        Part("WingL", root, new Vector3(-3.95f, 1.3f, 0.4f), new Vector3(6.1f, 0.08f, 2.4f), wing);
        Part("WingR", root, new Vector3(3.95f, 1.3f, 0.4f), new Vector3(6.1f, 0.08f, 2.4f), wing);

        // The chest bone: the plates and the Chest socket ride on it (1.9 m in front of Root: under the arch after the crash).
        Transform chestBone = ArenaSceneBuilder.Child(QuestNames.SocketChest, root, new Vector3(0f, 1.25f, 1.9f)).transform;
        Transform chest = ArenaSceneBuilder.Child(QuestNames.SocketChest, chestBone, new Vector3(0f, -0.35f, 0.75f)).transform;
        chest.localRotation = Quaternion.Euler(40f, 0f, 0f);         // out of the breast: forward and down
        for (int i = 0; i < 6; i++)
        {
            float x = (i % 3 - 1) * 0.42f, y = -0.15f - (i / 3) * 0.42f;
            MeshRenderer plate = Part(QuestNames.ArmourPlatePrefix + (i + 1).ToString("00"), chestBone, new Vector3(x, y, 0.8f), new Vector3(0.38f, 0.38f, 0.08f), body);
            plate.transform.localRotation = Quaternion.Euler(40f, 0f, 0f);
        }

        // The head bone at the front, high: the Head socket on its roof, the Mouth below its tip, pointing out (+Z).
        Transform headBone = ArenaSceneBuilder.Child(QuestNames.SocketHead, root, new Vector3(0f, 1.9f, 4.05f)).transform;
        Part("Skull", headBone, Vector3.zero, new Vector3(0.8f, 0.7f, 1.1f), body);
        ArenaSceneBuilder.Child(QuestNames.SocketHead, headBone, new Vector3(0f, 0.35f, -0.05f));
        ArenaSceneBuilder.Child(QuestNames.SocketMouth, headBone, new Vector3(0f, -0.15f, 0.55f));
        ArenaSceneBuilder.Child(QuestNames.SocketEyeL, headBone, new Vector3(-0.3f, 0.12f, 0.2f));
        ArenaSceneBuilder.Child(QuestNames.SocketEyeR, headBone, new Vector3(0.3f, 0.12f, 0.2f));

        // The tail's last bone and the TailTip socket at the capsule's end, pointing away from the body.
        Transform tailBone = ArenaSceneBuilder.Child("Tail8", root, new Vector3(0f, 1.25f, -4.3f)).transform;
        Transform tip = ArenaSceneBuilder.Child(QuestNames.SocketTailTip, tailBone, new Vector3(0f, 0f, -0.2f)).transform;
        tip.localRotation = Quaternion.Euler(0f, 180f, 0f);

        var parts = model.AddComponent<QuestDragonModel>();
        parts.placeholder = true;
        parts.animator = animator;
        var missing = parts.FindParts();
        if (missing.Count > 0) throw new System.InvalidOperationException("[QuestGreybox] the grey-box dragon lacks " + string.Join(", ", missing));
        return model;
    }

    /// <summary>A plain URP Lit material of the grey boxes (Settings/Greybox), made once.</summary>
    public static Material GreyMaterial(string name, int color)
    {
        ArenaEditorUtil.EnsureFolder(GreyboxFolder);
        string path = GreyboxFolder + "/" + name + ".mat";
        var material = AssetDatabase.LoadAssetAtPath<Material>(path);
        if (material != null) return material;
        material = new Material(Shader.Find("Universal Render Pipeline/Lit")) { name = name };
        Color c = ArenaEditorUtil.Hex(color);
        material.SetColor("_BaseColor", c);
        material.SetColor("_Color", c);
        material.SetFloat("_Smoothness", 0.2f);
        AssetDatabase.CreateAsset(material, path);
        return material;
    }

    private static MeshRenderer Part(string name, Transform parent, Vector3 localCentre, Vector3 size, Material material)
    {
        MeshRenderer r = ArenaSceneBuilder.MeshObject(name, parent, Resources.GetBuiltinResource<Mesh>("Cube.fbx"), ArenaLayers.Props, ShadowCastingMode.On, material);
        r.transform.localPosition = localCentre;
        r.transform.localRotation = Quaternion.identity;
        r.transform.localScale = size;
        return r;
    }

    /// <summary>
    /// AC_GreyboxDragon: one state per contract clip and Downed, no transitions (QuestDragon cross-fades by name),
    /// Idle the default. Each plays an empty clip of the contract's length. Made once; the clips are refreshed on
    /// every build so their lengths follow QuestStageRows.
    /// </summary>
    public static AnimatorController GreyboxController()
    {
        ArenaEditorUtil.EnsureFolder(GreyboxFolder);
        var clips = new AnimationClip[QuestStageRows.ClipNames.Length];
        for (int i = 0; i < clips.Length; i++) clips[i] = GreyboxClip(QuestStageRows.ClipNames[i], QuestStageRows.ClipLengths[i], QuestStageRows.ClipLoops[i]);

        var controller = AssetDatabase.LoadAssetAtPath<AnimatorController>(GreyboxControllerPath);
        if (controller == null) controller = AnimatorController.CreateAnimatorControllerAtPath(GreyboxControllerPath);
        AnimatorStateMachine machine = controller.layers[0].stateMachine;
        for (int i = 0; i < clips.Length; i++)
        {
            string name = QuestStageRows.ClipNames[i];
            AnimatorState state = null;
            foreach (ChildAnimatorState child in machine.states)
                if (child.state.name == name) state = child.state;
            if (state == null) state = machine.AddState(name, new Vector3(260f, 60f * i, 0f));
            state.motion = clips[i];
            state.writeDefaultValues = false;
            if (name == "Idle") machine.defaultState = state;
        }
        EditorUtility.SetDirty(controller);
        AssetDatabase.SaveAssets();
        return controller;
    }

    private static AnimationClip GreyboxClip(string name, float seconds, bool loop)
    {
        string path = GreyboxFolder + "/GB_" + name + ".anim";
        var clip = AssetDatabase.LoadAssetAtPath<AnimationClip>(path);
        bool created = clip == null;
        if (created) clip = new AnimationClip { name = name, frameRate = QuestStageRows.ClipFps };
        clip.ClearCurves();
        clip.SetCurve(ClipLengthChild, typeof(Transform), "localPosition.x", AnimationCurve.Constant(0f, seconds, 0f));
        AnimationClipSettings settings = AnimationUtility.GetAnimationClipSettings(clip);
        settings.loopTime = loop;
        AnimationUtility.SetAnimationClipSettings(clip, settings);
        if (created) AssetDatabase.CreateAsset(clip, path);
        else EditorUtility.SetDirty(clip);
        return clip;
    }
}
