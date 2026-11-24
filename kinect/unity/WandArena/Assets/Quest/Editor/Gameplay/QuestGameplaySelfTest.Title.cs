using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using WandArena;
using WandQuest;
using Object = UnityEngine.Object;

/// <summary>
/// The self test's checks of the title screen (QuestTitleFlow, QuestDirector.Title.cs, QuestCameraMover's title
/// hold and dive, QuestTitleAudio's clips): the order of its events (shown, ready, started, the fade, ended, then the
/// quest's Starting), the operator's Enter, a player who leaves, a circle before the second is up, the director's own
/// wiring on a small scene of test objects (the camera at the title pose, the dive, station 0), no title without a
/// title pose or with -quest-no-title, the dive's pace, the sway, the presenter's panel
/// and the title sounds' import settings.
/// Called from RunChecks (Title();), or alone: -executeMethod QuestGameplaySelfTest.RunTitle.
/// </summary>
public static partial class QuestGameplaySelfTest
{
    /// <summary>The title's checks alone (batch: -executeMethod QuestGameplaySelfTest.RunTitle).</summary>
    public static void RunTitle()
    {
        ArenaBuild.Steps(() =>
        {
            passed = 0;
            Failures.Clear();
            Title();
            string summary = string.Format(CultureInfo.InvariantCulture, "[QuestSelfTest] title: {0} check(s) passed, {1} failed", passed, Failures.Count);
            if (Failures.Count > 0) throw new InvalidOperationException(summary + ":\n  " + string.Join("\n  ", Failures));
            Debug.Log(summary);
        });
    }

    private static void Title()
    {
        TitleFlowOrder();
        TitleDirector();
        TitleRules();
        TitleSounds();
        TitleLevel();
        KeeperLines();
        KeeperNarrator();
        KeeperPrologue();
        KeeperHolds();
    }

    /// <summary>A QuestEvents of its own whose title events are written down in order ("shown", "ready", "left", "started:how", "ended").</summary>
    private static QuestEvents TitleEvents(GameObject root, List<string> order)
    {
        var events = root.AddComponent<QuestEvents>();
        events.TitleShown += () => order.Add("shown");
        events.TitlePlayerReady += ready => order.Add(ready ? "ready" : "left");
        // (TitleStarted carries no argument: how it started is the flow's StartedHow, logged "[Title] start (how)".)
        events.TitleStarted += () => order.Add("started:" + LastHow(root));
        events.TitleEnded += () => order.Add("ended");
        events.PrologueStarted += () => order.Add("prologue");
        events.PrologueBeat += beat => order.Add("beat" + beat.ToString(CultureInfo.InvariantCulture));
        events.PrologueEnded += () => order.Add("prologue-end");
        return events;
    }

    /// <summary>How the title just started: the StartedHow of the flow being tested (TitleHow), or of the director's flow.</summary>
    private static QuestTitleFlow TitleHow;

    private static string LastHow(GameObject root)
    {
        if (TitleHow != null) return TitleHow.StartedHow;
        foreach (QuestDirector d in root.GetComponentsInChildren<QuestDirector>(true))
            if (d.TitleFlow != null && d.TitleFlow.Current != QuestTitleFlow.State.Waiting && d.TitleFlow.Current != QuestTitleFlow.State.Ready) return d.TitleFlow.StartedHow;
        return "?";
    }

    /// <summary>The plain state machine on its own clock: the circle, the operator's Enter, a player who leaves.</summary>
    private static void TitleFlowOrder()
    {
        var root = new GameObject("TitleSelfTest");
        try
        {
            var order = new List<string>();
            QuestEvents events = TitleEvents(root, order);

            // A player steps in at 2 s, is ready at 3 s, draws the circle at 5 s; the black is due 0.5 s before the dive's end.
            var flow = new QuestTitleFlow(events);
            TitleHow = flow;
            flow.Show();
            var steps = new List<QuestTitleFlow.Step>();
            float t = 0f;
            for (; t < 5f; t += 0.05f) steps.Add(flow.Tick(t, t >= 2f));
            bool readyAtOne = steps.Contains(QuestTitleFlow.Step.Ready) && flow.Current == QuestTitleFlow.State.Ready && events.TitlePlayerIsReady;
            bool started = flow.Circle(5f, true);
            QuestTitleFlow.Step early = flow.Tick(5f + QuestEvents.TitleDiveSeconds - QuestTitleFlow.FadeSeconds - 0.02f, true);
            QuestTitleFlow.Step fade = flow.Tick(5f + QuestEvents.TitleDiveSeconds - QuestTitleFlow.FadeSeconds + 0.02f, true);
            QuestTitleFlow.Step between = flow.Tick(5f + QuestEvents.TitleDiveSeconds - 0.02f, true);
            QuestTitleFlow.Step end = flow.Tick(5f + QuestEvents.TitleDiveSeconds + 0.01f, true);
            Check(readyAtOne && started && early == QuestTitleFlow.Step.None && fade == QuestTitleFlow.Step.FadeOut && between == QuestTitleFlow.Step.None &&
                  end == QuestTitleFlow.Step.Ended && flow.Current == QuestTitleFlow.State.Ended && !events.InTitle &&
                  string.Join(",", order) == "shown,ready,started:circle,ended",
                  "title: shown, ready after 1 s present and tracked, the circle starts, the black 0.5 s before the end, ended after " +
                  QuestEvents.TitleDiveSeconds.ToString("0.0", CultureInfo.InvariantCulture) + " s (" + string.Join(",", order) + ")");
            Check(Near(QuestEvents.TitleDiveSeconds, 3.2f) && Near(QuestTitleFlow.ReadySeconds, 1f) && Near(QuestTitleFlow.LeaveSeconds, 3f),
                  "title: the dive 3.2 s, ready after 1 s, gone after 3 s away");
            Check(!flow.Circle(9f, true) && !flow.Operator(9f) && order.Count == 4, "title: nothing starts it twice");

            // The operator's Enter with nobody there: started without a ready player.
            order.Clear();
            var enter = new QuestTitleFlow(events);
            TitleHow = enter;
            enter.Show();
            for (t = 0f; t < 4f; t += 0.1f) enter.Tick(t, false);
            bool entered = enter.Operator(4f);
            for (t = 4f; t <= 4f + QuestEvents.TitleDiveSeconds + 0.05f; t += 0.05f) enter.Tick(t, false);
            Check(entered && enter.StartedHow == "operator" && enter.Current == QuestTitleFlow.State.Ended && string.Join(",", order) == "shown,started:operator,ended",
                  "title: Enter starts it at any time, nobody needed (" + string.Join(",", order) + ")");

            // A player who leaves: away 2.9 s keeps them ready, 3 s in a row is gone; back for 1 s is a new arrival.
            order.Clear();
            var leave = new QuestTitleFlow(events);
            TitleHow = leave;
            leave.Show();
            for (t = 0f; t <= 1.01f; t += 0.01f) leave.Tick(t, true);                  // ready at 1 s
            for (t = 1.1f; t < 4.0f; t += 0.05f) leave.Tick(t, false);                 // away 2.9 s
            bool stillReady = leave.Current == QuestTitleFlow.State.Ready;
            leave.Tick(4.0f, true);                                                      // back: the away clock starts again
            for (t = 4.1f; t < 7.05f; t += 0.05f) leave.Tick(t, false);                // away 2.95 s
            bool stillReady2 = leave.Current == QuestTitleFlow.State.Ready;
            QuestTitleFlow.Step gone = leave.Tick(7.2f, false);                         // 3.1 s away
            bool waiting = leave.Current == QuestTitleFlow.State.Waiting && !events.TitlePlayerIsReady;
            for (t = 8f; t < 8.95f; t += 0.05f) leave.Tick(t, true);
            bool notYet = leave.Current == QuestTitleFlow.State.Waiting;
            leave.Tick(9.01f, true);
            Check(stillReady && stillReady2 && gone == QuestTitleFlow.Step.Left && waiting && notYet && leave.Current == QuestTitleFlow.State.Ready &&
                  leave.Arrivals == 2 && string.Join(",", order) == "shown,ready,left,ready",
                  "title: leaving resets: away under 3 s keeps the player, 3 s away is gone (ready false), back 1 s is a new arrival (" +
                  string.Join(",", order) + ")");

            // A circle before the second is up makes the player ready first; a circle with nobody there does nothing.
            order.Clear();
            var quick = new QuestTitleFlow(events);
            TitleHow = quick;
            quick.Show();
            quick.Tick(0f, true);
            bool nobody = quick.Circle(0.3f, false);
            bool circle = quick.Circle(0.5f, true);
            Check(!nobody && circle && string.Join(",", order) == "shown,ready,started:circle",
                  "title: a circle at 0.5 s raises ready before started; a circle with nobody on the mark does nothing (" + string.Join(",", order) + ")");
        }
        finally
        {
            TitleHow = null;
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// The director's own title on test objects (edit mode: its Start does not run, so the title's private steps are
    /// called as Start and Update call them): the camera at the title pose, the circle, the dive, then station 0 and the
    /// Starting phase; Enter; no title without a title pose.
    /// </summary>
    private static void TitleDirector()
    {
        TitleHow = null;
        var root = new GameObject("TitleDirectorSelfTest");
        QuestSpellTable table = ScriptableObject.CreateInstance<QuestSpellTable>();
        try
        {
            var order = new List<string>();
            QuestEvents events = TitleEvents(root, order);
            events.spells = table;
            var level = root.AddComponent<QuestLevel>();
            Transform station0 = new GameObject("Station0").transform, pose = new GameObject("TitlePose").transform;
            Transform dive1 = new GameObject("Dive1").transform, dive2 = new GameObject("Dive2").transform, rig = new GameObject("Rig").transform;
            foreach (Transform t in new[] { station0, pose, dive1, dive2, rig }) t.SetParent(root.transform);
            station0.position = new Vector3(0f, 1.6f, 0f);
            pose.SetPositionAndRotation(new Vector3(20f, 120f, -160f), Quaternion.Euler(25f, -10f, 0f));
            dive1.position = new Vector3(10f, 60f, -80f);
            dive2.position = new Vector3(0f, 8f, -12f);
            level.stations = new[] { station0 };
            level.titlePose = pose;
            level.titleDive = new[] { dive1, null, dive2 };
            var mover = root.AddComponent<QuestCameraMover>();
            mover.rig = rig;
            mover.level = level;
            var director = root.AddComponent<QuestDirector>();
            director.events = events;
            director.level = level;
            director.mover = mover;

            const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
            MethodInfo begin = typeof(QuestDirector).GetMethod("TitleBegin", Private);
            MethodInfo update = typeof(QuestDirector).GetMethod("UpdateTitle", Private);
            MethodInfo cast = typeof(QuestDirector).GetMethod("TitleCast", Private);
            if (begin == null || update == null || cast == null)
            {
                Check(false, "title: QuestDirector has TitleBegin, UpdateTitle and TitleCast");
                return;
            }
            bool plays = (bool)begin.Invoke(director, null);
            Check(plays && director.Phase == QuestPhase.Title && Near(rig.position, pose.position) && mover.InTitle && order.Count == 0,
                  "title: the director begins in the title: the camera at the title pose, TitleShown not yet (the first Update raises it)");
            // No WandInput here: everyone counts as present and tracked, so the player is ready after 1 s.
            for (float t = 0f; t <= 1.05f; t += 0.05f) update.Invoke(director, new object[] { t });
            cast.Invoke(director, new object[] { "thrust", 1.2f });
            bool thrustIgnored = director.TitleFlow.Current == QuestTitleFlow.State.Ready;
            // Levitation's swipe up is not the title's circle (decision 48: the rune circle is QuestStageRows.TitleGesture).
            cast.Invoke(director, new object[] { "swipe_up", 1.3f });
            bool swipeIgnored = director.TitleFlow.Current == QuestTitleFlow.State.Ready;
            cast.Invoke(director, new object[] { "circle", 1.5f });
            // A second circle during the start's burst is ignored (only the operator's Enter skips the prologue).
            cast.Invoke(director, new object[] { "circle", 1.6f });
            // The prologue (no Keeper here: the beats come 0.8 s apart), then the dive, then Starting.
            bool prologue = director.TitleFlow.Current == QuestTitleFlow.State.Prologue && !mover.TitleDiving && director.Phase == QuestPhase.Title;
            bool sawDive = false, stillTitle = false, castInBeat = false;
            for (float t = 1.55f; t < 13f && director.Phase == QuestPhase.Title; t += 0.05f)
            {
                update.Invoke(director, new object[] { t });
                if (!castInBeat && director.TitleFlow.PrologueRunning && director.TitleFlow.Beat == 2)
                {
                    // A circle during the prologue's beats is ignored too: all five beats still come.
                    cast.Invoke(director, new object[] { "circle", t });
                    castInBeat = true;
                }
                if (director.TitleFlow.Current == QuestTitleFlow.State.Diving)
                {
                    sawDive |= mover.TitleDiving;
                    stillTitle = true;
                }
            }
            Check(thrustIgnored && swipeIgnored && prologue && castInBeat && sawDive && stillTitle && director.Phase == QuestPhase.Starting &&
                  string.Join(",", order) == "shown,ready,started:circle,prologue,beat1,beat2,beat3,beat4,beat5,prologue-end,ended" &&
                  Near(rig.position, station0.position) && !mover.InTitle,
                  "title: shown, ready, the circle (a thrust or Levitation's swipe up does nothing), the prologue's five beats (a circle in the burst or in beat 2 does not skip it), " +
                  "the dive, ended, then Starting with the camera at station 0 (" + string.Join(",", order) + ", " + director.Phase + ")");

            // Enter (QuestDirector.Skip) at the title starts it at once; a second Enter skips the prologue to the dive.
            order.Clear();
            director.enabled = true;
            plays = (bool)begin.Invoke(director, null);
            update.Invoke(director, new object[] { 20f });
            director.Skip();
            bool intoPrologue = director.TitleFlow.Current == QuestTitleFlow.State.Prologue && director.TitleFlow.StartedHow == "operator";
            cast.Invoke(director, new object[] { "circle", 20.2f });
            bool circleIgnored = director.TitleFlow.Current == QuestTitleFlow.State.Prologue && !mover.TitleDiving;
            director.Skip();
            Check(plays && intoPrologue && circleIgnored && director.TitleFlow.Current == QuestTitleFlow.State.Diving && mover.TitleDiving &&
                  string.Join(",", order) == "shown,started:operator",
                  "title: Enter (Skip) starts it at once, a circle then does not skip the prologue, a second Enter does: on to the dive (" +
                  string.Join(",", order) + ")");

            // No title pose: the quest starts as before (no title, the outside stays off).
            var bare = new GameObject("TitleDirectorBare");
            bare.transform.SetParent(root.transform);
            var bareDirector = bare.AddComponent<QuestDirector>();
            bareDirector.events = events;
            bareDirector.level = level;
            level.titlePose = null;
            order.Clear();
            bool bareTitle = (bool)begin.Invoke(bareDirector, null);
            Check(!bareTitle && bareDirector.Phase == QuestPhase.Starting && bareDirector.TitleFlow == null && order.Count == 0,
                  "title: no title pose: no title, the quest starts at the lantern as before");
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(table);
        }
    }

    /// <summary>The switches, the pace of the dive, the sway, the presenter's panel.</summary>
    private static void TitleRules()
    {
        Check(QuestDirector.TitleOffReason(false, true, false) == null && QuestDirector.TitleOffReason(true, true, false) == "-quest-no-title" &&
              QuestDirector.TitleOffReason(false, false, false) != null && QuestDirector.TitleOffReason(false, true, true) != null,
              "title: it plays unless -quest-no-title, the level tour or no title pose");
        QuestCommandLine.Settings s = QuestCommandLine.Parse(new[] { "x", "-quest-no-title" });
        QuestCommandLine.Settings plain = QuestCommandLine.Parse(new[] { "x", "-quest-autopilot" });
        Check(s.noTitle && !s.titleDemo && !plain.noTitle && !plain.titleDemo && QuestCommandLine.Parse(new[] { "x", "-QUEST-TITLE-DEMO" }).titleDemo,
              "title: -quest-no-title skips it (the autopilot plays it unless given); -quest-title-demo is TITLE FX's");

        float last = 0f, lastSpeed = 0f;
        bool accelerating = true;
        for (int i = 1; i <= 100; i++)
        {
            float p = QuestTitleFlow.DivePace(i / 100f), speed = p - last;
            accelerating &= p >= last && speed >= lastSpeed - 1e-6f;
            last = p;
            lastSpeed = speed;
        }
        Check(Near(QuestTitleFlow.DivePace(0f), 0f) && Near(QuestTitleFlow.DivePace(1f), 1f) && QuestTitleFlow.DivePace(0.02f) < 0.001f && accelerating &&
              QuestTitleFlow.DivePace(0.5f) < 0.3f,
              "title: the dive starts from rest and keeps accelerating into the castle (half the time, " +
              QuestTitleFlow.DivePace(0.5f).ToString("0.00", CultureInfo.InvariantCulture) + " of the way)");

        Quaternion pose = Quaternion.Euler(20f, 30f, 0f);
        float most = 0f, fastest = 0f;
        Quaternion before = pose;
        for (float t = 0f; t <= 120f; t += 0.05f)
        {
            Quaternion q = QuestTitleFlow.Sway(pose, t, 1.2f, 0.5f, 23f, 31f);
            most = Mathf.Max(most, Quaternion.Angle(pose, q));
            fastest = Mathf.Max(fastest, Quaternion.Angle(before, q) / 0.05f);
            before = q;
        }
        Check(Quaternion.Angle(QuestTitleFlow.Sway(pose, 0f, 1.2f, 0.5f, 23f, 31f), pose) < 0.01f && most <= 1.4f && most >= 0.8f && fastest < 0.5f,
              string.Format(CultureInfo.InvariantCulture, "title: the sway is gentle: at most {0:0.00} deg from the pose, at most {1:0.00} deg/s", most, fastest));

        string lines = QuestPresenterOverlay.Lines(false, 0f, "disconnected", false, false, false, "", 59.6f, "title (waiting)", false, true, true);
        string live = QuestPresenterOverlay.Lines(true, 30f, "ok", true, true, true, "COM3", 60f, "Aiming at Lantern", false, false, true);
        Check(lines.Contains("Bridge   NOT CONNECTED") && lines.Contains("Box      not connected") && lines.Contains("60 fps") && lines.Contains("MUTED (M)") &&
              live.Contains("present, wand tracked") && live.Contains("connected (COM3)") && live.Contains("on (M mutes)"),
              "title: the presenter's panel (F1) shows the bridge, the player, the box, the frame rate and the music");
    }

    /// <summary>
    /// LEVEL's title in the built scene (QuestCastleExterior.Problems: the castle's outside built inactive, the title pose,
    /// at least four dive waypoints ending low before the temple's gate, looking the way station 0 looks).
    /// </summary>
    private static void TitleLevel()
    {
        if (!System.IO.File.Exists(System.IO.Path.Combine(System.IO.Path.GetDirectoryName(Application.dataPath), ArenaBuild.QuestScenePath)))
        {
            Debug.Log("[QuestSelfTest] title: no built quest scene: the castle's title fields are not checked");
            return;
        }
        UnityEngine.SceneManagement.Scene open = UnityEngine.SceneManagement.SceneManager.GetSceneByPath(ArenaBuild.QuestScenePath);
        bool opened = false;
        try
        {
            if (!open.IsValid() || !open.isLoaded)
            {
                open = UnityEditor.SceneManagement.EditorSceneManager.OpenScene(ArenaBuild.QuestScenePath, UnityEditor.SceneManagement.OpenSceneMode.Additive);
                opened = true;
            }
            QuestLevel level = null;
            foreach (GameObject root in open.GetRootGameObjects())
            {
                level = root.GetComponentInChildren<QuestLevel>(true);
                if (level != null) break;
            }
            List<string> problems = QuestCastleExterior.Problems(level);
            Check(problems.Count == 0, "title: the castle's outside, the title pose and the dive are as the title needs them" +
                                       (problems.Count == 0 ? "" : ": " + string.Join("; ", problems)));
        }
        finally
        {
            if (opened && open.IsValid()) UnityEditor.SceneManagement.EditorSceneManager.CloseScene(open, true);
        }
    }

    /// <summary>The title's music loads from Resources with the settings QuestAudioImport gives it (the Keeper's greeting replaced the old narrator line).</summary>
    private static void TitleSounds()
    {
        string folder = QuestAudioImport.TitleFolder + "Resources/" + QuestTitleAudio.Folder;
        var music = AssetImporter.GetAtPath(folder + QuestTitleAudio.MusicName + ".wav") as AudioImporter;
        if (music == null)
        {
            Check(false, "title: the music is imported (" + folder + QuestTitleAudio.MusicName + ".wav)");
            return;
        }
        AudioImporterSampleSettings m = music.defaultSampleSettings;
        AudioClip loop = Resources.Load<AudioClip>(QuestTitleAudio.Folder + QuestTitleAudio.MusicName);
        Check(m.loadType == AudioClipLoadType.Streaming && m.compressionFormat == AudioCompressionFormat.Vorbis && !music.forceToMono,
              "title: the music is streamed, Vorbis, stereo kept (QuestAudioImport, the Title folder)");
        Check(loop != null && Mathf.Abs(loop.length - 61f) < 0.2f,
              string.Format(CultureInfo.InvariantCulture, "title: the music loop ({0:0.0} s) loads from Resources", loop != null ? loop.length : 0f));
    }

    // ---------------------------------------------------------------- phase 3: the Keeper (QuestNarrator, the prologue, the holds)

    /// <summary>The code's ten lines are the file's (Assets/Quest/Audio/Keeper/KeeperLines.txt), each with its clip.</summary>
    private static void KeeperLines()
    {
        const string file = "Assets/Quest/Audio/Keeper/KeeperLines.txt";
        var rows = new List<string[]>();
        if (System.IO.File.Exists(file))
            foreach (string raw in System.IO.File.ReadAllLines(file))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#")) continue;
                string[] parts = line.Split('|');
                if (parts.Length >= 3) rows.Add(new[] { parts[0].Trim(), parts[2].Trim() });
            }
        bool same = rows.Count == QuestKeeperLines.All.Length && rows.Count == 10;
        for (int i = 0; same && i < rows.Count; i++)
            same = rows[i][0] == QuestKeeperLines.All[i].Key && rows[i][1] == QuestKeeperLines.All[i].Value;
        Check(same, "keeper: the code's ten lines and subtitles are KeeperLines.txt's (" + rows.Count + " in the file)");
        Check(QuestKeeperLines.Prologue.Length == QuestEvents.PrologueBeats && QuestKeeperLines.PrologueLine(1) == "k02-prologue-1" &&
              QuestKeeperLines.PrologueLine(5) == "k06-prologue-5" && QuestKeeperLines.PrologueLine(6) == "" && QuestKeeperLines.Subtitle("k99") == "",
              "keeper: the prologue's five beats say k02..k06; no other line exists");

        var bad = new List<string>();
        float shortest = 99f, longest = 0f;
        foreach (KeyValuePair<string, string> line in QuestKeeperLines.All)
        {
            string path = QuestAudioImport.KeeperFolder + "Resources/" + QuestNarrator.Folder + line.Key + ".wav";
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            AudioClip clip = Resources.Load<AudioClip>(QuestNarrator.Folder + line.Key);
            if (importer == null || clip == null) { bad.Add(line.Key + " missing"); continue; }
            if (importer.defaultSampleSettings.loadType != AudioClipLoadType.DecompressOnLoad) bad.Add(line.Key + " not decompressed on load");
            shortest = Mathf.Min(shortest, clip.length);
            longest = Mathf.Max(longest, clip.length);
        }
        Check(bad.Count == 0 && shortest > 2f && longest < 12f,
              string.Format(CultureInfo.InvariantCulture, "keeper: the ten clips load from Resources/QuestKeeper, decompressed on load ({0:0.0}-{1:0.0} s){2}",
                            shortest, longest, bad.Count == 0 ? "" : ": " + string.Join(", ", bad)));
    }

    /// <summary>A QuestEvents whose Keeper events are written down: "say:key:seconds", "done:key" / "done:key:skipped".</summary>
    private static QuestEvents KeeperEvents(GameObject root, List<string> order)
    {
        var events = root.AddComponent<QuestEvents>();
        events.NarratorLine += (key, subtitle, seconds) => order.Add("say:" + key + ":" + seconds.ToString("0.0", CultureInfo.InvariantCulture));
        events.NarratorDone += (key, skipped) => order.Add("done:" + key + (skipped ? ":skipped" : ""));
        events.PrologueStarted += () => order.Add("prologue");
        events.PrologueBeat += beat => order.Add("beat" + beat.ToString(CultureInfo.InvariantCulture));
        events.PrologueEnded += () => order.Add("prologue-end");
        return events;
    }

    /// <summary>The narrator: a line's length is its clip's; it ends by itself; Enter skips it; -quest-no-narrator skips every line at once.</summary>
    private static void KeeperNarrator()
    {
        var root = new GameObject("KeeperSelfTest");
        try
        {
            var order = new List<string>();
            QuestEvents events = KeeperEvents(root, order);
            var keeper = root.AddComponent<QuestNarrator>();
            keeper.events = events;
            float yard = keeper.LineSeconds(QuestKeeperLines.Yard);
            keeper.Say(QuestKeeperLines.Yard, 0f);
            keeper.Tick(yard - 0.5f);
            bool still = keeper.Saying(QuestKeeperLines.Yard) && events.NarratorSpeaking;
            keeper.Tick(yard + keeper.tailSeconds + 0.01f);
            Check(still && !keeper.Speaking && !events.NarratorSpeaking && order.Count == 2 && order[0].StartsWith("say:k08-yard:") && order[1] == "done:k08-yard",
                  string.Format(CultureInfo.InvariantCulture, "keeper: a line lasts its clip ({0:0.0} s) and ends by itself ({1})", yard, string.Join(",", order)));

            order.Clear();
            keeper.Say(QuestKeeperLines.Vision, 20f);
            keeper.Tick(21f);
            bool skipped = keeper.Skip();
            Check(skipped && !keeper.Speaking && string.Join(",", order).EndsWith("done:k07-vision:skipped") && !keeper.Skip(),
                  "keeper: Enter skips the line he speaks (NarratorDone skipped); with nothing said it does nothing");

            order.Clear();
            keeper.Say(QuestKeeperLines.FinalCrystal, 30f);
            keeper.Say(QuestKeeperLines.Dawn, 31f);
            Check(order.Count == 3 && order[1] == "done:k09-final-crystal:skipped" && keeper.Saying(QuestKeeperLines.Dawn) && !keeper.Say("k11-nothing", 32f),
                  "keeper: one line at a time (a new line ends the old one); an unknown key is refused");
            keeper.Skip();

            order.Clear();
            keeper.skipAll = true;
            keeper.Say(QuestKeeperLines.Greeting, 40f);
            Check(!keeper.Speaking && string.Join(",", order) == "say:k01-title-greeting:0.0,done:k01-title-greeting:skipped" &&
                  QuestCommandLine.Parse(new[] { "x", "-quest-no-narrator", "-quest-no-prologue" }).noNarrator &&
                  QuestCommandLine.Parse(new[] { "x", "-quest-no-prologue" }).noPrologue && !QuestCommandLine.Parse(new[] { "x" }).noNarrator,
                  "keeper: -quest-no-narrator says and skips every line at once (" + string.Join(",", order) + "); -quest-no-prologue parses");

            // The voice is dry everywhere: no reverb zone (the arena's stone corridor reaches the sanctum). It must not
            // bypass the listener's effects: the recorder's tap is one, and videos would lose him.
            var source = root.AddComponent<AudioSource>();
            QuestNarrator.Dry(source);
            Check(source.bypassReverbZones && source.reverbZoneMix == 0f && !source.bypassListenerEffects,
                  "keeper: his voice bypasses reverb zones (dry, k07 in the sanctum too) and still reaches the listener, so the recorder's tap hears him");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// The prologue with the Keeper: after the circle, PrologueStarted 1.4 s later, each beat with its line, the next beat
    /// QuestTitleFlow.GapAfter (0.8, 0.8, 0.5, 0.5, 0.4 s) after the line ends, PrologueEnded and the dive after the fifth; the operator's Enter skips to the dive (a gesture never does).
    /// </summary>
    private static void KeeperPrologue()
    {
        var root = new GameObject("KeeperPrologueSelfTest");
        try
        {
            var order = new List<string>();
            QuestEvents events = KeeperEvents(root, order);
            var keeper = root.AddComponent<QuestNarrator>();
            keeper.events = events;
            var flow = new QuestTitleFlow(events, QuestEvents.TitleDiveSeconds, true);
            flow.Show();
            flow.Tick(0f, true, false);
            flow.Tick(1.01f, true, false);                  // ready
            flow.Circle(2f, true);
            float prologueAt = -1f, diveAt = -1f, lastDone = -1f, shortestGap = 99f;
            bool was = false;
            for (float t = 2f; t < 80f && flow.Current == QuestTitleFlow.State.Prologue; t += 0.02f)
            {
                keeper.Tick(t);
                bool speaking = keeper.Speaking;
                if (was && !speaking) lastDone = t;          // the line ended at this tick
                QuestTitleFlow.Step step = flow.Tick(t, true, speaking);
                if (step == QuestTitleFlow.Step.Prologue) prologueAt = t;
                if (step == QuestTitleFlow.Step.Beat)
                {
                    if (lastDone >= 0f) shortestGap = Mathf.Min(shortestGap, t - lastDone);
                    keeper.Say(QuestKeeperLines.PrologueLine(flow.Beat), t);
                }
                if (step == QuestTitleFlow.Step.Dive)
                {
                    diveAt = t;
                    if (lastDone >= 0f) shortestGap = Mathf.Min(shortestGap, t - lastDone);
                }
                was = keeper.Speaking;
            }
            // The order: prologue, then beat n and its line, done, ... five times, then the prologue's end.
            var want = new List<string> { "prologue" };
            for (int b = 1; b <= 5; b++)
            {
                want.Add("beat" + b);
                want.Add("say:" + QuestKeeperLines.PrologueLine(b));
                want.Add("done:" + QuestKeeperLines.PrologueLine(b));
            }
            want.Add("prologue-end");
            var got = new List<string>();
            foreach (string o in order) got.Add(o.StartsWith("say:") ? o.Substring(0, o.LastIndexOf(':')) : o);
            float sum = 0f;
            foreach (string key in QuestKeeperLines.Prologue) sum += keeper.LineSeconds(key) + keeper.tailSeconds;
            Check(string.Join(",", got) == string.Join(",", want) && flow.Current == QuestTitleFlow.State.Diving && Near(prologueAt - 2f, QuestTitleFlow.BurstSeconds, 0.05f) &&
                  shortestGap >= QuestTitleFlow.BeatGapSeconds - 0.05f && diveAt - prologueAt >= sum,
                  string.Format(CultureInfo.InvariantCulture,
                                "keeper: the prologue: 1.4 s after the circle, five beats each with its line (k02..k06), the next 0.4-0.8 s after each line (GapAfter), then the dive ({0:0.0} s of prologue, {1:0.0} s of lines)",
                                diveAt - prologueAt, sum));

            // The operator's Enter during the prologue: the line stops, the prologue ends, the dive begins.
            order.Clear();
            var skip = new QuestTitleFlow(events, QuestEvents.TitleDiveSeconds, true);
            skip.Show();
            skip.Operator(100f);
            for (float t = 100f; t < 104f; t += 0.02f)
            {
                keeper.Tick(t);
                if (skip.Tick(t, true, keeper.Speaking) == QuestTitleFlow.Step.Beat) keeper.Say(QuestKeeperLines.PrologueLine(skip.Beat), t);
            }
            bool inBeat1 = skip.Beat == 1 && keeper.Saying(QuestKeeperLines.PrologueLine(1));
            keeper.Skip();
            bool skipped = skip.SkipPrologue(104f);
            Check(inBeat1 && skipped && skip.Current == QuestTitleFlow.State.Diving && Near(skip.DiveStartedAt, 104f) &&
                  string.Join(",", order).EndsWith("done:k02-prologue-1:skipped,prologue-end"),
                  "keeper: Enter during the prologue stops the line and goes to the dive (" + string.Join(",", order) + ")");
            Check(Near(QuestCameraMover.PushMetres(0f, 7f, 34f), 0f) && Near(QuestCameraMover.PushMetres(34f, 7f, 34f), 7f) &&
                  QuestCameraMover.PushMetres(1f, 7f, 34f) < 0.01f && QuestCameraMover.PushMetres(17f, 7f, 34f) - QuestCameraMover.PushMetres(16f, 7f, 34f) < 0.45f,
                  "keeper: the prologue's push toward the castle starts and ends at rest, under 0.45 m/s");
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    /// <summary>
    /// The holds: k08 holds the yard's first stage (the dragon waits for his last word), k09 the final crystal; Enter
    /// skips the line and the stage begins; with -quest-no-narrator nothing waits.
    /// </summary>
    private static void KeeperHolds()
    {
        Check(QuestDirector.ArrivalLine(QuestStage.DragonFire, 8, 8, false, false) == QuestKeeperLines.Yard &&
              QuestDirector.ArrivalLine(QuestStage.DragonFire, 8, 8, true, false) == null &&
              QuestDirector.ArrivalLine(QuestStage.FinalCrystal, 10, 8, true, false) == QuestKeeperLines.FinalCrystal &&
              QuestDirector.ArrivalLine(QuestStage.FinalCrystal, 10, 8, true, true) == null &&
              QuestDirector.ArrivalLine(QuestStage.Chasm, 1, 8, false, false) == null && QuestDirector.ArrivalLine(QuestStage.GateKey, 7, 8, false, false) == null,
              "keeper: the yard's first arrival waits for k08, the final crystal for k09; no other stage waits");

        QuestSpellTable table = ScriptableObject.CreateInstance<QuestSpellTable>();
        QuestStageRows.ApplyTo(table);
        var root = new GameObject("KeeperHoldSelfTest");
        try
        {
            var order = new List<string>();
            QuestEvents events = KeeperEvents(root, order);
            events.spells = table;
            var level = root.AddComponent<QuestLevel>();
            var keeper = root.AddComponent<QuestNarrator>();
            keeper.events = events;
            QuestDirector director = HoldDirector(root, events, level, keeper, table);
            if (director == null)
            {
                Check(false, "keeper: QuestDirector has Arrive and UpdateListening, RunStages and RunIndex");
                return;
            }
            const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
            MethodInfo arrive = typeof(QuestDirector).GetMethod("Arrive", Private);
            MethodInfo listen = typeof(QuestDirector).GetMethod("UpdateListening", Private);
            // A cast from the walk's last moments (kept for the arrival, 2.6) is dropped by the hold, not judged after it.
            FieldInfo early = typeof(QuestDirector).GetField("earlyPending", Private);
            FieldInfo earlyGesture = typeof(QuestDirector).GetField("earlyGesture", Private);
            if (early != null) early.SetValue(director, true);
            if (earlyGesture != null) earlyGesture.SetValue(director, "circle");
            arrive.Invoke(director, null);
            bool holding = director.Phase == QuestPhase.Listening && director.ListeningStage == QuestStage.DragonFire && keeper.Saying(QuestKeeperLines.Yard) &&
                           events.Stage != QuestStage.DragonFire;
            Check(early != null && holding && !(bool)early.GetValue(director),
                  "keeper: a cast kept from the walk's end is dropped when k08 holds the yard (the player casts again after the Keeper)");
            listen.Invoke(director, new object[] { 1f });
            bool stillHolding = director.Phase == QuestPhase.Listening && events.Stage != QuestStage.DragonFire;
            director.Skip();                                   // the operator's Enter: the line is skipped
            listen.Invoke(director, new object[] { 2f });
            Check(holding && stillHolding && events.Stage == QuestStage.DragonFire && director.Phase == QuestPhase.Window &&
                  string.Join(",", order).Contains("done:k08-yard:skipped"),
                  "keeper: at the yard the dragon waits for k08 (Listening); Enter skips the line and DragonFire begins (" + director.Phase + ")");

            // -quest-no-narrator: the line is skipped at once and the stage begins without a wait.
            var root2 = new GameObject("KeeperHoldSelfTest2");
            root2.transform.SetParent(root.transform);
            var keeper2 = root2.AddComponent<QuestNarrator>();
            keeper2.events = events;
            keeper2.skipAll = true;
            QuestDirector quick = HoldDirector(root2, events, level, keeper2, table);
            arrive.Invoke(quick, null);
            Check(quick.Phase == QuestPhase.Window && events.Stage == QuestStage.DragonFire && !keeper2.Speaking,
                  "keeper: with -quest-no-narrator nothing waits: DragonFire begins on arrival");
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(table);
        }
    }

    /// <summary>A director (edit mode) of the medium run, standing at GateKey with DragonFire next.</summary>
    private static QuestDirector HoldDirector(GameObject root, QuestEvents events, QuestLevel level, QuestNarrator keeper, QuestSpellTable table)
    {
        var director = root.AddComponent<QuestDirector>();
        director.events = events;
        director.level = level;
        director.narrator = keeper;
        PropertyInfo stages = typeof(QuestDirector).GetProperty("RunStages"), index = typeof(QuestDirector).GetProperty("RunIndex");
        if (stages == null || index == null || stages.GetSetMethod(true) == null || index.GetSetMethod(true) == null) return null;
        QuestStage[] run = QuestDirector.RunOf(table, QuestLength.Medium);
        stages.GetSetMethod(true).Invoke(director, new object[] { run });
        index.GetSetMethod(true).Invoke(director, new object[] { Array.IndexOf(run, QuestStage.GateKey) });
        return director;
    }
}
