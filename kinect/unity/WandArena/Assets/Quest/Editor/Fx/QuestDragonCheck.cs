using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.Animations;
using UnityEngine;
using WandQuest;
using Object = UnityEngine.Object;

/// <summary>
/// Checks a dragon model against the contract of QUEST-SPEC-ACTS-2-3.md 6.2-6.5 (run by the scene build on the
/// scene's dragons and by the self test on the grey-box dragon and Dragon.fbx). It fails when:
///  - a contract clip, a socket (Mouth, Head, Chest, TailTip) or a plate (ArmourPlate_01 .. N, N 4-8, on the
///    bone Chest) is missing, or a budget of 6.4 is broken (25 000 triangles, 80 bones, 2 materials, textures 2048);
///  - a clip's length, or a key time in the stage rows, differs from Dragon.clips.json by more than one frame (the
///    grey box has no file: its clips must have the contract's lengths, and the rows' key times must lie in them);
///  - a mirrored variant (GetHitB, FireBreathB: Variants) is not as long as the clip it mirrors, or its key times in
///    Dragon.clips.json are not that clip's (the game times the variant on the original's rows);
///  - the origin is not at the feet (the lowest point in Idle within 0.1 m of y = 0), or the size is off (rest pose
///    8.7-9.6 m long, 13.5-14.5 m span);
///  - it does not face +Z on +Y under an identity wrapper (in Idle the Mouth socket's z above 0, its forward within
///    45 degrees of +Z, Head above Chest);
///  - the 7 m rule is broken: the mesh baked at 10 frames a second through every clip each stage uses, at the
///    place the stage rows and the level put it (the young dragon's heap, the landing, the pull-up, the crash),
///    comes within the row's nearestMetres of that stage's station (6 m for the young dragon);
///  - the young dragon does not fit the corridor at its scale (0.35) nor at the fallback (0.31): in Land from
///    touchdownAt and in TakeOff up to airborneAt, a vertex below the springing line (y 2.4) beyond |x| 2.2;
///  - the portcullis would pass into the body or hang in the air: in the prone pose (Downed, or Crash's last
///    frame) the top of the body 1.4-2.4 m in front of Root (within the portcullis' 5 m) is above its rest height
///    (portcullisRestHeight, 2.2 m) or more than 0.15 m below it.
/// FX owns this file from Build 1 on (it builds the real model from Dragon.fbx); the Art folder is only read.
/// </summary>
public static class QuestDragonCheck
{
    public const string FbxPath = "Assets/Quest/Art/Dragon/Dragon.fbx";
    public const string ClipsJsonPath = "Assets/Quest/Art/Dragon/Dragon.clips.json";
    private const float Frame = 1f / 30f, SampleStep = 0.1f;
    private const int MaxTriangles = 25000, MaxBones = 80, MaxMaterials = 2, MaxTexture = 2048, MinPlates = 4, MaxPlates = 8;
    private const float SpringingLine = 2.4f, CorridorHalfWidth = 2.2f;

    /// <summary>The baked mirror images (polish, 23 Nov) and the clips they mirror: same length, same key times.</summary>
    public static readonly (string variant, string original)[] Variants = { ("GetHitB", "GetHit"), ("FireBreathB", "FireBreath") };

    /// <summary>A clip as Dragon.clips.json describes it.</summary>
    public class ClipInfo
    {
        public string name;
        public float length;
        public bool loop;
        public readonly Dictionary<string, float> keyTimes = new Dictionary<string, float>();
    }

    /// <summary>Where a stage puts the dragon, and which clips it plays there.</summary>
    private struct Placement
    {
        public string name;
        public Vector3 position;
        public Quaternion rotation;
        public float scale;
        public Vector3 eye;             // the stage's station
        public float nearest;           // metres
        public (string clip, float from, float to)[] clips;
    }

    // ------------------------------------------------------------------ entry points

    /// <summary>
    /// The scene build: every model under the scene's dragon and smallDragon wrappers (each a direct child with a
    /// QuestDragonModel: the grey box, and the real one once FX builds it), at the scene's anchors and stations.
    /// The models under dragon get the whole check; each model under smallDragon gets its fields checked and its
    /// own localScale set to the young size that fits the corridor (that of the dragon's model of the same kind:
    /// the row's scale, or its fallbackScale). Both wrappers keep scale 1. Dragon.fbx, while the scene does not use
    /// it yet, is checked too but only reported.
    /// </summary>
    public static void Scene(QuestBuildContext q, List<string> problems)
    {
        var notes = new List<string>();
        QuestLevel level = q.level;
        var fitted = new Dictionary<bool, float>();     // the young dragon's size, by placeholder
        List<QuestDragonModel> big = QuestDragonModel.ModelsUnder(level.dragon);
        if (big.Count == 0) problems.Add("the dragon wrapper (QuestLevel.dragon) holds no model (a direct child with a QuestDragonModel)");
        if (level.dragon != null && !Near(level.dragon.localScale, 1f)) problems.Add("the dragon wrapper must keep scale 1 (QuestDragon never scales)");
        var names = new List<string>();
        foreach (QuestDragonModel model in big)
        {
            string label = Label(model);
            names.Add(label);
            Fields(model, problems, label);
            if (!Near(model.transform.localScale, 1f)) problems.Add(label + ": its scale under the dragon wrapper must be 1");
            Func<string, AnimationClip> clips = ControllerClips(model.animator != null ? model.animator.runtimeAnimatorController : null);
            float young = Check(model.gameObject, clips, model.placeholder ? null : ReadClipsFile(), q.spells, level, problems, notes, label, model.animator);
            if (!fitted.ContainsKey(model.placeholder)) fitted[model.placeholder] = young;
        }
        if (level.smallDragon != null)
        {
            if (!Near(level.smallDragon.localScale, 1f)) problems.Add("the smallDragon wrapper must keep scale 1 (the young dragon's size is its model's own scale)");
            QuestStageEntry youngRow = q.spells != null ? q.spells.Stage(QuestStage.CorridorDragon) : null;
            List<QuestDragonModel> small = QuestDragonModel.ModelsUnder(level.smallDragon);
            if (small.Count == 0) problems.Add("the smallDragon wrapper (QuestLevel.smallDragon) holds no model (a direct child with a QuestDragonModel)");
            foreach (QuestDragonModel model in small)
            {
                string label = "young " + Label(model);
                Fields(model, problems, label);
                if (!fitted.TryGetValue(model.placeholder, out float young))
                {
                    problems.Add(label + ": the dragon wrapper has no " + (model.placeholder ? "grey box" : "real model") + " of its kind to fit it with");
                    continue;
                }
                if (young <= 0f) continue;      // the corridor check has failed already
                if (!Near(model.transform.localScale, young))
                {
                    model.transform.localScale = Vector3.one * young;
                    Debug.Log("[QuestDragonFx] young dragon at " + young.ToString("0.00", CultureInfo.InvariantCulture) + " (" + Label(model) + ")");
                }
                if (youngRow != null && !Mathf.Approximately(young, youngRow.dragon.scale) && !Mathf.Approximately(young, youngRow.dragon.fallbackScale))
                    problems.Add(label + ": its size " + young.ToString("0.00", CultureInfo.InvariantCulture) + " is neither the row's scale nor its fallbackScale");
            }
        }
        BossFx(q, problems, notes);
        foreach (string note in notes) Debug.Log("[QuestDragonCheck] " + note);
        foreach (string problem in problems) Debug.LogError("[QuestDragonCheck] " + problem);
        if (problems.Count == 0) Debug.Log("[QuestDragonCheck] the scene's dragons pass (" + string.Join(", ", names) + ")");

        // Dragon.fbx is checked through the scene's real model once FX has built it in; otherwise reported only.
        if (File.Exists(FbxPath) && !big.Exists(m => !m.placeholder))
        {
            var fbxProblems = new List<string>();
            var fbxNotes = new List<string>();
            CheckFbx(q.spells, fbxProblems, fbxNotes);
            foreach (string note in fbxNotes) Debug.Log("[QuestDragonCheck] Dragon.fbx: " + note);
            foreach (string problem in fbxProblems) Debug.LogWarning("[QuestDragonCheck] Dragon.fbx (not in the scene yet, reported only): " + problem);
            Debug.Log("[QuestDragonCheck] Dragon.fbx: " + (fbxProblems.Count == 0 ? "PASSES" : fbxProblems.Count + " problem(s)") + " (reported only until FX builds it into the scene)");
        }
    }

    private static string Label(QuestDragonModel model) => model.placeholder ? "grey-box dragon" : model.name;

    /// <summary>
    /// Build 2's checks of the boss and its effects (8.4, 8.5): the real boss casts the moon's shadows and the real young
    /// dragon none (its rust materials, its plates off); the breath's particles stay in budget (at most 150, each at
    /// most 0.15 of the screen, plain billboards); the dragon's effects own one light (FireLight; the arena's flash
    /// light is the second).
    /// </summary>
    private static void BossFx(QuestBuildContext q, List<string> problems, List<string> notes)
    {
        foreach (QuestDragonModel model in QuestDragonModel.ModelsUnder(q.level.dragon))
        {
            if (model.placeholder) continue;
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
                if (r.shadowCastingMode == UnityEngine.Rendering.ShadowCastingMode.Off) { problems.Add(model.name + ": " + r.name + " casts no shadow (the boss casts the yard's moon shadows)"); break; }
        }
        foreach (QuestDragonModel model in QuestDragonModel.ModelsUnder(q.level.smallDragon))
        {
            if (model.placeholder) continue;
            foreach (Renderer r in model.GetComponentsInChildren<Renderer>(true))
            {
                if (r.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off) { problems.Add("young " + model.name + ": " + r.name + " casts shadows (indoors nothing does)"); break; }
                Material m = r.sharedMaterial;
                if (m != null && m.name != QuestDragonAssets.YoungBody && m.name != QuestDragonAssets.YoungWing) { problems.Add("young " + model.name + ": " + r.name + " is not rust-tinted (" + m.name + ")"); break; }
            }
            foreach (Renderer plate in model.plates)
                if (plate != null && plate.gameObject.activeSelf) { problems.Add("young " + model.name + ": its plates must be off"); break; }
        }
        Transform fx = q.fxRoot != null ? q.fxRoot.Find("Dragon") : null;
        if (fx == null) { notes.Add("no FX/QuestFx/Dragon: the boss's effects were not checked"); return; }
        Transform breathObject = fx.Find("Breath");
        var breath = breathObject != null ? breathObject.GetComponent<ParticleSystem>() : null;
        if (breath == null) problems.Add("the boss's breath (FX/QuestFx/Dragon/Breath) is missing");
        else
        {
            var r = breath.GetComponent<ParticleSystemRenderer>();
            if (breath.main.maxParticles > 150) problems.Add("the breath holds up to " + breath.main.maxParticles + " particles (8.5: at most 150)");
            if (r.maxParticleSize > 0.15f + 1e-4f) problems.Add("the breath's particles may grow to " + r.maxParticleSize + " of the screen (8.5: at most 0.15)");
            if (r.renderMode != ParticleSystemRenderMode.Billboard) problems.Add("the breath's particles must be plain billboards (a stretched one outgrows the 0.15 cap)");
        }
        // The breath's ribbons: the body and the core, flowing flame on the arena's additive shader, casting nothing.
        foreach (var (ribbon, material) in new[] { ("BreathFlame", QuestDragonAssets.BreathFlame), ("BreathCore", QuestDragonAssets.BreathCore) })
        {
            Transform t = fx.Find(ribbon);
            var line = t != null ? t.GetComponent<LineRenderer>() : null;
            if (line == null) problems.Add("the breath's ribbon FX/QuestFx/Dragon/" + ribbon + " is missing");
            else if (line.sharedMaterial == null || line.sharedMaterial.name != material) problems.Add("the breath's ribbon " + ribbon + " does not use " + material);
            else if (line.positionCount != QuestDragonFx.BreathPoints || line.shadowCastingMode != UnityEngine.Rendering.ShadowCastingMode.Off)
                problems.Add("the breath's ribbon " + ribbon + " must have " + QuestDragonFx.BreathPoints + " points and cast no shadow");
        }
        // The warm-up (8.4): every material of the boss and of its effects has a sample in one of the warm-up lists,
        // so the first breath, shatter or crash does not stall on a shader or a texture upload.
        var warmed = new HashSet<Material>();
        foreach (QuestFxPrewarm list in q.fxRoot.GetComponentsInChildren<QuestFxPrewarm>(true))
            if (list.samples != null)
                foreach (Renderer sample in list.samples.GetComponentsInChildren<Renderer>(true))
                    warmed.Add(sample.sharedMaterial);
        var cold = new List<string>();
        var bossRenderers = new List<Renderer>(fx.GetComponentsInChildren<Renderer>(true));
        foreach (QuestDragonModel model in QuestDragonModel.ModelsUnder(q.level.dragon))
            if (!model.placeholder) bossRenderers.AddRange(model.GetComponentsInChildren<Renderer>(true));
        foreach (Renderer r in bossRenderers)
            foreach (Material m in r.sharedMaterials)
                if (m != null && !warmed.Contains(m) && !cold.Contains(m.name)) cold.Add(m.name);
        if (cold.Count > 0) notes.Add("the boss's materials not in any warm-up list (QuestFxPrewarm): " + string.Join(", ", cold));
        else notes.Add("the boss's and its effects' materials are all in the warm-up lists");
        int lights = fx.GetComponentsInChildren<Light>(true).Length;
        if (lights > 1) problems.Add("the dragon's effects own " + lights + " lights (8.5: FX lights at most 2 at a time; FireLight plus the arena's flash)");
        notes.Add("the boss's effects: breath " + (breath != null ? breath.main.maxParticles + " particles, max size " + breath.GetComponent<ParticleSystemRenderer>().maxParticleSize.ToString("0.00", CultureInfo.InvariantCulture) : "missing")
                  + " and 2 flame ribbons, " + lights + " light(s) of its own; the boss casts shadows, the young dragon none");
    }

    private static bool Near(Vector3 scale, float value) => Mathf.Abs(scale.x - value) < 1e-4f && Mathf.Abs(scale.y - value) < 1e-4f && Mathf.Abs(scale.z - value) < 1e-4f;

    /// <summary>A QuestDragonModel's fields: what QuestDragon relies on, as its FindParts would fill them.</summary>
    public static void Fields(QuestDragonModel model, List<string> problems, string label)
    {
        void Fail(string what) => problems.Add(label + ": " + what);
        if (model.animator == null || model.animator.runtimeAnimatorController == null) Fail("QuestDragonModel.animator is empty or has no controller");
        var sockets = new (Transform field, string name)[]
        {
            (model.mouth, QuestNames.SocketMouth), (model.head, QuestNames.SocketHead), (model.chest, QuestNames.SocketChest), (model.tailTip, QuestNames.SocketTailTip),
        };
        foreach (var (field, name) in sockets)
        {
            if (field == null) Fail("QuestDragonModel's socket " + name + " is empty");
            else if (field != QuestDragonModel.FindSocket(model.transform, name)) Fail("QuestDragonModel's socket " + name + " is not the model's socket " + name + " (QuestDragonModel.FindSocket)");
        }
        if (model.plates == null || model.plates.Length < MinPlates || model.plates.Length > MaxPlates) Fail("QuestDragonModel.plates holds " + (model.plates != null ? model.plates.Length : 0) + " plates (4-8)");
        else
            for (int i = 0; i < model.plates.Length; i++)
                if (model.plates[i] == null || model.plates[i].name != QuestNames.ArmourPlatePrefix + (i + 1).ToString("00"))
                    Fail("QuestDragonModel.plates[" + i + "] is not " + QuestNames.ArmourPlatePrefix + (i + 1).ToString("00"));
    }

    /// <summary>
    /// FX's own run of the self test's dragon part (-executeMethod QuestDragonCheck.RunSelfTest, for a check against the
    /// contract alone): logs the notes, fails (exit code 1 in batch mode) on a problem of the grey box or of Dragon.fbx.
    /// </summary>
    public static void RunSelfTest()
    {
        var problems = new List<string>();
        var notes = new List<string>();
        SelfTest(problems, notes);
        foreach (string note in notes) Debug.Log("[QuestDragonCheck] " + note);
        foreach (string note in notes) if (note.StartsWith("FBX PROBLEM", StringComparison.Ordinal)) problems.Add(note);
        if (problems.Count > 0) throw new InvalidOperationException("[QuestDragonCheck] " + problems.Count + " problem(s):\n  " + string.Join("\n  ", problems));
        Debug.Log("[QuestDragonCheck] self test: the grey-box dragon and Dragon.fbx pass");
    }

    /// <summary>
    /// The dragon fight's synthesised sounds as WAV files (-executeMethod QuestDragonCheck.ExportSounds, into the folder
    /// in QUEST_SOUND_DIR, or Library/QuestSounds), with each one's length, peak and loudness logged: for listening on
    /// another machine and for comparing levels without the game.
    /// </summary>
    public static void ExportSounds()
    {
        string dir = Environment.GetEnvironmentVariable("QUEST_SOUND_DIR");
        if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Directory.GetCurrentDirectory(), "Library", "QuestSounds");
        Directory.CreateDirectory(dir);
        var clips = new (string name, Func<AudioClip> make)[]
        {
            ("BossRoar", QuestSynth.BossRoar), ("WingGust", QuestSynth.WingGust), ("BreathIgnite", QuestSynth.BreathIgnite),
            ("BreathRoar", QuestSynth.BreathRoar), ("FireTurnedBack", QuestSynth.FireTurnedBack), ("Cough", QuestSynth.Cough),
            ("PlatesFlare", QuestSynth.PlatesFlare), ("PlatesShatter", QuestSynth.PlatesShatter), ("EyeFlare", QuestSynth.EyeFlare),
            ("Crash", QuestSynth.Crash), ("DiveRush", QuestSynth.DiveRush), ("Heave", QuestSynth.Heave), ("LastBreath", QuestSynth.LastBreath),
        };
        foreach (var (name, make) in clips)
        {
            AudioClip clip = make();
            var data = new float[clip.samples * clip.channels];
            clip.GetData(data, 0);
            float peak = 0f;
            double sum = 0;
            foreach (float v in data) { peak = Mathf.Max(peak, Mathf.Abs(v)); sum += v * v; }
            float rms = data.Length > 0 ? (float)Math.Sqrt(sum / data.Length) : 0f;
            string path = Path.Combine(dir, name + ".wav");
            WriteWav(path, data, clip.channels, clip.frequency);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[QuestDragonCheck] sound {0}: {1:0.00} s, peak {2:0.00}, rms {3:0.000} ({4:0.0} dBFS) -> {5}",
                                    name, clip.length, peak, rms, 20f * Mathf.Log10(Mathf.Max(rms, 1e-6f)), path));
            Object.DestroyImmediate(clip);
        }
    }

    private static void WriteWav(string path, float[] data, int channels, int rate)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            int bytes = data.Length * 2;
            w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + bytes); w.Write(new[] { 'W', 'A', 'V', 'E' });
            w.Write(new[] { 'f', 'm', 't', ' ' }); w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate);
            w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(bytes);
            foreach (float v in data) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32768, 32767));
        }
    }

    /// <summary>The self test: the grey-box dragon must pass; Dragon.fbx, if it exists, is checked and its problems reported in 'notes' (prefixed FBX).</summary>
    public static void SelfTest(List<string> problems, List<string> notes)
    {
        // The fight plan's armour (25 Nov 2026, QuestFightPlan): each plate step shatters a group of the model's plates
        // (QuestDragonFx: the groups are the plate steps), so a plan may ask for at most as many plate steps as the fewest
        // plates a model may have. (Read through locals: two constants compared would make the compiler warn of unreachable code.)
        int maxPlates = QuestFightPlan.MaxPlates, minPlates = MinPlates;
        if (maxPlates > minPlates)
            problems.Add("QuestFightPlan.MaxPlates (" + maxPlates + ") is more than the fewest plates a model may have (" + minPlates + ")");
        else notes.Add("the fight plan's plate steps (at most " + maxPlates + ") fit the fewest plates a model may have (" + minPlates + ")");
        QuestSpellTable table = AssetDatabase.LoadAssetAtPath<QuestSpellTable>(QuestPaths.SpellTable);
        bool temporary = table == null;
        if (temporary) table = ScriptableObject.CreateInstance<QuestSpellTable>();
        var wrapper = new GameObject("QuestDragonCheck (temporary)");
        try
        {
            GameObject model = QuestGreybox.DragonModel(wrapper.transform);
            Animator animator = model.GetComponent<Animator>();
            QuestDragonModel parts = model.GetComponent<QuestDragonModel>();
            if (parts == null || !parts.placeholder) problems.Add("grey-box dragon: no QuestDragonModel with placeholder");
            else Fields(parts, problems, "grey-box dragon");
            float young = Check(model, ControllerClips(animator.runtimeAnimatorController), null, table, null, problems, notes, "grey-box dragon", animator);
            notes.Add("grey-box dragon: " + (problems.Count == 0 ? "passes" : problems.Count + " problem(s)") + ", young dragon at " + young.ToString("0.00", CultureInfo.InvariantCulture));
            if (File.Exists(FbxPath))
            {
                var fbxProblems = new List<string>();
                var fbxNotes = new List<string>();
                CheckFbx(table, fbxProblems, fbxNotes);
                foreach (string note in fbxNotes) notes.Add("FBX " + note);
                foreach (string problem in fbxProblems) notes.Add("FBX PROBLEM " + problem);
                notes.Add("FBX: " + (fbxProblems.Count == 0 ? "passes" : fbxProblems.Count + " problem(s)"));
            }
            else notes.Add("no " + FbxPath + ": only the grey box was checked");
        }
        finally
        {
            Object.DestroyImmediate(wrapper);
            if (temporary) Object.DestroyImmediate(table);
        }
    }

    /// <summary>Dragon.fbx (read only): its takes by name (a Blender prefix such as "Dragon|" stripped), against Dragon.clips.json.</summary>
    public static void CheckFbx(QuestSpellTable table, List<string> problems, List<string> notes)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(FbxPath);
        if (prefab == null)
        {
            problems.Add(FbxPath + " does not import as a model");
            return;
        }
        var takes = new Dictionary<string, AnimationClip>();
        foreach (Object asset in AssetDatabase.LoadAllAssetRepresentationsAtPath(FbxPath))
        {
            if (!(asset is AnimationClip clip) || clip.name.StartsWith("__preview__", StringComparison.Ordinal)) continue;
            string name = clip.name;
            int bar = name.LastIndexOf('|');
            if (bar >= 0) name = name.Substring(bar + 1);
            if (!takes.ContainsKey(name)) takes[name] = clip;
        }
        notes.Add(takes.Count + " take(s): " + string.Join(", ", new List<string>(takes.Keys)));
        // QuestDragonImport takes the plates' constant curves out, so the Animator never pins them (they shatter in Build 2).
        int plateCurves = 0;
        foreach (AnimationClip clip in takes.Values)
            foreach (EditorCurveBinding binding in AnimationUtility.GetCurveBindings(clip))
                if (QuestDragonImport.IsPlatePath(binding.path)) plateCurves++;
        if (plateCurves > 0) problems.Add(plateCurves + " curve(s) of the clips still animate the armour plates (QuestDragonImport takes them out)");
        else notes.Add("no clip animates the armour plates");
        var importer = AssetImporter.GetAtPath(FbxPath) as ModelImporter;
        if (importer != null) notes.Add("import: " + importer.animationType + " rig, optimize game objects " + importer.optimizeGameObjects + " (set by QuestDragonImport)");
        GameObject instance = Object.Instantiate(prefab);
        instance.name = "Dragon.fbx (temporary)";
        instance.hideFlags = HideFlags.DontSave;
        try
        {
            Check(instance, name => takes.TryGetValue(name, out AnimationClip c) ? c : null, ReadClipsFile(), table, null, problems, notes, "Dragon.fbx", null);
        }
        finally
        {
            Object.DestroyImmediate(instance);
        }
    }

    // ------------------------------------------------------------------ the check

    /// <summary>Runs every check on a model instance; returns the young dragon's scale that fits the corridor (0 if none).</summary>
    private static float Check(GameObject model, Func<string, AnimationClip> clipFor, Dictionary<string, ClipInfo> file, QuestSpellTable table,
                               QuestLevel level, List<string> problems, List<string> notes, string label, Animator animator)
    {
        void Fail(string what) => problems.Add(label + ": " + what);
        Transform wrapper = model.transform.parent;
        Vector3 savedPos = wrapper != null ? wrapper.position : Vector3.zero;
        Quaternion savedRot = wrapper != null ? wrapper.rotation : Quaternion.identity;
        Vector3 savedScale = wrapper != null ? wrapper.localScale : Vector3.one;
        Vector3 modelPos = model.transform.localPosition;
        Quaternion modelRot = model.transform.localRotation;
        Vector3 modelScale = model.transform.localScale;
        bool wasActive = model.activeSelf, wrapperActive = wrapper == null || wrapper.gameObject.activeSelf;
        // Measured under an identity wrapper at the origin: the FBX root's own rotation (axis conversion) counts.
        if (wrapper != null)
        {
            wrapper.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            wrapper.localScale = Vector3.one;
            if (!wrapperActive) wrapper.gameObject.SetActive(true);
        }
        else model.transform.SetPositionAndRotation(Vector3.zero, model.transform.rotation);
        if (!wasActive) model.SetActive(true);
        if (animator != null) animator.enabled = false;     // sampled by hand below
        float youngScale = 0f;
        try
        {
            // ---- clips
            var clips = new Dictionary<string, AnimationClip>();
            for (int i = 0; i < QuestStageRows.ClipNames.Length; i++)
            {
                string name = QuestStageRows.ClipNames[i];
                AnimationClip clip = clipFor(name);
                bool contract = i < QuestStageRows.ContractClips;
                if (clip == null)
                {
                    if (contract) Fail("the clip " + name + " is missing");
                    else notes.Add(label + ": no " + name + " (the prone checks use Crash's last frame)");
                    continue;
                }
                clips[name] = clip;
                float expected = QuestStageRows.ClipLengths[i];
                string source = "the contract";
                if (file != null)
                {
                    if (file.TryGetValue(name, out ClipInfo info)) { expected = info.length; source = "Dragon.clips.json"; }
                    else if (contract) Fail(name + " is not in Dragon.clips.json");
                }
                if (Mathf.Abs(clip.length - expected) > Frame + 1e-4f)
                    Fail(string.Format(CultureInfo.InvariantCulture, "{0} is {1:0.000} s long, {2} says {3:0.000} s", name, clip.length, source, expected));
                if (file != null && file.TryGetValue(name, out ClipInfo json) && Mathf.Abs(json.length - QuestStageRows.ClipLengths[i]) > Frame + 1e-4f)
                    notes.Add(label + string.Format(CultureInfo.InvariantCulture, ": {0} is {1:0.00} s in Dragon.clips.json, {2:0.00} s in the contract (the file is the source)", name, json.length, QuestStageRows.ClipLengths[i]));
            }
            // ---- the mirrored variants: the original's length and key times (QuestDragon times them on the original's rows)
            foreach (var (variant, original) in Variants)
            {
                if (!clips.TryGetValue(variant, out AnimationClip v) || !clips.TryGetValue(original, out AnimationClip o)) continue;
                if (Mathf.Abs(v.length - o.length) > Frame + 1e-4f)
                    Fail(string.Format(CultureInfo.InvariantCulture, "{0} is {1:0.000} s long, {2} {3:0.000} s (a mirrored variant keeps its original's length)", variant, v.length, original, o.length));
                if (file == null || !file.TryGetValue(variant, out ClipInfo vi) || !file.TryGetValue(original, out ClipInfo oi)) continue;
                bool same = vi.keyTimes.Count == oi.keyTimes.Count;
                foreach (KeyValuePair<string, float> k in oi.keyTimes)
                    same &= vi.keyTimes.TryGetValue(k.Key, out float t) && Mathf.Abs(t - k.Value) <= 1e-4f;
                if (!same) Fail(variant + "'s key times in Dragon.clips.json are not " + original + "'s");
            }
            if (animator != null && animator.runtimeAnimatorController is AnimatorController controller)
            {
                var states = new HashSet<string>();
                foreach (ChildAnimatorState s in controller.layers[0].stateMachine.states) states.Add(s.state.name);
                foreach (string name in QuestStageRows.ClipNames)
                    if (!states.Contains(name)) Fail("the controller " + controller.name + " has no state " + name);
            }

            // ---- key times in the stage rows
            if (table != null)
            {
                foreach (QuestStageEntry row in table.stages)
                {
                    if (row == null || !row.usesDragon) continue;
                    KeyTimes(row, clips, file, msg => Fail(row.stage + ": " + msg));
                }
            }

            // ---- sockets and plates
            Transform root = model.transform;
            Transform mouth = QuestDragonModel.FindSocket(root, QuestNames.SocketMouth), head = QuestDragonModel.FindSocket(root, QuestNames.SocketHead);
            Transform chest = QuestDragonModel.FindSocket(root, QuestNames.SocketChest), tail = QuestDragonModel.FindSocket(root, QuestNames.SocketTailTip);
            if (mouth == null) Fail("the socket Mouth is missing");
            if (head == null) Fail("the socket Head is missing");
            if (chest == null) Fail("the socket Chest is missing");
            if (tail == null) Fail("the socket TailTip is missing");
            if (QuestDragonModel.FindSocket(root, QuestNames.SocketEyeL) == null || QuestDragonModel.FindSocket(root, QuestNames.SocketEyeR) == null) notes.Add(label + ": no EyeL / EyeR (optional: the flare uses Head)");
            int plates = 0;
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (!t.name.StartsWith(QuestNames.ArmourPlatePrefix, StringComparison.Ordinal)) continue;
                plates++;
                if (t.GetComponent<Renderer>() == null) Fail(t.name + " has no renderer of its own");
                if (t.parent == null || t.parent.name != QuestNames.SocketChest) Fail(t.name + " is not parented to the bone Chest (parent " + (t.parent != null ? t.parent.name : "none") + ")");
            }
            for (int i = 1; i <= plates; i++)
                if (Find(root, QuestNames.ArmourPlatePrefix + i.ToString("00")) == null) Fail(QuestNames.ArmourPlatePrefix + i.ToString("00") + " is missing (the plates are numbered 01 .. " + plates + ")");
            if (plates < MinPlates || plates > MaxPlates) Fail("it has " + plates + " armour plates (4-8)");

            // ---- budgets
            Budgets(root, Fail, notes, label);

            // ---- rest pose (the skinned meshes unskinned: the bind pose): size; Idle: origin and facing
            Surface rest = Bake(root, true);
            Bounds b = BoundsOf(rest.v);
            notes.Add(label + string.Format(CultureInfo.InvariantCulture, ": rest pose {0:0.00} m long, {1:0.00} m span, {2:0.00} m high, {3} vertices, {4} triangles",
                                            b.size.z, b.size.x, b.size.y, rest.v.Count, rest.t.Count / 3));
            if (b.size.z < 8.7f || b.size.z > 9.6f) Fail(string.Format(CultureInfo.InvariantCulture, "the rest pose is {0:0.00} m long (8.7-9.6)", b.size.z));
            if (b.size.x < 13.5f || b.size.x > 14.5f) Fail(string.Format(CultureInfo.InvariantCulture, "the rest pose spans {0:0.00} m (13.5-14.5)", b.size.x));
            if (clips.TryGetValue("Idle", out AnimationClip idle))
            {
                float lowest = float.PositiveInfinity;
                for (float t = 0f; t <= idle.length + 1e-4f; t += SampleStep)
                {
                    idle.SampleAnimation(model, t);
                    foreach (Vector3 v in Bake(root, false).v) lowest = Mathf.Min(lowest, v.y);
                }
                if (Mathf.Abs(lowest) > 0.1f) Fail(string.Format(CultureInfo.InvariantCulture, "the lowest point in Idle is at y {0:0.000} (the origin must be on the ground between the feet, within 0.1 m)", lowest));
                idle.SampleAnimation(model, 0f);
                if (mouth != null && head != null && chest != null)
                {
                    float dot = Vector3.Dot(mouth.forward, Vector3.forward);
                    if (mouth.position.z <= 0f || dot <= 0.7f)
                        Fail(string.Format(CultureInfo.InvariantCulture, "it does not face +Z: the Mouth socket at z {0:0.00}, its forward . +Z = {1:0.00} (above 0.7)", mouth.position.z, dot));
                    if (head.position.y <= chest.position.y) Fail("Head is not above Chest: it does not stand on +Y");
                }
            }

            // ---- the 7 m rule, the corridor, the portcullis
            QuestStageEntry youngRow = table != null ? table.Stage(QuestStage.CorridorDragon) : null;
            QuestStageEntry fire = table != null ? table.Stage(QuestStage.DragonFire) : null;
            QuestStageEntry dive = table != null ? table.Stage(QuestStage.DragonDive) : null;
            QuestStageEntry portcullis = table != null ? table.Stage(QuestStage.DragonPortcullis) : null;
            QuestDragonTimes times = fire != null ? fire.dragon : new QuestDragonTimes();
            QuestDragonTimes youngTimes = youngRow != null ? youngRow.dragon : new QuestDragonTimes { scale = 0.35f, fallbackScale = 0.31f };

            youngScale = CorridorFit(model, root, clips, youngTimes, Fail, notes, label);
            var placements = Placements(level, table, youngRow, fire, dive, portcullis, youngScale > 0f ? youngScale : youngTimes.scale, times, youngTimes);
            foreach (Placement p in placements) NearestRule(model, root, clips, p, Fail, notes, label);
            Prone(model, root, clips, portcullis != null ? portcullis.portcullisRestHeight : 2.2f, Fail, notes, label);
        }
        finally
        {
            if (animator != null) animator.enabled = true;
            foreach (AnimationClip clip in new[] { clipFor("Idle") }) if (clip != null) clip.SampleAnimation(model, 0f);
            if (!wasActive) model.SetActive(false);
            model.transform.localPosition = modelPos;
            model.transform.localRotation = modelRot;
            model.transform.localScale = modelScale;
            if (wrapper != null)
            {
                wrapper.SetPositionAndRotation(savedPos, savedRot);
                wrapper.localScale = savedScale;
                if (!wrapperActive) wrapper.gameObject.SetActive(false);
            }
        }
        return youngScale;
    }

    /// <summary>The rows' key times against the clips (and Dragon.clips.json when there is one).</summary>
    private static void KeyTimes(QuestStageEntry row, Dictionary<string, AnimationClip> clips, Dictionary<string, ClipInfo> file, Action<string> fail)
    {
        QuestDragonTimes d = row.dragon;
        var keys = new (string clip, string key, float value)[]
        {
            ("TakeOff", "airborneAt", d.takeOffAirborneAt), ("Land", "touchdownAt", d.landTouchdownAt),
            ("FireBreath", "inhaleTo", d.breathInhaleTo), ("FireBreath", "fireFrom", d.breathFireFrom), ("FireBreath", "fireTo", d.breathFireTo),
            ("FireballShot", "launchAt", d.fireballLaunchAt), ("Roar", "roarFrom", d.roarFrom), ("Roar", "roarTo", d.roarTo),
            ("GetHit", "impactAt", d.hitImpactAt), ("GetHit", "recoilAt", d.hitRecoilAt),
            ("Crash", "impactAt", d.crashImpactAt), ("Crash", "restAt", d.crashRestAt), ("Death", "stillFrom", d.deathStillFrom),
        };
        foreach (var k in keys)
        {
            if (clips.TryGetValue(k.clip, out AnimationClip clip) && (k.value < -1e-4f || k.value > clip.length + Frame))
                fail(string.Format(CultureInfo.InvariantCulture, "{0}.{1} = {2:0.000} s lies outside the clip ({3:0.000} s)", k.clip, k.key, k.value, clip.length));
            if (file == null) continue;
            if (!file.TryGetValue(k.clip, out ClipInfo info) || !info.keyTimes.TryGetValue(k.key, out float wanted))
            {
                fail("Dragon.clips.json has no key time " + k.clip + "." + k.key);
                continue;
            }
            if (Mathf.Abs(wanted - k.value) > Frame + 1e-4f)
                fail(string.Format(CultureInfo.InvariantCulture, "{0}.{1} is {2:0.000} s in the row, {3:0.000} s in Dragon.clips.json", k.clip, k.key, k.value, wanted));
        }
    }

    private static void Budgets(Transform root, Action<string> fail, List<string> notes, string label)
    {
        long triangles = 0;
        var bones = new HashSet<Transform>();
        var materials = new HashSet<Material>();
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(true))
        {
            Mesh mesh = r is SkinnedMeshRenderer s ? s.sharedMesh : r.GetComponent<MeshFilter>() != null ? r.GetComponent<MeshFilter>().sharedMesh : null;
            for (int i = 0; mesh != null && i < mesh.subMeshCount; i++) triangles += mesh.GetIndexCount(i) / 3;
            if (r is SkinnedMeshRenderer skinned) foreach (Transform bone in skinned.bones) if (bone != null) bones.Add(bone);
            foreach (Material m in r.sharedMaterials) if (m != null) materials.Add(m);
        }
        notes.Add(label + ": " + triangles + " triangles, " + bones.Count + " bones, " + materials.Count + " material(s)");
        if (triangles > MaxTriangles) fail(triangles + " triangles (at most " + MaxTriangles + ")");
        if (bones.Count > MaxBones) fail(bones.Count + " bones (at most " + MaxBones + ")");
        if (materials.Count > MaxMaterials) fail(materials.Count + " materials (at most " + MaxMaterials + ": the body, the wings)");
        foreach (Material m in materials)
            foreach (string property in m.GetTexturePropertyNames())
            {
                Texture t = m.GetTexture(property);
                if (t != null && (t.width > MaxTexture || t.height > MaxTexture)) fail(m.name + "." + property + " is " + t.width + " x " + t.height + " (at most 2048)");
            }
    }

    /// <summary>The young dragon on its heap in Land (from touchdown) and TakeOff (up to push-off): no vertex below the springing line beyond the corridor's walls.</summary>
    private static float CorridorFit(GameObject model, Transform root, Dictionary<string, AnimationClip> clips, QuestDragonTimes young,
                                     Action<string> fail, List<string> notes, string label)
    {
        var windows = new List<(AnimationClip clip, float from, float to)>();
        if (clips.TryGetValue("Land", out AnimationClip land)) windows.Add((land, young.landTouchdownAt, land.length));
        if (clips.TryGetValue("TakeOff", out AnimationClip takeOff)) windows.Add((takeOff, 0f, young.takeOffAirborneAt));
        if (windows.Count == 0) return young.scale;
        foreach (float scale in new[] { young.scale, young.fallbackScale })
        {
            float worst = 0f;
            foreach (var w in windows)
                for (float t = w.from; t <= w.to + 1e-4f; t += SampleStep)
                {
                    w.clip.SampleAnimation(model, t);
                    // On the heap 1.0 m up, the model scaled: the part of the surface below the springing line,
                    // and how far it reaches across the corridor (x).
                    Surface surface = Bake(root, false);
                    float below = (SpringingLine - QuestGreybox.SmallDragonLandAt.y) / scale;
                    var planes = new[] { new Vector4(0f, 1f, 0f, below) };       // keep y <= below
                    worst = Mathf.Max(worst, scale * MaxOver(surface, planes, v => Mathf.Abs(v.x)));
                }
            bool fits = worst <= CorridorHalfWidth;
            notes.Add(label + string.Format(CultureInfo.InvariantCulture, ": young dragon at {0:0.00}: below the springing line it reaches |x| {1:0.00} m ({2})",
                                            scale, worst, fits ? "fits the corridor" : "beyond the walls at 2.2 m"));
            if (fits) return scale;
        }
        fail("the young dragon does not fit the corridor at " + young.scale.ToString("0.00", CultureInfo.InvariantCulture) + " nor at the fallback " +
             young.fallbackScale.ToString("0.00", CultureInfo.InvariantCulture));
        return 0f;
    }

    private static List<Placement> Placements(QuestLevel level, QuestSpellTable table, QuestStageEntry young, QuestStageEntry fire, QuestStageEntry dive,
                                              QuestStageEntry portcullis, float youngScale, QuestDragonTimes t, QuestDragonTimes yt)
    {
        Vector3 Station(QuestStageEntry row, Vector3 fallback) =>
            level != null && row != null && row.station >= 0 && row.station < level.stations.Length && level.stations[row.station] != null ? level.stations[row.station].position : fallback;
        (Vector3, Quaternion) At(string anchor, Vector3 fallback, float yaw)
        {
            Transform a = level != null ? level.Anchor(anchor) : null;
            return a != null ? (a.position, a.rotation) : (fallback, Quaternion.Euler(0f, yaw, 0f));
        }
        var list = new List<Placement>();
        var (heap, heapRot) = At(QuestNames.SmallDragonLand, QuestGreybox.SmallDragonLandAt, 180f);
        list.Add(new Placement
        {
            name = "the young dragon on its heap", position = heap, rotation = heapRot, scale = youngScale,
            eye = Station(young, QuestGreybox.StationCorridor), nearest = young != null ? young.nearestMetres : 6f,
            clips = new[] { ("Land", yt.landTouchdownAt, 99f), ("Idle", 0f, 99f), ("FireballShot", 0f, 99f), ("GetHit", 0f, 99f), ("GetHitB", 0f, 99f), ("Roar", 0f, 99f), ("TakeOff", 0f, yt.takeOffAirborneAt) },
        });
        var (land, landRot) = At(QuestNames.DragonLand, QuestGreybox.DragonLandAt, 180f);
        list.Add(new Placement
        {
            name = "the dragon at its landing", position = land, rotation = landRot, scale = 1f,
            eye = Station(fire, QuestGreybox.StationYard), nearest = fire != null ? fire.nearestMetres : 7f,
            clips = new[] { ("Land", t.landTouchdownAt, 99f), ("Roar", 0f, 99f), ("Idle", 0f, 99f), ("FireBreath", 0f, 99f), ("FireBreathB", 0f, 99f), ("Stunned", 0f, 99f), ("GetHit", 0f, 99f), ("GetHitB", 0f, 99f), ("TakeOff", 0f, t.takeOffAirborneAt) },
        });
        var (pull, pullRot) = At(QuestNames.DragonPullUp, QuestGreybox.DragonPullUpAt, 180f);
        list.Add(new Placement
        {
            name = "the dragon at its pull-up", position = pull, rotation = pullRot, scale = 1f,
            eye = Station(dive, QuestGreybox.StationYard), nearest = dive != null ? dive.nearestMetres : 7f,
            clips = new[] { ("Dive", 0f, 99f), ("Hover", 0f, 99f) },
        });
        var (crash, crashRot) = At(QuestNames.DragonCrash, QuestGreybox.DragonCrashAt, 0f);
        list.Add(new Placement
        {
            name = "the dragon after its crash", position = crash, rotation = crashRot, scale = 1f,
            eye = Station(portcullis, QuestGreybox.StationGatehouse), nearest = portcullis != null ? portcullis.nearestMetres : 7f,
            clips = new[] { ("Crash", 0f, 99f), ("Downed", 0f, 99f), ("Death", 0f, 99f) },
        });
        return list;
    }

    private static void NearestRule(GameObject model, Transform root, Dictionary<string, AnimationClip> clips, Placement p, Action<string> fail, List<string> notes, string label)
    {
        float nearest = float.PositiveInfinity;
        string where = "";
        Matrix4x4 place = Matrix4x4.TRS(p.position, p.rotation, Vector3.one * p.scale);
        foreach (var (name, from, to) in p.clips)
        {
            if (!clips.TryGetValue(name, out AnimationClip clip)) continue;
            float end = Mathf.Min(to, clip.length);
            for (float t = from; t <= end + 1e-4f; t += SampleStep)
            {
                clip.SampleAnimation(model, t);
                Surface surface = Bake(root, false);
                for (int i = 0; i < surface.v.Count; i++) surface.v[i] = place.MultiplyPoint3x4(surface.v[i]);
                float d = Nearest(surface, p.eye);
                if (d < nearest)
                {
                    nearest = d;
                    where = name + " at " + t.ToString("0.0", CultureInfo.InvariantCulture) + " s";
                }
            }
        }
        if (float.IsInfinity(nearest)) return;
        notes.Add(label + string.Format(CultureInfo.InvariantCulture, ": {0}: nearest point {1:0.00} m from the station ({2}; at least {3:0.0})", p.name, nearest, where, p.nearest));
        if (nearest < p.nearest)
            fail(string.Format(CultureInfo.InvariantCulture, "{0} comes within {1:0.00} m of the camera ({2}); the rule is {3:0.0} m", p.name, nearest, where, p.nearest));
    }

    /// <summary>In the prone pose the top of the body over the shoulders carries the portcullis' rail, flat.</summary>
    private static void Prone(GameObject model, Transform root, Dictionary<string, AnimationClip> clips, float restHeight, Action<string> fail, List<string> notes, string label)
    {
        var frames = new List<(AnimationClip clip, float t)>();
        if (clips.TryGetValue("Downed", out AnimationClip downed))
            for (float t = 0f; t <= downed.length + 1e-4f; t += SampleStep) frames.Add((downed, t));
        else if (clips.TryGetValue("Crash", out AnimationClip crash)) frames.Add((crash, crash.length));
        if (frames.Count == 0) return;
        float highest = float.NegativeInfinity, lowestTop = float.PositiveInfinity;
        foreach (var (clip, t) in frames)
        {
            clip.SampleAnimation(model, t);
            // The top of the surface 1.4-2.4 m in front of Root and within the portcullis' 5 m width.
            var planes = new[] { new Vector4(0f, 0f, -1f, -1.4f), new Vector4(0f, 0f, 1f, 2.4f), new Vector4(1f, 0f, 0f, 2.5f), new Vector4(-1f, 0f, 0f, 2.5f) };
            float top = MaxOver(Bake(root, false), planes, v => v.y);
            highest = Mathf.Max(highest, top);
            lowestTop = Mathf.Min(lowestTop, top);
        }
        notes.Add(label + string.Format(CultureInfo.InvariantCulture, ": prone ({0}), the back over the shoulders is {1:0.00}-{2:0.00} m high (the portcullis rests at {3:0.00})",
                                        downed != null ? "Downed" : "Crash's last frame", lowestTop, highest, restHeight));
        if (highest > restHeight + 1e-3f) fail(string.Format(CultureInfo.InvariantCulture, "prone, the body over the shoulders is {0:0.00} m high: the portcullis (rest {1:0.00} m) would pass into it", highest, restHeight));
        if (lowestTop < restHeight - 0.15f) fail(string.Format(CultureInfo.InvariantCulture, "prone, the body over the shoulders is only {0:0.00} m high: the portcullis' rail (rest {1:0.00} m) would hang in the air", lowestTop, restHeight));
    }

    // ------------------------------------------------------------------ helpers

    /// <summary>A model's surface in world space: vertices and triangles (three indices each).</summary>
    private class Surface
    {
        public readonly List<Vector3> v = new List<Vector3>(4096);
        public readonly List<int> t = new List<int>(8192);
        public float maxEdge;
    }

    /// <summary>
    /// The surface of the model's renderers in world space: the skinned ones baked in their current pose, or with
    /// 'rest' unskinned (the bind pose: the mesh as authored, under its renderer's transform).
    /// </summary>
    private static Surface Bake(Transform root, bool rest)
    {
        var surface = new Surface();
        var baked = new Mesh();
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(false))
        {
            Mesh mesh;
            Matrix4x4 m;
            if (r is SkinnedMeshRenderer skinned)
            {
                if (skinned.sharedMesh == null) continue;
                if (rest)
                {
                    mesh = skinned.sharedMesh;
                    m = skinned.transform.localToWorldMatrix;
                }
                else
                {
                    skinned.BakeMesh(baked, true);
                    mesh = baked;
                    m = Matrix4x4.TRS(skinned.transform.position, skinned.transform.rotation, Vector3.one);
                }
            }
            else
            {
                var filter = r.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                mesh = filter.sharedMesh;
                m = r.transform.localToWorldMatrix;
            }
            int offset = surface.v.Count;
            foreach (Vector3 v in mesh.vertices) surface.v.Add(m.MultiplyPoint3x4(v));
            foreach (int i in mesh.triangles) surface.t.Add(offset + i);
        }
        Object.DestroyImmediate(baked);
        for (int i = 0; i + 2 < surface.t.Count; i += 3)
        {
            Vector3 a = surface.v[surface.t[i]], b = surface.v[surface.t[i + 1]], c = surface.v[surface.t[i + 2]];
            surface.maxEdge = Mathf.Max(surface.maxEdge, Mathf.Max((a - b).sqrMagnitude, Mathf.Max((b - c).sqrMagnitude, (c - a).sqrMagnitude)));
        }
        surface.maxEdge = Mathf.Sqrt(surface.maxEdge);
        return surface;
    }

    /// <summary>The surface's distance from a point: on its triangles, not only at its vertices (a grey box's faces are large).</summary>
    private static float Nearest(Surface s, Vector3 p)
    {
        float vertex = float.PositiveInfinity;
        foreach (Vector3 v in s.v) vertex = Mathf.Min(vertex, (v - p).sqrMagnitude);
        vertex = Mathf.Sqrt(vertex);
        if (s.t.Count == 0) return vertex;
        // Only triangles with a vertex this near can come nearer than the nearest vertex.
        float reach = vertex + s.maxEdge, best = vertex;
        float reach2 = reach * reach;
        for (int i = 0; i + 2 < s.t.Count; i += 3)
        {
            Vector3 a = s.v[s.t[i]], b = s.v[s.t[i + 1]], c = s.v[s.t[i + 2]];
            if ((a - p).sqrMagnitude > reach2 && (b - p).sqrMagnitude > reach2 && (c - p).sqrMagnitude > reach2) continue;
            best = Mathf.Min(best, Vector3.Distance(ClosestOnTriangle(p, a, b, c), p));
        }
        return best;
    }

    /// <summary>The closest point of a triangle to p (Ericson, Real-Time Collision Detection 5.1.5).</summary>
    private static Vector3 ClosestOnTriangle(Vector3 p, Vector3 a, Vector3 b, Vector3 c)
    {
        Vector3 ab = b - a, ac = c - a, ap = p - a;
        float d1 = Vector3.Dot(ab, ap), d2 = Vector3.Dot(ac, ap);
        if (d1 <= 0f && d2 <= 0f) return a;
        Vector3 bp = p - b;
        float d3 = Vector3.Dot(ab, bp), d4 = Vector3.Dot(ac, bp);
        if (d3 >= 0f && d4 <= d3) return b;
        float vc = d1 * d4 - d3 * d2;
        if (vc <= 0f && d1 >= 0f && d3 <= 0f) return a + ab * (d1 / (d1 - d3));
        Vector3 cp = p - c;
        float d5 = Vector3.Dot(ab, cp), d6 = Vector3.Dot(ac, cp);
        if (d6 >= 0f && d5 <= d6) return c;
        float vb = d5 * d2 - d1 * d6;
        if (vb <= 0f && d2 >= 0f && d6 <= 0f) return a + ac * (d2 / (d2 - d6));
        float va = d3 * d6 - d5 * d4;
        if (va <= 0f && d4 - d3 >= 0f && d5 - d6 >= 0f) return b + (c - b) * ((d4 - d3) / ((d4 - d3) + (d5 - d6)));
        float denom = 1f / (va + vb + vc);
        return a + ab * (vb * denom) + ac * (vc * denom);
    }

    /// <summary>
    /// The largest value of f over the part of the surface inside every plane (plane (n, d): keep n . x &lt;= d):
    /// each triangle is clipped, and f (|x| or y: piecewise linear) is largest at a corner of what is left.
    /// Negative infinity if nothing is inside.
    /// </summary>
    private static float MaxOver(Surface s, Vector4[] planes, Func<Vector3, float> f)
    {
        float best = float.NegativeInfinity;
        var poly = new List<Vector3>(8);
        var next = new List<Vector3>(8);
        for (int i = 0; i + 2 < s.t.Count; i += 3)
        {
            poly.Clear();
            poly.Add(s.v[s.t[i]]);
            poly.Add(s.v[s.t[i + 1]]);
            poly.Add(s.v[s.t[i + 2]]);
            foreach (Vector4 plane in planes)
            {
                var n = new Vector3(plane.x, plane.y, plane.z);
                next.Clear();
                for (int k = 0; k < poly.Count; k++)
                {
                    Vector3 a = poly[k], b = poly[(k + 1) % poly.Count];
                    float da = Vector3.Dot(n, a) - plane.w, db = Vector3.Dot(n, b) - plane.w;
                    if (da <= 0f) next.Add(a);
                    if ((da < 0f && db > 0f) || (da > 0f && db < 0f)) next.Add(a + (b - a) * (da / (da - db)));
                }
                poly.Clear();
                poly.AddRange(next);
                if (poly.Count == 0) break;
            }
            foreach (Vector3 v in poly) best = Mathf.Max(best, f(v));
        }
        return best;
    }

    private static Bounds BoundsOf(List<Vector3> points)
    {
        if (points.Count == 0) return new Bounds();
        var b = new Bounds(points[0], Vector3.zero);
        foreach (Vector3 p in points) b.Encapsulate(p);
        return b;
    }

    private static Transform Find(Transform root, string name)
    {
        foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            if (t.name == name) return t;
        return null;
    }

    /// <summary>The clips of an Animator controller by state name (the grey box's), or by clip name.</summary>
    private static Func<string, AnimationClip> ControllerClips(RuntimeAnimatorController controller)
    {
        var map = new Dictionary<string, AnimationClip>();
        if (controller is AnimatorController editable)
        {
            foreach (ChildAnimatorState s in editable.layers[0].stateMachine.states)
                if (s.state.motion is AnimationClip clip) map[s.state.name] = clip;
        }
        else if (controller != null)
        {
            foreach (AnimationClip clip in controller.animationClips) if (clip != null && !map.ContainsKey(clip.name)) map[clip.name] = clip;
        }
        return name => map.TryGetValue(name, out AnimationClip c) ? c : null;
    }

    /// <summary>Dragon.clips.json (ART writes it beside the FBX): name, length, loop and key times of every clip; null if there is none.</summary>
    public static Dictionary<string, ClipInfo> ReadClipsFile()
    {
        if (!File.Exists(ClipsJsonPath)) return null;
        string text = File.ReadAllText(ClipsJsonPath);
        var clips = new Dictionary<string, ClipInfo>();
        // A small reader for the file's flat shape (JsonUtility cannot read the keyTimes dictionaries).
        foreach (Match m in Regex.Matches(text, "\\{[^{}]*\"name\"\\s*:\\s*\"(?<name>[^\"]+)\"[^{}]*\"keyTimes\"\\s*:\\s*\\{(?<keys>[^{}]*)\\}[^{}]*\\}"))
        {
            string body = m.Value;
            var info = new ClipInfo { name = m.Groups["name"].Value };
            Match length = Regex.Match(body, "\"length\"\\s*:\\s*(?<v>[-0-9.eE]+)");
            if (length.Success) info.length = float.Parse(length.Groups["v"].Value, CultureInfo.InvariantCulture);
            info.loop = Regex.IsMatch(body, "\"loop\"\\s*:\\s*true");
            foreach (Match k in Regex.Matches(m.Groups["keys"].Value, "\"(?<k>[^\"]+)\"\\s*:\\s*(?<v>[-0-9.eE]+)"))
                info.keyTimes[k.Groups["k"].Value] = float.Parse(k.Groups["v"].Value, CultureInfo.InvariantCulture);
            clips[info.name] = info;
        }
        return clips;
    }
}
