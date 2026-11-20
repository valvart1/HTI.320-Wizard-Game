using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using KinectWand;
using UnityEditor;
using UnityEngine;
using WandArena;
using WandQuest;
using Object = UnityEngine.Object;

/// <summary>
/// A quick self test of the gameplay's rules and maths, without entering Play mode: the cast judge, the help
/// ladder, the aim measure, the camera curve, the plank's plane, snap zone and help timers, the HUD's gesture
/// tracer, the command line, the autopilot's datagrams
/// (under a culture that writes a decimal comma, like the laptop's) and the spell table. The project has no test
/// framework package, so this is a plain editor method:
///   menu Wizard Quest/Gameplay Self Test, or -executeMethod QuestGameplaySelfTest.Run
///   (Tools/quest-check.sh gameplay --method QuestGameplaySelfTest.Run)
/// It logs one line per check and throws at the end if any failed (batch mode then exits with code 1).
/// The whole game in play is tested by the autopilot: Tools/quest-smoke.sh gameplay 80 -quest-autopilot.
/// </summary>
public static class QuestGameplaySelfTest
{
    private static int passed;
    private static readonly List<string> Failures = new List<string>();

    [MenuItem("Wizard Quest/Gameplay Self Test")]
    public static void Run()
    {
        ArenaBuild.Steps(RunChecks);
    }

    private static void RunChecks()
    {
        passed = 0;
        Failures.Clear();
        Judge();
        Help();
        Aim();
        CameraCurve();
        Plank();
        CommandLine();
        Datagrams();
        SpellTable();
        Tracer();
        Ease();

        string summary = string.Format(CultureInfo.InvariantCulture, "[QuestSelfTest] {0} check(s) passed, {1} failed", passed, Failures.Count);
        if (Failures.Count > 0) throw new InvalidOperationException(summary + ":\n  " + string.Join("\n  ", Failures));
        Debug.Log(summary);
    }

    private static void Check(bool ok, string what)
    {
        if (ok) passed++;
        else
        {
            Failures.Add(what);
            Debug.LogError("[QuestSelfTest] FAILED: " + what);
        }
    }

    private static bool Near(float a, float b, float tolerance = 1e-3f) => Mathf.Abs(a - b) <= tolerance;
    private static bool Near(Vector3 a, Vector3 b, float tolerance = 1e-3f) => Vector3.Distance(a, b) <= tolerance;

    // ---------------------------------------------------------------- the rules

    private static void Judge()
    {
        QuestSpellTable table = ScriptableObject.CreateInstance<QuestSpellTable>();
        QuestSpellEntry ignite = table.ForStage(QuestStage.Lantern), levitation = table.ForStage(QuestStage.Chasm);

        Check(QuestDirector.Judge(true, ignite, ignite, true, out _), "the right spell on the target succeeds");
        Check(!QuestDirector.Judge(true, ignite, levitation, true, out QuestFizzle why) && why == QuestFizzle.WrongSpell, "another spell is WrongSpell");
        Check(!QuestDirector.Judge(true, ignite, null, true, out why) && why == QuestFizzle.WrongSpell, "a gesture not in the table is WrongSpell");
        Check(!QuestDirector.Judge(true, ignite, ignite, false, out why) && why == QuestFizzle.OffTarget, "the right spell beside the target is OffTarget");
        Check(!QuestDirector.Judge(false, ignite, ignite, true, out why) && why == QuestFizzle.Busy, "a cast outside Aiming is Busy");
        Check(!QuestDirector.Judge(true, null, ignite, true, out why) && why == QuestFizzle.Busy, "a cast in the victory is Busy");
        Object.DestroyImmediate(table);
    }

    private static void Help()
    {
        var director = new GameObject("SelfTestDirector").AddComponent<QuestDirector>();
        try
        {
            float hint = director.stuckHintSeconds, anywhere = director.stuckAssistSeconds, any = director.anyCastSeconds;
            Check(hint < anywhere && anywhere < any && any < director.solveItselfSeconds && director.solveItselfSeconds <= 120f,
                  "the help comes in order and the obstacle solves itself within 2 minutes");
            Check(QuestDirector.HelpAt(0f, hint, anywhere, any) == QuestHelp.None && QuestDirector.HelpAt(hint, hint, anywhere, any) == QuestHelp.Hint &&
                  QuestDirector.HelpAt(anywhere + 1f, hint, anywhere, any) == QuestHelp.AimAnywhere && QuestDirector.HelpAt(any, hint, anywhere, any) == QuestHelp.AnyCast,
                  "the help steps: none, hint, aim anywhere, any gesture");
            Check(director.fizzleHoldMax <= 2f && director.earlyCastSeconds > 0f, "an unrecognized piece waits at most 2 s; a cast just before arriving is kept");
        }
        finally
        {
            Object.DestroyImmediate(director.gameObject);
        }
    }

    // ---------------------------------------------------------------- aiming

    private static void Aim()
    {
        // A 1 m sphere 10 m away with a 60 degree field of view: the screen is 11.55 m high there.
        Check(Near(QuestAim.ApparentRadius(1f, 10f, 60f), 1f / (20f * Mathf.Tan(30f * Mathf.Deg2Rad))), "apparent radius");
        Check(Near(QuestAim.ApparentRadius(1f, 5f, 60f), 2f * QuestAim.ApparentRadius(1f, 10f, 60f)), "twice as close looks twice as big");
        Check(Near(QuestAim.ScreenDistance(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.8f), 16f / 9f), 0.3f), "vertical distance in screen heights");
        Check(Near(QuestAim.ScreenDistance(new Vector2(0.4f, 0.5f), new Vector2(0.5f, 0.5f), 16f / 9f), 0.1f * 16f / 9f), "horizontal distance counts by the aspect ratio");

        // The lantern from the entrance (QUEST-SPEC.md 2.3): its aim circle with the starting assist.
        float lantern = QuestAim.ApparentRadius(0.75f, 4.5f, 58f) + 0.12f;
        Check(lantern > 0.2f && lantern < 0.4f, "the lantern's aim circle is generous but not the whole screen (" + lantern.ToString("0.00", CultureInfo.InvariantCulture) + ")");
    }

    // ---------------------------------------------------------------- the camera's curve

    private static void CameraCurve()
    {
        // paths[1] of the spec: the chasm station, onto and off the bridge, the barrier station.
        var points = new List<Vector3> { new Vector3(0f, 1.62f, 12.8f), new Vector3(0f, 1.76f, 17.5f), new Vector3(0f, 1.76f, 21.5f), new Vector3(0f, 1.62f, 26.5f) };
        var turns = new List<Quaternion> { Quaternion.Euler(8f, 0f, 0f), Quaternion.Euler(6f, 0f, 0f), Quaternion.Euler(3f, 0f, 0f), Quaternion.Euler(1f, 0f, 0f) };

        QuestCameraMover.Evaluate(points, turns, 0f, out Vector3 p, out Quaternion r);
        Check(Near(p, points[0]) && Quaternion.Angle(r, turns[0]) < 0.1f, "the curve starts at the first station");
        QuestCameraMover.Evaluate(points, turns, 1f, out p, out r);
        Check(Near(p, points[3]) && Quaternion.Angle(r, turns[3]) < 0.1f, "the curve ends at the next station");

        float lastZ = float.NegativeInfinity, maxStep = 0f, maxTurn = 0f, minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
        Quaternion lastR = turns[0];
        Vector3 lastP = points[0];
        bool forward = true, level = true;
        for (int i = 1; i <= 200; i++)
        {
            QuestCameraMover.Evaluate(points, turns, i / 200f, out p, out r);
            forward &= p.z > lastZ - 1e-4f;
            level &= Mathf.Abs(p.x) < 1e-4f;
            maxStep = Mathf.Max(maxStep, Vector3.Distance(p, lastP));
            maxTurn = Mathf.Max(maxTurn, Quaternion.Angle(r, lastR));
            minY = Mathf.Min(minY, p.y);
            maxY = Mathf.Max(maxY, p.y);
            lastZ = p.z;
            lastP = p;
            lastR = r;
        }
        Check(forward, "the camera never moves backward");
        Check(level, "the camera stays in the middle of the way (no sideways drift)");
        Check(maxStep < 0.15f, "no jump along the curve (largest step " + maxStep.ToString("0.000", CultureInfo.InvariantCulture) + " m of 13.7 m in 200 steps)");
        Check(maxTurn < 0.5f, "the rotation turns smoothly");
        Check(minY > 1.55f && maxY < 1.85f, "the eye height stays near the waypoints (no big overshoot)");

        // A single segment (no waypoints) is a straight line.
        var two = new List<Vector3> { Vector3.zero, new Vector3(0f, 0f, 10f) };
        var twoTurns = new List<Quaternion> { Quaternion.identity, Quaternion.identity };
        QuestCameraMover.Evaluate(two, twoTurns, 0.5f, out p, out _);
        Check(Near(p, new Vector3(0f, 0f, 5f)), "without waypoints the path is straight");
    }

    // ---------------------------------------------------------------- the plank

    private static void Plank()
    {
        // The spec's plank plane: through the plank's start (-2, 16.6) and the slot (0, 19.5), +x toward the slot.
        var start = new Vector3(-2f, 0.07f, 16.6f);
        var slot = new Vector3(0f, 0.07f, 19.5f);
        Vector3 along = slot - start;
        along.y = 0f;
        var go = new GameObject("SelfTestPlane");
        try
        {
            Transform plane = go.transform;
            plane.SetPositionAndRotation(new Vector3(slot.x, 0f, slot.z), Quaternion.LookRotation(Vector3.Cross(along.normalized, Vector3.up), Vector3.up));
            var min = new Vector2(-along.magnitude - 0.8f, 0.35f);
            var max = new Vector2(1f, 2.4f);
            Check(Near(plane.right, along.normalized), "the plane's +x runs from the plank's start toward the slot");

            // From the chasm station, a ray at the snap point (0.5 m above the slot) hits it exactly.
            var eye = new Vector3(0f, 1.62f, 12.8f);
            Vector3 snap = slot + Vector3.up * 0.5f;
            Check(PlankController.PlaneGoal(new Ray(eye, (snap - eye).normalized), plane, min, max, out Vector3 goal) && Near(goal, snap, 0.01f),
                  "the plank goes where the pointer's ray meets its plane");
            // A ray far down is limited to the lowest height.
            Check(PlankController.PlaneGoal(new Ray(eye, (new Vector3(0f, -3f, 19.5f) - eye).normalized), plane, min, max, out goal) && Near(goal.y, 0.35f, 0.01f),
                  "the plank never goes below plankPlaneMin.y");
            // A ray along the plane or away from it gives no goal (the plank then stays where it is).
            Check(!PlankController.PlaneGoal(new Ray(eye, -plane.forward), plane, min, max, out _) ||
                  !PlankController.PlaneGoal(new Ray(eye, plane.forward), plane, min, max, out _), "a ray away from the plane gives no goal");

            // On screen, from the chasm station: the critic's player held the pointer on the left part of the
            // outline at viewport (0.45, 0.42) and the plank did not snap. Now that is inside the snap zone.
            var camera = new GameObject("SelfTestCamera").AddComponent<Camera>();
            try
            {
                camera.transform.SetPositionAndRotation(eye, Quaternion.Euler(8f, 0f, 0f));
                camera.fieldOfView = 58f;
                camera.aspect = 16f / 9f;
                Check(PlankController.PlaneGoal(camera.ViewportPointToRay(new Vector3(0.45f, 0.42f, 0f)), plane, min, max, out goal), "a goal for the critic's pointer");
                Vector3 a = camera.WorldToViewportPoint(goal), b = camera.WorldToViewportPoint(snap);
                float onScreen = QuestAim.ScreenDistance(a, b, camera.aspect);
                var defaults = new GameObject("SelfTestDefaults").AddComponent<PlankController>();
                Check(onScreen <= defaults.SnapScreenRadiusAt(0f),
                      "a plank that looks on the outline is in the snap zone, though it is far away in depth (" +
                      onScreen.ToString("0.000", CultureInfo.InvariantCulture) + " screen heights, " + Vector3.Distance(goal, snap).ToString("0.00", CultureInfo.InvariantCulture) + " m)");
                Object.DestroyImmediate(defaults.gameObject);
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
            }
        }
        finally
        {
            Object.DestroyImmediate(go);
        }

        var controller = new GameObject("SelfTestPlank").AddComponent<PlankController>();
        try
        {
            Check(Near(controller.SnapDistanceAt(0f), 1.5f) && Near(controller.SnapScreenRadiusAt(controller.widenFrom), 0.12f), "the snap zone starts at 0.12 screen heights or 1.5 m");
            Check(controller.widenFrom <= 5f && Near(controller.SnapScreenRadiusAt(60f), controller.widenedScreenRadius) &&
                  controller.widenedScreenRadius > controller.snapScreenRadius * 2f, "the snap zone soon grows to more than twice its size");
            Check(controller.autoPlaceSeconds <= 30f, "the plank goes in by itself after at most 30 s");
        }
        finally
        {
            Object.DestroyImmediate(controller.gameObject);
        }
    }

    // ---------------------------------------------------------------- command line

    private static void CommandLine()
    {
        QuestCommandLine.Settings s = QuestCommandLine.Parse(new[] { "WandArena.exe", "-arena-mute" });
        Check(!s.autopilot && !s.autopilotTrouble && Near(s.autopilotDelay, 3f) && Near(s.victorySeconds, 14f) && s.autopilotShots == "", "the defaults");

        s = QuestCommandLine.Parse(new[] { "x", "-quest-autopilot", "-quest-autopilot-delay", "1.5", "-quest-autopilot-loop", "-QUEST-AUTOPILOT-MISTAKES",
                                           "-quest-autopilot-trouble", "-quest-victory-seconds", "6", "-quest-autopilot-shots", "C:\\shots" });
        Check(s.autopilot && s.autopilotLoop && s.autopilotMistakes && s.autopilotTrouble, "the flags");
        Check(Near(s.autopilotDelay, 1.5f) && Near(s.victorySeconds, 6f), "numbers with a decimal point");
        Check(s.autopilotShots == "C:\\shots", "the screenshot folder");

        s = QuestCommandLine.Parse(new[] { "x", "-quest-autopilot-stuck" });
        Check(s.autopilotStuck && !s.autopilot, "the stuck player switch");

        s = QuestCommandLine.Parse(new[] { "x", "-quest-victory-seconds", "2,5", "-quest-autopilot-delay" });
        Check(Near(s.victorySeconds, 14f) && Near(s.autopilotDelay, 3f), "a decimal comma or a missing number keeps the default");
    }

    // ---------------------------------------------------------------- the autopilot's datagrams

    private static void Datagrams()
    {
        CultureInfo before = Thread.CurrentThread.CurrentCulture;
        try
        {
            // Like the laptop's Finnish locale: a decimal comma. (Built by hand, so the test needs no culture data.)
            var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            comma.NumberFormat.NumberDecimalSeparator = ",";
            Thread.CurrentThread.CurrentCulture = comma;

            string json = QuestDatagrams.Wand(12, 3.25, true, new Vector3(0.312f, -0.104f, 0.455f), new Vector3(0f, 0.6f, 0.8f), new Vector2(0.76f, 0.56f), 1.234f);
            Check(1.5f.ToString() == "1,5", "the test culture writes a decimal comma");
            Check(!json.Contains("0,312") && json.Contains("0.312"), "numbers are written with a decimal point under a decimal-comma culture");
            var wand = JsonUtility.FromJson<WandMessage>(json);
            Check(wand.type == WandMessage.TypeWand && wand.seq == 12 && Math.Abs(wand.t - 3.25) < 1e-6 && wand.tracked, "wand: type, seq, t, tracked");
            Check(wand.pos != null && wand.pos.Length == 3 && Near(wand.pos[1], -0.104f) && wand.screen != null && Near(wand.screen[0], 0.76f), "wand: pos and screen");

            var spell = JsonUtility.FromJson<WandMessage>(QuestDatagrams.Spell(13, 4.0, "circle", 0.92f, 0.8f));
            Check(spell.type == WandMessage.TypeSpell && spell.gesture == "circle" && Near(spell.confidence, 0.92f) && string.IsNullOrEmpty(spell.spell),
                  "spell: the gesture, the confidence, no arena spell name");

            var fail = JsonUtility.FromJson<WandMessage>(QuestDatagrams.CastFail(14, 4.5, "unrecognized", "", 0.35f, 0.8f));
            Check(fail.type == WandMessage.TypeCastFail && fail.reason == "unrecognized" && fail.best == "", "cast_fail");

            var status = JsonUtility.FromJson<WandMessage>(QuestDatagrams.Status(15, 5.0, "replay", 30f, true, WandInput.ProtocolVersion));
            Check(status.type == WandMessage.TypeStatus && status.sensor == "replay" && Near(status.fps, 30f) && status.player && status.version == "1", "status");

            var player = JsonUtility.FromJson<WandMessage>(QuestDatagrams.Player(1, 0.0, true, "autopilot"));
            Check(player.type == WandMessage.TypePlayer && player.present && player.id == "autopilot", "player");

            var start = JsonUtility.FromJson<WandMessage>(QuestDatagrams.CastStart(16, 5.5));
            Check(start.type == WandMessage.TypeCastStart && start.seq == 16, "cast_start");

            Check(QuestDatagrams.Player(1, 0.0, true, "a\"b").Contains("a\\\"b"), "quotes in strings are escaped");
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }

        // The autopilot's pose matches the bridge's screen mapping both ways.
        Vector2 point = new Vector2(0.23f, 0.31f);
        Check(Vector2.Distance(QuestAutopilot.ScreenOf(QuestAutopilot.HandPose(point)), point) < 1e-4f, "hand pose and screen point agree");
        Check(Near(QuestAutopilot.GestureOffset(0, 1f).z, 0.25f) && Near(QuestAutopilot.GestureOffset(3, 1f).y, 0.3f) &&
              Near(QuestAutopilot.GestureOffset(2, 1f).y, -0.3f) && Near(QuestAutopilot.GestureOffset(1, 1f), Vector3.zero, 1e-3f),
              "the gestures' shapes: thrust 25 cm forward, swipe 30 cm up, zigzag 30 cm down, the circle closes");
        Check(Near(QuestAutopilot.GestureOffset(2, 0f), Vector3.zero) && Near(QuestAutopilot.GestureOffset(1, 0f), Vector3.zero), "gestures start at the hand");
    }

    // ---------------------------------------------------------------- the spell table

    private static void SpellTable()
    {
        QuestSpellTable table = AssetDatabase.LoadAssetAtPath<QuestSpellTable>(QuestPaths.SpellTable);
        bool temporary = table == null;
        if (temporary) table = ScriptableObject.CreateInstance<QuestSpellTable>();
        try
        {
            var gestures = new HashSet<string>();
            for (int i = 0; i < 4; i++)
            {
                var stage = (QuestStage)i;
                QuestSpellEntry entry = table.ForStage(stage);
                Check(entry != null, "a spell for " + stage);
                if (entry == null) continue;
                Check(table.ForGesture(entry.gesture) == entry, stage + ": its gesture casts its spell");
                Check(gestures.Add(entry.gesture.ToLowerInvariant()), stage + ": no other obstacle uses the gesture " + entry.gesture);
                Check(QuestHudAtlas.GestureCell(entry.gesture) >= 0, stage + ": the HUD has an icon and the autopilot a movement for " + entry.gesture);
                Check(entry.successSeconds > 0f && !string.IsNullOrEmpty(entry.hint) && !string.IsNullOrEmpty(entry.objective), stage + ": texts and timing");
            }
            Check(table.ForStage(QuestStage.Victory) == null, "the victory needs no spell");
        }
        finally
        {
            if (temporary) Object.DestroyImmediate(table);
        }

        // The atlas layout: the four icons fill the top row, cells never overlap.
        Rect a = QuestHudAtlas.Uv(0), b = QuestHudAtlas.Uv(3), c = QuestHudAtlas.Uv(QuestHudAtlas.PointerRing);
        Check(Near(a.y, 0.5f) && Near(b.x, 0.75f) && Near(c.y, 0f) && Near(c.x, 0f) && Near(a.width, 0.25f), "the atlas cells");
    }

    // ---------------------------------------------------------------- the HUD's gesture tracer

    private static void Tracer()
    {
        // It follows the strokes QuestGestureIcons paints (cell pixels from the centre).
        Check(Near(QuestHud.TracePoint(2, 0f), new Vector3(-42f, 40f)) && Near(QuestHud.TracePoint(2, 1f), new Vector3(36f, -34f)), "the zigzag tracer runs along the Z");
        Vector2 end = QuestHud.TracePoint(1, 1f);
        Check(Near(end.magnitude, 40f, 0.01f) && Near(Mathf.Atan2(end.y, end.x) * Mathf.Rad2Deg, 50f, 0.1f), "the circle tracer ends at the arrow head (410 degrees)");
        Check(QuestHud.TracePoint(3, 1f).y > QuestHud.TracePoint(3, 0f).y + 80f, "the swipe tracer goes up");
        Check(QuestHud.TracePoint(0, 0.5f) == Vector2.zero, "the thrust tracer stays in the middle (it grows instead)");

        // The marker: above a low target, beside a high one (the lantern from the entrance), never on it.
        Vector2 low = QuestHud.MarkerPlace(new Vector2(0.25f, 0.25f), 0.2f, 16f / 9f, 0.09f, 0.62f);
        Check(Near(low.x, 0.25f) && low.y > 0.25f + 0.2f, "the marker floats above a low target");
        Vector2 lantern = QuestHud.MarkerPlace(new Vector2(0.4f, 0.53f), 0.15f, 16f / 9f, 0.09f, 0.62f);
        Check(lantern.x < 0.4f - 0.15f / (16f / 9f) && lantern.y <= 0.62f, "the marker goes beside a high target, on the far side from the middle");
        Vector2 edge = QuestHud.MarkerPlace(new Vector2(0.1f, 0.6f), 0.15f, 16f / 9f, 0.09f, 0.62f);
        Check(edge.x > 0.1f, "with no room on the far side it goes to the other side");
    }

    private static void Ease()
    {
        Check(Near(QuestEase.Smootherstep(0f), 0f) && Near(QuestEase.Smootherstep(1f), 1f) && Near(QuestEase.Smootherstep(0.5f), 0.5f), "smootherstep");
        Check(Near(QuestEase.Remap01(18f, 14f, 26f), 1f / 3f) && Near(QuestEase.Remap01(5f, 14f, 26f), 0f) && Near(QuestEase.Remap01(30f, 14f, 26f), 1f), "remap");
    }
}
