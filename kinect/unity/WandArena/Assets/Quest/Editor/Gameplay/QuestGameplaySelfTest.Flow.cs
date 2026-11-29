using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEditor;
using UnityEngine;
using WandArena;
using WandQuest;
using Object = UnityEngine.Object;

/// <summary>
/// The self test's checks of the storyline's flow (QuestDirector.Flow.cs, QuestCameraMover; Build 2): which stages
/// each length plays, where -quest-start-act begins, the boss reactions, the sanctum's new ending and the dawn, the
/// medium run's stations and walks, and the camera mover's waypoints (the climb's room swap listens to them). The
/// fight's part follows the fight plan (25 Nov 2026, QuestFightPlan): the same checks for every plan of FightSpecs,
/// with the phases it switches off left out of the lists, the stations and the reactions.
/// Called from RunChecks (Flow();), or alone: -executeMethod QuestGameplaySelfTest.RunFlow.
/// </summary>
public static partial class QuestGameplaySelfTest
{
    /// <summary>The flow's checks alone (batch: -executeMethod QuestGameplaySelfTest.RunFlow).</summary>
    public static void RunFlow()
    {
        ArenaBuild.Steps(() =>
        {
            passed = 0;
            Failures.Clear();
            Flow();
            string summary = string.Format(CultureInfo.InvariantCulture, "[QuestSelfTest] flow: {0} check(s) passed, {1} failed", passed, Failures.Count);
            if (Failures.Count > 0) throw new InvalidOperationException(summary + ":\n  " + string.Join("\n  ", Failures));
            Debug.Log(summary);
        });
    }

    private static void Flow()
    {
        var table = ScriptableObject.CreateInstance<QuestSpellTable>();
        QuestStageRows.ApplyTo(table);

        // The lengths (7.2): short is today's four, medium the whole storyline, full plays as medium until the Shades exist.
        QuestStage[] shortRun = QuestDirector.RunOf(table, QuestLength.Short);
        QuestStage[] mediumRun = QuestDirector.RunOf(table, QuestLength.Medium);
        QuestStage[] fullRun = QuestDirector.RunOf(table, QuestLength.Full);
        Check(SameStages(shortRun, table.shortStages), "flow: short plays today's four stages (" + string.Join(", ", shortRun) + ")");
        Check(mediumRun.Length == 13 && SameStages(mediumRun, table.mediumStages), "flow: medium plays all thirteen stages in order (" + mediumRun.Length + ")");
        Check(SameStages(fullRun, table.mediumStages) && Array.IndexOf(fullRun, QuestStage.GateShades) < 0 && Array.IndexOf(fullRun, QuestStage.CaveShades) < 0,
              "flow: full plays as medium (the Shades are Build 3's)");
        Check(QuestDirector.Built(QuestStage.GateKey) && QuestDirector.Built(QuestStage.DragonFire) && QuestDirector.Built(QuestStage.DragonPortcullis) &&
              QuestDirector.Built(QuestStage.FinalCrystal) && !QuestDirector.Built(QuestStage.GateShades) && !QuestDirector.Built(QuestStage.CaveShades),
              "flow: every stage is built but the Shades");

        // -quest-start-act (7.3): act 2 begins at the gate key, act 3 at the dragon's fire; short has neither.
        Check(QuestDirector.ActStartIndex(table, mediumRun, 2) == Array.IndexOf(mediumRun, QuestStage.GateKey), "flow: -quest-start-act 2 begins at GateKey");
        Check(QuestDirector.ActStartIndex(table, mediumRun, 3) == Array.IndexOf(mediumRun, QuestStage.DragonFire), "flow: -quest-start-act 3 begins at DragonFire");
        Check(QuestDirector.ActStartIndex(table, shortRun, 2) < 0, "flow: short has no act 2 to start at");

        // The medium run's stations, so its walks are 4, 5, 1, 6, 7, 8, 9, (none twice), 10, 11 and the dawn's push-in 12 (8.3).
        var stations = new List<int>();
        foreach (QuestStage stage in mediumRun) stations.Add(table.Stage(stage).station);
        int[] want = { 0, 5, 1, 2, 6, 3, 7, 8, 8, 8, 8, 9, 10 };
        Check(string.Join(",", stations) == string.Join(",", want), "flow: medium's stations " + string.Join(",", stations));
        Check(table.Stage(QuestStage.FinalCrystal).victoryStation == 11 && table.Stage(QuestStage.Crystal).victoryStation == 4,
              "flow: the dawn pushes in to station 11 (short's victory to 4)");

        // Boss reactions (2.6, 5.0): between the yard's phases, at its station; none before the walks. The default plan's
        // breathers are 3-4 s (the arm's rest, the next phase's card); every plan's are checked in FlowOfPlan.
        QuestStageEntry portcullis = table.Stage(QuestStage.DragonPortcullis), finalCrystal = table.Stage(QuestStage.FinalCrystal);
        QuestStage[] yard = QuestFightPlan.Default.Played(QuestFightPlan.Stages);
        for (int i = 0; i + 2 < yard.Length; i++)
        {
            QuestStageEntry row = table.Stage(yard[i]);
            Check(QuestDirector.ReactsBetween(row, table.Stage(yard[i + 1])) && row.reactSeconds >= 3f && row.reactSeconds <= 4f,
                  "flow: the dragon reacts 3-4 s between " + yard[i] + " and " + yard[i + 1] + " (the default plan)");
        }
        QuestStageEntry lastYard = table.Stage(yard[yard.Length - 2]);
        Check(!QuestDirector.ReactsBetween(lastYard, portcullis) && !QuestDirector.ReactsBetween(portcullis, finalCrystal),
              "flow: the last yard phase (" + lastYard.stage + ") and the portcullis end in walks (paths 10 and 11), not reactions");
        Check(!QuestDirector.ReactsBetween(table.Stage(QuestStage.CorridorDragon), table.Stage(QuestStage.Crystal)) &&
              !QuestDirector.ReactsBetween(table.Stage(QuestStage.Chasm), table.Stage(QuestStage.Barrier)),
              "flow: Act I's stages never react");
        int reactions = 0;
        for (int i = 0; i + 1 < shortRun.Length; i++) if (QuestDirector.ReactsBetween(table.Stage(shortRun[i]), table.Stage(shortRun[i + 1]))) reactions++;
        Check(reactions == 0, "flow: short has no reaction");

        // The sanctum's new ending (3.5) and the dawn (5.6): medium and full only.
        QuestStageEntry crystal = table.Stage(QuestStage.Crystal);
        Check(QuestDirector.EndsInEnding(QuestLength.Medium, crystal, true) && QuestDirector.EndsInEnding(QuestLength.Full, crystal, true),
              "flow: medium and full end Act I in the new ending");
        Check(!QuestDirector.EndsInEnding(QuestLength.Short, crystal, true) && !QuestDirector.EndsInEnding(QuestLength.Medium, crystal, false),
              "flow: short (and a run with nothing after the crystal) ends in today's victory");
        Check(!QuestDirector.EndsInEnding(QuestLength.Medium, table.Stage(QuestStage.Barrier), true), "flow: only the crystal has the ending");
        Check(crystal.endingVisionAt > 0f && crystal.endingVisionAt < crystal.successSeconds && crystal.successSeconds <= crystal.endingWalkAt,
              "flow: the vision comes during the crystal's light, ActEnded(1) at its end, the walk after (" +
              crystal.endingVisionAt + " / " + crystal.successSeconds + " / " + crystal.endingWalkAt + " s)");
        Check(QuestDirector.EndsInDawn(QuestLength.Medium, finalCrystal, true) && !QuestDirector.EndsInDawn(QuestLength.Short, crystal, true) &&
              !QuestDirector.EndsInDawn(QuestLength.Medium, crystal, true), "flow: only the final crystal ends in the dawn (Outro)");
        Check(Near(finalCrystal.outroSeconds, 6f), "flow: Victory 6 s into the dawn");

        // The camera mover's waypoints (the climb's swap): the chord length, and every waypoint reported once, in order.
        var distances = new List<float>();
        QuestCameraMover.Distances(new List<Vector3> { Vector3.zero, new Vector3(0f, 0f, 3f), new Vector3(0f, 4f, 3f) }, distances);
        Check(distances.Count == 3 && Near(distances[0], 0f) && Near(distances[1], 3f) && Near(distances[2], 7f), "flow: the mover measures the curve by its chords");
        MoverWaypoints();
        MoverPace();

        Object.DestroyImmediate(table);
        foreach (string spec in FightSpecs) FlowOfPlan(spec);
    }

    /// <summary>
    /// A fight plan's flow (QuestStageRows.ApplyFight on a table, as the director does on the run's copy): medium and full
    /// play the storyline without the phases it switches off; -quest-start-act 2 and 3 begin at the gate key and at the
    /// fire (always played); the medium run's stations lose one yard station per phase off; the dragon reacts between two
    /// yard phases, and the last yard phase ends in the walk to the gatehouse.
    /// </summary>
    private static void FlowOfPlan(string spec)
    {
        QuestFightPlan plan = QuestFightPlan.Parse(spec, out List<string> problems);
        if (problems.Count > 0)
        {
            Check(false, "flow, fight plan '" + spec + "': refused (" + string.Join("; ", problems) + ")");
            return;
        }
        var table = ScriptableObject.CreateInstance<QuestSpellTable>();
        try
        {
            QuestStageRows.ApplyTo(table);
            QuestStageRows.ApplyFight(table, plan);
            QuestStage[] played = plan.Played(QuestFightPlan.Stages);
            QuestStage[] medium = QuestDirector.RunOf(table, QuestLength.Medium), full = QuestDirector.RunOf(table, QuestLength.Full);
            int off = QuestFightPlan.Stages.Length - played.Length;
            bool lists = medium.Length == 13 - off && SameStages(full, medium) && Array.IndexOf(medium, QuestStage.DragonFire) >= 0 &&
                         Array.IndexOf(medium, QuestStage.DragonPortcullis) == Array.IndexOf(medium, QuestStage.FinalCrystal) - 1;
            foreach (QuestStage s in QuestFightPlan.Stages) lists &= (Array.IndexOf(medium, s) >= 0) == plan.Plays(s);
            Check(lists && QuestDirector.ActStartIndex(table, medium, 2) == Array.IndexOf(medium, QuestStage.GateKey) &&
                  QuestDirector.ActStartIndex(table, medium, 3) == Array.IndexOf(medium, QuestStage.DragonFire),
                  "flow, fight plan '" + spec + "': medium (and full) play " + medium.Length + " stages; -quest-start-act 2 at GateKey, 3 at DragonFire");
            var stations = new List<int>();
            foreach (QuestStage stage in medium) stations.Add(table.Stage(stage).station);
            var want = new List<int> { 0, 5, 1, 2, 6, 3, 7 };
            for (int i = 0; i < played.Length - 1; i++) want.Add(8);
            want.Add(9);
            want.Add(10);
            Check(string.Join(",", stations) == string.Join(",", want), "flow, fight plan '" + spec + "': medium's stations " + string.Join(",", stations));
            bool chain = true;
            for (int i = 0; i + 1 < played.Length; i++)
            {
                QuestStageEntry row = table.Stage(played[i]), next = table.Stage(played[i + 1]);
                chain &= played[i + 1] == QuestStage.DragonPortcullis
                    ? !QuestDirector.ReactsBetween(row, next) && row.successSeconds <= 0.1f
                    : QuestDirector.ReactsBetween(row, next) && row.reactSeconds >= QuestFightPlan.MinReact && row.reactSeconds <= QuestFightPlan.MaxReact;
            }
            Check(chain, "flow, fight plan '" + spec + "': the dragon reacts between its yard phases (" + string.Join(", ", played) +
                  "), and the last ends in the walk to the gatehouse");
        }
        finally
        {
            Object.DestroyImmediate(table);
        }
    }

    /// <summary>The pace of a move (QuestCameraMover.Progress): Act I's moves on the smootherstep as before; a long walk eases in and out and keeps a steady pace.</summary>
    private static void MoverPace()
    {
        bool same = true;
        for (int i = 0; i <= 20; i++) same &= Near(QuestCameraMover.Progress(i * 6.5f / 20f, 6.5f, 8f, 2f), QuestEase.Smootherstep(i / 20f));
        Check(same, "flow: a move under 8 s (every one of Act I's) keeps the smootherstep of time");

        const float climb = 15f;
        const int samples = 3000;
        float last = 0f, lastSpeed = 0f, peak = 0f, jump = 0f;
        bool forward = true;
        for (int i = 1; i <= samples; i++)
        {
            float s = QuestCameraMover.Progress(i * climb / samples, climb, 8f, 2f);
            float speed = (s - last) * samples;     // the mean speed is 1 on this scale
            forward &= s >= last - 1e-6f;
            peak = Mathf.Max(peak, speed);
            if (i > 1) jump = Mathf.Max(jump, Mathf.Abs(speed - lastSpeed));
            last = s;
            lastSpeed = speed;
        }
        float startSpeed = QuestCameraMover.Progress(climb / samples, climb, 8f, 2f) * samples;
        Check(forward && Near(QuestCameraMover.Progress(0f, climb, 8f, 2f), 0f) && Near(last, 1f) && startSpeed < 0.01f && jump < 0.01f && peak < 1.2f,
              string.Format(CultureInfo.InvariantCulture,
                            "flow: a long walk (the climb's 15 s) starts and stops gently and keeps a steady pace: peak {0:0.00} x its mean speed (a smootherstep: 1.88)", peak));
    }

    /// <summary>A path with three waypoints (one missing) and no time: the move ends at once and reports 0 and 2, in order; a jump reports nothing.</summary>
    private static void MoverWaypoints()
    {
        var root = new GameObject("FlowSelfTest");
        try
        {
            var rig = new GameObject("Rig").transform;
            rig.SetParent(root.transform);
            var level = root.AddComponent<QuestLevel>();
            var s0 = new GameObject("S0").transform;
            var s1 = new GameObject("S1").transform;
            var w0 = new GameObject("W0").transform;
            var w2 = new GameObject("W2").transform;
            foreach (Transform t in new[] { s0, s1, w0, w2 }) t.SetParent(root.transform);
            s1.position = new Vector3(0f, 0f, 10f);
            w0.position = new Vector3(0f, 0f, 3f);
            w2.position = new Vector3(0f, 0f, 7f);
            level.stations = new[] { s0, s1 };
            level.paths = new[] { new QuestPath { from = 0, to = 1, seconds = 0f, swapAt = 2, waypoints = new[] { w0, null, w2 } } };
            var mover = root.AddComponent<QuestCameraMover>();
            mover.rig = rig;
            mover.level = level;
            var reported = new List<int>();
            mover.WaypointPassed += i => reported.Add(i);
            bool moved = mover.MoveBetween(0, 1);
            Check(moved && !mover.IsMoving && Near(rig.position, s1.position) && mover.PathIndex == 0 && string.Join(",", reported) == "0,2",
                  "flow: a move reports its waypoints in order, each once (" + string.Join(",", reported) + ")");
            reported.Clear();
            mover.JumpTo(0);
            Check(Near(rig.position, s0.position) && mover.PathIndex == -1 && reported.Count == 0 && mover.From == 0 && mover.To == 0,
                  "flow: a jump puts the rig on the station at once and reports no waypoint");
            Check(!mover.MoveBetween(1, 0), "flow: no path, no move (the director dips to black instead)");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    private static bool SameStages(IList<QuestStage> a, IList<QuestStage> b)
    {
        if (a == null || b == null || a.Count != b.Count) return false;
        for (int i = 0; i < a.Count; i++) if (a[i] != b[i]) return false;
        return true;
    }
}
