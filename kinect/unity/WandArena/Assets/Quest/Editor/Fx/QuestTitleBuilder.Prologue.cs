using UnityEditor;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WandArena;
using WandQuest;

// The prologue's pictures (phase 3; QuestTitleFx.Prologue.cs plays them): the golden motes and glow of the castle's
// light, the dragon's dark copy and its flight past the moon to its lair (checked clear of the castle), the embers and
// ash, the cold grade.
public static partial class QuestTitleBuilder
{
    /// <summary>
    /// The dragon's copy is this much bigger than the boss: about twice the moon's disc as it crosses it, about the
    /// keep's width as it passes over the castle (polish, 23 Nov: it now flies down onto the castle, so less than 2.2).
    /// </summary>
    private const float ProloguedragonScale = 1.6f;
    /// <summary>How far from beat 3's camera it crosses the moon (m).</summary>
    private const float DragonMoonDistance = 190f;
    /// <summary>The flight's length (s): about the Keeper's line of beat 3 (k04, 7.5 s).</summary>
    private const float DragonSeconds = 8f;

    private static void PrologueAssets()
    {
        Create("M_QTitleSilhouette", "QuestTitleSilhouette");
        Additive("M_QTitleGold", "T_Glow", new Color(4.2f, 2.6f, 1.1f, 1f), 0f, 0f);
        Additive("M_QTitleGoldGlow", "T_Glow", Color.white, 30f, 0f);
        Additive("M_QTitleEmber", "T_Glow", new Color(5f, 2.2f, 0.7f, 1f), 0f, 0.5f);
        var alpha = Shader.Find("Arena/FX/Alpha");
        if (alpha == null) throw new System.InvalidOperationException("[QuestTitleBuilder] Shader not found: Arena/FX/Alpha");
        Material ash = ArenaEditorUtil.SaveAsset(new Material(alpha) { name = "M_QTitleAsh" }, MaterialFolder + "/M_QTitleAsh.mat");
        ash.SetTexture("_MainTex", ArenaMaterialGen.Generated("T_Glow"));
        ash.SetColor("_Color", new Color(0.42f, 0.42f, 0.46f, 0.9f));
        ash.SetFloat("_Lit", 0f);
        ash.SetFloat("_SoftFade", 0f);
        ash.SetFloat("_NearFade", 0.8f);
        EditorUtility.SetDirty(ash);

        // The cold of the dragon's coming (beats 3-4), over the title's grade: grey, darker, colder.
        VolumeProfile cold = NewProfile("V_QTitleCold");
        ColorAdjustments grade = Add<ColorAdjustments>(cold);
        grade.saturation.Override(-62f);
        grade.postExposure.Override(-0.6f);
        grade.contrast.Override(36f);
        WhiteBalance white = Add<WhiteBalance>(cold);
        white.temperature.Override(-22f);
        Vignette vignette = Add<Vignette>(cold);
        vignette.intensity.Override(0.56f);
        vignette.smoothness.Override(0.55f);
        EditorUtility.SetDirty(cold);
    }

    private static void Prologue(QuestBuildContext q, QuestTitleFx fx, Transform root, Transform pose, Vector3 crag)
    {
        QuestLevel level = q.level;
        Transform parent = ArenaSceneBuilder.Child("Prologue", root).transform;
        Transform exterior = level.castleExterior != null ? level.castleExterior.transform : null;

        // ---- the castle's light: golden motes rising from the walls, a soft glow round the keep
        Bounds castle = new Bounds(new Vector3(crag.x, 20f, crag.z), new Vector3(60f, 40f, 120f));
        Transform walls = Find(exterior, "Walls");
        if (walls != null && Bounds(walls, out Bounds wb)) castle = wb;
        ParticleSystem motes = ArenaSceneBuilder.Particles("GoldMotes", parent, Load("M_QTitleGold"), 420, -0.02f, 0.3f, 1f, 0.6f,
                                                           ArenaSceneBuilder.Fade(0.15f, 0.65f), false, ArenaLayers.FXNoReflect);
        motes.transform.position = new Vector3(castle.center.x, castle.max.y - 12f, castle.center.z);
        ParticleSystem.MainModule main = motes.main;
        main.loop = true;
        main.playOnAwake = false;
        main.duration = 10f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(8f, 13f);
        main.startSize = new ParticleSystem.MinMaxCurve(0.45f, 1.1f);
        main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 0.78f, 0.42f, 1f), new Color(1f, 0.92f, 0.65f, 1f));
        ParticleSystem.EmissionModule emission = motes.emission;
        emission.enabled = true;
        emission.rateOverTime = 0f;
        ParticleSystem.ShapeModule shape = motes.shape;
        shape.enabled = true;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(castle.size.x * 0.75f, 24f, castle.size.z * 0.75f);
        ParticleSystem.VelocityOverLifetimeModule rise = motes.velocityOverLifetime;
        rise.enabled = true;
        rise.space = ParticleSystemSimulationSpace.World;
        rise.x = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
        rise.y = new ParticleSystem.MinMaxCurve(1.2f, 3.4f);
        rise.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);
        ParticleSystem.NoiseModule swirl = motes.noise;
        swirl.enabled = true;
        swirl.strength = 1.6f;
        swirl.frequency = 0.08f;
        swirl.scrollSpeed = 0.15f;
        swirl.quality = ParticleSystemNoiseQuality.Low;
        fx.goldMotes = motes;

        Vector3 keep = new Vector3(castle.center.x, castle.center.y + 6f, castle.center.z);
        Quaternion facing = pose != null ? Quaternion.LookRotation(keep - pose.position) : Quaternion.identity;
        fx.goldGlow = ArenaSceneBuilder.Card("GoldGlow", parent, keep, facing, new Vector2(150f, 110f), Load("M_QTitleGoldGlow"), ArenaLayers.FXNoReflect);
        fx.goldGlow.enabled = false;

        // ---- the dragon: its own copy of the model, dark, flapping, along a path past the moon to the lair
        Vector3 lair = crag + new Vector3(0f, 60f, 420f);
        Transform lairGlow = Find(exterior, "LairGlow");
        if (lairGlow != null) lair = lairGlow.position;
        fx.lair = lair;
        Dragon(fx, parent);
        if (pose != null)
        {
            Transform pillar = Find(exterior, "LightPillar");
            Vector3 crystal = pillar != null ? pillar.position : new Vector3(castle.center.x, castle.max.y, castle.center.z);
            DragonReach reach = Reach(fx);
            fx.dragonPath = DragonPath(fx, pose, crystal, lair, reach.Middle, out fx.dragonTimes, out int passAt);
            fx.dragonSeconds = DragonSeconds;
            CheckClearance(fx, exterior, reach);
            // LEVEL's castle light puts the pillar out as the dragon passes through it (beat 3).
            var castleLight = q.levelRoot != null ? q.levelRoot.GetComponent<QuestCastleExterior>() : null;
            if (castleLight != null) castleLight.dragonPassSeconds = fx.dragonTimes[passAt] * DragonSeconds;
        }

        // ---- embers and ash in front of the camera (beat 4)
        Vector3 ahead = pose != null ? pose.position + pose.forward * 15f : crag;
        Quaternion poseTurn = pose != null ? pose.rotation : Quaternion.identity;
        fx.embers = Drift("Embers", parent, Load("M_QTitleEmber"), ahead, poseTurn, 220, new ParticleSystem.MinMaxCurve(0.07f, 0.2f),
                          new Color(1f, 0.5f, 0.2f, 1f), new Color(1f, 0.72f, 0.35f, 1f), new Vector2(-0.25f, 0.5f), 0.8f);
        fx.ash = Drift("Ash", parent, Load("M_QTitleAsh"), ahead, poseTurn, 360, new ParticleSystem.MinMaxCurve(0.09f, 0.24f),
                       new Color(0.8f, 0.8f, 0.85f, 1f), new Color(1f, 1f, 1f, 0.7f), new Vector2(-0.9f, -0.3f), 0.35f);

        fx.cold = Volume(root.parent, "TitleCold", "V_QTitleCold", 9.5f);
    }

    /// <summary>Particles drifting through a box in front of the camera (world space), started by QuestTitleFx.</summary>
    private static ParticleSystem Drift(string name, Transform parent, Material material, Vector3 at, Quaternion turn, int max,
                                        ParticleSystem.MinMaxCurve size, Color a, Color b, Vector2 fall, float flicker)
    {
        GameObject go = ArenaSceneBuilder.Child(name, parent, Vector3.zero, ArenaLayers.FXNoReflect);
        go.transform.SetPositionAndRotation(at, turn);
        var ps = go.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.loop = true;
        main.playOnAwake = false;
        main.duration = 10f;
        main.startLifetime = new ParticleSystem.MinMaxCurve(4f, 8f);
        main.startSpeed = 0f;
        main.startSize = size;
        main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
        main.startColor = new ParticleSystem.MinMaxGradient(a, b);
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = max;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.rateOverTime = 0f;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.shapeType = ParticleSystemShapeType.Box;
        shape.scale = new Vector3(30f, 18f, 22f);
        ParticleSystem.VelocityOverLifetimeModule drift = ps.velocityOverLifetime;
        drift.enabled = true;
        drift.space = ParticleSystemSimulationSpace.World;
        drift.x = new ParticleSystem.MinMaxCurve(0.2f, 0.9f);
        drift.y = new ParticleSystem.MinMaxCurve(fall.x, fall.y);
        drift.z = new ParticleSystem.MinMaxCurve(-0.2f, 0.2f);
        ParticleSystem.NoiseModule noise = ps.noise;
        noise.enabled = true;
        noise.strength = 0.5f;
        noise.frequency = 0.35f;
        noise.scrollSpeed = 0.3f;
        noise.quality = ParticleSystemNoiseQuality.Low;
        ParticleSystem.ColorOverLifetimeModule fade = ps.colorOverLifetime;
        fade.enabled = true;
        var gradient = new Gradient();
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                         new[] { new GradientAlphaKey(0f, 0f), new GradientAlphaKey(1f, 0.15f), new GradientAlphaKey(1f - flicker * 0.6f, 0.35f),
                                 new GradientAlphaKey(1f, 0.55f), new GradientAlphaKey(1f - flicker * 0.5f, 0.75f), new GradientAlphaKey(0f, 1f) });
        fade.color = gradient;
        ParticleSystem.RotationOverLifetimeModule spin = ps.rotationOverLifetime;
        spin.enabled = true;
        spin.z = new ParticleSystem.MinMaxCurve(-1.5f, 1.5f);
        Renderer(ps, material);
        return ps;
    }

    /// <summary>The dragon's copy for the prologue: Dragon.fbx, AC_Dragon (its Hover clip), every renderer in the dark silhouette.</summary>
    private static void Dragon(QuestTitleFx fx, Transform parent)
    {
        var fbx = AssetDatabase.LoadAssetAtPath<GameObject>(QuestDragonCheck.FbxPath);
        var controller = AssetDatabase.LoadAssetAtPath<RuntimeAnimatorController>(QuestDragonAssets.ControllerPath);
        if (fbx == null || controller == null) { Debug.LogWarning("[QuestTitleBuilder] no Dragon.fbx or AC_Dragon: the prologue has no dragon"); return; }
        GameObject root = ArenaSceneBuilder.Child("PrologueDragon", parent);
        GameObject model = Object.Instantiate(fbx, root.transform, false);
        model.name = "Model";
        model.transform.localScale = Vector3.one * ProloguedragonScale;
        foreach (Transform t in model.GetComponentsInChildren<Transform>(true)) t.gameObject.layer = ArenaLayers.Props;
        Animator animator = model.GetComponent<Animator>();
        if (animator == null) animator = model.AddComponent<Animator>();
        if (animator.avatar == null)
            foreach (Object asset in AssetDatabase.LoadAllAssetsAtPath(QuestDragonCheck.FbxPath))
                if (asset is Avatar avatar) animator.avatar = avatar;
        animator.runtimeAnimatorController = controller;
        animator.applyRootMotion = false;
        animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
        Material silhouette = Load("M_QTitleSilhouette");
        Renderer[] renderers = model.GetComponentsInChildren<Renderer>(true);
        foreach (Renderer r in renderers)
        {
            var materials = new Material[r.sharedMaterials.Length];
            for (int i = 0; i < materials.Length; i++) materials[i] = silhouette;
            r.sharedMaterials = materials;
            r.shadowCastingMode = ShadowCastingMode.Off;
            r.receiveShadows = false;
            r.lightProbeUsage = LightProbeUsage.Off;
            r.reflectionProbeUsage = ReflectionProbeUsage.Off;
            if (r is SkinnedMeshRenderer skinned)
            {
                skinned.skinnedMotionVectors = false;
                Bounds b = skinned.localBounds;
                b.extents = b.extents * 1.8f + Vector3.one;
                skinned.localBounds = b;
            }
        }
        fx.dragon = root.transform;
        fx.dragonAnimator = animator;
        fx.dragonRenderers = renderers;
        root.SetActive(false);
    }

    /// <summary>
    /// The flight, laid out for beat 3's camera (QuestCameraMover.TitleShots; the camera also follows it part of the
    /// way): in from beyond the right edge, across the moon's disc (DragonMoonDistance away), a glide down onto the
    /// castle, through the pillar of light over the crystal (the light goes with it) just over the keep's spire, on past
    /// the keep's west side and then climbing away over the yard and the mountain toward the lair, high and far,
    /// shrinking. 'times': when it
    /// reaches each point (shares); 'passAt' the one where it passes through the pillar.
    /// Review, 23 Nov: it turned north over the keep and flew through the keep's stair turret (its cone and flag at the
    /// south-west corner rise 4 m over the old swoop), and it passed above the moon instead of across it. Now it passes
    /// the pillar higher, keeps heading west after it and turns north only beyond the keep's west wall (CheckClearance
    /// measures it against the exterior's stone); the curve is a centripetal Catmull-Rom; the moon crossing is laid out
    /// for where the camera is at that moment (still gliding in from beat 2's shot) and for the body's middle, which
    /// flies above its root (the feet).
    /// </summary>
    private static Vector3[] DragonPath(QuestTitleFx fx, Transform pose, Vector3 crystal, Vector3 lair, float bodyMiddle, out float[] times, out int passAt)
    {
        times = new[] { 0f, 0.11f, 0.26f, 0.38f, 0.48f, 0.65f, 1f };
        passAt = 3;
        QuestCameraMover.TitleShotPose(pose.position, pose.rotation, 3, out Vector3 c, out Quaternion _);
        // Where the camera is as the dragon crosses the moon: on its glide from beat 2's shot (at rest by then) to beat 3's.
        QuestCameraMover.TitleShotPose(pose.position, pose.rotation, 2, out Vector3 c2, out Quaternion _);
        QuestCameraMover.TitleGlide(c2, Vector3.zero, c, QuestCameraMover.TitleShots[3].seconds, times[1] * DragonSeconds, out Vector3 eye, out Vector3 _);
        Vector3 moon = new Vector3(0.956f, 0.242f, 0.169f);
        if (fx.moonDisc != null)
        {
            Vector3 from = fx.moonDisc.parent != null && fx.moonDisc.parent.name == "Sky" ? fx.moonDisc.parent.position : pose.position;
            Vector3 d = fx.moonDisc.position - from;
            if (d.sqrMagnitude > 1f) moon = d.normalized;
        }
        Vector3 Turn(Vector3 dir, float yaw, float pitch) => Quaternion.AngleAxis(yaw, Vector3.up) * Quaternion.AngleAxis(-pitch, Vector3.Cross(Vector3.up, dir).normalized) * dir;
        Vector3 body = Vector3.up * bodyMiddle;       // the sky (and the moon in it) goes with the camera: only its position counts
        Vector3 start = eye + Turn(moon, 13f, 1.5f) * (DragonMoonDistance * 1.06f) - body;
        Vector3 cross = eye + moon * DragonMoonDistance - body;
        // down through the crystal's pillar (south of the keep: only the ward's lower towers are near), on west past
        // the keep, its stair turret 20 m and more to the right, and only beyond the keep's west wall round to the
        // north, climbing over the yard toward the lair. Beat 3's camera stands about as high as the turret's spire, so
        // the spire's tip lies on the picture's horizon: lower (the old 56 m), the dragon passing in front of it seemed
        // to sit on the spire; at 5.5 m over the flag its underside passes about 4 m over the flag in the picture.
        float swoopHeight = QuestLevelLayout.KeepTurretTop + QuestLevelLayout.KeepTurretRoof + 5.5f;
        Vector3 swoop = new Vector3(crystal.x, Mathf.Max(crystal.y + 4f, swoopHeight), crystal.z);
        Vector3 glide = Vector3.Lerp(cross, swoop, 0.5f) + Vector3.up * 14f;
        Vector3 past = new Vector3(-QuestLevelLayout.KeepHalfWidth - 17.5f, swoop.y + 8f, QuestLevelLayout.KeepZ0 - 2f);
        Vector3 toLair = Vector3.ProjectOnPlane(lair - swoop, Vector3.up).normalized;
        Vector3 beyond = swoop + toLair * 85f + new Vector3(-8f, 26f, 0f);
        Vector3 flat = Vector3.ProjectOnPlane(lair - c, Vector3.up).normalized;
        Vector3 away = c + (Quaternion.AngleAxis(-12f, Vector3.up) * flat) * 560f + Vector3.up * 150f;
        return new[] { start, cross, glide, swoop, past, beyond, away };
    }

    /// <summary>The prologue dragon's reach around its root in its flight pose (metres, its scale in): lowest and highest point, widest from the root across.</summary>
    private struct DragonReach
    {
        public float low, high, across;
        public float Middle => (low + high) * 0.5f;
    }

    /// <summary>
    /// The prologue dragon's reach in its flight clip (Fly, else Hover leaned forward as QuestTitleFx flies it),
    /// sampled through the clip and baked; a fallback from the model's rest size if there is no clip.
    /// </summary>
    private static DragonReach Reach(QuestTitleFx fx)
    {
        var reach = new DragonReach { low = -0.5f, high = 4.8f * ProloguedragonScale, across = 7.1f * ProloguedragonScale };
        if (fx.dragon == null || fx.dragonAnimator == null || fx.dragonAnimator.runtimeAnimatorController == null) return reach;
        AnimationClip Clip(string name)
        {
            foreach (AnimationClip c in fx.dragonAnimator.runtimeAnimatorController.animationClips)
            {
                if (c == null) continue;
                string n = c.name;
                int bar = n.LastIndexOf('|');
                if (bar >= 0) n = n.Substring(bar + 1);
                if (n == name) return c;
            }
            return null;
        }
        AnimationClip clip = Clip("Fly");
        bool leaned = clip == null;
        if (clip == null) clip = Clip("Hover");
        if (clip == null) return reach;
        Transform root = fx.dragon;
        GameObject model = fx.dragonAnimator.gameObject;
        Quaternion lean = Quaternion.Euler(leaned ? fx.dragonLean : 0f, 0f, 0f);
        float low = float.PositiveInfinity, high = float.NegativeInfinity, across = 0f;
        var baked = new Mesh();
        const int Samples = 12;
        bool wasActive = root.gameObject.activeSelf;
        root.gameObject.SetActive(true);        // baked while active (Dragon() builds it switched off)
        // Baked at the model's own size and scaled here, as QuestDragonCheck measures it: BakeMesh leaves a parent's
        // scale out, so a bake of the 1.6 times copy measured the dragon at its own size.
        Vector3 modelScale = model.transform.localScale;
        float scale = modelScale.x;
        model.transform.localScale = Vector3.one;
        for (int k = 0; k < Samples; k++)
        {
            clip.SampleAnimation(model, clip.length * k / Samples);
            foreach (Renderer r in fx.dragonRenderers)
            {
                if (r == null) continue;
                Mesh mesh;
                Matrix4x4 m;
                if (r is SkinnedMeshRenderer skinned)
                {
                    if (skinned.sharedMesh == null) continue;
                    skinned.BakeMesh(baked, true);
                    mesh = baked;
                    m = Matrix4x4.TRS(skinned.transform.position, skinned.transform.rotation, Vector3.one);
                }
                else
                {
                    var filter = r.GetComponent<MeshFilter>();
                    if (filter == null || filter.sharedMesh == null) continue;
                    mesh = filter.sharedMesh;
                    m = r.transform.localToWorldMatrix;
                }
                foreach (Vector3 v in mesh.vertices)
                {
                    Vector3 p = lean * root.InverseTransformPoint(m.MultiplyPoint3x4(v));
                    low = Mathf.Min(low, p.y);
                    high = Mathf.Max(high, p.y);
                    across = Mathf.Max(across, new Vector2(p.x, p.z).magnitude);
                }
            }
        }
        Object.DestroyImmediate(baked);
        clip.SampleAnimation(model, 0f);
        model.transform.localScale = modelScale;
        root.gameObject.SetActive(wasActive);
        if (float.IsInfinity(low)) return reach;
        return new DragonReach { low = low * scale, high = high * scale, across = across * scale };
    }

    /// <summary>
    /// The flight must stay clear of the castle (review, 23 Nov: it flew through the keep's stair turret): sampled along
    /// the curve QuestTitleFx flies (QuestTitleFx.PathPoint), the dragon's underside at each point is its lowest point
    /// less what a full bank (35 degrees) lowers a wing at that distance from the root, out to its reach across plus
    /// 1 m (all of it shrinking with the dragon at the end, as QuestTitleFx shrinks it: the time at each point from the
    /// same timing, QuestTitleFx.MonotoneAt); every vertex of the exterior's stone (towers, cones, flag poles, roofs,
    /// the cliff, the mountain, the far range) under it must be at least 1 m lower. Logs the closest call; a warning if
    /// it does not clear.
    /// </summary>
    private static void CheckClearance(QuestTitleFx fx, Transform exterior, DragonReach reach)
    {
        Vector3[] points = fx.dragonPath;
        if (exterior == null || points == null || points.Length < 2 || fx.dragonTimes == null || fx.dragonTimes.Length != points.Length) return;
        int segments = points.Length - 1, Samples = segments * 100;
        const float Margin = 1f;
        float bankDrop = Mathf.Sin(35f * Mathf.Deg2Rad);
        var path = new Vector3[Samples + 1];
        var length = new float[Samples + 1];
        for (int i = 0; i <= Samples; i++)
        {
            path[i] = QuestTitleFx.PathPoint(points, i / (float)Samples);
            if (i > 0) length[i] = length[i - 1] + Vector3.Distance(path[i - 1], path[i]);
        }
        var knots = new float[points.Length];
        for (int i = 0; i < knots.Length; i++) knots[i] = length[i * 100];
        float[] slopes = QuestTitleFx.MonotoneSlopes(fx.dragonTimes, knots);
        // its size at each point: the share of the flight's time when it is there (the length flown is monotone in time)
        var size = new float[Samples + 1];
        for (int i = 0; i <= Samples; i++)
        {
            float lo = 0f, hi = 1f;
            for (int k = 0; k < 30; k++)
            {
                float mid = (lo + hi) * 0.5f;
                if (QuestTitleFx.MonotoneAt(fx.dragonTimes, knots, slopes, mid) < length[i]) lo = mid; else hi = mid;
            }
            size[i] = 1f - QuestEase.Smoothstep((hi - fx.dragonShrinkFrom) / Mathf.Max(1e-3f, 1f - fx.dragonShrinkFrom));
        }
        float lowest = float.PositiveInfinity, radius = reach.across + Margin;
        for (int i = 0; i <= Samples; i++) lowest = Mathf.Min(lowest, path[i].y + reach.low * size[i] - radius * bankDrop);
        // Only what reaches up near the flight's height matters (the keep's top, its turret, the tall towers, the peaks).
        var high = new System.Collections.Generic.List<Vector3>(4096);
        foreach (MeshFilter filter in exterior.GetComponentsInChildren<MeshFilter>(true))
        {
            if (filter.sharedMesh == null || filter.gameObject.layer != ArenaLayers.Architecture) continue;
            if (!filter.sharedMesh.isReadable) { Debug.LogWarning("[QuestTitleBuilder] the prologue dragon's clearance: " + filter.name + " is not readable (left out)"); continue; }
            Matrix4x4 m = filter.transform.localToWorldMatrix;
            foreach (Vector3 v in filter.sharedMesh.vertices)
            {
                Vector3 w = m.MultiplyPoint3x4(v);
                if (w.y + Margin > lowest) high.Add(w);
            }
        }
        float worst = float.PositiveInfinity;
        Vector3 worstAt = Vector3.zero, worstPoint = Vector3.zero;
        for (int i = 0; i <= Samples; i++)
        {
            Vector3 p = path[i];
            float r = reach.across * size[i] + Margin;
            foreach (Vector3 w in high)
            {
                float h = new Vector2(w.x - p.x, w.z - p.z).magnitude;
                if (h >= r) continue;
                float under = p.y + reach.low * size[i] - h * bankDrop;       // the dragon's underside over that point
                float clear = under - (w.y + Margin);
                if (clear < worst) { worst = clear; worstAt = p; worstPoint = w; }
            }
        }
        if (float.IsInfinity(worst))
        {
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "[QuestTitleBuilder] the prologue dragon's flight clears the castle: nothing of it comes within {0:0.0} m across of its path ({1} high points; its reach {2:0.0} m down, {3:0.0} m up, {4:0.0} m across)",
                radius, high.Count, -reach.low, reach.high, reach.across));
            return;
        }
        string line = string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "the prologue dragon's flight: its underside passes {0:0.0} m over the castle at the closest (the point {1} under it at {2}; its reach {3:0.0} m down, {4:0.0} m up, {5:0.0} m across)",
            worst, worstPoint.ToString("F1"), worstAt.ToString("F1"), -reach.low, reach.high, reach.across);
        if (worst >= 0f) Debug.Log("[QuestTitleBuilder] " + line);
        else Debug.LogWarning("[QuestTitleBuilder] " + line + ": IT FLIES THROUGH THE CASTLE (QuestTitleBuilder.DragonPath)");
    }
}
