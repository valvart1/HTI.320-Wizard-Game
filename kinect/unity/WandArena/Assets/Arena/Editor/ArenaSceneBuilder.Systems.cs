using System;
using System.Collections.Generic;
using KinectWand;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.UI;
using WandArena;

// The interactive half of the scene builder: wand input, feedback systems, the effect toolbox (particles,
// cards, lights), the three targets, the wand, the spells and the start fade. The HUD is in
// ArenaSceneBuilder.Hud.cs.
public static partial class ArenaSceneBuilder
{
    private static void Systems(Context c)
    {
        InputAndDiagnostics(c);
        Feedback(c);
        Effects(c);
        Room(c);
        Targets(c);
        Wand(c);
        Spells(c);
        Hud(c);         // ArenaSceneBuilder.Hud.cs
        Audio(c);
        Bootstrap(c);
    }

    // ------------------------------------------------------------------ input

    public static void InputAndDiagnostics(Context c)
    {
        // Wand input: the receiver API from Assets/KinectWand. F1 shows its debug view (ArenaHotkeys).
        GameObject wandObject = Child("KinectWand", null);
        c.wandInput = wandObject.AddComponent<WandInput>();
        c.debugView = wandObject.AddComponent<WandDebugView>();
        c.debugView.enabled = false;

        // Physical feedback: the team's Arduino (LEDs + buzzer) follows every spell. See KinectWand/README.md.
        Child("ArduinoLink", c.systems).AddComponent<ArduinoLink>();
    }

    // ------------------------------------------------------------------ camera and post feedback

    public static void Feedback(Context c)
    {
        var feedback = c.shakePivot.gameObject.AddComponent<CameraFeedback>();
        feedback.viewCamera = c.mainCamera;
        feedback.baseFov = c.mainCamera.fieldOfView;

        Child("HitStop", c.systems).AddComponent<HitStop>();

        var post = c.postParent.gameObject.AddComponent<PostPulse>();
        post.baseVolume = c.volumes["ArenaPost"];
        string[] beats = Enum.GetNames(typeof(PostBeat));
        post.beatVolumes = new Volume[beats.Length];
        for (int i = 0; i < beats.Length; i++) post.beatVolumes[i] = c.volumes[beats[i]];
        c.prewarm.Add(post);
    }

    // ------------------------------------------------------------------ effect toolbox

    /// <summary>Alpha over a particle's life: fades in until 'inEnd', stays, fades out from 'outStart'.</summary>
    public static Gradient Fade(float inEnd, float outStart)
    {
        var gradient = new Gradient();
        var alpha = new List<GradientAlphaKey>();
        if (inEnd > 0f) alpha.Add(new GradientAlphaKey(0f, 0f));
        alpha.Add(new GradientAlphaKey(1f, inEnd));
        if (outStart > inEnd) alpha.Add(new GradientAlphaKey(1f, outStart));
        alpha.Add(new GradientAlphaKey(0f, 1f));
        gradient.SetKeys(new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) }, alpha.ToArray());
        return gradient;
    }

    /// <summary>
    /// One kind of particle for the whole scene: a world-space system that never emits by itself
    /// (FxLibrary.Emit places every particle). gravity: 1 = falls, negative = rises. size0/size1: size factor
    /// at birth and death. atlas: pick one of the four puffs of the 2x2 smoke atlas per particle.
    /// </summary>
    public static ParticleSystem Particles(string name, Transform parent, Material material, int max, float gravity, float drag,
                                            float size0, float size1, Gradient fade, bool atlas, int layer = ArenaLayers.FX)
    {
        GameObject go = Child(name, parent, Vector3.zero, layer);
        var ps = go.AddComponent<ParticleSystem>();
        ParticleSystem.MainModule main = ps.main;
        main.loop = true;
        main.playOnAwake = true;
        main.duration = 5f;
        main.startSpeed = 0f;
        main.startLifetime = 1f;
        main.startSize = 0.1f;
        main.simulationSpace = ParticleSystemSimulationSpace.World;
        main.maxParticles = max;
        main.gravityModifier = gravity;
        main.cullingMode = ParticleSystemCullingMode.AlwaysSimulate;
        ParticleSystem.EmissionModule emission = ps.emission;
        emission.enabled = false;
        ParticleSystem.ShapeModule shape = ps.shape;
        shape.enabled = false;

        if (drag > 0f)
        {
            ParticleSystem.LimitVelocityOverLifetimeModule limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 1000f;        // no speed limit, only drag
            limit.dampen = 0f;
            limit.drag = drag;
            limit.multiplyDragByParticleSize = false;
            limit.multiplyDragByParticleVelocity = false;
        }

        float largest = Mathf.Max(size0, size1);
        ParticleSystem.SizeOverLifetimeModule size = ps.sizeOverLifetime;
        size.enabled = true;
        size.size = new ParticleSystem.MinMaxCurve(largest, AnimationCurve.EaseInOut(0f, size0 / largest, 1f, size1 / largest));

        ParticleSystem.ColorOverLifetimeModule color = ps.colorOverLifetime;
        color.enabled = true;
        color.color = fade;

        if (atlas)
        {
            ParticleSystem.TextureSheetAnimationModule sheet = ps.textureSheetAnimation;
            sheet.enabled = true;
            sheet.numTilesX = 2;
            sheet.numTilesY = 2;
            sheet.animation = ParticleSystemAnimationType.WholeSheet;
            sheet.frameOverTime = new ParticleSystem.MinMaxCurve(0f, 0.999f);   // a random puff, kept for life
            sheet.cycleCount = 1;
        }

        var renderer = go.GetComponent<ParticleSystemRenderer>();
        renderer.sharedMaterial = material;
        renderer.shadowCastingMode = ShadowCastingMode.Off;
        renderer.receiveShadows = false;
        renderer.lightProbeUsage = LightProbeUsage.Off;
        renderer.reflectionProbeUsage = ReflectionProbeUsage.Off;
        return ps;
    }

    /// <summary>Particles bounce on the floor (one plane, no physics scene involved).</summary>
    public static void BounceOnFloor(ParticleSystem ps, Transform floorPlane, float bounce, float dampen)
    {
        ParticleSystem.CollisionModule collision = ps.collision;
        collision.enabled = true;
        collision.type = ParticleSystemCollisionType.Planes;
        collision.mode = ParticleSystemCollisionMode.Collision3D;
        collision.AddPlane(floorPlane);
        collision.bounce = bounce;
        collision.dampen = dampen;
        collision.lifetimeLoss = 0.1f;
        collision.radiusScale = 0.5f;
    }

    public static void Effects(Context c)
    {
        Transform parent = Child("Effects", c.fx).transform;

        var cards = Child("Cards", parent).AddComponent<CardPool>();
        cards.assets = c.assets;
        cards.viewCamera = c.mainCamera;
        cards.capacity = 64;

        // Spell lights: unshadowed point lights that exist from the start (LightPool only moves and dims them).
        var lightPool = Child("SpellLights", parent).AddComponent<LightPool>();
        lightPool.lights = new Light[6];
        for (int i = 0; i < lightPool.lights.Length; i++)
        {
            Light light = PointLight("SpellLight" + i, lightPool.transform, new Vector3(0f, 2f, 6f), 0xFFFFFF, 0f, 5f, 0f);
            light.enabled = false;
            lightPool.lights[i] = light;
        }

        var fx = Child("FxLibrary", parent).AddComponent<FxLibrary>();
        fx.assets = c.assets;
        fx.cards = cards;
        fx.lights = lightPool;
        fx.viewCamera = c.mainCamera;
        c.fxLibrary = fx;
        c.prewarm.Add(fx);

        Transform kinds = Child("Particles", parent).transform;
        Transform floorPlane = Child("FloorPlane", kinds, new Vector3(0f, 0.012f, 0f)).transform;   // +y is the plane normal

        // Sparks: streaks along their velocity, fall, bounce once or twice.
        fx.sparks = Particles("Sparks", kinds, Mat("M_FxSpark"), 500, 1f, 0.5f, 1f, 0.35f, Fade(0f, 0.55f), false);
        var sparkRenderer = fx.sparks.GetComponent<ParticleSystemRenderer>();
        sparkRenderer.renderMode = ParticleSystemRenderMode.Stretch;
        sparkRenderer.velocityScale = 0.045f;
        sparkRenderer.lengthScale = 1.6f;
        sparkRenderer.cameraVelocityScale = 0f;
        BounceOnFloor(fx.sparks, floorPlane, 0.5f, 0.35f);

        // Embers: glowing dots that wander upward.
        fx.embers = Particles("Embers", kinds, Mat("M_FxEmber"), 300, -0.04f, 0.7f, 1f, 0.3f, Fade(0.05f, 0.45f), false);
        ParticleSystem.NoiseModule emberNoise = fx.embers.noise;
        emberNoise.enabled = true;
        emberNoise.strength = 0.35f;
        emberNoise.frequency = 0.9f;
        emberNoise.scrollSpeed = 0.4f;

        fx.motes = Particles("Motes", kinds, Mat("M_FxMote"), 400, 0f, 0.25f, 1f, 0.5f, Fade(0.12f, 0.55f), false);

        // Fire puffs: grow fast, the noise erosion eats them as their alpha falls.
        fx.fire = Particles("Fire", kinds, Mat("M_FxFire"), 60, -0.2f, 2.5f, 0.3f, 1f, Fade(0f, 0f), true);
        fx.smoke = Particles("Smoke", kinds, Mat("M_FxSmoke"), 80, -0.015f, 0.35f, 0.45f, 1f, Fade(0.18f, 0.45f), true);
        fx.dust = Particles("DustPuffs", kinds, Mat("M_FxDustPuff"), 90, 0.02f, 1.6f, 0.4f, 1f, Fade(0.1f, 0.3f), true);
        fx.soot = Particles("Soot", kinds, Mat("M_FxSoot"), 60, -0.03f, 1.5f, 0.5f, 1f, Fade(0.1f, 0.4f), true, ArenaLayers.FXNoReflect);
        foreach (ParticleSystem puffs in new[] { fx.fire, fx.smoke, fx.dust, fx.soot })
        {
            ParticleSystem.RotationOverLifetimeModule turn = puffs.rotationOverLifetime;
            turn.enabled = true;
            turn.z = new ParticleSystem.MinMaxCurve(-0.6f, 0.6f);     // radians per second
        }

        // Debris: small solid chunks (lit by the scene), tumbling, bouncing on the floor.
        fx.debris = Particles("Debris", kinds, Mat("M_Debris"), 90, 1f, 0.05f, 1f, 1f, Fade(0f, 0.9f), false, ArenaLayers.Props);
        ParticleSystem.MainModule debrisMain = fx.debris.main;
        debrisMain.startRotation3D = true;
        ParticleSystem.SizeOverLifetimeModule debrisSize = fx.debris.sizeOverLifetime;
        debrisSize.size = new ParticleSystem.MinMaxCurve(1f, new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.85f, 1f), new Keyframe(1f, 0f)));
        ParticleSystem.RotationOverLifetimeModule tumble = fx.debris.rotationOverLifetime;
        tumble.enabled = true;
        tumble.separateAxes = true;
        tumble.x = new ParticleSystem.MinMaxCurve(-9f, 9f);
        tumble.y = new ParticleSystem.MinMaxCurve(-9f, 9f);
        tumble.z = new ParticleSystem.MinMaxCurve(-9f, 9f);
        var debrisRenderer = fx.debris.GetComponent<ParticleSystemRenderer>();
        debrisRenderer.renderMode = ParticleSystemRenderMode.Mesh;
        debrisRenderer.mesh = MeshAsset("Debris");
        debrisRenderer.alignment = ParticleSystemRenderSpace.World;
        debrisRenderer.enableGPUInstancing = false;
        BounceOnFloor(fx.debris, floorPlane, 0.35f, 0.5f);

        // Shards: glowing hexagons that drift and turn (the shield breaking up, a rune circle shattering).
        fx.shards = Particles("Shards", kinds, Mat("M_FxShard"), 120, 0f, 0.8f, 1f, 0.5f, Fade(0.05f, 0.4f), false);
        ParticleSystem.RotationOverLifetimeModule shardTurn = fx.shards.rotationOverLifetime;
        shardTurn.enabled = true;
        shardTurn.z = new ParticleSystem.MinMaxCurve(-2f, 2f);

        // Scorch marks: a few floor quads, reused.
        var scorches = Child("Scorches", parent).AddComponent<ScorchPool>();
        scorches.cracks = new Renderer[3];
        for (int i = 0; i < scorches.cracks.Length; i++)
            scorches.cracks[i] = Card("ScorchCrack" + i, scorches.transform, Vector3.zero, Quaternion.identity, Vector2.one, Mat("M_ScorchCrack"), ArenaLayers.FloorDecal, true);
        scorches.ferns = new Renderer[2];
        for (int i = 0; i < scorches.ferns.Length; i++)
            scorches.ferns[i] = Card("ScorchFern" + i, scorches.transform, Vector3.zero, Quaternion.identity, Vector2.one, Mat("M_ScorchLichtenberg"), ArenaLayers.FloorDecal, true);
    }

    // ------------------------------------------------------------------ the room's own reactions

    private static void Room(Context c)
    {
        c.room = Child("RoomReactions", c.systems).AddComponent<RoomReactions>();
        c.room.moonBeams = c.moonBeams;
        c.room.moonwellRunes = c.moonwellRunes;
        c.room.warmGlows = c.warmGlows.ToArray();
        c.room.idleSway = new[] { c.idleSway };

        c.grimoire = c.lectern.gameObject.AddComponent<Grimoire>();
        c.grimoire.glyphs = c.grimoireGlyphs;

        var pulse = Child("FloorPulse", c.systems).AddComponent<FloorPulse>();
        pulse.room = c.room;
        pulse.grimoire = c.grimoire;
        pulse.moonwellCentre = ArenaLayout.Moonwell;
    }

    // ------------------------------------------------------------------ targets

    private static void Targets(Context c)
    {
        Transform parent = Child("Targets", c.world).transform;
        Material wood = Mat("M_Wood"), linen = Mat("M_Linen"), iron = Mat("M_Iron"), brass = Mat("M_Brass");

        ArenaTarget knight = Dummy(parent, "DummyA", ArenaLayout.TargetA, "DummyKnight", new[] { wood, linen, iron, brass });
        knight.beamWindowX = -ArenaTextureGen.LancetX;
        knight.debrisColor = new Color(0.55f, 0.42f, 0.3f);

        ArenaTarget scarecrow = Dummy(parent, "DummyC", ArenaLayout.TargetC, "DummyScarecrow", new[] { wood, linen, Mat("M_ClothDark"), brass });
        scarecrow.beamWindowX = ArenaTextureGen.LancetX;
        scarecrow.debrisColor = new Color(0.55f, 0.42f, 0.3f);

        // The bust: the plinth stays put, only the bust rocks and levitates.
        Transform root = Child("BustB", parent, ArenaLayout.TargetB, ArenaLayers.Props).transform;
        MeshObject("Plinth", root, MeshAsset("Plinth"), ArenaLayers.Props, ShadowCastingMode.On, Mat("M_Marble"));
        Transform lift = Child("LiftPart", root, new Vector3(0f, 1.0f, 0f), ArenaLayers.Props).transform;
        Transform rock = Child("RockPivot", lift, Vector3.zero, ArenaLayers.Props).transform;
        Model("marble_bust_01", rock, Vector3.zero, BustYaw, 0.72f, Mat("M_Bust"), ArenaLayers.Props, ShadowCastingMode.On);
        GameObject overlay = Model("marble_bust_01", rock, Vector3.zero, BustYaw, 0.72f, Mat("M_EnergyOverlay"), ArenaLayers.FX, ShadowCastingMode.Off);
        overlay.name = "Overlay";
        Renderer[] overlays = overlay.GetComponentsInChildren<Renderer>();
        foreach (Renderer r in overlays) r.receiveShadows = false;
        var bust = root.gameObject.AddComponent<ArenaTarget>();
        bust.id = "BustB";
        bust.liftPart = lift;
        bust.rockPivot = rock;
        bust.aimPoint = Child("AimPoint", rock, new Vector3(0f, 0.4f, 0f)).transform;
        bust.overlays = overlays;
        bust.beamWindowX = 0f;
        bust.rockPeakDegrees = 6f;
        bust.rockFrequency = 3f;
        bust.debrisColor = new Color(0.85f, 0.86f, 0.9f);

        c.targets = new[] { knight, bust, scarecrow };
    }

    /// <summary>A training dummy: Target > LiftPart > RockPivot > visual + overlay + aim point (see ArenaTarget).</summary>
    private static ArenaTarget Dummy(Transform parent, string id, Vector3 position, string mesh, Material[] materials)
    {
        Transform root = Child(id, parent, position, ArenaLayers.Props).transform;
        // Turned to face the player (the dummy meshes face -z).
        root.localRotation = Quaternion.LookRotation(new Vector3(position.x, 0f, position.z));
        Transform lift = Child("LiftPart", root, Vector3.zero, ArenaLayers.Props).transform;
        Transform rock = Child("RockPivot", lift, Vector3.zero, ArenaLayers.Props).transform;
        MeshObject("Visual", rock, MeshAsset(mesh), ArenaLayers.Props, ShadowCastingMode.On, materials);

        var overlayMaterials = new Material[materials.Length];
        for (int i = 0; i < overlayMaterials.Length; i++) overlayMaterials[i] = Mat("M_EnergyOverlay");
        MeshRenderer overlay = MeshObject("Overlay", rock, MeshAsset(mesh), ArenaLayers.FX, ShadowCastingMode.Off, overlayMaterials);
        overlay.receiveShadows = false;

        var target = root.gameObject.AddComponent<ArenaTarget>();
        target.id = id;
        target.liftPart = lift;
        target.rockPivot = rock;
        target.aimPoint = Child("AimPoint", rock, new Vector3(0f, 1.2f, 0f)).transform;
        target.overlays = new Renderer[] { overlay };
        return target;
    }

    // ------------------------------------------------------------------ wand

    public static LineRenderer Line(string name, Transform parent, Material material, float width, int layer, bool worldSpace = true)
    {
        GameObject go = Child(name, parent, Vector3.zero, layer);
        var line = go.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = worldSpace;
        line.alignment = LineAlignment.View;
        line.textureMode = LineTextureMode.Stretch;
        line.widthMultiplier = width;
        line.numCornerVertices = 2;
        line.numCapVertices = 0;
        line.shadowCastingMode = ShadowCastingMode.Off;
        line.receiveShadows = false;
        line.lightProbeUsage = LightProbeUsage.Off;
        line.positionCount = 0;
        line.enabled = false;
        return line;
    }

    public static void Wand(Context c)
    {
        Transform parent = Child("Wand", null).transform;       // WandRig places its children in world space
        Transform cameraTransform = c.mainCamera.transform;

        MeshRenderer model = MeshObject("WandModel", parent, MeshAsset("Wand"), ArenaLayers.Wand, ShadowCastingMode.Off,
                                        Mat("M_WandWood"), Mat("M_Quartz"), Mat("M_Brass"));
        model.receiveShadows = false;
        Transform tipAnchor = Child("TipAnchor", parent).transform;
        MeshRenderer halo = Card("TipHalo", parent, Vector3.zero, Quaternion.identity, new Vector2(0.1f, 0.1f), Mat("M_FxCardFlat"), ArenaLayers.Wand);
        MeshRenderer streak = Card("TipStreak", parent, Vector3.zero, Quaternion.identity, new Vector2(0.3f, 0.02f), Mat("M_FxStreak"), ArenaLayers.Wand);
        Light tipLight = PointLight("TipLight", parent, Vector3.zero, 0xE6F0FF, 0.6f, 2f, 0f);

        // The room is dark where the player stands: two small lights that reach only the wand
        // (range under 1.5 m, nothing else is that close to the camera) give it a warm side and a cold edge.
        PointLight("WandKeyLight", cameraTransform, new Vector3(0.5f, 0.3f, 0.1f), 0xFFC38A, 0.8f, 1.5f, 0f);
        PointLight("WandRimLight", cameraTransform, new Vector3(-0.25f, 0.35f, 1.0f), 0x9DB8FF, 1.6f, 1.4f, 0f);

        c.wandRig = parent.gameObject.AddComponent<WandRig>();
        c.wandRig.viewCamera = cameraTransform;
        c.wandRig.anchor = c.shoulderAnchor;
        c.wandRig.wandModel = model.transform;
        c.wandRig.tipAnchor = tipAnchor;
        c.wandRig.anchorOffset = c.shoulderAnchor.localPosition;

        c.wandTip = parent.gameObject.AddComponent<WandTip>();
        c.wandTip.rig = c.wandRig;
        c.wandTip.wandRenderer = model;
        c.wandTip.halo = halo;
        c.wandTip.streak = streak;
        c.wandTip.tipLight = tipLight;
        c.wandTip.viewCamera = cameraTransform;
        c.wandTip.assets = c.assets;

        // The gesture ribbon lives in camera space, so camera shake never bends it.
        LineRenderer ribbonLine = Line("GestureRibbon", cameraTransform, Mat("M_FxRibbon"), 0.01f, ArenaLayers.Wand, false);
        ribbonLine.enabled = true;
        ribbonLine.numCapVertices = 2;
        c.ribbon = parent.gameObject.AddComponent<GestureRibbon>();
        c.ribbon.rig = c.wandRig;
        c.ribbon.line = ribbonLine;
        c.ribbon.viewCamera = cameraTransform;

        c.aim = Child("Aim", c.systems).AddComponent<AimService>();
        c.aim.targets = c.targets;
        c.aim.viewCamera = c.mainCamera;
        var cue = c.aim.gameObject.AddComponent<AimCue>();
        cue.aim = c.aim;
        cue.rig = c.wandRig;
        cue.glint = Card("AimGlint", c.fx, new Vector3(0f, 0.02f, 8.2f), Quaternion.identity, new Vector2(0.8f, 0.8f), Mat("M_FxAimGlint"), ArenaLayers.FloorDecal, true);
    }

    // ------------------------------------------------------------------ spells

    private static void Spells(Context c)
    {
        Transform parent = Child("Spells", c.fx).transform;
        Transform cameraTransform = c.mainCamera.transform;

        // ---- charge, glyph, fizzle
        var charge = Child("Charge", parent).AddComponent<ChargeEffect>();
        charge.rig = c.wandRig;
        charge.tip = c.wandTip;
        charge.ribbon = c.ribbon;

        MeshRenderer glyphCard = Card("SpellGlyph", parent, Vector3.zero, Quaternion.identity, new Vector2(0.15f, 0.15f), Mat("M_FxRunes"), ArenaLayers.FXNoReflect);
        var glyph = glyphCard.gameObject.AddComponent<SpellGlyphPop>();
        glyph.rig = c.wandRig;
        glyph.glyph = glyphCard;
        glyph.viewCamera = cameraTransform;
        c.prewarm.Add(glyph);

        var fizzle = Child("Fizzle", parent).AddComponent<FizzleEffect>();
        fizzle.rig = c.wandRig;
        fizzle.tip = c.wandTip;
        fizzle.ribbon = c.ribbon;
        fizzle.glyph = glyph;

        // ---- bolt: two projectiles (a second cast may start while the first still flies)
        var bolt = Child("Bolt", parent).AddComponent<BoltSpell>();
        bolt.rig = c.wandRig;
        bolt.tip = c.wandTip;
        bolt.projectiles = new BoltProjectile[2];
        var tail = new Gradient();
        tail.SetKeys(
            new[] { new GradientColorKey(new Color(1f, 0.96f, 0.84f), 0f), new GradientColorKey(new Color(1f, 0.54f, 0.16f), 0.3f), new GradientColorKey(new Color(0.83f, 0.19f, 0.1f), 1f) },
            new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.7f, 0.4f), new GradientAlphaKey(0f, 1f) });
        for (int i = 0; i < bolt.projectiles.Length; i++)
        {
            GameObject go = Child("BoltProjectile" + i, bolt.transform, new Vector3(0f, 1.5f, 3f), ArenaLayers.FX);
            var trail = go.AddComponent<TrailRenderer>();
            trail.sharedMaterial = Mat("M_FxTrail");
            trail.time = 0.45f;
            trail.widthMultiplier = 0.24f;
            trail.widthCurve = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.25f, 0.6f), new Keyframe(1f, 0f));
            trail.colorGradient = tail;
            trail.minVertexDistance = 0.08f;
            trail.alignment = LineAlignment.View;
            trail.textureMode = LineTextureMode.Stretch;
            trail.numCapVertices = 2;
            trail.shadowCastingMode = ShadowCastingMode.Off;
            trail.receiveShadows = false;
            trail.emitting = false;
            var projectile = go.AddComponent<BoltProjectile>();
            projectile.trail = trail;
            projectile.head = Card("Head", go.transform, Vector3.zero, Quaternion.identity, new Vector2(0.4f, 0.4f), Mat("M_FxCard"));
            projectile.flare = Card("Flare", go.transform, Vector3.zero, Quaternion.identity, Vector2.one, Mat("M_FxStar"));
            projectile.viewCamera = cameraTransform;
            bolt.projectiles[i] = projectile;
        }
        c.prewarm.Add(bolt);

        // ---- lightning: every bolt is a pair of camera-facing ribbons (white core, violet halo)
        var lightning = Child("Lightning", parent).AddComponent<LightningSpell>();
        Transform lines = lightning.transform;
        Material core = Mat("M_FxLightningCore"), haloMaterial = Mat("M_FxLightningHalo");
        lightning.rig = c.wandRig;
        lightning.tip = c.wandTip;
        lightning.aim = c.aim;
        lightning.beamHalo = Line("BeamHalo", lines, haloMaterial, 0.5f, ArenaLayers.FX);
        lightning.beamCore = Line("BeamCore", lines, core, 0.07f, ArenaLayers.FX);
        lightning.wandHalo = Line("WandHalo", lines, haloMaterial, 0.3f, ArenaLayers.FX);
        lightning.wandCore = Line("WandCore", lines, core, 0.045f, ArenaLayers.FX);
        // The wand's arc starts half a metre from the camera: thin there, full width at the target.
        lightning.wandHalo.widthCurve = AnimationCurve.EaseInOut(0f, 0.06f, 1f, 1f);
        lightning.wandCore.widthCurve = AnimationCurve.EaseInOut(0f, 0.2f, 1f, 1f);
        lightning.branches = new LineRenderer[3];
        for (int i = 0; i < 3; i++) lightning.branches[i] = Line("Branch" + i, lines, core, 0.03f, ArenaLayers.FX);
        lightning.chains = new LineRenderer[2];
        for (int i = 0; i < 2; i++) lightning.chains[i] = Line("Chain" + i, lines, core, 0.035f, ArenaLayers.FX);
        lightning.tipArcs = new LineRenderer[2];
        for (int i = 0; i < 2; i++) lightning.tipArcs[i] = Line("TipArc" + i, lines, core, 0.006f, ArenaLayers.FXNoReflect);
        lightning.windowY = ArenaTextureGen.RoseY + 0.6f;
        c.prewarm.Add(lightning);

        // ---- shield: a dome around the player, seen from inside
        var shield = Child("Shield", parent).AddComponent<ShieldSpell>();
        MeshRenderer dome = MeshObject("Dome", shield.transform, MeshAsset("Dome"), ArenaLayers.FXNoReflect, ShadowCastingMode.Off, Mat("M_ShieldDome"));
        dome.receiveShadows = false;
        shield.rig = c.wandRig;
        shield.tip = c.wandTip;
        shield.ribbon = c.ribbon;
        shield.viewCamera = c.mainCamera;
        shield.dome = dome;
        shield.wisp = Card("Wisp", shield.transform, new Vector3(0f, 1f, 6f), Quaternion.identity, new Vector2(0.35f, 0.35f), Mat("M_FxCard"));
        c.prewarm.Add(shield);

        // ---- levitate
        var levitate = Child("Levitate", parent).AddComponent<LevitateSpell>();
        levitate.rig = c.wandRig;
        levitate.tip = c.wandTip;
        levitate.aim = c.aim;
        levitate.tether = Line("Tether", levitate.transform, Mat("M_FxRibbon"), 0.03f, ArenaLayers.FX);
        c.prewarm.Add(levitate);

        // ---- the director: WandInput's events -> the effects above
        c.director = Child("SpellDirector", c.systems).AddComponent<SpellDirector>();
        c.director.assets = c.assets;
        c.director.room = c.room;
        c.director.aim = c.aim;
        c.director.charge = charge;
        c.director.ribbon = c.ribbon;
        c.director.glyph = glyph;
        c.director.bolt = bolt;
        c.director.shield = shield;
        c.director.lightning = lightning;
        c.director.levitate = levitate;
        c.director.fizzle = fizzle;
    }

    // ------------------------------------------------------------------ audio

    public static AudioSource Source(string name, Transform parent, float spatialBlend)
    {
        var source = Child(name, parent).AddComponent<AudioSource>();
        source.playOnAwake = false;
        source.spatialBlend = spatialBlend;         // 0 = plain stereo, 1 = fully positioned in the room
        source.rolloffMode = AudioRolloffMode.Linear;
        source.minDistance = 4f;
        source.maxDistance = 45f;
        source.dopplerLevel = 0f;
        return source;
    }

    public static void Audio(Context c)
    {
        // In the middle of the nave, so the reverb zone covers the whole room.
        GameObject root = Child("Audio", null, new Vector3(0f, 2f, 8f));
        var audio = root.AddComponent<ArenaAudio>();
        audio.voices = new AudioSource[8];
        for (int i = 0; i < audio.voices.Length; i++) audio.voices[i] = Source("Voice" + i, root.transform, 0.6f);
        string[] loops = Enum.GetNames(typeof(SfxLoop));
        audio.loops = new AudioSource[loops.Length];
        for (int i = 0; i < loops.Length; i++) audio.loops[i] = Source(loops[i], root.transform, 0f);
        audio.ambience = Source("Ambience", root.transform, 0f);

        var reverb = root.AddComponent<AudioReverbZone>();
        reverb.reverbPreset = AudioReverbPreset.StoneCorridor;
        reverb.minDistance = 40f;
        reverb.maxDistance = 60f;
    }

    // ------------------------------------------------------------------ start-up

    public static void Bootstrap(Context c)
    {
        var diagnostics = Child("Diagnostics", c.systems).AddComponent<ArenaDiagnostics>();

        var hotkeys = Child("Hotkeys", c.systems).AddComponent<ArenaHotkeys>();
        hotkeys.debugView = c.debugView;
        hotkeys.hud = c.hudCanvas;
        QuitHint(hotkeys);   // ArenaSceneBuilder.Hud.cs

        // Black full-screen image for the start fade, on its own canvas above everything.
        GameObject fadeCanvas = Child("FadeCanvas", null);
        var canvas = fadeCanvas.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 100;
        var fade = Child("Fade", fadeCanvas.transform).AddComponent<Image>();
        fade.color = Color.black;
        fade.raycastTarget = false;
        RectTransform rect = fade.rectTransform;
        rect.anchorMin = Vector2.zero;
        rect.anchorMax = Vector2.one;
        rect.offsetMin = rect.offsetMax = Vector2.zero;

        var bootstrap = Child("Bootstrap", c.systems).AddComponent<ArenaBootstrap>();
        bootstrap.diagnostics = diagnostics;
        bootstrap.room = c.room;
        bootstrap.fadeImage = fade;
        bootstrap.prewarm = c.prewarm.ToArray();
    }
}
