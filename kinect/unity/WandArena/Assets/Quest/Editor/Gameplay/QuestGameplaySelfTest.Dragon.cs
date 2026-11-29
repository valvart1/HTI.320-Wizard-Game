using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using WandArena;
using WandQuest;
using Object = UnityEngine.Object;

/// <summary>
/// The big dragon's self test (QUEST-SPEC-ACTS-2-3.md 5.0-5.4, 8.2, 8.7; b2w:gp-dragon): its timing as plain functions
/// (the breath's wind-up, fire, landing and hold; the dive's circling, wind-up, dive and keep window; the portcullis'
/// Death after the slam; Downed's heave), the key times in the rows against Dragon.clips.json, the moving target's
/// latch (QuestAim: the dive judged where the head was when the gesture began), and the 7 m rule on every flight
/// path (the arrival, the climb, the circling, the dive from anywhere on its circle with the Dive pose's forward
/// reach, the pull-up and the climb back to any variant, the veer and the crash with the camera walking to the
/// gatehouse, and the fight plan's rise and veer from the ground: BossRise):
/// first with a stick-figure of the dragon (snout, horns, wingtips, tail), then, when Dragon.fbx imports, with every
/// vertex of the real mesh in every frame of the clip each path plays. The layout is the scene's (Quest.unity's
/// stations and anchors) when the scene exists, else the grey box's numbers.
///   -executeMethod QuestGameplaySelfTest.RunDragon   (alone), or DragonBoss() from RunChecks.
/// </summary>
public static partial class QuestGameplaySelfTest
{
    [MenuItem("Wizard Quest/Gameplay Self Test (dragon)")]
    public static void RunDragon()
    {
        ArenaBuild.Steps(() =>
        {
            passed = 0;
            Failures.Clear();
            dragonStrict = true;
            try { DragonBoss(); }
            finally { dragonStrict = false; }
            string summary = string.Format(CultureInfo.InvariantCulture, "[QuestSelfTest] dragon: {0} check(s) passed, {1} failed", passed, Failures.Count);
            if (Failures.Count > 0) throw new InvalidOperationException(summary + ":\n  " + string.Join("\n  ", Failures));
            Debug.Log(summary);
        });
    }

    /// <summary>
    /// RunDragon fails on the clearance of the castle; the main self test (RunChecks) logs it as a warning, since only
    /// LEVEL's anchors and geometry can fix it and it should not stop everyone else's checks meanwhile.
    /// </summary>
    private static bool dragonStrict;

    private static void DragonBoss()
    {
        var table = ScriptableObject.CreateInstance<QuestSpellTable>();
        try
        {
            BossTiming(table);
            FightRules(table);           // QuestGameplaySelfTest.Fight.cs (phase 3, the long fight)
            BossKeyTimes(table);
            MovingLatch();
            BossLayout layout = BossLayout.Load(table);
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[QuestSelfTest] dragon: layout from {0}: yard station {1}, gatehouse station {2}, sky {3}{11}, land {4} (yaw {5:0}), pull-up {6}, crash {7} (yaw {8:0}), dive start {9}, {10} orbit point(s)",
                layout.source, layout.yard, layout.gatehouse, layout.sky, layout.land, layout.landRot.eulerAngles.y, layout.pullUp, layout.crash,
                layout.crashRot.eulerAngles.y, layout.diveStart, layout.orbit.Count, layout.hasPass ? " through " + layout.pass : ""));
            BossPaths(table, layout);
            BossRise(table, layout);
            BossMesh(table, layout);
        }
        finally
        {
            Object.DestroyImmediate(table);
        }
    }

    // ---------------------------------------------------------------- timing

    private static void BossTiming(QuestSpellTable table)
    {
        QuestStageEntry fire = table.Stage(QuestStage.DragonFire), armour = table.Stage(QuestStage.DragonArmour);
        QuestStageEntry dive = table.Stage(QuestStage.DragonDive), port = table.Stage(QuestStage.DragonPortcullis);
        Check(fire != null && armour != null && dive != null && port != null && fire.usesDragon && armour.usesDragon && dive.usesDragon && port.usesDragon,
              "dragon: the four boss rows exist and play the dragon");
        if (fire == null || dive == null || port == null) return;

        // The breath (5.1): the wind-up is FireBreath up to fireFrom: 1.2 s, 2.4 s at the Hint speed (the inhale at half speed).
        Check(Near(QuestAttackTiming.WindUpSeconds(fire, false), 1.2f) && Near(QuestAttackTiming.WindUpSeconds(fire, true), 2.4f) &&
              Near(QuestDragonFlight.InhaleSpeed(fire, false), 1f) && Near(QuestDragonFlight.InhaleSpeed(fire, true), 0.5f),
              "dragon: the breath's wind-up is the inhale up to fireFrom: 1.2 s at speed 1, 2.4 s at half speed");
        // Its flames reach the ward 0.6 s before the fire stops: 1.4 s after the fire starts (2.0 s of fire).
        float launch = 10f, windUp = launch - 1.2f, lands = launch + QuestDragonFlight.BreathLandsAfter(fire, false);
        Check(Near(QuestDragonFlight.BreathLandsAfter(fire, false), 1.4f) && Near(QuestAttackTiming.FlightSeconds(fire, false), 2f) && Near(fire.rest, 2.5f),
              "dragon: unanswered, the flames reach the ward 1.4 s into the 2.0 s of fire (0.6 s before it stops); the next breath 2.5 s after");
        float hold = QuestAttackTiming.HoldUntil(lands, fire.holdMax, false);
        Check(QuestAttackTiming.Classify(launch + 0.3f, windUp, launch, hold, fire.keepBefore) == QuestWindow.Flight &&
              Near(QuestAttackTiming.TurnBackAt(QuestWindow.Flight, launch + 0.3f, launch, fire.keptDelay), launch + 0.3f),
              "dragon: a circle whose result comes 0.3 s after the fire starts turns it back at once");
        Check(QuestAttackTiming.Classify(windUp + 0.2f, windUp, launch, hold, fire.keepBefore) == QuestWindow.WindUp &&
              Near(QuestAttackTiming.TurnBackAt(QuestWindow.WindUp, windUp + 0.2f, launch, fire.keptDelay), launch + 0.5f),
              "dragon: a result in the inhale turns the fire back 0.5 s after it starts");
        Check(QuestAttackTiming.Classify(windUp - 1.4f, windUp, launch, hold, fire.keepBefore) == QuestWindow.Keep &&
              QuestAttackTiming.Classify(lands + 0.05f, windUp, launch, hold, fire.keepBefore) == QuestWindow.Closed,
              "dragon: a result 1.4 s before the inhale is kept; one after the flames reached the ward does not answer");
        float held = QuestAttackTiming.HoldUntil(lands, fire.holdMax, true);
        Check(Near(held, lands + 2.5f) && QuestAttackTiming.Classify(lands + 2.4f, windUp, launch, held, fire.keepBefore) == QuestWindow.Flight &&
              QuestDragonFlight.HoldSpeed * 2.5f + 1.2f + 1.4f <= fire.dragon.breathFireTo,
              "dragon: a gesture under way holds the breath's shimmer up to 2.5 s, the fire still pouring (sustain at 0.2) when the hold ends");
        Check(QuestAttackTiming.Slow(true, fire.firstAtHintSpeed, false, QuestHelp.None) && QuestAttackTiming.Slow(false, true, true, QuestHelp.None) &&
              QuestAttackTiming.Slow(false, true, false, QuestHelp.Hint) && !QuestAttackTiming.Slow(false, true, false, QuestHelp.None),
              "dragon: the first breath and dive of a run, every one after a miss and every one from Hint on come at the Hint speed");

        // The dive (5.3): it circles 4 s: Busy 2.5 s, then 1.5 s in which a cast is kept; the bank 1.0 s; the dive 3.0 s, 4.5 s slow.
        float start = 20f, due = start + dive.circleSeconds;
        Check(Near(dive.circleSeconds, 4f) && Near(dive.busyCircleSeconds, 2.5f) && Near(dive.circleSeconds - dive.busyCircleSeconds, dive.keepBefore) &&
              QuestDragonFlight.CircleWindow(start + 2.4f, due, dive.keepBefore) == QuestWindow.Closed &&
              QuestDragonFlight.CircleWindow(start + 2.6f, due, dive.keepBefore) == QuestWindow.Keep &&
              QuestDragonFlight.CircleWindow(start + 0.5f, due, dive.keepBefore) == QuestWindow.Closed,
              "dragon: while it circles a cast is Busy for 2.5 s and kept in the last 1.5 s before its wind-up");
        Check(Near(QuestAttackTiming.WindUpSeconds(dive, false), 1f) && Near(QuestAttackTiming.FlightSeconds(dive, false), 3f) &&
              Near(QuestAttackTiming.FlightSeconds(dive, true), 4.5f) && Near(dive.rest, 4f),
              "dragon: the bank 1.0 s, the dive 3.0 s (4.5 s at the Hint speed), the next dive 4 s after a pull-up");
        float dl = 30f, dland = dl + 3f;
        Check(QuestAttackTiming.Classify(dl + 1f, dl - 1f, dl, dland, dive.keepBefore) == QuestWindow.Flight &&
              QuestAttackTiming.Classify(dland + 0.1f, dl - 1f, dl, dland, dive.keepBefore) == QuestWindow.Closed &&
              QuestAttackTiming.Classify(dland + 2f, dl - 1f, dl, QuestAttackTiming.HoldUntil(dland, dive.holdMax, true), dive.keepBefore) == QuestWindow.Flight,
              "dragon: a thrust 1.0 s into the dive answers it; after the pull-up it does not, unless a gesture under way held it there");

        // The portcullis (5.4): it lands 1.7 s after the success (FX: the chain breaks 1.05, it hangs 0.15, falls 0.5); Death then; one heave in 6 s.
        Check(Near(QuestDragonFlight.DyingAfter(port), 1.7f) && Near(QuestDragonFlight.DyingAfter(port) + QuestDragon.ClipLength("Death"), port.successSeconds),
              "dragon: Death starts when the portcullis lands, 1.7 s after the success, and ends with the stage's 5.3 s");
        PortcullisFxLands(port);
        Check(Near(QuestDragonFlight.HeaveSpeed(port), 0.5f) && Near(QuestDragon.ClipLength("Downed") / QuestDragonFlight.HeaveSpeed(port), port.heaveSeconds),
              "dragon: Downed plays at 0.5, so one heave takes the row's 6 s");
        // The breathers between the yard's phases are the fight plan's (QuestFightPlan.reactSeconds); before the gatehouse
        // there is none: the walk starts with the last yard phase's success (0.1 s).
        QuestFightPlan plan = QuestFightPlan.Default;
        QuestStage[] yard = plan.Played(QuestFightPlan.Stages);
        bool breathers = Near(fire.landsBeforeFireEnds, 0.6f) && plan.reactSeconds >= QuestFightPlan.MinReact && plan.reactSeconds <= QuestFightPlan.MaxReact;
        for (int i = 0; i + 1 < yard.Length; i++)
        {
            QuestStageEntry row = table.Stage(yard[i]);
            breathers &= row != null && (yard[i + 1] == QuestStage.DragonPortcullis
                ? Near(row.successSeconds, 0.1f) && Near(row.reactSeconds, 0f)
                : Near(row.reactSeconds, plan.reactSeconds));
        }
        Check(breathers, "dragon: the breathers " + plan.reactSeconds + " s between the default plan's yard phases (stunned, the take-off, the crash-landing), " +
              "the walk to the gatehouse starts with " + yard[yard.Length - 2] + "'s success");
        Check(QuestDragon.Loops("Hover") && QuestDragon.Loops("Dive") && QuestDragon.Loops("Downed") && !QuestDragon.Loops("Crash") && !QuestDragon.Loops("Roar"),
              "dragon: Hover, Dive and Downed loop; Crash and Roar do not");
        // The view follows the boss up (QuestDragon.Look): the chest's elevation above lookFromDegrees, at most lookMaxDegrees.
        Check(Near(QuestDragonFlight.Elevation(Vector3.zero, new Vector3(3f, 5f, 4f)), 45f) && Near(QuestDragonFlight.LookUp(2f, LookFrom, LookMax), 0f) &&
              Near(QuestDragonFlight.LookUp(14f, LookFrom, LookMax), 10f) && Near(QuestDragonFlight.LookUp(40f, LookFrom, LookMax), LookMax),
              "dragon: the view tilts up by the boss's chest elevation above " + LookFrom + " degrees, at most " + LookMax);
        Check(Near(QuestDragonFlight.Bearing(Vector3.zero, 0f, new Vector3(1f, 3f, 1f)), 45f) && Near(QuestDragonFlight.Bearing(Vector3.zero, 90f, new Vector3(0f, 0f, 1f)), -90f) &&
              Near(QuestDragonFlight.LookSide(10f, LookSideFrom, 30f), 0f) && Near(QuestDragonFlight.LookSide(-40f, LookSideFrom, 30f), -18f) &&
              Near(QuestDragonFlight.LookSide(80f, LookSideFrom, 30f), 30f) && Near(QuestDragonFlight.LookSide(80f, LookSideFrom, 0f), 0f),
              "dragon: the view turns toward the boss by its bearing beyond " + LookSideFrom + " degrees either side, at most lookSideMaxDegrees");
    }

    /// <summary>
    /// FX's portcullis (decision 48: Disintegration breaks its chain) lands on Death's first frame: a fresh
    /// QuestPortcullisFx's breakSeconds + hangSeconds + slamSeconds equal DyingAfter (1.7 s). Read by reflection,
    /// so this file still compiles in a copy without FX's folders; there the check says so and passes.
    /// </summary>
    private static void PortcullisFxLands(QuestStageEntry port)
    {
        Type fxType = null;
        foreach (System.Reflection.Assembly assembly in AppDomain.CurrentDomain.GetAssemblies())
            if ((fxType = assembly.GetType("WandQuest.QuestPortcullisFx")) != null) break;
        if (fxType == null)
        {
            Check(true, "dragon: no QuestPortcullisFx in this copy (FX's folders left out): its 1.7 s is not measured");
            return;
        }
        var probe = new GameObject("PortcullisFxProbe") { hideFlags = HideFlags.HideAndDontSave };
        try
        {
            Component fx = probe.AddComponent(fxType);
            float Seconds(string field) => fxType.GetField(field) != null ? (float)fxType.GetField(field).GetValue(fx) : float.NaN;
            float breaks = Seconds("breakSeconds"), hang = Seconds("hangSeconds"), slam = Seconds("slamSeconds");
            string what = string.Format(CultureInfo.InvariantCulture,
                                        "dragon: FX's portcullis lands on Death's first frame: the chain breaks {0:0.00} s + it hangs {1:0.00} s + it falls {2:0.00} s = DyingAfter {3:0.00} s",
                                        breaks, hang, slam, QuestDragonFlight.DyingAfter(port));
            Check(Near(breaks + hang + slam, QuestDragonFlight.DyingAfter(port)), what);
            Debug.Log("[QuestSelfTest] measured: " + what);
        }
        finally
        {
            Object.DestroyImmediate(probe);
        }
    }

    /// <summary>The key times the boss reads from its rows equal Dragon.clips.json (the one source, 6.2).</summary>
    private static void BossKeyTimes(QuestSpellTable table)
    {
        string path = Path.Combine(Application.dataPath, "Quest/Art/Dragon/Dragon.clips.json");
        if (!File.Exists(path))
        {
            Check(true, "dragon: no Dragon.clips.json (the grey box's contract lengths only)");
            return;
        }
        string json = File.ReadAllText(path);
        float Key(string clip, string key)
        {
            Match m = Regex.Match(json, "\"name\"\\s*:\\s*\"" + clip + "\"[\\s\\S]*?\"keyTimes\"\\s*:\\s*\\{([^}]*)\\}");
            if (!m.Success) return float.NaN;
            Match k = Regex.Match(m.Groups[1].Value, "\"" + key + "\"\\s*:\\s*([-0-9.]+)");
            return k.Success ? float.Parse(k.Groups[1].Value, CultureInfo.InvariantCulture) : float.NaN;
        }
        foreach (QuestStage s in new[] { QuestStage.DragonFire, QuestStage.DragonArmour, QuestStage.DragonDive, QuestStage.DragonPortcullis })
        {
            QuestDragonTimes t = table.Stage(s).dragon;
            bool ok = Near(t.landTouchdownAt, Key("Land", "touchdownAt"), 0.034f) && Near(t.takeOffAirborneAt, Key("TakeOff", "airborneAt"), 0.034f) &&
                      Near(t.breathFireFrom, Key("FireBreath", "fireFrom"), 0.034f) && Near(t.breathFireTo, Key("FireBreath", "fireTo"), 0.034f) &&
                      Near(t.roarFrom, Key("Roar", "roarFrom"), 0.034f) && Near(t.roarTo, Key("Roar", "roarTo"), 0.034f) &&
                      Near(t.crashImpactAt, Key("Crash", "impactAt"), 0.034f) && Near(t.crashRestAt, Key("Crash", "restAt"), 0.034f) &&
                      Near(t.deathStillFrom, Key("Death", "stillFrom"), 0.034f) && Near(t.animatorSpeed, 1f);
            Check(ok, "dragon: " + s + "'s key times (touchdown, airborne, fire, roar, crash, still) equal Dragon.clips.json, speed 1");
        }
    }

    /// <summary>QuestAim's latch for a moving target: the dive is judged where the head was when the gesture began (2.4, 8.2).</summary>
    private static void MovingLatch()
    {
        var cameraObject = new GameObject("SelfTestDiveCamera");
        var headObject = new GameObject(QuestNames.DragonHead);
        var breathObject = new GameObject(QuestNames.DragonBreath);
        try
        {
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.transform.SetPositionAndRotation(QuestGreybox.StationYard, Quaternion.Euler(-8f, 0f, 0f));
            camera.fieldOfView = 58f;
            camera.aspect = 16f / 9f;
            QuestTarget head = headObject.AddComponent<QuestTarget>();
            head.id = QuestNames.DragonHead;
            head.stage = QuestStage.DragonDive;
            head.aimRadius = 4f;
            QuestTarget breath = breathObject.AddComponent<QuestTarget>();
            breath.id = QuestNames.DragonBreath;
            breath.noAim = true;
            Check(QuestAim.JudgedAtLatch(head) && !QuestAim.JudgedAtLatch(breath), "aim: the diving head is judged at the latch; the breath (noAim) counts anywhere");

            // The head at the gesture's start, 1.0 s into the dive, and 0.8 s later when the result arrives.
            Vector3 atStart = QuestDragonFlight.DivePoint(new Vector3(0f, 19f, 107f), QuestGreybox.DragonPullUpAt, QuestGreybox.StationYard, 0.26f) + new Vector3(0f, 2f, -4f);
            Vector3 atResult = QuestDragonFlight.DivePoint(new Vector3(0f, 19f, 107f), QuestGreybox.DragonPullUpAt, QuestGreybox.StationYard, 0.74f) + new Vector3(0f, 2f, -4f);
            Vector3 v = camera.WorldToViewportPoint(atStart);
            var pointer = new Vector2(v.x, v.y);
            Check(QuestAim.DistanceUnits(camera, pointer, atStart, head.aimRadius, 0.12f) <= 1f,
                  "aim: the pointer on the head when the gesture began is on the target (4.0 m round the head)");
            // 3.5 m beside the head at the start still counts (the radius); 7 m beside does not.
            Vector3 beside = camera.WorldToViewportPoint(atStart + camera.transform.right * 3.5f), far = camera.WorldToViewportPoint(atStart + camera.transform.right * 9f);
            Check(QuestAim.DistanceUnits(camera, new Vector2(beside.x, beside.y), atStart, head.aimRadius, 0f) <= 1f &&
                  QuestAim.DistanceUnits(camera, new Vector2(far.x, far.y), atStart, head.aimRadius, 0.12f) > 1f,
                  "aim: 3.5 m beside the head counts, 9 m beside it does not (OffTarget)");
            // Measured against where the head has flown by the result, the same pointer would miss: the latch decides.
            Check(Vector3.Distance(atStart, atResult) > 4f, "aim: the head moves more than its radius between the gesture's start and its result (" +
                  Vector3.Distance(atStart, atResult).ToString("0.0", CultureInfo.InvariantCulture) + " m)");
        }
        finally
        {
            Object.DestroyImmediate(cameraObject);
            Object.DestroyImmediate(headObject);
            Object.DestroyImmediate(breathObject);
        }
    }

    // ---------------------------------------------------------------- the layout

    private class BossLayout
    {
        public string source = "the grey box's numbers";
        public Vector3 yard = QuestGreybox.StationYard, gatehouse = QuestGreybox.StationGatehouse;
        public Vector3 sky = new Vector3(0f, 30f, 100f), land = QuestGreybox.DragonLandAt, pullUp = QuestGreybox.DragonPullUpAt, crash = QuestGreybox.DragonCrashAt;
        public Quaternion landRot = Quaternion.Euler(0f, 180f, 0f), crashRot = Quaternion.identity;
        // The arrival's pass point under DragonSky (QuestDragonFlight.ArrivalPassName: the hole it smashes in the yard's
        // right-hand wall), its heading there; none in the grey box.
        public bool hasPass;
        public Vector3 pass, passHeading = Vector3.forward;

        /// <summary>The arrival at s (QuestDragon.Boss.cs: through the pass point when there is one).</summary>
        public Vector3 Arrival(float s) => hasPass ? QuestDragonFlight.ArrivalPoint(sky, pass, passHeading, land, s) : QuestDragonFlight.ArrivalPoint(sky, land, s);

        /// <summary>The arrival's tangent at s.</summary>
        public Vector3 ArrivalDirection(float s) =>
            hasPass ? QuestDragonFlight.ArrivalTangent(sky, pass, passHeading, land, s) : QuestDragonFlight.ArrivalTangent(sky, land, s);

        /// <summary>Seconds into the arrival (of its 2.4) at which it spreads its wings past the pass (QuestDragon.UpdateApproach); infinity without a pass.</summary>
        public float UnfoldAt()
        {
            if (!hasPass) return float.PositiveInfinity;
            for (int i = 0; i <= 480; i++)
                if (Vector3.Dot(Arrival(QuestDragonFlight.Ease(i / 480f)) - pass, passHeading.normalized) >= QuestDragonFlight.ArrivalUnfoldPast) return i / 480f * 2.4f;
            return float.PositiveInfinity;
        }
        public Vector3 diveStart = new Vector3(0f, 20f, 107f);
        public List<Vector3> orbit = new List<Vector3>();
        // The shut portcullis (PortcullisDown: its root at the rectangle's middle, the plane its local x-y) and its size.
        public bool hasPortcullis;
        public Vector3 portcullisDown;
        public Quaternion portcullisRot = Quaternion.identity;
        public Vector2 portcullisSize = new Vector2(5f, 6f);
        // The yard's solid architecture (Room6_Yard's renderers on the Architecture layer: walls, gatehouse, cliff).
        public List<(Mesh mesh, Vector3 position, Quaternion rotation, Vector3 scale, string name)> solids =
            new List<(Mesh, Vector3, Quaternion, Vector3, string)>();
        // The portcullis' holding chain and its winch (decision 48; Room6_Yard/PortcullisChains and PortcullisWinch, on the
        // Props layer, so the clearance above does not see them): each renderer's world bounds, the overlay copies left out.
        public List<(string name, Bounds bounds)> winch = new List<(string, Bounds)>();
        // The view from the yard's station (the circling must be seen): its rotation and the camera's vertical field of view.
        public Quaternion yardRot = Quaternion.Euler(8f, 0f, 0f);
        public float fov = 60f;

        /// <summary>A copy with another circle (8 points round 'centre') and dive start: for proposing a circle to LEVEL.</summary>
        public BossLayout WithOrbit(Vector3 centre, float radius, Vector3 start, string what)
        {
            var copy = (BossLayout)MemberwiseClone();
            copy.orbit = new List<Vector3>();
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                copy.orbit.Add(centre + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * radius);
            }
            copy.diveStart = start;
            copy.source = source + " with " + what;
            return copy;
        }

        /// <summary>The scene's stations and anchors when Quest.unity exists (opened additively, closed again), else the grey box's.</summary>
        public static BossLayout Load(QuestSpellTable table)
        {
            var layout = new BossLayout();
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                layout.orbit.Add(new Vector3(Mathf.Sin(a) * 9f, 19f, 98f + Mathf.Cos(a) * 9f));
            }
            if (!File.Exists(Path.Combine(Path.GetDirectoryName(Application.dataPath), ArenaBuild.QuestScenePath))) return layout;
            Scene open = SceneManager.GetSceneByPath(ArenaBuild.QuestScenePath);
            bool opened = false;
            try
            {
                if (!open.IsValid() || !open.isLoaded)
                {
                    open = EditorSceneManager.OpenScene(ArenaBuild.QuestScenePath, OpenSceneMode.Additive);
                    opened = true;
                }
                QuestLevel level = null;
                foreach (GameObject root in open.GetRootGameObjects())
                {
                    level = root.GetComponentInChildren<QuestLevel>(true);
                    if (level != null) break;
                }
                if (level == null) return layout;
                QuestStageEntry fire = table.Stage(QuestStage.DragonFire), port = table.Stage(QuestStage.DragonPortcullis);
                Transform Station(int i) => i >= 0 && i < level.stations.Length ? level.stations[i] : null;
                if (Station(fire.station) != null) { layout.yard = Station(fire.station).position; layout.yardRot = Station(fire.station).rotation; }
                foreach (GameObject root in open.GetRootGameObjects())
                    foreach (Transform rig in root.GetComponentsInChildren<Transform>(true))
                    {
                        Camera cam = rig.name == QuestNames.CameraRig ? rig.GetComponentInChildren<Camera>(true) : null;
                        if (cam != null) layout.fov = cam.fieldOfView;
                    }
                if (Station(port.station) != null) layout.gatehouse = Station(port.station).position;
                Transform t;
                if ((t = level.Anchor(QuestNames.DragonSky)) != null)
                {
                    layout.sky = t.position;
                    Transform pass = t.Find(QuestDragonFlight.ArrivalPassName);
                    if (pass != null) { layout.hasPass = true; layout.pass = pass.position; layout.passHeading = pass.forward; }
                }
                if ((t = level.Anchor(QuestNames.DragonLand)) != null) { layout.land = t.position; layout.landRot = t.rotation; }
                if ((t = level.Anchor(QuestNames.DragonPullUp)) != null) layout.pullUp = t.position;
                if ((t = level.Anchor(QuestNames.DragonCrash)) != null) { layout.crash = t.position; layout.crashRot = t.rotation; }
                if ((t = level.Anchor(QuestNames.DragonDiveStart)) != null) layout.diveStart = t.position;
                var orbit = new List<Vector3>();
                for (int i = 1; i <= 12 && (t = level.Anchor(QuestNames.DragonOrbit + i)) != null; i++) orbit.Add(t.position);
                if (orbit.Count >= 3) layout.orbit = orbit;
                QuestTarget portcullis = level.TargetFor(QuestStage.DragonPortcullis);
                if ((t = level.Anchor(QuestNames.PortcullisDown)) != null && portcullis != null)
                {
                    layout.hasPortcullis = true;
                    layout.portcullisDown = t.position;
                    layout.portcullisRot = portcullis.transform.rotation;
                    if (portcullis.IsFlat) layout.portcullisSize = portcullis.flatSize;
                }
                foreach (GameObject root in open.GetRootGameObjects())
                    foreach (Transform room in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (room.name != QuestNames.RoomYard) continue;
                        foreach (MeshRenderer r in room.GetComponentsInChildren<MeshRenderer>(true))
                        {
                            var filter = r.GetComponent<MeshFilter>();
                            if (filter != null && filter.sharedMesh != null && !r.name.EndsWith("Overlay", StringComparison.Ordinal) &&
                                (UnderNamed(r.transform, "PortcullisChains") || UnderNamed(r.transform, "PortcullisWinch")))
                                layout.winch.Add((r.name, WorldBounds(filter)));
                            if (r.gameObject.layer != ArenaLayers.Architecture || filter == null || filter.sharedMesh == null) continue;
                            // The part of the right-hand wall the boss smashes as it arrives (idea 2, QuestLevelBuilder.WallBreach.cs):
                            // the arrival goes through it as it breaks, every other path comes after. The broken edge that stays
                            // (WallBreachBroken, built switched off) is measured with the walls.
                            if (r.name == "WallBreachIntact") continue;
                            layout.solids.Add((filter.sharedMesh, r.transform.position, r.transform.rotation, r.transform.lossyScale, r.name));
                        }
                    }
                layout.source = "Quest.unity's stations and anchors";
            }
            catch (Exception e)
            {
                Debug.LogWarning("[QuestSelfTest] dragon: could not read Quest.unity's layout (" + e.Message + "); the grey box's numbers instead");
            }
            finally
            {
                if (opened && open.IsValid()) EditorSceneManager.CloseScene(open, true);
            }
            layout.Propose();
            return layout;
        }

        /// <summary>
        /// For proposing a new circle to LEVEL: QUEST_DRAGON_ORBIT="cx,cy,cz,radius,dsx,dsy,dsz[,pux,puy,puz]" replaces the
        /// orbit (8 points), DragonDiveStart (and DragonPullUp) in this check only.
        /// </summary>
        private void Propose()
        {
            string v = Environment.GetEnvironmentVariable("QUEST_DRAGON_ORBIT");
            if (string.IsNullOrEmpty(v)) return;
            string[] p = v.Split(',');
            if (p.Length < 7) return;
            float F(int i) => float.Parse(p[i], CultureInfo.InvariantCulture);
            var c = new Vector3(F(0), F(1), F(2));
            float r = F(3);
            orbit = new List<Vector3>();
            for (int i = 0; i < 8; i++)
            {
                float a = i * Mathf.PI / 4f;
                orbit.Add(c + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * r);
            }
            diveStart = new Vector3(F(4), F(5), F(6));
            if (p.Length >= 10) pullUp = new Vector3(F(7), F(8), F(9));
            source += " with the proposed circle " + v;
        }
    }

    // ---------------------------------------------------------------- the 7 m rule on every path

    /// <summary>One pose of the boss on a path: where its root is, how it is turned, which clip it plays, and where the camera is.</summary>
    private struct BossPose
    {
        public string path, clip;
        public float clipTime;          // seconds into the clip at this pose; below 0: any frame (a loop, or a pose held for a while)
        public Vector3 position, eye;
        public Quaternion rotation;
    }

    /// <summary>The clip the boss flies forward on: Fly once the model has it (QuestDragon.FlightClip), else Hover.</summary>
    private static string FlightClipName => HasClipName("Fly") ? "Fly" : "Hover";

    private static bool HasClipName(string name) => Array.IndexOf(QuestStageRows.ClipNames, name) >= 0;

    /// <summary>The nose-down lean of the hovering clip in forward flight at 'speed' (QuestDragon.Fly), none for the Fly clip.</summary>
    private static Quaternion Lean(string clip, float speed) => clip == "Hover" ? Quaternion.Euler(QuestDragonFlight.FlightLean(speed), 0f, 0f) : Quaternion.identity;

    /// <summary>A dive variant's start before its bank ('extra' radians farther round the circle: a late wind-up) and the velocity it arrives with.</summary>
    private static void VariantStart(QuestDragonFlight.DiveVariant v, BossLayout l, QuestDragonFlight.Circle circle, float back, float omega, float extra,
                                     out Vector3 p0, out Vector3 v0)
    {
        if (v.onCircle)
        {
            float a = back + circle.dir * (v.angle + extra);
            p0 = QuestDragonFlight.CirclePoint(circle, a);
            v0 = QuestDragonFlight.CircleTangent(circle, a) * (0.6f * omega * circle.radius);
            return;
        }
        p0 = QuestDragonFlight.OffCircleStart(v, l.pullUp, l.yard);
        v0 = QuestDragonFlight.OffCircleArrival(v, l.pullUp, l.yard) * (0.6f * omega * circle.radius);
    }

    /// <summary>
    /// The bank (windUp seconds) and the dive (flight seconds) of a variant from p0 flying at v0, as QuestDragon flies them:
    /// the bank's rise and its tip into the dive, its turn onto the dive's first heading, its pitch over and its roll;
    /// the dive along the variant's curve with the roll it carries and the bank of its turn rate (bankPerYawRate 0.45, at
    /// most 32). Hover in the bank's first two thirds, then Dive. Returns the dive's start.
    /// </summary>
    private static Vector3 BankAndDive(List<BossPose> poses, string tag, QuestDragonFlight.DiveVariant v, BossLayout l, Vector3 p0, Vector3 v0,
                                       float windUp, float flight, int samples)
    {
        Vector3 pull = QuestDragonFlight.PullUpOf(v, l.pullUp, l.yard);
        Vector3 tip = BankTip(v, l, p0, v0, windUp, flight, out float yaw0, out float yaw1, out float endPitch, out float turn);
        for (int i = 0; i <= 10; i++)
        {
            float u = i / 10f;
            poses.Add(new BossPose { path = "the bank (" + tag + ")", clip = u < 0.65f ? "Hover" : DiveClipOf(v), clipTime = -1f,
                                     position = QuestDragonFlight.BankPoint(p0, v0, u * windUp, windUp, v.rise, tip),
                                     rotation = BankRotation(v, u, yaw0, yaw1, endPitch, turn), eye = l.yard });
        }
        Vector3 from = QuestDragonFlight.BankPoint(p0, v0, windUp, windUp, v.rise, tip);
        float roll0 = QuestDragonFlight.BankRoll(1f, turn, v.roll);
        for (int i = 0; i <= samples; i++)
        {
            float t = i / (float)samples, u = QuestDragonFlight.DiveEase(t);
            poses.Add(new BossPose { path = "the dive (" + tag + ")", clip = DiveClipOf(v), clipTime = -1f, position = QuestDragonFlight.DivePoint(from, pull, l.yard, u, v),
                                     rotation = DiveRotation(v, l, from, flight, t, roll0), eye = l.yard });
        }
        return from;
    }

    /// <summary>
    /// A variant's bank as QuestDragon.BeginBank plans it: its tip (the dive's first velocity, which its last part already
    /// falls along), the yaw it turns from and to, the pitch it tips over to and the way it turns.
    /// </summary>
    private static Vector3 BankTip(QuestDragonFlight.DiveVariant v, BossLayout l, Vector3 p0, Vector3 v0, float windUp, float flight,
                                   out float yaw0, out float yaw1, out float endPitch, out float turn)
    {
        Vector3 pull = QuestDragonFlight.PullUpOf(v, l.pullUp, l.yard);
        Vector3 end = QuestDragonFlight.BankPoint(p0, v0, windUp, windUp, v.rise, Vector3.zero);
        Vector3 first = QuestDragonFlight.DiveTangent(end, pull, l.yard, 0f, v);
        yaw0 = QuestDragonFlight.YawToward(Vector3.zero, v0);
        yaw1 = QuestDragonFlight.YawToward(Vector3.zero, first);
        endPitch = Mathf.Clamp(Mathf.Atan2(-first.y, Mathf.Max(0.1f, new Vector2(first.x, first.z).magnitude)) * Mathf.Rad2Deg, 10f, QuestDragonFlight.DiveMaxPitch);
        turn = Mathf.Sign(Mathf.DeltaAngle(yaw0, yaw1));
        return first * (QuestDragonFlight.DiveStartSpeed / flight);
    }

    /// <summary>The dive's rotation at t (0..1 of its flight seconds; QuestDragon.UpdateDive): along its curve, banked by its turn rate, with the roll it carries from its bank.</summary>
    private static Quaternion DiveRotation(QuestDragonFlight.DiveVariant v, BossLayout l, Vector3 from, float flight, float t, float roll0)
    {
        Vector3 pull = QuestDragonFlight.PullUpOf(v, l.pullUp, l.yard);
        Vector3 tangent = QuestDragonFlight.DiveTangent(from, pull, l.yard, QuestDragonFlight.DiveEase(t), v);
        Vector3 ahead = QuestDragonFlight.DiveTangent(from, pull, l.yard, QuestDragonFlight.DiveEase(Mathf.Min(1f, t + 0.02f)), v);
        float rate = Mathf.DeltaAngle(QuestDragonFlight.YawToward(Vector3.zero, tangent), QuestDragonFlight.YawToward(Vector3.zero, ahead)) / (0.02f * flight);
        float roll = QuestDragonFlight.Bank(rate, 0.45f, 32f) + QuestDragonFlight.DiveRoll(t, roll0);
        return QuestDragonFlight.Facing(tangent, roll, QuestDragonFlight.DiveMaxPitch);
    }

    /// <summary>The turn out of a dive into the climb back takes this long (QuestDragon.Recover's blendSeconds).</summary>
    private const float RecoverBlendSeconds = 0.6f;

    /// <summary>The clip a variant dives on (QuestDragon.DiveClip): Glide for a gliding one once the model has it, else Dive.</summary>
    private static string DiveClipOf(QuestDragonFlight.DiveVariant v) => v.glide && HasClipName("Glide") ? "Glide" : "Dive";

    /// <summary>The bank's rotation at u (0..1; QuestDragon.UpdateBank).</summary>
    private static Quaternion BankRotation(QuestDragonFlight.DiveVariant v, float u, float yaw0, float yaw1, float endPitch, float turn) =>
        Quaternion.Euler(QuestDragonFlight.BankPitch(u, endPitch), Mathf.LerpAngle(yaw0, yaw1, QuestDragonFlight.Ease(u)), QuestDragonFlight.BankRoll(u, turn, v.roll));

    /// <summary>
    /// The poses of every flight path QuestDragon flies, from QuestDragonFlight's functions with the layout's
    /// anchors (sampled finely; the camera walks to the gatehouse during the crash, a smoothstep over path 10's 5 s).
    /// Polish (23 Nov): every dive variant, both launch sides, every stand mark and hop, the tumbles' extremes.
    /// </summary>
    private static List<BossPose> BossPoses(QuestSpellTable table, BossLayout l)
    {
        var poses = new List<BossPose>();
        QuestStageEntry fire = table.Stage(QuestStage.DragonFire), dive = table.Stage(QuestStage.DragonDive);
        var circle = QuestDragonFlight.CircleOf(l.orbit, 1f);
        float omega = 2f * Mathf.PI / 9f;
        string flight = FlightClipName;
        void Add(string path, string clip, Vector3 p, Quaternion r, Vector3 eye, float clipTime = -1f) =>
            poses.Add(new BossPose { path = path, clip = clip, clipTime = clipTime, position = p, rotation = r, eye = eye });
        float landYaw = l.landRot.eulerAngles.y;
        Vector3 Mark(int i) => QuestDragon.StandMarkPoint(l.land, i);
        Quaternion MarkRot(int i) => QuestDragon.StandRotation(l.land, l.landRot, l.yard, i);
        int marks = QuestDragon.StandMarks.Length;
        var variants = QuestDragonFlight.DiveVariants;
        float back = QuestDragonFlight.AngleOf(circle, l.diveStart);
        // TakeOff from its crouch (0.35 s in): airborne at airborneAt, the flight clip from 0.3 s before its end.
        float airborne = fire.dragon != null ? fire.dragon.takeOffAirborneAt : 0.85f, takeOffEnd = QuestDragon.ClipLength("TakeOff") - 0.3f;

        // The arrival: Hover, then Land (from 1.4 s of 2.4 s), down onto the landing. Through a pass point (the hole it
        // smashes in the yard's right-hand wall, idea 2) QuestDragon.StartArrival plays Dive (its wings folded) and spreads
        // them on Hover (from its beginning, a 0.25 s cross-fade) once its root is ArrivalUnfoldPast metres past the pass:
        // every Dive frame up to then and through the fade; after it Hover's two sampled frames either side of its time
        // since the unfold (the opening wings must clear the hole's sides); sampled every 0.025 s (it flies about 20 m/s
        // there). The plain drop is measured with every frame of the loop.
        float hoverLength = QuestDragon.ClipLength("Hover");
        int arrivalSteps = l.hasPass ? 96 : 40;
        float unfoldAt = l.UnfoldAt();
        for (int i = 0; i <= arrivalSteps; i++)
        {
            float s = QuestDragonFlight.Ease(i / (float)arrivalSteps);
            Vector3 p = l.Arrival(s);
            Quaternion r = Quaternion.Slerp(QuestDragonFlight.Facing(l.ArrivalDirection(s), 0f, 35f), l.landRot, s);
            float at = i / (float)arrivalSteps * 2.4f;     // 1.4 s of Hover (or Dive, then Hover), then Land up to its touchdownAt (1.0 s)
            if (at >= 1.4f) Add("the arrival", "Land", p, r, l.yard, at - 1.4f);
            if (!l.hasPass) { if (at < 1.4f) Add("the arrival", "Hover", p, r, l.yard, -1f); }
            else if (at < 1.4f || at < unfoldAt + 0.25f)        // through the unfold's cross-fade, which Land's may take on
            {
                if (at < unfoldAt + 0.25f) Add("the arrival", "Dive", p, r, l.yard, -1f);
                if (at < unfoldAt) continue;
                float since = at - unfoldAt;
                float before = Mathf.Floor(since / 0.1f + 1e-3f) * 0.1f, after = Mathf.Ceil(since / 0.1f - 1e-3f) * 0.1f;   // SampleBoss's frames
                Add("the arrival", "Hover", p, r, l.yard, Mathf.Repeat(before, hoverLength));
                if (after > before + 1e-3f) Add("the arrival", "Hover", p, r, l.yard, Mathf.Repeat(after, hoverLength));
            }
        }
        // Standing on its marks: every ground clip, the body turned by a hit's twist (8 degrees) or the armour's sway (7).
        foreach (string clip in new[] { "Idle", "FireBreath", "FireBreathB", "Roar", "GetHit", "GetHitB", "Stunned" })
        {
            if (!HasClipName(clip)) continue;
            for (int m = 0; m < marks; m++)
                foreach (float yaw in new[] { -8f, 0f, 8f })
                    Add("standing on its marks (mark " + m + ")", clip, Mark(m), MarkRot(m) * Quaternion.Euler(0f, yaw, 0f), l.yard);
        }
        // The take-off's crouch on every mark: TakeOff from TakeOffOffset to its lift-off (a take-off, a leap or a hop
        // pushes off from where it stands, facing the way it stood).
        for (int m = 0; m < marks; m++)
            for (int i = 0; i <= 6; i++)
                Add("standing on its marks (mark " + m + ", the take-off's crouch)", "TakeOff", Mark(m), MarkRot(m), l.yard,
                    Mathf.Lerp(QuestDragon.TakeOffOffset, airborne, i / 6f));
        // The flap-hops between its marks (TakeOff to its lift-off, the arc, Land from its reach to its touchdown).
        for (int a = 0; a < marks; a++)
            for (int b = 0; b < marks; b++)
            {
                if (a == b) continue;
                for (int i = 0; i <= 12; i++)
                {
                    float p = i / 12f;
                    float clipTime = p < 0.5f ? Mathf.Min(QuestDragon.ClipLength("TakeOff"), airborne + p * 0.8f * QuestDragon.HopLiftSpeed)
                                              : Mathf.Max(0f, (fire.dragon != null ? fire.dragon.landTouchdownAt : 1f) - (1f - p) * 0.6f);
                    Add("the hop between its marks (" + a + " to " + b + ")", p < 0.5f ? "TakeOff" : "Land", QuestDragon.HopPoint(Mark(a), Mark(b), p),
                        QuestDragon.HopRotation(Mark(a), Mark(b), MarkRot(a), MarkRot(b), p), l.yard, clipTime);
                }
            }
        // The climb onto the circle after the take-off (3 s) from every mark, launched to either side.
        float entry = QuestDragonFlight.EntryAngle(circle);
        Vector3 entryPoint = QuestDragonFlight.CirclePoint(circle, entry);
        for (int mk = 0; mk < marks; mk++)
            foreach (float side in new[] { -1f, 1f })
            {
                Vector3 p0 = Mark(mk);
                Vector3 m0 = QuestDragonFlight.ClimbStartVelocity(p0, l.yard, side) * 3f, m1 = QuestDragonFlight.CircleTangent(circle, entry) * (omega * circle.radius) * 3f;
                float startYaw = MarkRot(mk).eulerAngles.y;
                for (int i = 0; i <= 24; i++)
                {
                    float u = i / 24f, at = airborne + u * 3f;
                    string clip = at < takeOffEnd ? "TakeOff" : flight;
                    Add("the climb onto the circle (mark " + mk + ", side " + side + ")", clip, QuestDragonFlight.Hermite(p0, m0, entryPoint, m1, u),
                        QuestDragonFlight.ClimbRotation(QuestDragonFlight.HermiteTangent(p0, m0, entryPoint, m1, u), u, startYaw, clip == "Fly"), l.yard, clip == "TakeOff" ? at : -1f);
                }
            }
        // The circling all round (both bobs), banked, leaning into its flight at the circle's speed.
        foreach (float bob in new[] { -0.5f, 0.5f })
            for (int i = 0; i < 48; i++)
            {
                float a = i * Mathf.PI * 2f / 48f;
                Vector3 p = QuestDragonFlight.CirclePoint(circle, a) + Vector3.up * bob;
                Add("the circling", flight, p, QuestDragonFlight.Facing(QuestDragonFlight.CircleTangent(circle, a), -25f, 25f) * Lean(flight, omega * circle.radius), l.yard);
            }
        // Every dive variant: the bank and the dive (the classic one also from up to 90 degrees either side of its start, a
        // late wind-up; the other circle ones 30), at the row's pace and the fastest a fight plan may give the rage
        // (QuestFightPlan.FastestPace, which its validator holds every pace to), and at the Hint speed.
        var diveStarts = new List<(int v, Vector3 from, float flight)>();
        float windUp = QuestAttackTiming.WindUpSeconds(dive, false), flightS = QuestAttackTiming.FlightSeconds(dive, false);
        float slowFlight = QuestAttackTiming.FlightSeconds(dive, true), fastPace = QuestFightPlan.FastestPace;
        for (int vi = 0; vi < variants.Length; vi++)
        {
            var v = variants[vi];
            int spread = !v.onCircle ? 0 : vi == 0 ? 3 : 1;
            for (int k = -spread; k <= spread; k++)
            {
                VariantStart(v, l, circle, back, omega, k * Mathf.PI / 6f, out Vector3 p0, out Vector3 v0);
                string tag = v.name + ", " + (k * 30) + " degrees round";
                Vector3 from = BankAndDive(poses, tag, v, l, p0, v0, windUp, flightS, 30);
                if (k == 0)
                {
                    diveStarts.Add((vi, from, flightS));
                    diveStarts.Add((vi, BankAndDive(poses, v.name + ", the rage's pace", v, l, p0, v0, windUp * fastPace, flightS * fastPace, 20), flightS * fastPace));
                    diveStarts.Add((vi, BankAndDive(poses, v.name + ", the Hint speed", v, l, p0, v0, windUp, slowFlight, 20), slowFlight));
                }
            }
        }
        // The pull-up of every variant: braking, rearing and rising 1.6 m.
        Vector3 Pull(int vi) => QuestDragonFlight.PullUpOf(variants[vi], l.pullUp, l.yard);
        for (int vi = 0; vi < variants.Length; vi++)
        {
            float yawToEye = QuestDragonFlight.YawToward(Pull(vi), l.yard);
            for (int i = 0; i <= 10; i++)
            {
                float u = i / 10f;
                Add("the pull-up (" + variants[vi].name + ")", "Hover", Pull(vi) + Vector3.up * (1.6f * QuestDragonFlight.EaseOut(u)),
                    Quaternion.Euler(-22f * Mathf.Sin(Mathf.PI * u), yawToEye, 0f), l.yard);
            }
        }
        // The climbing turn to the next dive's start (QuestDragon.Recover: its momentum without any part toward the camera,
        // curling up and to either side): after a pull-up (at rest, 3 s or 1.2 s), and after a flare or a broken-off dive
        // anywhere in a dive (5 s: blinded 1 s and the rest 4 s), each to EVERY variant (the fight plan's variants may
        // chain any two: A to A, B to A, C to D, ...; QuestFightPlan's variants, the table's diveOrder).
        Vector3 viewAway = l.pullUp - l.yard;
        viewAway.y = 0f;
        Vector3 viewRight = Vector3.Cross(Vector3.up, viewAway.normalized);
        void ClimbBack(string name, Vector3 p0, Vector3 vel, int next, float T, Quaternion? blinded, bool fromStart)
        {
            var nv = QuestDragonFlight.Variant(next);
            VariantStart(nv, l, circle, back, omega, 0f, out Vector3 p1, out Vector3 v1);
            // QuestDragon.Recover curls toward the next start when it lies more than 4 m to one side; else either way.
            float toStart = Vector3.Dot(p1 - p0, viewRight);
            foreach (float side in Mathf.Abs(toStart) > 4f ? new[] { Mathf.Sign(toStart) } : new[] { -1f, 1f })
            {
                Vector3 n0 = QuestDragon.RecoverVelocity(vel, p0, l.yard, viewRight, side) * T, n1 = v1 * T;
                for (int i = 0; i <= 14; i++)
                {
                    float u = i / 14f;
                    if (!fromStart && u * T < RecoverBlendSeconds) continue;    // still turning out of its dive: sampled below
                    Vector3 tangent = QuestDragonFlight.HermiteTangent(p0, n0, p1, n1, u);
                    Add(name + " (to " + nv.name + ", side " + side + ")", flight, QuestDragonFlight.Hermite(p0, n0, p1, n1, u),
                        QuestDragonFlight.Facing(tangent, 0f, 35f) * Lean(flight, tangent.magnitude / T), l.yard);
                }
                if (blinded == null) continue;
                // Blinded (phase 3's flare): its first RecoverBlendSeconds as QuestDragon shows them, the turn out of the dive
                // (Recover's blend from the rotation it had) with the flinch on top (QuestDragon.ApplyPose: thrown back 25
                // degrees and rolled 15 to the side it climbs to, as Recover calls Flinch), at its peak and dying out.
                foreach (float ft in new[] { 0f, 0.04f, 0.08f, 0.15f, 0.25f, 0.35f, 0.45f, 0.55f, 0.6f })
                {
                    float u = ft / T, k = ft >= 0.6f ? 0f : ft < 0.08f ? ft / 0.08f : 1f - QuestDragonFlight.Ease((ft - 0.08f) / 0.52f);
                    Vector3 tangent = QuestDragonFlight.HermiteTangent(p0, n0, p1, n1, u);
                    Quaternion climb = QuestDragonFlight.Facing(tangent, 0f, 35f) * Lean(flight, tangent.magnitude / T);
                    Quaternion r = Quaternion.Slerp(blinded.Value, climb, QuestDragonFlight.Ease(ft / RecoverBlendSeconds)) * Quaternion.Euler(-25f * k, 0f, 15f * side * k);
                    Add(name + " (to " + nv.name + ", side " + side + ", blinded)", flight, QuestDragonFlight.Hermite(p0, n0, p1, n1, u), r, l.yard);
                }
            }
        }
        for (int vi = 0; vi < variants.Length; vi++)
            foreach (float T in new[] { 3f, 1.2f })
                for (int next = 0; next < variants.Length; next++)
                    ClimbBack("the climb back after a pull-up", Pull(vi) + Vector3.up * 1.6f, Vector3.zero, next, T, null, true);
        // A flare anywhere in a dive, and while it hovers at its pull-up (a gesture under way: it holds there facing the
        // camera, still; that one is sampled from its blend on).
        foreach (var (vi, from, F) in diveStarts)
        {
            if (F < flightS - 0.01f) continue;      // a flare that climbs back is phase 3's (the row's pace, or the Hint speed)
            var v = variants[vi];
            VariantStart(v, l, circle, back, omega, 0f, out Vector3 s0, out Vector3 sv0);
            BankTip(v, l, s0, sv0, windUp, F, out _, out _, out _, out float turn);
            float roll0 = QuestDragonFlight.BankRoll(1f, turn, v.roll);
            foreach (float at in new[] { 0.15f, 0.5f, 0.85f })
            {
                float u0 = QuestDragonFlight.DiveEase(at);
                Vector3 p0 = QuestDragonFlight.DivePoint(from, Pull(vi), l.yard, u0, v);
                Vector3 vel = QuestDragonFlight.DiveTangent(from, Pull(vi), l.yard, u0, v) * QuestDragonFlight.DiveEaseSlope(at) / F;
                for (int next = 0; next < variants.Length; next++)
                    ClimbBack("the climb back after a flare", p0, vel, next, 5f, DiveRotation(v, l, from, F, at, roll0), true);
            }
            for (int next = 0; next < variants.Length; next++)
                ClimbBack("the climb back after a flare", Pull(vi), Vector3.zero, next, 5f,
                          Quaternion.Euler(0f, QuestDragonFlight.YawToward(Pull(vi), l.yard), 0f), false);
        }
        // Back onto the circle with no dive to start (QuestDragon.FlyBackToCircle: its momentum without any part toward the
        // camera, never sinking, at most the circle's speed): from an off-circle start reached with nobody there or a
        // knockback, and from a bank broken off (the player gone) anywhere in it, its tip too (already falling along the
        // dive at the camera), for every variant at the row's pace and the rage's fastest. The first 0.35 s blend from the
        // bank's own rotation (and clip) at the break-off.
        float flyBack = QuestDragon.FlyBackSeconds;
        for (int vi = 0; vi < variants.Length; vi++)
            foreach (float pace in new[] { 1f, fastPace })
            {
                var v = variants[vi];
                VariantStart(v, l, circle, back, omega, 0f, out Vector3 p1, out Vector3 v1);
                float W = windUp * pace;
                Vector3 tip = BankTip(v, l, p1, v1, W, flightS * pace, out float yaw0, out float yaw1, out float endPitch, out float turn);
                foreach (float bankShare in new[] { 0f, 0.5f, 0.85f, 1f })
                {
                    float t = bankShare * W, ta = Mathf.Max(0f, t - 0.02f), tb = Mathf.Min(W, t + 0.02f);
                    Vector3 q0 = QuestDragonFlight.BankPoint(p1, v1, t, W, v.rise, tip);
                    Vector3 vel = (QuestDragonFlight.BankPoint(p1, v1, tb, W, v.rise, tip) - QuestDragonFlight.BankPoint(p1, v1, ta, W, v.rise, tip)) / Mathf.Max(1e-3f, tb - ta);
                    float ab = QuestDragonFlight.AngleOf(circle, q0) + circle.dir * 0.6f;
                    Vector3 q1 = QuestDragonFlight.CirclePoint(circle, ab);
                    Vector3 w0 = QuestDragon.FlyBackVelocity(vel, q0, l.yard, omega * circle.radius) * flyBack;
                    Vector3 w1 = QuestDragonFlight.CircleTangent(circle, ab) * (0.6f * omega * circle.radius) * flyBack;
                    string name = "the flight back onto the circle (" + v.name + ", " + Mathf.RoundToInt(bankShare * 100f) + "% into its bank" +
                                  (pace < 1f ? ", the rage's pace" : "") + ")";
                    Quaternion broken = BankRotation(v, bankShare, yaw0, yaw1, endPitch, turn);
                    for (int i = 0; i <= 20; i++)
                    {
                        float u = i / 20f;
                        Vector3 p = QuestDragonFlight.Hermite(q0, w0, q1, w1, u), tangent = QuestDragonFlight.HermiteTangent(q0, w0, q1, w1, u);
                        Add(name, flight, p, QuestDragonFlight.Facing(tangent, 0f, 35f) * Lean(flight, tangent.magnitude / flyBack), l.yard);
                        if (u * flyBack < 0.35f) Add(name, bankShare < 0.65f ? "Hover" : DiveClipOf(v), p, broken, l.yard);
                    }
                }
            }
        // The veer and the crash, answered anywhere in a dive of any variant at any pace it may fly (the dive phase's own
        // when it is the last before the portcullis: a fight plan with the rage off; the rage's fastest; the Hint speed),
        // tucked (Dive) and tumbling (the wobble's extremes either way), the camera walking to the gatehouse.
        QuestDragonTimes times = fire.dragon;
        Vector3 crashForward = l.crashRot * Vector3.forward;
        Vector3 impact = QuestDragonFlight.ImpactPoint(l.crash, crashForward, QuestDragon.DefaultCrashSlideMetres);
        impact.y = l.crash.y;
        foreach (var (vi, from, F) in diveStarts)
            foreach (float answeredAt in new[] { 0.1f, 0.4f, 0.7f, 1f })
            {
                var v = variants[vi];
                float u0 = QuestDragonFlight.DiveEase(answeredAt);
                Vector3 p0 = QuestDragonFlight.DivePoint(from, Pull(vi), l.yard, u0, v);
                Vector3 v0 = QuestDragonFlight.DiveTangent(from, Pull(vi), l.yard, u0, v) * QuestDragonFlight.DiveEaseSlope(answeredAt) / F;
                float veer = QuestDragonFlight.VeerSeconds(p0, impact), total = veer + times.crashImpactAt;
                Vector3 n0 = QuestDragonFlight.VeerVelocity(v0, p0, l.yard, impact) * total, n1 = QuestDragonFlight.ImpactVelocity(crashForward) * total;
                string name = "the veer and the crash (" + v.name + ", answered " + Mathf.RoundToInt(answeredAt * 100f) + "% into the dive)";
                for (int i = 0; i <= 20; i++)
                {
                    float u = i / 20f, t = u * total;
                    Vector3 p = QuestDragonFlight.Hermite(p0, n0, impact, n1, u);
                    foreach (float sign in u < 0.6f ? new[] { -1f, 1f } : new[] { 0f })
                    {
                        Quaternion flying = QuestDragonFlight.Facing(QuestDragonFlight.HermiteTangent(p0, n0, impact, n1, u), 25f * sign * (1f - u), 40f);
                        Quaternion r = Quaternion.Slerp(flying, l.crashRot, QuestDragonFlight.Ease((u - 0.55f) / 0.45f));
                        Add(name, t < veer ? "Dive" : "Crash", p, r, CameraOnPath10(l, 0.1f, t), t < veer ? -1f : t - veer);
                    }
                }
                if (!Mathf.Approximately(answeredAt, 0.4f)) continue;      // the slide: once per dive
                for (int i = 0; i <= 10; i++)
                {
                    float settled = QuestDragon.ClipLength("Crash");     // the slide eases out up to the clip's end (QuestDragon.UpdateVeer)
                    float k = i / 10f, t = total + k * (settled - times.crashImpactAt);
                    Add("the slide under the arch (" + v.name + ")", "Crash", Vector3.Lerp(impact, l.crash, QuestDragonFlight.EaseOut(k)), l.crashRot, CameraOnPath10(l, 0.1f, t),
                        times.crashImpactAt + k * (settled - times.crashImpactAt));
                }
            }
        // The fight plan (25 Nov 2026): a phase that ends on the ground right before the portcullis (the fire, the armour, a
        // rage without a dive) takes off from its mark, rises (QuestDragonFlight.Rise*: TakeOff from its lift-off, then the
        // flight clip; QuestDragonFlight.RiseRotation from the mark's yaw, as QuestDragon.UpdateRise) and veers into the gatehouse from the rise's end with the
        // rise's own end velocity (the blinded veer: Dive, then Crash; the wobble's extremes either way). The walk waits for
        // the crash, so the camera stays at the yard's station; the camera walking from 0.1 s on is sampled too.
        for (int mk = 0; mk < marks; mk++)
        {
            Vector3 lift = Mark(mk), top = QuestDragonFlight.RisePoint(lift, impact);
            Vector3 r0 = QuestDragonFlight.RiseStartVelocity(lift, impact) * QuestDragonFlight.RiseSeconds;
            Vector3 r1 = QuestDragonFlight.RiseEndVelocity(lift, impact) * QuestDragonFlight.RiseSeconds;
            float markYaw = MarkRot(mk).eulerAngles.y;
            for (int i = 0; i <= 14; i++)
            {
                float u = i / 14f, at = airborne + u * QuestDragonFlight.RiseSeconds;
                string clip = at < takeOffEnd ? "TakeOff" : flight;
                Add("the rise into the veer (mark " + mk + ")", clip, QuestDragonFlight.Hermite(lift, r0, top, r1, u),
                    QuestDragonFlight.RiseRotation(QuestDragonFlight.HermiteTangent(lift, r0, top, r1, u), u, markYaw, clip == "Fly"), l.yard, clip == "TakeOff" ? at : -1f);
            }
            float veer = QuestDragonFlight.VeerSeconds(top, impact), total = veer + times.crashImpactAt;
            Vector3 n0 = QuestDragonFlight.VeerVelocity(r1 / QuestDragonFlight.RiseSeconds, top, l.yard, impact) * total;
            Vector3 n1 = QuestDragonFlight.ImpactVelocity(crashForward) * total;
            for (int i = 0; i <= 20; i++)
            {
                float u = i / 20f, t = u * total;
                Vector3 p = QuestDragonFlight.Hermite(top, n0, impact, n1, u);
                foreach (float sign in u < 0.6f ? new[] { -1f, 1f } : new[] { 0f })
                {
                    Quaternion flying = QuestDragonFlight.Facing(QuestDragonFlight.HermiteTangent(top, n0, impact, n1, u), 25f * sign * (1f - u), 40f);
                    Quaternion r = Quaternion.Slerp(flying, l.crashRot, QuestDragonFlight.Ease((u - 0.55f) / 0.45f));
                    Add("the veer and the crash from the rise (mark " + mk + ")", t < veer ? "Dive" : "Crash", p, r, l.yard, t < veer ? -1f : t - veer);
                    Add("the veer and the crash from the rise (mark " + mk + ", the camera walking)", t < veer ? "Dive" : "Crash", p, r, CameraOnPath10(l, 0.1f, t),
                        t < veer ? -1f : t - veer);
                }
            }
        }
        // Phase 3, the long fight: the rage's leap from every mark to either side (TakeOff from its crouch, then the climbing
        // join to any variant's start, its seconds and the crouch's), then the glide back down to its next mark after a
        // flare or a rake (and the dive's crash-landing), from the pull-up and from anywhere in a dive of any variant.
        foreach (float leap in new[] { 1.4f, 2.6f })
            for (int mk = 0; mk < marks; mk++)
                foreach (float side in new[] { -1f, 1f })
                    for (int vi = 0; vi < variants.Length; vi++)
                    {
                        float T = leap + 0.35f;
                        VariantStart(variants[vi], l, circle, back, omega, 0f, out Vector3 p1, out Vector3 v1);
                        Vector3 p0 = Mark(mk);
                        Vector3 n0 = QuestDragonFlight.ClimbStartVelocity(p0, l.yard, side) * 2.2f * T, n1 = v1 * T;
                        float startYaw = MarkRot(mk).eulerAngles.y;
                        for (int i = 0; i <= 14; i++)
                        {
                            float u = i / 14f, at = airborne + u * T;
                            string clip = at < takeOffEnd ? "TakeOff" : flight;
                            Add("the rage's leap (mark " + mk + ", side " + side + ", to " + variants[vi].name + ")", clip, QuestDragonFlight.Hermite(p0, n0, p1, n1, u),
                                QuestDragonFlight.ClimbRotation(QuestDragonFlight.HermiteTangent(p0, n0, p1, n1, u), u, startYaw, clip == "Fly"), l.yard, clip == "TakeOff" ? at : -1f);
                        }
                    }
        // From the pull-up, and from a flare anywhere in a dive: the rage's glides at its fastest pace, the crash-landing (phase 3) at the row's.
        var glideFrom = new List<(Vector3 p, Vector3 v, string what, bool rage)>();
        for (int vi = 0; vi < variants.Length; vi++)
            foreach (bool rage in new[] { true, false })
                glideFrom.Add((Pull(vi) + Vector3.up * 1.6f, Vector3.zero, "the pull-up", rage));
        foreach (var (vi, from, F) in diveStarts)
            foreach (float at in new[] { 0.25f, 0.6f, 1f })
            {
                bool rage = Mathf.Abs(F - flightS * fastPace) < 0.01f;
                if (!rage && Mathf.Abs(F - flightS) > 0.01f) continue;
                var v = variants[vi];
                float u0 = QuestDragonFlight.DiveEase(at);
                glideFrom.Add((QuestDragonFlight.DivePoint(from, Pull(vi), l.yard, u0, v),
                               QuestDragonFlight.DiveTangent(from, Pull(vi), l.yard, u0, v) * QuestDragonFlight.DiveEaseSlope(at) / F, v.name, rage));
            }
        foreach (bool hard in new[] { false, true })
            foreach (var (gp, gv, what, rage) in glideFrom)
                for (int mk = 0; mk < marks; mk++)
                {
                    if (hard == rage) continue;
                    Vector3 v = gv, toEyeG = l.yard - gp;
                    toEyeG.y = 0f;
                    toEyeG = toEyeG.sqrMagnitude > 1e-6f ? toEyeG.normalized : Vector3.back;
                    float toward = Vector3.Dot(v, toEyeG);
                    if (toward > 0f) v -= toEyeG * toward;
                    float T = hard ? 1.3f : 1.8f;
                    Vector3 mark = Mark(mk), above = mark + Vector3.up * (hard ? 2.2f : 3.5f);
                    float markYaw = MarkRot(mk).eulerAngles.y;
                    Vector3 g0 = (v * 0.5f + Vector3.up * (hard ? -1f : 3f)) * T, g1 = Vector3.down * (hard ? 10f : 3f) * T;
                    string name = (hard ? "the crash-landing in the yard" : "the glide back to its landing") + " (from " + what + " to mark " + mk + ")";
                    for (int i = 0; i <= 10; i++)
                    {
                        float u = i / 10f, t = u * T;
                        Quaternion r = QuestDragonFlight.LandingRotation(QuestDragonFlight.HermiteTangent(gp, g0, above, g1, u), markYaw, u);
                        Vector3 p = QuestDragonFlight.Hermite(gp, g0, above, g1, u);
                        if (hard)
                        {
                            // The tumble's extremes (its wobble either way, the nose down); tucked, then flapping wildly.
                            Add(name, u < 0.75f ? "Dive" : "Hover", p, r * Quaternion.Euler(20f * (1f - u), 0f, -40f * (1f - u)), l.yard);
                            Add(name, u < 0.75f ? "Dive" : "Hover", p, r * Quaternion.Euler(20f * (1f - u), 0f, 40f * (1f - u)), l.yard);
                        }
                        else
                        {
                            string clip = HasClipName("Glide") && u < 0.6f ? "Glide" : "Hover";
                            Add(name, clip, p, r, l.yard);
                            // The blinded flinch at the flare (the rage): thrown back 25 degrees, rolled 15 either way.
                            if (t < 0.4f && what != "the pull-up")
                                foreach (float side in new[] { -1f, 1f })
                                    Add(name, "Hover", p, r * Quaternion.Euler(-25f, 0f, 15f * side), l.yard);
                        }
                    }
                    for (int i = 0; i <= 3; i++)
                        Add(name, "Land", Vector3.Lerp(above, mark, i / 3f), MarkRot(mk), l.yard, 0.55f + 0.45f * i / 3f);
                }

        // The fire slash on its marks: the body turned at most 16 degrees each way (QuestDragon.Wounds.cs), in Roar.
        for (int mk = 0; mk < marks; mk++)
            foreach (float yaw in new[] { -16f, -8f, 8f, 16f })
                Add("the slash's turn on its marks (mark " + mk + ")", "Roar", Mark(mk), MarkRot(mk) * Quaternion.Euler(0f, yaw, 0f), l.yard);

        // Pinned under the arch (Downed's heave), and its death there, seen from the gatehouse's station.
        foreach (string clip in new[] { "Downed", "Death" })
            Add("lying under the arch", clip, l.crash, l.crashRot, l.gatehouse);
        return poses;
    }

    /// <summary>
    /// The fight plan's rise and veer from the ground (25 Nov 2026; QuestDragon.Exit.cs, QuestDragonFlight.Rise*), from
    /// every stand mark: the rise never dips back down and never heads away from the gatehouse (no yaw flip), the veer
    /// after it never overshoots the impact toward the castle (its distance to the impact over the ground only falls),
    /// and the whole exit with the contract's clips (the hit, the shriek to roarTo, the crouch to the lift-off, the rise,
    /// the veer, the impact and its hold) leaves at least 3 s of the walk's cap (QuestDragon.GroundExitHoldSeconds,
    /// counted from the exit's start). The 7 m rule and the castle's clearance of the same path are BossPoses'.
    /// </summary>
    private static void BossRise(QuestSpellTable table, BossLayout l)
    {
        QuestStageEntry fire = table.Stage(QuestStage.DragonFire);
        QuestDragonTimes times = fire.dragon;
        Vector3 crashForward = l.crashRot * Vector3.forward;
        Vector3 impact = QuestDragonFlight.ImpactPoint(l.crash, crashForward, QuestDragon.DefaultCrashSlideMetres);
        impact.y = l.crash.y;
        float longestVeer = 0f, lowestTop = float.PositiveInfinity;
        var bad = new List<string>();
        for (int mk = 0; mk < QuestDragon.StandMarks.Length; mk++)
        {
            Vector3 lift = QuestDragon.StandMarkPoint(l.land, mk), top = QuestDragonFlight.RisePoint(lift, impact);
            Vector3 r0 = QuestDragonFlight.RiseStartVelocity(lift, impact) * QuestDragonFlight.RiseSeconds;
            Vector3 r1 = QuestDragonFlight.RiseEndVelocity(lift, impact) * QuestDragonFlight.RiseSeconds;
            lowestTop = Mathf.Min(lowestTop, top.y - lift.y);
            float lastY = lift.y;
            for (int i = 1; i <= 100; i++)
            {
                float u = i / 100f;
                Vector3 p = QuestDragonFlight.Hermite(lift, r0, top, r1, u), tangent = QuestDragonFlight.HermiteTangent(lift, r0, top, r1, u);
                if (p.y < lastY - 1e-4f) { bad.Add("mark " + mk + ": the rise dips at " + u.ToString("0.00", CultureInfo.InvariantCulture)); break; }
                lastY = p.y;
                var flat = new Vector3(tangent.x, 0f, tangent.z);
                if (flat.sqrMagnitude > 1e-6f && Vector3.Dot(flat.normalized, QuestDragonFlight.FlatToward(p, impact)) < -1e-3f)
                {
                    bad.Add("mark " + mk + ": the rise heads away from the gatehouse at " + u.ToString("0.00", CultureInfo.InvariantCulture));
                    break;
                }
            }
            float veer = QuestDragonFlight.VeerSeconds(top, impact), total = veer + times.crashImpactAt;
            longestVeer = Mathf.Max(longestVeer, veer);
            Vector3 n0 = QuestDragonFlight.VeerVelocity(r1 / QuestDragonFlight.RiseSeconds, top, l.yard, impact) * total;
            Vector3 n1 = QuestDragonFlight.ImpactVelocity(crashForward) * total;
            float FlatDistance(Vector3 p) => new Vector2(p.x - impact.x, p.z - impact.z).magnitude;
            float lastD = FlatDistance(top);
            for (int i = 1; i <= 100; i++)
            {
                float d = FlatDistance(QuestDragonFlight.Hermite(top, n0, impact, n1, i / 100f));
                if (d > lastD + 0.02f) { bad.Add("mark " + mk + ": the veer overshoots the impact at " + (i / 100f).ToString("0.00", CultureInfo.InvariantCulture)); break; }
                lastD = d;
            }
        }
        Check(bad.Count == 0, "dragon: the rise from every mark climbs " + lowestTop.ToString("0.0", CultureInfo.InvariantCulture) +
              " m without dipping or turning from the gatehouse, and its veer never overshoots the impact (no yaw flip, no swing toward the castle)" +
              (bad.Count == 0 ? "" : ": " + string.Join("; ", bad)));

        // The exit's own time with the contract's clips, against the walk's cap.
        float hold;
        var probe = new GameObject("SelfTestDragonProbe") { hideFlags = HideFlags.HideAndDontSave };
        try { hold = probe.AddComponent<QuestDragon>().crashHoldSeconds; }
        finally { Object.DestroyImmediate(probe); }
        float hit = QuestDragon.ClipLength("GetHit"), roar = times.roarTo, crouch = times.takeOffAirborneAt - QuestDragon.TakeOffOffset;
        float exit = hit + roar + crouch + QuestDragonFlight.RiseSeconds + longestVeer + times.crashImpactAt + hold;
        Check(exit <= QuestDragon.GroundExitHoldSeconds - 3f,
              string.Format(CultureInfo.InvariantCulture,
                            "dragon: the take-off, rise and veer into the gatehouse take {0:0.0} s (hit {1:0.0} + shriek {2:0.0} + crouch {3:0.00} + rise {4:0.0} + veer {5:0.00} + " +
                            "impact {6:0.0} + hold {7:0.0}), at least 3 s under the walk's cap of {8:0} s from the exit's start", exit, hit, roar, crouch,
                            QuestDragonFlight.RiseSeconds, longestVeer, times.crashImpactAt, hold, QuestDragon.GroundExitHoldSeconds));
    }

    /// <summary>The camera on path 10 (the yard to the gatehouse, 5 s, starting 'delay' after the answer): a smoothstep between the stations.</summary>
    private static Vector3 CameraOnPath10(BossLayout l, float delay, float t)
    {
        return Vector3.Lerp(l.yard, l.gatehouse, QuestDragonFlight.Ease((t - delay) / 5f));
    }

    /// <summary>A stick figure of the boss in its root's space (rest pose, metres; +z forward): snout, horns, wingtips and their elbows, tail.</summary>
    private static readonly Vector3[] StickFigure =
    {
        new Vector3(0f, 2.3f, 4.6f), new Vector3(0f, 3.0f, 3.6f), new Vector3(0f, 1.0f, 2.0f), new Vector3(0f, 0.6f, -4.6f),
        new Vector3(7.1f, 2.0f, -0.6f), new Vector3(-7.1f, 2.0f, -0.6f), new Vector3(3.6f, 2.6f, 0.4f), new Vector3(-3.6f, 2.6f, 0.4f),
    };

    private static void BossPaths(QuestSpellTable table, BossLayout l)
    {
        float rule = table.Stage(QuestStage.DragonDive).nearestMetres;
        var circle = QuestDragonFlight.CircleOf(l.orbit, 1f);
        Check(circle.radius >= 5f && circle.radius <= 12f && circle.centre.y - l.yard.y >= 3f,
              "dragon: its circle over the yard (" + l.source + "): radius " + circle.radius.ToString("0.0", CultureInfo.InvariantCulture) +
              " m, " + (circle.centre.y - l.yard.y).ToString("0.0", CultureInfo.InvariantCulture) + " m above the camera");
        // The dive ends at its pull-up coming level toward the camera; with the Dive pose's reach (5 m) its root keeps 12 m.
        // Every variant (polish, 23 Nov): from its own start, its distance from the camera only falls on the way.
        float back = QuestDragonFlight.AngleOf(circle, l.diveStart);
        float omega = 2f * Mathf.PI / 9f;
        float nearestRoot = float.PositiveInfinity;
        var turns = new List<string>();
        foreach (QuestDragonFlight.DiveVariant v in QuestDragonFlight.DiveVariants)
        {
            VariantStart(v, l, circle, back, omega, 0f, out Vector3 p0, out Vector3 v0);
            Vector3 from = QuestDragonFlight.BankPoint(p0, v0, 1f, 1f, v.rise, Vector3.zero);
            Vector3 pull = QuestDragonFlight.PullUpOf(v, l.pullUp, l.yard), toEyeV = l.yard - pull;
            toEyeV.y = 0f;
            Vector3 end = QuestDragonFlight.DiveTangent(from, pull, l.yard, 1f, v);
            bool falls = true;
            float last = float.PositiveInfinity;
            for (int i = 0; i <= 100; i++)
            {
                float d = Vector3.Distance(l.yard, QuestDragonFlight.DivePoint(from, pull, l.yard, i / 100f, v));
                if (d > last + 0.02f) falls = false;
                last = d;
                nearestRoot = Mathf.Min(nearestRoot, d);
            }
            Check(Near(QuestDragonFlight.DivePoint(from, pull, l.yard, 0f, v), from) && Near(QuestDragonFlight.DivePoint(from, pull, l.yard, 1f, v), pull) &&
                  Vector3.Dot(new Vector3(end.x, 0f, end.z).normalized, toEyeV.normalized) > 0.95f && Mathf.Abs(end.y) / new Vector2(end.x, end.z).magnitude < 0.2f && falls &&
                  Mathf.Abs(Vector3.Distance(l.yard, pull) - Vector3.Distance(l.yard, l.pullUp)) < 0.2f,
                  "dragon: dive " + v.name + " runs from its start to its pull-up (as far from the camera as DragonPullUp), ever nearer the camera, and comes in level toward it");
            Vector3 first = QuestDragonFlight.DiveTangent(from, pull, l.yard, 0f, v);
            turns.Add(v.name + " " + Mathf.DeltaAngle(QuestDragonFlight.YawToward(Vector3.zero, v0), QuestDragonFlight.YawToward(Vector3.zero, first)).ToString("+0;-0", CultureInfo.InvariantCulture));
        }
        for (int k = -3; k <= 3; k++)
        {
            Vector3 s = QuestDragonFlight.BankPoint(QuestDragonFlight.CirclePoint(circle, back + k * Mathf.PI / 6f), Vector3.zero, 1f, 1f);
            for (int i = 0; i <= 100; i++) nearestRoot = Mathf.Min(nearestRoot, Vector3.Distance(l.yard, QuestDragonFlight.DivePoint(s, l.pullUp, l.yard, i / 100f)));
        }
        // The variants differ: no two start within 3 m of each other, and their banks turn both ways.
        bool apart = true, bothWays = false, right = false, left = false;
        var starts = new List<Vector3>();
        foreach (QuestDragonFlight.DiveVariant v in QuestDragonFlight.DiveVariants)
        {
            VariantStart(v, l, circle, back, omega, 0f, out Vector3 p0, out Vector3 v0);
            Vector3 from = QuestDragonFlight.BankPoint(p0, v0, 1f, 1f, v.rise, Vector3.zero);
            foreach (Vector3 other in starts) if (Vector3.Distance(other, from) < 3f) apart = false;
            starts.Add(from);
            float turn = Mathf.DeltaAngle(QuestDragonFlight.YawToward(Vector3.zero, v0),
                                          QuestDragonFlight.YawToward(Vector3.zero, QuestDragonFlight.DiveTangent(from, QuestDragonFlight.PullUpOf(v, l.pullUp, l.yard), l.yard, 0f, v)));
            if (turn > 5f) right = true;
            if (turn < -5f) left = true;
        }
        bothWays = right && left;
        Check(apart && bothWays, "dragon: its " + QuestDragonFlight.DiveVariants.Length + " dives start at least 3 m apart and bank both ways (" + string.Join(", ", turns) + " degrees)");
        // Each dive's wind-up is seen from the yard's station (its chest in the picture, clear of the HUD's stage card).
        var unseen = new List<string>();
        foreach (QuestDragonFlight.DiveVariant v in QuestDragonFlight.DiveVariants)
        {
            VariantStart(v, l, circle, back, omega, 0f, out Vector3 p0, out Vector3 v0);
            foreach (float u in new[] { 0f, 0.5f, 1f })
                if (!SeenFromYard(l, QuestDragonFlight.BankPoint(p0, v0, u, 1f, v.rise, Vector3.zero) + new Vector3(0f, 2f, 0f))) unseen.Add(v.name + " at " + u.ToString("0.0", CultureInfo.InvariantCulture));
        }
        Check(unseen.Count == 0, "dragon: every dive's bank is seen from the yard's station, under the stage card" + (unseen.Count > 0 ? " (not: " + string.Join(", ", unseen) + ")" : ""));
        // ... and under the rage's prompt banner too ("Now: point and thrust" hangs under the stage card, down to y 0.73 over
        // x 0.18-0.82; any variant can be the rage's): the dragon's top (BankTop over its root, the hovering pose) stays
        // under BannerBottom while the view follows its chest, so the head the HUD asks to aim at is never behind it.
        var underBanner = new List<string>();
        float highest = 0f;
        string highestAt = "";
        foreach (QuestDragonFlight.DiveVariant v in QuestDragonFlight.DiveVariants)
        {
            VariantStart(v, l, circle, back, omega, 0f, out Vector3 p0, out Vector3 v0);
            for (int i = 0; i <= 8; i++)
            {
                Vector3 root = QuestDragonFlight.BankPoint(p0, v0, i / 8f, 1f, v.rise, Vector3.zero);
                if (!ViewFromYard(l, root + Vector3.up * BankTop, root + Vector3.up * 2.5f, out float x, out float y) || x < 0.18f || x > 0.82f) continue;
                if (y > highest) { highest = y; highestAt = v.name + " at " + (i / 8f).ToString("0.00", CultureInfo.InvariantCulture); }
                if (y > BannerBottom) underBanner.Add(v.name + " at " + (i / 8f).ToString("0.00", CultureInfo.InvariantCulture) + " (y " + y.ToString("0.00", CultureInfo.InvariantCulture) + ")");
            }
        }
        Report(underBanner.Count == 0, "dragon: every dive's bank keeps the dragon under the rage's prompt banner: its top at most y " +
               highest.ToString("0.00", CultureInfo.InvariantCulture) + " (" + highestAt + "; at most " + BannerBottom.ToString("0.00", CultureInfo.InvariantCulture) + ")" +
               (underBanner.Count > 0 ? " (over it: " + string.Join(", ", underBanner) + ")" : ""));
        // Without Dragon.fbx this is the dive's measure (the stick figure's below); with it, the mesh check is.
        bool meshMeasures = AssetDatabase.LoadAssetAtPath<GameObject>(BossFbx) != null;
        Report(meshMeasures || nearestRoot - QuestDragonFlight.DiveReach >= rule,
              "dragon: on every dive its root keeps " + nearestRoot.ToString("0.00", CultureInfo.InvariantCulture) + " m from the camera" +
              (meshMeasures ? " (Dragon.fbx's mesh is measured below)" : ": with the Dive pose's 5 m reach, at least " + rule + " m"));
        // Through the hole in the yard's wall it spreads its wings before Land at 1.4 s (whose cross-fade takes the opening
        // wings on from there), past the pass, as the poses above measure it.
        if (l.hasPass)
        {
            float unfoldAt = l.UnfoldAt();
            Check(unfoldAt <= 1.4f - 0.1f, "dragon: through the hole in the yard's wall it spreads its wings " +
                  (float.IsPositiveInfinity(unfoldAt) ? "never" : unfoldAt.ToString("0.00", CultureInfo.InvariantCulture) + " s into its arrival") +
                  ", before Land at 1.4 s");
        }
        // The arrival never comes nearer than its landing spot (QuestDragonCheck measures the landing's clips there).
        float landing = Vector3.Distance(l.yard, l.land), arrival = float.PositiveInfinity;
        for (int i = 0; i <= 100; i++) arrival = Mathf.Min(arrival, Vector3.Distance(l.yard, l.Arrival(i / 100f)));
        Check(arrival >= landing - 0.25f, "dragon: its drop out of the dark comes no nearer than its landing spot (" +
              arrival.ToString("0.00", CultureInfo.InvariantCulture) + " m, the landing " + landing.ToString("0.00", CultureInfo.InvariantCulture) + " m)");

        // Every path with the stick figure (snout, horns, wingtips, tail): the nearest point to the camera.
        var nearestByPath = new Dictionary<string, (float d, string clip)>();
        foreach (BossPose pose in BossPoses(table, l))
        {
            float d = float.PositiveInfinity;
            foreach (Vector3 point in StickFigure) d = Mathf.Min(d, Vector3.Distance(pose.eye, pose.position + pose.rotation * point));
            string key = Regex.Replace(pose.path, " \\(.*\\)$", "");
            if (!nearestByPath.TryGetValue(key, out var best) || d < best.d) nearestByPath[key] = (d, pose.path + " at " + pose.position.ToString("F1") + ", eye " + pose.eye.ToString("F1"));
        }
        foreach (var pair in nearestByPath)
        {
            // At the landing and the crash the clips' own poses are QuestDragonCheck's (the mesh, at those anchors).
            bool onGround = pair.Key == "the arrival" || pair.Key.StartsWith("the veer", StringComparison.Ordinal) || pair.Key == "the rise into the veer" ||
                            pair.Key == "the rage's leap" || pair.Key == "the glide back to its landing" || pair.Key == "the crash-landing in the yard" ||
                            pair.Key.StartsWith("the slash", StringComparison.Ordinal) || pair.Key == "standing on its marks" || pair.Key == "the hop between its marks";
            float need = onGround ? rule - 1.5f : rule;
            Report(meshMeasures || pair.Value.d >= need, "dragon: " + pair.Key + ": its stick figure keeps " + pair.Value.d.ToString("0.00", CultureInfo.InvariantCulture) +
                  " m from the camera (" + (meshMeasures ? "Dragon.fbx's mesh is measured below" : "at least " + need.ToString("0.0", CultureInfo.InvariantCulture)) +
                  "; " + pair.Value.clip + ")");
        }
    }

    /// <summary>A check whose measured numbers are worth reading when it passes too (the 7 m rule).</summary>
    private static void Report(bool ok, string what)
    {
        if (ok) Debug.Log("[QuestSelfTest] ok: " + what);
        Check(ok, what);
    }

    // ---------------------------------------------------------------- the 7 m rule and the clearance on the real mesh

    private const string BossFbx = "Assets/Quest/Art/Dragon/Dragon.fbx";

    /// <summary>Dragon.fbx's vertices in its root's space in every frame (10 a second) of the flight clips, and its Chest socket per frame.</summary>
    private class BossFrames
    {
        public readonly Dictionary<string, List<Vector3[]>> verts = new Dictionary<string, List<Vector3[]>>();
        public readonly Dictionary<string, List<Vector3>> chests = new Dictionary<string, List<Vector3>>();
        public bool Complete => verts.ContainsKey("Dive") && verts.ContainsKey("Hover");
        public int Vertices => verts.TryGetValue("Dive", out List<Vector3[]> d) && d.Count > 0 ? d[0].Length : 0;

        /// <summary>The frames of 'clip' (Hover's for a clip not sampled).</summary>
        public void Of(string clip, out List<Vector3[]> v, out List<Vector3> c)
        {
            if (verts.TryGetValue(clip, out v) && chests.TryGetValue(clip, out c)) return;
            v = verts["Hover"];
            c = chests["Hover"];
        }
    }

    /// <summary>
    /// Samples Dragon.fbx's flight clips (null when it does not import); 'whilePosed' runs with the posed instance and
    /// its takes before the instance goes again.
    /// </summary>
    private static BossFrames SampleBoss(Action<GameObject, Dictionary<string, AnimationClip>> whilePosed)
    {
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(BossFbx);
        if (prefab == null) return null;
        var clips = new Dictionary<string, AnimationClip>();
        foreach (Object asset in AssetDatabase.LoadAllAssetRepresentationsAtPath(BossFbx))
        {
            if (!(asset is AnimationClip clip) || clip.name.StartsWith("__preview__", StringComparison.Ordinal)) continue;
            string name = clip.name.Substring(clip.name.LastIndexOf('|') + 1);
            if (!clips.ContainsKey(name)) clips[name] = clip;
        }
        GameObject instance = Object.Instantiate(prefab);
        instance.hideFlags = HideFlags.DontSave;
        instance.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
        instance.transform.localScale = Vector3.one;
        var frames = new BossFrames();
        try
        {
            Transform chest = QuestDragonModel.FindSocket(instance.transform, QuestNames.SocketChest);
            foreach (string name in new[] { "Hover", "Land", "TakeOff", "Dive", "Crash", "Downed", "Death", "Fly", "Glide",
                                            "Idle", "FireBreath", "FireBreathB", "Roar", "GetHit", "GetHitB", "Stunned" })
            {
                if (!clips.TryGetValue(name, out AnimationClip clip)) continue;
                var list = new List<Vector3[]>();
                var chestList = new List<Vector3>();
                for (float t = 0f; t <= clip.length + 1e-4f; t += 0.1f)
                {
                    clip.SampleAnimation(instance, t);
                    list.Add(BakeVertices(instance.transform));
                    chestList.Add(chest != null ? instance.transform.InverseTransformPoint(chest.position) : new Vector3(0f, 2f, 1.5f));
                }
                frames.verts[name] = list;
                frames.chests[name] = chestList;
            }
            whilePosed?.Invoke(instance, clips);
        }
        finally
        {
            Object.DestroyImmediate(instance);
        }
        return frames;
    }

    /// <summary>The frames a pose looks at: its own clip time, or every 'loopStride'-th frame of a loop (a pose held for a while).</summary>
    private static void FrameRange(BossPose pose, int count, int loopStride, out int first, out int last, out int step)
    {
        first = 0;
        last = count - 1;
        step = Mathf.Max(1, loopStride);
        if (pose.clipTime < 0f) return;
        first = last = Mathf.Clamp(Mathf.RoundToInt(pose.clipTime / 0.1f), 0, count - 1);
        step = 1;
    }

    /// <summary>Per path (the name without its bracket): the nearest mesh point to the camera, and where.</summary>
    private static Dictionary<string, (float d, string where)> NearestByPath(List<BossPose> poses, BossFrames frames, int vertexStride, int loopStride)
    {
        var nearest = new Dictionary<string, (float d, string where)>();
        var reach = new Dictionary<Vector3[], float>();     // per frame: the farthest vertex from the root
        foreach (BossPose pose in poses)
        {
            frames.Of(pose.clip, out List<Vector3[]> set, out _);
            string key = Regex.Replace(pose.path, " \\(.*\\)$", "");
            float bestD = nearest.TryGetValue(key, out var known) ? known.d : float.PositiveInfinity;
            // The placing is rigid (a rotation and a move): the eye in the root's space gives the same distances.
            Vector3 eye = Quaternion.Inverse(pose.rotation) * (pose.eye - pose.position);
            float eyeDistance = eye.magnitude;
            float d2 = float.PositiveInfinity;
            int frame = 0;
            FrameRange(pose, set.Count, loopStride, out int first, out int last, out int step);
            for (int f = first; f <= last; f += step)
            {
                Vector3[] v = set[f];
                if (!reach.TryGetValue(v, out float r))
                {
                    r = 0f;
                    foreach (Vector3 p in v) r = Mathf.Max(r, p.magnitude);
                    reach[v] = r;
                }
                // No vertex of this frame can come nearer than the path's nearest so far: nothing to measure.
                float floor = eyeDistance - r;
                if (floor > 0f && floor * floor >= Mathf.Min(d2, bestD * bestD)) continue;
                for (int i = 0; i < v.Length; i += vertexStride)
                {
                    float e = (v[i] - eye).sqrMagnitude;
                    if (e < d2) { d2 = e; frame = f; }
                }
            }
            if (d2 == float.PositiveInfinity) continue;
            float d = Mathf.Sqrt(d2);
            if (d < bestD) nearest[key] = (d, pose.path + ", " + pose.clip + " at " + (frame * 0.1f).ToString("0.0", CultureInfo.InvariantCulture) + " s");
        }
        return nearest;
    }

    /// <summary>The yard's solid architecture as temporary mesh colliders on layer 31 (back faces hit while they exist).</summary>
    private sealed class SolidColliders : IDisposable
    {
        public const int Layer = 31;
        public const int Mask = 1 << Layer;
        private readonly List<GameObject> made = new List<GameObject>();
        private readonly bool backfaces;

        public SolidColliders(BossLayout l)
        {
            backfaces = Physics.queriesHitBackfaces;
            foreach (var s in l.solids)
            {
                var go = new GameObject("QuestSelfTest clearance " + s.name) { hideFlags = HideFlags.HideAndDontSave, layer = Layer };
                go.transform.SetPositionAndRotation(s.position, s.rotation);
                go.transform.localScale = s.scale;
                go.AddComponent<MeshCollider>().sharedMesh = s.mesh;
                made.Add(go);
            }
            Physics.SyncTransforms();
            Physics.queriesHitBackfaces = true;
        }

        public void Dispose()
        {
            Physics.queriesHitBackfaces = backfaces;
            foreach (GameObject go in made) Object.DestroyImmediate(go);
            made.Clear();
        }
    }

    /// <summary>
    /// Per path: the deepest mesh point behind the yard's solid architecture as seen from the dragon's own Chest socket
    /// and from its root (lines from both to the point cross a wall, the gatehouse or the cliff: a point hidden from only
    /// one of them is in the open round a corner), and where. Needs SolidColliders.
    /// </summary>
    private static Dictionary<string, (float depth, string where)> ClearanceByPath(List<BossPose> poses, BossFrames frames, int vertexStride, int loopStride, ref int lines)
    {
        var worst = new Dictionary<string, (float depth, string where)>();
        foreach (BossPose pose in poses)
        {
            frames.Of(pose.clip, out List<Vector3[]> set, out List<Vector3> chestSet);
            string key = Regex.Replace(pose.path, " \\(.*\\)$", "");
            if (!worst.ContainsKey(key)) worst[key] = (0f, "");
            // Nothing of the castle within the model's reach of its root: nothing to measure at this pose.
            if (!Physics.CheckSphere(pose.position + pose.rotation * new Vector3(0f, 2.5f, 0f), 9.5f, SolidColliders.Mask, QueryTriggerInteraction.Ignore)) continue;
            Matrix4x4 place = Matrix4x4.TRS(pose.position, pose.rotation, Vector3.one);
            FrameRange(pose, set.Count, loopStride, out int first, out int last, out int step);
            Vector3 low = place.MultiplyPoint3x4(new Vector3(0f, 0.3f, 0f));
            for (int f = first; f <= last; f += step)
            {
                Vector3 from = place.MultiplyPoint3x4(chestSet[f]);
                Vector3[] v = set[f];
                for (int i = 0; i < v.Length; i += vertexStride)
                {
                    Vector3 to = place.MultiplyPoint3x4(v[i]);
                    lines++;
                    if (!Physics.Linecast(from, to, out RaycastHit hit, SolidColliders.Mask, QueryTriggerInteraction.Ignore)) continue;
                    // Seen from its root too? Then the point is in the open round a corner (a wing beside the arch's jamb).
                    lines++;
                    if (!Physics.Linecast(low, to, out RaycastHit hit2, SolidColliders.Mask, QueryTriggerInteraction.Ignore)) continue;
                    float depth = Mathf.Min(Vector3.Distance(hit.point, to), Vector3.Distance(hit2.point, to));
                    if (depth > worst[key].depth)
                        worst[key] = (depth, pose.path + ", " + pose.clip + " at " + (f * 0.1f).ToString("0.0", CultureInfo.InvariantCulture) + " s, root " +
                                             pose.position.ToString("F1") + ", into " + hit.collider.name.Replace("QuestSelfTest clearance ", "") + " at " + hit.point.ToString("F1"));
                }
            }
        }
        return worst;
    }

    /// <summary>How far a mesh point may pass into the yard's walls, gatehouse or cliff on a flight path (a wing tip brushing the stone).</summary>
    private const float ClearanceTolerance = 0.15f;

    /// <summary>
    /// On the ground under the arch (the slide to rest, pinned, its death): ART's prone pose X0 lays the wing arms past
    /// the gatehouse's tower corners at the recess' edges, low by the floor (about 0.5 m into the stone beside the
    /// jambs with DragonCrash where the portcullis needs it). Allowed up to this until LEVEL breaks those corners
    /// (b2w-requests.md, gp-dragon 12:55); logged as a warning when over ClearanceTolerance.
    /// </summary>
    private const float ArchClearanceTolerance = 0.6f;

    private static float ToleranceOf(string path) =>
        path.StartsWith("the slide under the arch", StringComparison.Ordinal) || path == "lying under the arch" ? ArchClearanceTolerance : ClearanceTolerance;

    /// <summary>
    /// Every vertex of Dragon.fbx in every frame (10 a second) of the clip each path plays, at every pose of every path:
    /// the 7 m rule. Then the boss never flies through the castle: in every third frame, no point of the mesh (every 6th
    /// vertex) lies behind the yard's solid architecture as seen from its Chest socket (Room6_Yard's renderers on the
    /// Architecture layer; the floor, the ramp and the props are not measured). And where the crash leaves it.
    /// </summary>
    private static void BossMesh(QuestSpellTable table, BossLayout l)
    {
        BossFrames frames = SampleBoss((instance, clips) => BossCrashRest(instance, clips, l));
        if (frames == null)
        {
            Check(true, "dragon: no Dragon.fbx: the mesh check of the flight paths is left to the stick figure");
            return;
        }
        if (!frames.Complete)
        {
            Check(false, "dragon: Dragon.fbx has no Dive or Hover take to measure the flight paths with");
            return;
        }
        float rule = table.Stage(QuestStage.DragonDive).nearestMetres;
        List<BossPose> poses = BossPoses(table, l);
        foreach (var pair in NearestByPath(poses, frames, 1, 1))
            Report(pair.Value.d >= rule, "dragon (Dragon.fbx, " + frames.Vertices + " vertices): " + pair.Key + ": nearest point " +
                  pair.Value.d.ToString("0.00", CultureInfo.InvariantCulture) + " m from the camera (" + pair.Value.where + "; at least " + rule + ")");
        WinchClear(poses, frames, l);
        if (l.solids.Count == 0)
        {
            Check(true, "dragon: no yard architecture in the scene: the flight paths' clearance is not measured");
            return;
        }
        var started = DateTime.Now;
        int lines = 0;
        Dictionary<string, (float depth, string where)> worst;
        using (new SolidColliders(l)) worst = ClearanceByPath(poses, frames, 6, 3, ref lines);
        Debug.Log(string.Format(CultureInfo.InvariantCulture, "[QuestSelfTest] dragon: clearance: {0} line(s) against {1} solid(s) in {2:0.0} s",
                                lines, l.solids.Count, (DateTime.Now - started).TotalSeconds));
        foreach (var pair in worst)
        {
            float tolerance = ToleranceOf(pair.Key);
            string line = "dragon (Dragon.fbx): " + pair.Key + ": " + (pair.Value.depth <= 0f
                ? "clear of the yard's walls, gatehouse and cliff"
                : "deepest point " + pair.Value.depth.ToString("0.00", CultureInfo.InvariantCulture) + " m into the stone (" + pair.Value.where + ")") +
                " (at most " + tolerance.ToString("0.00", CultureInfo.InvariantCulture) + " m)";
            bool ok = pair.Value.depth <= tolerance;
            if (pair.Value.depth > ClearanceTolerance && ok) Debug.LogWarning("[QuestSelfTest] WARNING: " + line);
            if (!ok && !dragonStrict)
            {
                Debug.LogWarning("[QuestSelfTest] WARNING (RunDragon fails on it; LEVEL's anchors or geometry): " + line);
                ok = true;
            }
            Report(ok, line);
        }
    }

    // ---------------------------------------------------------------- the holding chain's winch and the pinned dragon

    /// <summary>
    /// How far every point of the dragon must stay from the bounds of each part of the portcullis' holding chain and its
    /// winch (world-aligned boxes, so the real gap is larger): the final review (decision 48) found the winch drum at the
    /// chain's foot where the pinned dragon's right wing lands, so the lit chain seemed to end at its wing wrist ("the
    /// dragon is chained") and the drum sat in the membrane.
    /// </summary>
    private const float WinchMargin = 0.4f;

    /// <summary>True when t or one of its parents is named 'name'.</summary>
    private static bool UnderNamed(Transform t, string name)
    {
        for (; t != null; t = t.parent) if (t.name == name) return true;
        return false;
    }

    /// <summary>A renderer's world bounds from its mesh (a switched-off renderer's own bounds are empty).</summary>
    private static Bounds WorldBounds(MeshFilter filter)
    {
        Bounds local = filter.sharedMesh.bounds;
        Matrix4x4 m = filter.transform.localToWorldMatrix;
        var world = new Bounds(m.MultiplyPoint3x4(local.center), Vector3.zero);
        for (int i = 0; i < 8; i++)
            world.Encapsulate(m.MultiplyPoint3x4(local.center + Vector3.Scale(local.extents, new Vector3((i & 1) == 0 ? -1f : 1f, (i & 2) == 0 ? -1f : 1f, (i & 4) == 0 ? -1f : 1f))));
        return world;
    }

    /// <summary>
    /// The holding chain and its winch stay clear of the dragon where it comes to rest and lies: every vertex of Dragon.fbx
    /// in the slide under the arch (Crash to its last frame) and in every frame of Downed (pinned) and Death at DragonCrash
    /// stays at least WinchMargin from the bounds of every part of PortcullisChains and PortcullisWinch (Room6_Yard).
    /// </summary>
    private static void WinchClear(List<BossPose> poses, BossFrames frames, BossLayout l)
    {
        if (l.winch.Count == 0)
        {
            Check(true, "dragon: no holding chain or winch in the scene: their clearance of the pinned dragon is not measured");
            return;
        }
        // All parts together: no part is nearer a point than this box is (a quick skip for the points far from it).
        Bounds all = l.winch[0].bounds;
        foreach (var part in l.winch) all.Encapsulate(part.bounds);
        float best = float.PositiveInfinity;
        string where = "";
        Vector3 at = Vector3.zero;
        foreach (BossPose pose in poses)
        {
            if (pose.path != "lying under the arch" && !pose.path.StartsWith("the slide under the arch", StringComparison.Ordinal)) continue;
            frames.Of(pose.clip, out List<Vector3[]> set, out _);
            Matrix4x4 place = Matrix4x4.TRS(pose.position, pose.rotation, Vector3.one);
            FrameRange(pose, set.Count, 1, out int first, out int last, out int step);
            for (int f = first; f <= last; f += step)
                foreach (Vector3 v in set[f])
                {
                    Vector3 p = place.MultiplyPoint3x4(v);
                    if (all.SqrDistance(p) >= best * best) continue;
                    foreach (var part in l.winch)
                    {
                        float d = part.bounds.SqrDistance(p);
                        if (d >= best * best) continue;
                        best = Mathf.Sqrt(d);
                        at = p;
                        where = part.name + ", " + pose.path + ", " + pose.clip + " at " + (f * 0.1f).ToString("0.0", CultureInfo.InvariantCulture) + " s";
                    }
                }
        }
        string parts = "";
        foreach (var part in l.winch)
            if (part.name != "ChainGrate" && part.name != "PulleyWheel")
                parts += (parts.Length > 0 ? ", " : "") + part.name + " y " + part.bounds.min.y.ToString("0.00", CultureInfo.InvariantCulture) + ".." +
                         part.bounds.max.y.ToString("0.00", CultureInfo.InvariantCulture);
        Report(best >= WinchMargin, "dragon (Dragon.fbx): the portcullis' holding chain and its winch stay clear of the dragon at rest under the arch " +
               "(the slide's end, pinned, its death): nearest point " + best.ToString("0.00", CultureInfo.InvariantCulture) + " m from their bounds (" + where +
               ", at " + at.ToString("F2") + ") (at least " + WinchMargin.ToString("0.00", CultureInfo.InvariantCulture) +
               " m; " + parts + ")");
    }

    // ---------------------------------------------------------------- proposing a circle (a tool for LEVEL's anchors)

    /// <summary>The look's numbers (QuestDragon's lookFromDegrees, lookMaxDegrees and lookSideFromDegrees as built).</summary>
    private const float LookFrom = 4f, LookMax = 18f, LookSideFrom = 22f;

    /// <summary>QuestDragon's lookSideMaxDegrees as built, or QUEST_DRAGON_LOOK_SIDE to try another.</summary>
    private static float LookSideMax
    {
        get
        {
            string v = Environment.GetEnvironmentVariable("QUEST_DRAGON_LOOK_SIDE");
            return !string.IsNullOrEmpty(v) && float.TryParse(v, NumberStyles.Float, CultureInfo.InvariantCulture, out float d) ? d : 30f;
        }
    }

    /// <summary>
    /// How much of the circling the player sees from the yard's station, the view following it up as QuestDragon.Look
    /// tilts it: the share of the circle (its Chest socket, both bobs) inside the picture and clear of the HUD's stage
    /// card (the top middle: x 0.13-0.87; the chest under y 0.74 there, so its wings clear the card at 0.81), whether
    /// the wind-up at the dive start is seen, and how far the circle is from the camera on average.
    /// </summary>
    /// <summary>A point is seen from the yard's station, the view following the boss up and sideways (QuestDragon.Look): in the picture, clear of the stage card.</summary>
    private static bool SeenFromYard(BossLayout l, Vector3 world)
    {
        if (!ViewFromYard(l, world, world, out float x, out float y)) return false;
        if (x < 0.03f || x > 0.97f || y < 0.03f || y > 0.97f) return false;
        return !(x > 0.13f && x < 0.87f && y > 0.74f);
    }

    /// <summary>How high over its root the hovering boss reaches (metres; its head and raised wings), and the lowest edge of the rage's prompt banner (viewport y).</summary>
    private const float BankTop = 4.5f, BannerBottom = 0.72f;

    /// <summary>
    /// Where 'world' is in the picture from the yard's station (viewport x, y; false behind the camera), the view following
    /// 'lookAt' up and sideways as QuestDragon.Look follows the boss's chest.
    /// </summary>
    private static bool ViewFromYard(BossLayout l, Vector3 world, Vector3 lookAt, out float x, out float y)
    {
        float aspect = 16f / 9f, tanHalf = Mathf.Tan(l.fov * 0.5f * Mathf.Deg2Rad);
        float look = QuestDragonFlight.LookUp(QuestDragonFlight.Elevation(l.yard, lookAt), LookFrom, LookMax);
        float side = QuestDragonFlight.LookSide(QuestDragonFlight.Bearing(l.yard, l.yardRot.eulerAngles.y, lookAt), LookSideFrom, LookSideMax);
        Vector3 v = Quaternion.Inverse(Quaternion.Euler(0f, side, 0f) * l.yardRot * Quaternion.Euler(-look, 0f, 0f)) * (world - l.yard);
        x = y = 0f;
        if (v.z <= 0.1f) return false;
        x = 0.5f + v.x / (v.z * tanHalf * aspect) * 0.5f;
        y = 0.5f + v.y / (v.z * tanHalf) * 0.5f;
        return true;
    }

    private static float CircleSeen(BossLayout l, BossFrames frames, out bool bankSeen, out float meanDistance)
    {
        var circle = QuestDragonFlight.CircleOf(l.orbit, 1f);
        Vector3 chest = frames.chests["Hover"][0];
        bool Seen(Vector3 world) => SeenFromYard(l, world);
        int seen = 0, all = 0;
        float distance = 0f;
        foreach (float bob in new[] { -0.5f, 0.5f })
            for (int i = 0; i < 48; i++)
            {
                float a = i * Mathf.PI * 2f / 48f;
                Vector3 p = QuestDragonFlight.CirclePoint(circle, a) + Vector3.up * bob;
                Quaternion r = QuestDragonFlight.Facing(QuestDragonFlight.CircleTangent(circle, a), -25f, 25f);
                all++;
                distance += Vector3.Distance(l.yard, p + r * chest);
                if (Seen(p + r * chest)) seen++;
            }
        float back = QuestDragonFlight.AngleOf(circle, l.diveStart);
        Vector3 b0 = QuestDragonFlight.CirclePoint(circle, back);
        bankSeen = Seen(QuestDragonFlight.BankPoint(b0, Vector3.zero, 1f, 1f) + chest);
        meanDistance = all > 0 ? distance / all : 0f;
        return all > 0 ? (float)seen / all : 0f;
    }

    /// <summary>"a0,a1,da;..." -> five lists of values from a0 to a1 in steps of da.</summary>
    private static float[][] CircleGrid(string spec)
    {
        string[] parts = spec.Split(';');
        var result = new float[5][];
        for (int i = 0; i < 5; i++)
        {
            string[] p = (i < parts.Length ? parts[i] : "0,0,1").Split(',');
            float a0 = float.Parse(p[0], CultureInfo.InvariantCulture), a1 = p.Length > 1 ? float.Parse(p[1], CultureInfo.InvariantCulture) : a0;
            float da = p.Length > 2 ? Mathf.Max(0.01f, float.Parse(p[2], CultureInfo.InvariantCulture)) : 1f;
            var list = new List<float>();
            for (float a = a0; a <= a1 + 1e-3f; a += da) list.Add(a);
            result[i] = list.ToArray();
        }
        return result;
    }

    /// <summary>
    /// -executeMethod QuestGameplaySelfTest.ProposeDragonCircle: tries circles over the yard (centre, radius, height and
    /// where the dive starts) against the scene's layout and Dragon.fbx, coarsely (every 16th vertex, every 4th frame):
    /// the 7 m rule on every path, the clearance of the castle, and how much of the circling the player sees. Logs the
    /// best ones that pass; check the chosen one with QUEST_DRAGON_ORBIT and RunDragon before asking LEVEL for it.
    /// </summary>
    public static void ProposeDragonCircle()
    {
        ArenaBuild.Steps(() =>
        {
            var table = ScriptableObject.CreateInstance<QuestSpellTable>();
            try
            {
                BossLayout l = BossLayout.Load(table);
                BossFrames frames = SampleBoss(null);
                if (frames == null || !frames.Complete) throw new InvalidOperationException("[QuestSelfTest] dragon circle: no Dragon.fbx to measure with");
                float rule = table.Stage(QuestStage.DragonDive).nearestMetres;
                var results = new List<(float seen, bool bank, float nearest, float depth, float distance, string what, float dive)>();
                var started = DateTime.Now;
                int lines = 0, unseen = 0, tooNear = 0;
                using (new SolidColliders(l))
                {
                    float current = CircleSeen(l, frames, out bool currentBank, out float currentDistance);
                    Debug.Log(string.Format(CultureInfo.InvariantCulture, "[QuestSelfTest] dragon circle: the scene's circle is seen {0:P0} of the time (wind-up seen: {1}), {2:0.0} m away on average; fov {3:0.#}",
                                            current, currentBank, currentDistance, l.fov));
                    // The grid: QUEST_DRAGON_CIRCLE_GRID="cx0,cx1,dcx;cz0,cz1,dcz;r0,r1,dr;cy0,cy1,dcy;a0,a1,da" (degrees for the dive
                    // start round the circle, 0 = its back), else the default below.
                    float[][] grid = CircleGrid(Environment.GetEnvironmentVariable("QUEST_DRAGON_CIRCLE_GRID") ??
                                                "-2,10,3;88,97,3;5,8,1.5;11,17,2;-40,40,40");
                    foreach (float cx in grid[0])
                    foreach (float cz in grid[1])
                    foreach (float r in grid[2])
                    foreach (float cy in grid[3])
                    foreach (float startDeg in grid[4])
                    {
                        var c = new Vector3(cx, cy, cz);
                        float a = startDeg * Mathf.Deg2Rad;
                        Vector3 start = c + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * r + Vector3.up * 0.5f;
                        string what = string.Format(CultureInfo.InvariantCulture, "QUEST_DRAGON_ORBIT=\"{0},{1},{2},{3},{4:0.##},{5:0.##},{6:0.##}\"",
                                                    cx, cy, cz, r, start.x, start.y, start.z);
                        BossLayout k = l.WithOrbit(c, r, start, what);
                        float seen = CircleSeen(k, frames, out bool bank, out float distance);
                        if (seen < 0.4f) { unseen++; continue; }
                        List<BossPose> poses = BossPoses(table, k);
                        float nearest = float.PositiveInfinity;
                        foreach (var pair in NearestByPath(poses, frames, 16, 4)) nearest = Mathf.Min(nearest, pair.Value.d);
                        if (nearest < rule) { tooNear++; continue; }
                        float depth = 0f;      // beyond each path's tolerance (the arch's ground contact is LEVEL's, the same for every circle)
                        foreach (var pair in ClearanceByPath(poses, frames, 16, 4, ref lines))
                            depth = Mathf.Max(depth, pair.Value.depth - (ToleranceOf(pair.Key) - ClearanceTolerance));
                        results.Add((seen, bank, nearest, depth, distance, what, Vector3.Distance(start, l.pullUp)));
                    }
                }
                // Clear of the castle first, then the wind-up seen, then more of the circle seen (in 5 % steps), then nearer.
                results.Sort((p, q) =>
                {
                    int c = (q.depth <= ClearanceTolerance).CompareTo(p.depth <= ClearanceTolerance);
                    if (c == 0) c = q.bank.CompareTo(p.bank);
                    if (c == 0) c = Mathf.RoundToInt(q.seen * 20f).CompareTo(Mathf.RoundToInt(p.seen * 20f));
                    return c != 0 ? c : p.distance.CompareTo(q.distance);
                });
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "[QuestSelfTest] dragon circle: {0} candidate(s) kept ({3} seen too little, {4} too near), {1} line(s), {2:0} s",
                                        results.Count, lines, (DateTime.Now - started).TotalSeconds, unseen, tooNear));
                for (int i = 0; i < Mathf.Min(25, results.Count); i++)
                    Debug.Log(string.Format(CultureInfo.InvariantCulture, "[QuestSelfTest] dragon circle {0,2}: seen {1:P0}, wind-up seen {2}, {3:0.0} m away, nearest {4:0.00} m, into the stone {5:0.00} m, a dive of {7:0.0} m: {6}",
                                            i + 1, results[i].seen, results[i].bank, results[i].distance, results[i].nearest, results[i].depth, results[i].what, results[i].dive));
            }
            finally
            {
                Object.DestroyImmediate(table);
            }
        });
    }

    /// <summary>
    /// 5.3-5.4's Accept for where the crash leaves it: Crash's last frame at DragonCrash puts the Chest socket under the
    /// arch and the Head socket in the gate passage beyond the portcullis' plane; and the shut portcullis (PortcullisDown)
    /// rests on its shoulders without passing into the body: in Crash's last frame and in every frame of Downed (the
    /// portcullis slams during it) and of Death, the highest point of the mesh under the rail's footprint (the
    /// portcullis' width, its rail's 0.2 m depth) is at most 2 cm above the rail and at most 0.25 m below it.
    /// </summary>
    private static void BossCrashRest(GameObject instance, Dictionary<string, AnimationClip> clips, BossLayout l)
    {
        if (!clips.TryGetValue("Crash", out AnimationClip crash))
        {
            Check(false, "dragon: Dragon.fbx has no Crash take");
            return;
        }
        Transform chest = QuestDragonModel.FindSocket(instance.transform, QuestNames.SocketChest);
        Transform head = QuestDragonModel.FindSocket(instance.transform, QuestNames.SocketHead);
        if (chest == null || head == null)
        {
            Check(false, "dragon: Dragon.fbx has no Chest or Head socket");
            return;
        }
        if (!l.hasPortcullis)
        {
            Check(true, "dragon: no portcullis in the scene: the crash's rest under the arch is not measured");
            return;
        }
        Matrix4x4 place = Matrix4x4.TRS(l.crash, l.crashRot, Vector3.one);
        Matrix4x4 toGate = Matrix4x4.TRS(l.portcullisDown, l.portcullisRot, Vector3.one).inverse;   // x across, y up, z into the passage
        float half = l.portcullisSize.x * 0.5f, rail = -l.portcullisSize.y * 0.5f;
        Vector3 Gate(Transform socket) => toGate.MultiplyPoint3x4(place.MultiplyPoint3x4(instance.transform.InverseTransformPoint(socket.position)));

        crash.SampleAnimation(instance, crash.length);
        Vector3 c = Gate(chest), h = Gate(head);
        Report(Mathf.Abs(c.x) <= half - 0.3f && c.z >= -0.6f && c.z <= 5f && Mathf.Abs(h.x) <= half && h.z >= 0.5f,
               "dragon: the crash ends with the Chest socket under the arch (" + c.x.ToString("0.00", CultureInfo.InvariantCulture) + " m across, " +
               c.z.ToString("0.00", CultureInfo.InvariantCulture) + " m behind the portcullis' plane) and the head in the passage (" +
               h.z.ToString("0.00", CultureInfo.InvariantCulture) + " m behind it)");

        // The top of the body under the rail, frame by frame (relative to the rail: + passes into the body).
        float worstAbove = float.NegativeInfinity, worstBelow = float.PositiveInfinity;
        string atAbove = "", atBelow = "";
        void Measure(string clipName, float t)
        {
            float top = float.NegativeInfinity;
            foreach (Vector3 v in BakeVertices(instance.transform))
            {
                Vector3 g = toGate.MultiplyPoint3x4(place.MultiplyPoint3x4(v));
                if (Mathf.Abs(g.x) <= half && Mathf.Abs(g.z) <= 0.1f && g.y > top) top = g.y;
            }
            float d = top - rail;
            string at = clipName + " at " + t.ToString("0.0", CultureInfo.InvariantCulture) + " s";
            if (d > worstAbove) { worstAbove = d; atAbove = at; }
            if (d < worstBelow) { worstBelow = d; atBelow = at; }
        }
        Measure("Crash", crash.length);
        foreach (string name in new[] { "Downed", "Death" })
        {
            if (!clips.TryGetValue(name, out AnimationClip clip)) continue;
            for (float t = 0f; t <= clip.length + 1e-4f; t += 0.1f)
            {
                clip.SampleAnimation(instance, t);
                Measure(name, t);
            }
        }
        Report(worstAbove <= 0.02f && worstBelow >= -0.25f,
               "dragon: the shut portcullis' rail (" + (l.portcullisDown.y + rail - l.crash.y).ToString("0.00", CultureInfo.InvariantCulture) +
               " m above the yard) rests on the shoulders: the body's top under it is " + (-worstBelow).ToString("0.00", CultureInfo.InvariantCulture) +
               " m below it at most (" + atBelow + ") and " + worstAbove.ToString("0.00", CultureInfo.InvariantCulture) + " m above it at most (" + atAbove +
               "; at most 0.25 below, 0.02 above)");
    }

    /// <summary>The model's vertices in its root's space (the root at the origin): skinned meshes baked, rigid ones (the plates) as they are.</summary>
    private static Vector3[] BakeVertices(Transform root)
    {
        var all = new List<Vector3>();
        var baked = new Mesh();
        Matrix4x4 toRoot = root.worldToLocalMatrix;
        foreach (Renderer r in root.GetComponentsInChildren<Renderer>(false))
        {
            Mesh mesh;
            Matrix4x4 m;
            if (r is SkinnedMeshRenderer skinned)
            {
                if (skinned.sharedMesh == null) continue;
                skinned.BakeMesh(baked, true);
                mesh = baked;
                m = toRoot * Matrix4x4.TRS(skinned.transform.position, skinned.transform.rotation, Vector3.one);
            }
            else
            {
                var filter = r.GetComponent<MeshFilter>();
                if (filter == null || filter.sharedMesh == null) continue;
                mesh = filter.sharedMesh;
                m = toRoot * r.transform.localToWorldMatrix;
            }
            foreach (Vector3 v in mesh.vertices) all.Add(m.MultiplyPoint3x4(v));
        }
        Object.DestroyImmediate(baked);
        return all.ToArray();
    }
}
