using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Threading;
using UnityEngine;
using WandArena;
using WandQuest;
using Object = UnityEngine.Object;

/// <summary>
/// The self test's checks of the wand attunement's game side (29 Nov 2026): the bridge's attune_state parsed with
/// JsonUtility (the contract's example, real datagrams of the bridge, under a culture that writes a decimal comma),
/// the commands' datagrams, the title menu option (its region, the dwell with its grace and drain, its visibility, the
/// re-arm after an attunement, a wand held out only), the flow with a fake link (Connecting, the bridge's phases, Done for 4.5 s then Off,
/// NoBridge, C = stop, Enter = next, a lost bridge, an attunement already under way, the pings), the hub's Reset, and
/// the director's wiring (the title waits while attuning: the circle and Enter do not start it; afterwards they do).
/// Called from RunChecks (Attune();), or alone: -executeMethod QuestGameplaySelfTest.RunAttune.
/// </summary>
public static partial class QuestGameplaySelfTest
{
    /// <summary>The attunement's checks alone (batch: -executeMethod QuestGameplaySelfTest.RunAttune).</summary>
    public static void RunAttune()
    {
        ArenaBuild.Steps(() =>
        {
            passed = 0;
            Failures.Clear();
            Attune();
            string summary = string.Format(CultureInfo.InvariantCulture, "[QuestSelfTest] attune: {0} check(s) passed, {1} failed", passed, Failures.Count);
            if (Failures.Count > 0) throw new InvalidOperationException(summary + ":\n  " + string.Join("\n  ", Failures));
            Debug.Log(summary);
        });
    }

    private static void Attune()
    {
        try
        {
            AttuneParse();
            AttuneMenu();
            AttuneFlowMenu();
            AttuneFlowKey();
            AttuneFlowEdges();
            AttuneHub();
            AttuneDirector();
        }
        finally
        {
            QuestAttuneLink.ForTest = null;
            QuestAttune.Reset();
        }
    }

    /// <summary>The game's end of the link, in memory: what was sent, and the bridge's datagrams to hand over.</summary>
    private sealed class FakeAttuneLink : IQuestAttuneLink
    {
        public readonly List<string> Sent = new List<string>();
        public readonly Queue<string> Inbox = new Queue<string>();
        public void Send(string cmd) => Sent.Add(cmd);
        public bool TryReceive(out string json)
        {
            json = Inbox.Count > 0 ? Inbox.Dequeue() : null;
            return json != null;
        }
        public int Count(string cmd) => Sent.FindAll(c => c == cmd).Count;
        public string Last => Sent.Count > 0 ? Sent[Sent.Count - 1] : "";
    }

    /// <summary>An attune_state as the bridge writes it (its field order, invariant numbers).</summary>
    private static string AttuneJson(string phase, int round = 1, int dot = -1, float u = 0.5f, float v = 0.5f, float progress = 0f, int done = 0,
                                     int total = 13, bool player = true, bool tape = true, float quality = -1f, bool finished = false, bool saved = false,
                                     int dropped = 0, string text = "", string error = "")
    {
        return string.Format(CultureInfo.InvariantCulture,
            "{{\"type\":\"attune_state\",\"phase\":\"{0}\",\"round\":{1},\"dot\":{2},\"u\":{3:0.000},\"v\":{4:0.000},\"progress\":{5:0.000}," +
            "\"dots_done\":{6},\"dots_total\":{7},\"player\":{8},\"tape\":{9},\"distance\":2.20,\"text\":\"{10}\",\"seconds_left\":3," +
            "\"quality_cm\":{11},\"headline\":\"\",\"finished\":{12},\"saved\":{13},\"dropped_round\":{14},\"error\":\"{15}\"}}",
            phase, round, dot, u, v, progress, done, total, player ? "true" : "false", tape ? "true" : "false", text,
            quality < 0f ? "-1" : quality.ToString("0.0", CultureInfo.InvariantCulture), finished ? "true" : "false", saved ? "true" : "false", dropped, error);
    }

    // The contract's example, and two datagrams the bridge really sent (WandBridge run --demo-aimer, 29 Nov 2026).
    private const string ContractIntro =
        "{\"type\":\"attune_state\",\"phase\":\"intro\",\"round\":1,\"dot\":-1,\"u\":0.5,\"v\":0.5,\"progress\":0.0,\"dots_done\":0,\"dots_total\":13," +
        " \"player\":true,\"tape\":true,\"distance\":2.21,\"text\":\"Stand about 2 m from the TV and hold the wand the way you do when you play.\"," +
        " \"seconds_left\":4,\"quality_cm\":-1,\"headline\":\"\",\"finished\":false,\"saved\":false,\"dropped_round\":0,\"error\":\"\"}";
    private const string BridgeHold =
        "{\"type\":\"attune_state\",\"phase\":\"hold\",\"round\":1,\"dot\":0,\"u\":0.500,\"v\":0.500,\"progress\":0.016,\"dots_done\":0,\"dots_total\":13," +
        "\"player\":true,\"tape\":true,\"distance\":2.19,\"text\":\"Stand about 2 m from the TV and hold the wand the way you do when you play.\"," +
        "\"seconds_left\":0,\"quality_cm\":-1,\"headline\":\"\",\"finished\":false,\"saved\":false,\"dropped_round\":0,\"error\":\"\"}";
    private const string BridgeDone =
        "{\"type\":\"attune_state\",\"phase\":\"done\",\"round\":1,\"dot\":-1,\"u\":0.500,\"v\":0.500,\"progress\":0.000,\"dots_done\":0,\"dots_total\":13," +
        "\"player\":true,\"tape\":true,\"distance\":2.18,\"text\":\"No attunement was saved.\",\"seconds_left\":0,\"quality_cm\":-1,\"headline\":\"\"," +
        "\"finished\":true,\"saved\":false,\"dropped_round\":0,\"error\":\"\"}";

    /// <summary>attune_state into QuestAttuneState, and the commands' datagrams.</summary>
    private static void AttuneParse()
    {
        bool ok = QuestAttuneMessage.TryParse(ContractIntro, out QuestAttuneState s);
        Check(ok && s.Phase == QuestAttunePhase.Intro && s.Round == 1 && s.Dot == -1 && Near(s.U, 0.5f) && Near(s.V, 0.5f) && Near(s.Progress, 0f) &&
              s.DotsDone == 0 && s.DotsTotal == 13 && s.PlayerSeen && s.TapeSeen && Near(s.Distance, 2.21f) &&
              s.Text == "Stand about 2 m from the TV and hold the wand the way you do when you play." && s.SecondsLeft == 4 && Near(s.QualityCm, -1f) &&
              s.Headline == "" && !s.Finished && !s.Saved && s.DroppedRound == 0 && s.Error == "",
              "attune: the contract's example intro parses into every field of QuestAttuneState");
        bool hold = QuestAttuneMessage.TryParse(BridgeHold, out QuestAttuneState h);
        bool done = QuestAttuneMessage.TryParse(BridgeDone, out QuestAttuneState d);
        Check(hold && h.Phase == QuestAttunePhase.Hold && h.Dot == 0 && Near(h.Progress, 0.016f) && done && d.Phase == QuestAttunePhase.Done && d.Finished && !d.Saved &&
              d.Text == "No attunement was saved.",
              "attune: the bridge's own hold and done datagrams parse");

        // The laptop writes a decimal comma: JsonUtility must not care.
        CultureInfo culture = Thread.CurrentThread.CurrentCulture;
        try
        {
            Thread.CurrentThread.CurrentCulture = new CultureInfo("fi-FI");
            bool comma = QuestAttuneMessage.TryParse(AttuneJson("hold", 2, 7, 0.1f, 0.9f, 0.42f, 5, 14, quality: 4.2f, saved: true, dropped: 1), out QuestAttuneState c);
            Check(comma && c.Round == 2 && c.Dot == 7 && Near(c.U, 0.1f) && Near(c.V, 0.9f) && Near(c.Progress, 0.42f) && c.DotsDone == 5 && c.DotsTotal == 14 &&
                  Near(c.QualityCm, 4.2f) && c.Saved && c.DroppedRound == 1 && Near(c.Distance, 2.2f),
                  "attune: a state parses the same under a culture with a decimal comma (fi-FI)");
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = culture;
        }

        string[] words = { "off", "intro", "countdown", "move", "hold", "paused", "fitting", "results", "done" };
        QuestAttunePhase[] phases =
        {
            QuestAttunePhase.Off, QuestAttunePhase.Intro, QuestAttunePhase.Countdown, QuestAttunePhase.Move, QuestAttunePhase.Hold,
            QuestAttunePhase.Paused, QuestAttunePhase.Fitting, QuestAttunePhase.Results, QuestAttunePhase.Done,
        };
        bool all = true;
        for (int i = 0; i < words.Length; i++)
            all &= QuestAttuneMessage.TryParse(AttuneJson(words[i]), out QuestAttuneState w) && w.Phase == phases[i];
        all &= QuestAttuneMessage.TryParse(AttuneJson("HOLD"), out QuestAttuneState upper) && upper.Phase == QuestAttunePhase.Hold;
        Check(all && !QuestAttuneMessage.PhaseOf("connecting", out _) && !QuestAttuneMessage.PhaseOf("nobridge", out _),
              "attune: every phase word of the bridge (any case); connecting and nobridge are the game's own, never the bridge's");

        Check(!QuestAttuneMessage.TryParse("", out _) && !QuestAttuneMessage.TryParse(null, out _) && !QuestAttuneMessage.TryParse("attune_state but no JSON", out _) &&
              !QuestAttuneMessage.TryParse("{\"type\":\"wand\",\"note\":\"attune_state\"}", out _) &&
              !QuestAttuneMessage.TryParse(AttuneJson("dance"), out _) && !QuestAttuneMessage.TryParse("{\"type\":\"attune_state\"}", out _),
              "attune: refused: empty, not JSON, another type, an unknown phase, no phase");

        bool clamped = QuestAttuneMessage.TryParse(
            "{\"type\":\"attune_state\",\"phase\":\"move\",\"u\":1.7,\"v\":-0.2,\"progress\":2,\"dots_done\":-3,\"dots_total\":0,\"quality_cm\":-3,\"round\":-1,\"seconds_left\":-2}",
            out QuestAttuneState k);
        Check(clamped && Near(k.U, 1f) && Near(k.V, 0f) && Near(k.Progress, 1f) && k.DotsDone == 0 && k.DotsTotal == 1 && Near(k.QualityCm, -1f) && k.Round == 0 &&
              k.SecondsLeft == 0 && k.Dot == -1 && k.Text == "" && k.Error == "",
              "attune: numbers out of range are kept in range; missing fields keep their defaults (dot -1, texts empty)");
        bool escaped = QuestAttuneMessage.TryParse("{\"type\":\"attune_state\",\"phase\":\"results\",\"headline\":\"say \\\"good\\\" \\u00e9\",\"text\":\"a\\nb\"}", out QuestAttuneState e);
        Check(escaped && e.Headline == "say \"good\" \u00e9" && e.Text == "a\nb", "attune: escaped quotes, \\u escapes and new lines in the texts");

        Check(QuestAttuneLink.Command("start") == "{\"type\":\"attune\",\"cmd\":\"start\"}" && QuestAttuneLink.Command("ping") == "{\"type\":\"attune\",\"cmd\":\"ping\"}" &&
              QuestAttuneLink.Command("st\"o p") == "{\"type\":\"attune\",\"cmd\":\"stop\"}" &&
              QuestAttuneLink.DefaultPort == 5066 && QuestAttuneLink.DefaultReplyPort == 5067,
              "attune: the commands' datagrams ({\"type\":\"attune\",\"cmd\":\"start\"}); to 5066, the answers on 5067");
        Check(QuestAttuneLink.EndOfAttunement(BridgeDone) && QuestAttuneLink.EndOfAttunement(AttuneJson("off", 0)) && !QuestAttuneLink.EndOfAttunement(BridgeHold) &&
              !QuestAttuneLink.EndOfAttunement(ContractIntro) && !QuestAttuneLink.EndOfAttunement(null),
              "attune: after a stop for a scene change the link waits for the bridge's done or off (the states in flight are the old attunement's)");
        var link = new QuestAttuneLink(5066, 5067);
        link.Send("ping");
        Check(!link.TryReceive(out _) && link.Sent == 0, "attune: the real link does nothing outside Play mode (no socket in the editor's tests)");
    }

    /// <summary>The option's region and the dwell's rule (plain functions), and the contract's numbers.</summary>
    private static void AttuneMenu()
    {
        Check(Near(QuestAttune.MenuWidth, 0.24f) && Near(QuestAttune.MenuHeight, 0.26f) && Near(QuestAttune.MenuDwellSeconds, 2.0f) && Near(QuestAttune.ConnectSeconds, 3f) &&
              Near(QuestAttuneMenu.GraceSeconds, 0.35f) && Near(QuestAttuneMenu.DrainSeconds, 0.8f) && Near(QuestAttuneFlow.DoneSeconds, 4.5f) && Near(QuestAttuneFlow.NoBridgeSeconds, 4f) &&
              Near(QuestAttuneMenu.MinReach, 0.20f) && Near(QuestAttuneMenu.MaxDrop, 0.60f),
              "attune: the region 0.24 x 0.26, the dwell 2.0 s (grace 0.35 s, drain 0.8 s), the wand held out 0.20 m (not hanging 0.60 m), Connecting 3 s, NoBridge 4 s, Done 4.5 s");
        Check(QuestAttuneMenu.Inside(Vector2.zero) && QuestAttuneMenu.Inside(new Vector2(0.24f, 0.26f)) && QuestAttuneMenu.Inside(new Vector2(0.1f, 0.2f)) &&
              !QuestAttuneMenu.Inside(new Vector2(0.25f, 0.1f)) && !QuestAttuneMenu.Inside(new Vector2(0.1f, 0.27f)) && !QuestAttuneMenu.Inside(new Vector2(0.5f, 0.5f)) &&
              !QuestAttuneMenu.Inside(new Vector2(1f, 0f)) && !QuestAttuneMenu.Inside(new Vector2(0f, 1f)),
              "attune: the option's region is the bottom-left 0.24 x 0.26 of the screen, edges included (a clamped pointer in the corner is in it)");

        float dwell = 0f;
        for (int i = 0; i < 50; i++) dwell = QuestAttuneMenu.Step(dwell, true, 0f, 0.02f);
        float half = dwell;
        for (int i = 0; i < 55; i++) dwell = QuestAttuneMenu.Step(dwell, true, 0f, 0.02f);
        float full = dwell;
        float held = QuestAttuneMenu.Step(0.6f, false, 0.34f, 0.02f);
        float drained = 1f;
        int steps = 0;
        while (drained > 0f && steps < 1000) { drained = QuestAttuneMenu.Step(drained, false, 1f, 0.01f); steps++; }
        Check(Near(half, 0.5f, 0.01f) && Near(full, 1f) && Near(held, 0.6f) && Near(steps * 0.01f, 0.8f, 0.02f) && Near(QuestAttuneMenu.Step(0.3f, false, 0.36f, 0.1f), 0.175f, 0.001f),
              "attune: the dwell rises linearly (half at 1.0 s, full at 2.0 s), is held for the grace, then drains from full in 0.8 s (" +
              half.ToString("0.000", CultureInfo.InvariantCulture) + ", " + (steps * 0.01f).ToString("0.00", CultureInfo.InvariantCulture) + " s)");
    }

    private static readonly Vector2 Corner = new Vector2(0.06f, 0.08f), Middle = new Vector2(0.5f, 0.5f), Beside = new Vector2(0.3f, 0.1f);

    /// <summary>Ticks the flow every 20 ms from 'from' to 'to' (exclusive) with one pointer; returns the steps that were not None.</summary>
    private static List<QuestAttuneFlow.Step> AttuneTicks(QuestAttuneFlow flow, ref float t, float to, bool allowed, bool tracked, Vector2 pointer)
    {
        var steps = new List<QuestAttuneFlow.Step>();
        for (; t < to - 1e-4f; t += 0.02f)
        {
            QuestAttuneFlow.Step step = flow.Tick(t, allowed, tracked, pointer);
            if (step != QuestAttuneFlow.Step.None) steps.Add(step);
        }
        return steps;
    }

    /// <summary>The whole way through the menu: the dwell starts it, the bridge's phases, Enter, Done for 3 s, Off, the re-arm.</summary>
    private static void AttuneFlowMenu()
    {
        QuestAttune.Reset();
        var link = new FakeAttuneLink();
        var flow = new QuestAttuneFlow(link);
        var changes = new List<string>();
        int states = 0;
        QuestAttune.PhaseChanged += (before, now) => changes.Add(before + ">" + now.Phase);
        QuestAttune.Changed += _ => states++;

        float t = 0f;
        AttuneTicks(flow, ref t, 1f, true, true, Middle);
        bool visible = QuestAttune.MenuVisible && !QuestAttune.MenuHot && QuestAttune.MenuDwell == 0f && flow.Armed && link.Count("ping") == 1 && flow.Phase == QuestAttunePhase.Off;
        link.Inbox.Enqueue(AttuneJson("off", 0));
        AttuneTicks(flow, ref t, 1.1f, true, true, Middle);
        Check(visible && flow.BridgeAnswers && flow.BridgeChecked && flow.Phase == QuestAttunePhase.Off && states == 0,
              "attune: on the title the option shows, the game pings the bridge; its off answer changes nothing but that it answers");

        // Into the corner: hot at once, half full after 1.0 s.
        AttuneTicks(flow, ref t, 2.1f, true, true, Corner);
        float half = QuestAttune.MenuDwell;
        bool hot = QuestAttune.MenuHot && flow.Phase == QuestAttunePhase.Off;
        // It slips out for 0.3 s: held; back in: on from there.
        AttuneTicks(flow, ref t, 2.4f, true, true, Beside);
        float slipped = QuestAttune.MenuDwell;
        bool cold = !QuestAttune.MenuHot;
        float startedAt = -1f, dwellAtStart = 0f;
        for (; t < 4.0f && startedAt < 0f; t += 0.02f)
            if (flow.Tick(t, true, true, Corner) == QuestAttuneFlow.Step.Started)
            {
                startedAt = t;
                dwellAtStart = QuestAttune.MenuDwell;
            }
        Check(hot && Near(half, 0.5f, 0.03f) && cold && Near(slipped, half, 0.03f) && Near(startedAt, 3.38f, 0.05f) && dwellAtStart >= 1f &&
              flow.Phase == QuestAttunePhase.Connecting && flow.StartedHow == "menu" && link.Last == "start",
              "attune: the pointer on the option fills it (half at 1.0 s), a slip of 0.3 s keeps it, full after 2.0 s in all: start (menu), Connecting (" +
              half.ToString("0.00", CultureInfo.InvariantCulture) + ", " + slipped.ToString("0.00", CultureInfo.InvariantCulture) + ", " +
              startedAt.ToString("0.00", CultureInfo.InvariantCulture) + " s)");
        float start = startedAt;
        AttuneTicks(flow, ref t, start + 1.05f, true, true, Corner);
        Check(QuestAttune.MenuDwell == 0f && !QuestAttune.MenuHot && QuestAttune.MenuVisible && link.Count("start") == 2 && QuestAttune.Active,
              "attune: from the next frame the option is empty and cold (still visible under the attunement); no answer yet: start again after 1 s");

        // The bridge answers: its phases are published as they come.
        link.Inbox.Enqueue(AttuneJson("intro", 1, text: "Stand about 2 m from the TV"));
        AttuneTicks(flow, ref t, t + 0.04f, true, true, Corner);
        bool intro = flow.Phase == QuestAttunePhase.Intro && QuestAttune.Current.Round == 1 && QuestAttune.Current.Text == "Stand about 2 m from the TV";
        link.Inbox.Enqueue(AttuneJson("countdown", 1, 0));
        link.Inbox.Enqueue(AttuneJson("move", 1, 1, 0.1f, 0.9f, 0.3f));
        link.Inbox.Enqueue(AttuneJson("hold", 1, 1, 0.1f, 0.9f, 0.5f));
        AttuneTicks(flow, ref t, t + 0.02f, true, true, Corner);
        bool holding = flow.Phase == QuestAttunePhase.Hold && Near(QuestAttune.Current.U, 0.1f) && Near(QuestAttune.Current.V, 0.9f) && Near(QuestAttune.Current.Progress, 0.5f);
        bool next = flow.Next(t) && link.Last == "next";
        int pingsBefore = link.Count("ping");
        for (int i = 0; i < 100; i++)
        {
            // ~30 states a second, as the bridge sends them: nothing is lost, the flow keeps up.
            link.Inbox.Enqueue(AttuneJson("hold", 1, 1, 0.1f, 0.9f, 0.5f + i * 0.004f));
            AttuneTicks(flow, ref t, t + 0.034f, true, true, Corner);
        }
        bool live = flow.Phase == QuestAttunePhase.Hold && link.Count("ping") == pingsBefore && Near(QuestAttune.Current.Progress, 0.896f, 0.002f);
        Check(intro && holding && next && live,
              "attune: the bridge's intro, countdown, move and hold are published in order; Enter sends next; no pings while attuning");
        link.Inbox.Enqueue(AttuneJson("fitting", 1, done: 13));
        link.Inbox.Enqueue(AttuneJson("results", 1, done: 13, quality: 4.2f, finished: true, saved: true));
        AttuneTicks(flow, ref t, t + 0.04f, true, true, Corner);
        bool results = flow.Phase == QuestAttunePhase.Results && Near(QuestAttune.Current.QualityCm, 4.2f) && QuestAttune.Current.Finished;

        // Done: kept 4.5 s whatever comes (the repeats of done, a ping's off), then Off.
        link.Inbox.Enqueue(AttuneJson("done", 1, quality: 4.2f, finished: true, saved: true));
        AttuneTicks(flow, ref t, t + 0.02f, true, true, Corner);
        float doneAt = flow.PhaseSince;
        bool isDone = flow.Phase == QuestAttunePhase.Done && QuestAttune.Current.Saved && Near(QuestAttune.Current.QualityCm, 4.2f) && QuestAttune.Current.Dot == -1;
        link.Inbox.Enqueue(AttuneJson("done", 1, quality: 4.2f, finished: true, saved: true));
        link.Inbox.Enqueue(AttuneJson("off", 0));
        List<QuestAttuneFlow.Step> during = AttuneTicks(flow, ref t, doneAt + 4.48f, true, true, Corner);
        bool stillDone = flow.Phase == QuestAttunePhase.Done && during.Count == 0;
        List<QuestAttuneFlow.Step> after = AttuneTicks(flow, ref t, doneAt + 4.54f, true, true, Corner);
        Check(results && isDone && stillDone && flow.Phase == QuestAttunePhase.Off && after.Count == 1 && after[0] == QuestAttuneFlow.Step.Ended &&
              QuestAttune.Current.Saved && Near(QuestAttune.Current.QualityCm, 4.2f) && !QuestAttune.Active && flow.Starts == 1 && flow.Ends == 1,
              "attune: Fitting, Results, then Done (saved, 4.2 cm) for 4.5 s whatever else arrives, then Off (the result carried into Off)");
        string order = string.Join(",", changes);
        Check(order == "Off>Connecting,Connecting>Intro,Intro>Countdown,Countdown>Move,Move>Hold,Hold>Fitting,Fitting>Results,Results>Done,Done>Off" && states > 100,
              "attune: PhaseChanged once per change, in order (" + order + "); Changed for every state (" + states.ToString(CultureInfo.InvariantCulture) + ")");

        // The pointer still rests on the option: it does not fill again until it has left the region.
        // (The bridge answers the pings after it: never taken for silence.)
        for (int i = 0; i < 150; i++)
        {
            if (link.Last == "ping" && link.Inbox.Count == 0 && i % 10 == 5) link.Inbox.Enqueue(AttuneJson("off", 0, saved: true, quality: 4.2f));
            AttuneTicks(flow, ref t, t + 0.02f, true, true, Corner);
        }
        bool stillAnswers = flow.BridgeAnswers;
        bool rests = flow.Phase == QuestAttunePhase.Off && !QuestAttune.MenuHot && QuestAttune.MenuDwell == 0f && !flow.Armed;
        AttuneTicks(flow, ref t, t + 0.1f, true, true, Middle);
        AttuneTicks(flow, ref t, t + 0.6f, true, true, Corner);
        Check(rests && stillAnswers && flow.Armed && QuestAttune.MenuHot && QuestAttune.MenuDwell > 0.25f && flow.Phase == QuestAttunePhase.Off,
              "attune: after it, a pointer still resting on the option does not start another; once it has left, it fills again");
        // Untracked (the last place kept) does not fill; the title started: hidden, empty, no pings.
        AttuneTicks(flow, ref t, t + 1f, true, false, Corner);
        bool untracked = !QuestAttune.MenuHot && QuestAttune.MenuDwell == 0f;
        int pings = link.Count("ping");
        AttuneTicks(flow, ref t, t + 5f, false, true, Corner);
        Check(untracked && !QuestAttune.MenuVisible && !QuestAttune.MenuHot && QuestAttune.MenuDwell == 0f && link.Count("ping") == pings && flow.Phase == QuestAttunePhase.Off &&
              flow.Key(t, false) == QuestAttuneFlow.Step.None && flow.Phase == QuestAttunePhase.Off && link.Last != "start",
              "attune: an untracked wand does not fill it; once the title has started the option is hidden, no pings, C does nothing");
        QuestAttune.Reset();

        // A new title: a pointer that is in the corner from the first frame fills it (the bridge's player was there
        // before the game); only after an attunement must it leave first.
        var fresh = new QuestAttuneFlow(new FakeAttuneLink());
        float f = 0f, freshAt = -1f;
        for (; f < 3.0f && freshAt < 0f; f += 0.02f)
            if (fresh.Tick(f, true, true, Corner) == QuestAttuneFlow.Step.Started) freshAt = f;
        Check(Near(freshAt, 2.0f, 0.05f) && fresh.StartedHow == "menu",
              "attune: in a new title a pointer resting on the option from the first frame fills it in 2.0 s (" + freshAt.ToString("0.00", CultureInfo.InvariantCulture) + " s)");
        QuestAttune.Reset();
        // The tip (WandInput.WandPosition, from the shoulders; +z toward the screen): pointing at the TV's corner with the
        // arm out or bent is held out; a wand hanging at the side or held low against the body is not.
        Vector3 pointing = new Vector3(-0.35f, -0.25f, 0.45f), bent = new Vector3(-0.30f, -0.20f, 0.22f);
        Vector3 hanging = new Vector3(-0.20f, -0.75f, 0.35f), againstBody = new Vector3(-0.30f, -0.40f, 0.12f);
        Check(QuestAttuneMenu.Counts(true, false, false, pointing) && QuestAttuneMenu.Counts(true, false, false, bent) &&
              !QuestAttuneMenu.Counts(true, false, false, hanging) && !QuestAttuneMenu.Counts(true, false, false, againstBody) &&
              !QuestAttuneMenu.Counts(false, false, false, pointing) && !QuestAttuneMenu.Counts(true, true, false, pointing) &&
              !QuestAttuneMenu.Counts(true, false, true, pointing),
              "attune: only a tracked real wand held out rests on the option: not one hanging or held low against the body, not fake mode's mouse, not the autopilot (C works in all)");

        // A wand lowered while it fills (not held out any more): the grace, then it drains; it does not start.
        var lowered = new QuestAttuneFlow(new FakeAttuneLink());
        float l = 0f, loweredAt = -1f;
        for (; l < 1.2f; l += 0.02f) lowered.Tick(l, true, QuestAttuneMenu.Counts(true, false, false, pointing), Corner);
        float filled = QuestAttune.MenuDwell;
        for (; l < 4f && loweredAt < 0f; l += 0.02f)
            if (lowered.Tick(l, true, QuestAttuneMenu.Counts(true, false, false, hanging), Corner) == QuestAttuneFlow.Step.Started) loweredAt = l;
        Check(Near(filled, 0.6f, 0.03f) && loweredAt < 0f && QuestAttune.MenuDwell == 0f && !QuestAttune.MenuHot && lowered.Phase == QuestAttunePhase.Off,
              "attune: a wand lowered in the corner while the option fills (" + filled.ToString("0.00", CultureInfo.InvariantCulture) + ") does not start it: it drains");
        QuestAttune.Reset();
    }

    /// <summary>The C key: start at once, no bridge (NoBridge, then Off), C again = stop.</summary>
    private static void AttuneFlowKey()
    {
        QuestAttune.Reset();
        var link = new FakeAttuneLink();
        var flow = new QuestAttuneFlow(link);
        float t = 0f;
        AttuneTicks(flow, ref t, 0.5f, true, true, Middle);
        QuestAttuneFlow.Step key = flow.Key(t, true);
        float start = t;
        bool connecting = key == QuestAttuneFlow.Step.Started && flow.Phase == QuestAttunePhase.Connecting && flow.StartedHow == "key" && link.Last == "start";
        AttuneTicks(flow, ref t, start + 2.98f, true, true, Middle);
        bool waiting = flow.Phase == QuestAttunePhase.Connecting && link.Count("start") == 3;
        AttuneTicks(flow, ref t, start + 3.05f, true, true, Middle);
        bool none = flow.Phase == QuestAttunePhase.NoBridge && QuestAttune.Current.Error == QuestAttuneFlow.NoBridgeText && link.Last == "stop" && !flow.BridgeAnswers;
        link.Inbox.Enqueue(AttuneJson("intro"));     // a late answer: we already said stop
        AttuneTicks(flow, ref t, start + 6.98f, true, true, Middle);
        bool shown = flow.Phase == QuestAttunePhase.NoBridge;
        List<QuestAttuneFlow.Step> back = AttuneTicks(flow, ref t, start + 7.1f, true, true, Middle);
        Check(connecting && waiting && none && shown && flow.Phase == QuestAttunePhase.Off && back.Count == 1 && back[0] == QuestAttuneFlow.Step.Ended,
              "attune: C starts it at once (key); start again every second; no answer in 3 s: NoBridge (\"" + QuestAttuneFlow.NoBridgeText + "\", stop sent) for 4 s, then Off");

        // C while the bridge attunes: stop; the bridge's done ends it (not saved).
        flow.Key(t, true);
        link.Inbox.Enqueue(AttuneJson("intro"));
        AttuneTicks(flow, ref t, t + 0.04f, true, true, Middle);
        bool intro = flow.Phase == QuestAttunePhase.Intro;
        QuestAttuneFlow.Step stop = flow.Key(t, true);
        bool stopSent = link.Last == "stop" && stop == QuestAttuneFlow.Step.None && flow.Phase == QuestAttunePhase.Intro;
        link.Inbox.Enqueue(AttuneJson("intro"));
        link.Inbox.Enqueue(BridgeDone);
        AttuneTicks(flow, ref t, t + 0.04f, true, true, Middle);
        bool done = flow.Phase == QuestAttunePhase.Done && !QuestAttune.Current.Saved && QuestAttune.Current.Text == "No attunement was saved.";
        // C (or Enter) on the Done screen: back to the title at once.
        flow.Key(t, true);
        Check(intro && stopSent && done && flow.Phase == QuestAttunePhase.Off,
              "attune: C while it runs sends stop (the screen stays until the bridge's done); the done (not saved) follows; C on Done is back to the title");

        // C in Connecting: stop and Off at once; Enter in Connecting does nothing; Enter when Off is the title's.
        flow.Key(t, true);
        bool enterWaits = flow.Next(t) && flow.Phase == QuestAttunePhase.Connecting;
        flow.Key(t, true);
        Check(enterWaits && flow.Phase == QuestAttunePhase.Off && link.Last == "stop" && !flow.Next(t),
              "attune: C before the bridge answered: stop, Off at once; Enter then waits; Enter while Off is not the attunement's");
        QuestAttune.Reset();
    }

    /// <summary>A lost bridge, an attunement already under way, an off while attuning, stale states, junk, a silent link.</summary>
    private static void AttuneFlowEdges()
    {
        QuestAttune.Reset();
        var link = new FakeAttuneLink();
        var flow = new QuestAttuneFlow(link);
        float t = 0f;
        flow.Key(t, true);
        link.Inbox.Enqueue(AttuneJson("hold", 2, 4, 0.9f, 0.1f, 0.4f, 3, saved: true, quality: 6.3f));
        AttuneTicks(flow, ref t, 0.04f, true, true, Middle);
        AttuneTicks(flow, ref t, 0.02f + 3.96f, true, true, Middle);
        bool waits = flow.Phase == QuestAttunePhase.Hold;
        AttuneTicks(flow, ref t, 0.02f + 4.04f, true, true, Middle);
        Check(waits && flow.Phase == QuestAttunePhase.Done && QuestAttune.Current.Error == QuestAttuneFlow.LostText && QuestAttune.Current.Saved,
              "attune: no state for 4 s while attuning: the bridge is gone, Done (saved as last known)");
        flow.Next(t);

        // An attunement the bridge already runs (the game restarted during one): shown on the title, not after it started.
        QuestAttune.Reset();
        link = new FakeAttuneLink();
        flow = new QuestAttuneFlow(link);
        t = 0f;
        link.Inbox.Enqueue(AttuneJson("move", 3, 2));
        AttuneTicks(flow, ref t, 0.1f, false, true, Middle);
        bool ignored = flow.Phase == QuestAttunePhase.Off;
        link.Inbox.Enqueue(AttuneJson("move", 3, 2));
        List<QuestAttuneFlow.Step> adopt = AttuneTicks(flow, ref t, 0.2f, true, true, Middle);
        Check(ignored && flow.Phase == QuestAttunePhase.Move && flow.StartedHow == "bridge" && adopt.Count == 1 && adopt[0] == QuestAttuneFlow.Step.Started &&
              QuestAttune.Current.Round == 3,
              "attune: an attunement the bridge is already running is shown on the title (start (bridge)); not once the title has started");
        // The bridge is off while we attune (its done was lost): Done with its result.
        link.Inbox.Enqueue(AttuneJson("off", 3, saved: true, quality: 3.1f));
        AttuneTicks(flow, ref t, 0.3f, true, true, Middle);
        Check(flow.Phase == QuestAttunePhase.Done && QuestAttune.Current.Saved && Near(QuestAttune.Current.QualityCm, 3.1f),
              "attune: an off from the bridge while attuning (its done was lost) ends it: Done with the off's result");

        // Connecting takes only the bridge's own phases; junk is counted and ignored.
        QuestAttune.Reset();
        link = new FakeAttuneLink();
        flow = new QuestAttuneFlow(link);
        t = 0f;
        flow.Key(t, true);
        link.Inbox.Enqueue(BridgeDone);
        link.Inbox.Enqueue(AttuneJson("off"));
        link.Inbox.Enqueue("{\"type\":\"attune_state\",\"phase\":\"teleport\"}");
        link.Inbox.Enqueue("garbage");
        AttuneTicks(flow, ref t, 0.1f, true, true, Middle);
        Check(flow.Phase == QuestAttunePhase.Connecting && flow.Refused == 2,
              "attune: Connecting ignores a stale done or off (an older story); datagrams that are no attune_state are counted and ignored");
        flow.Key(t, true);

        // A test run's silent link: no pings; the C key shows NoBridge.
        QuestAttune.Reset();
        var silent = new QuestAttuneFlow(QuestAttuneLink.Silent.Instance);
        t = 0f;
        AttuneTicks(silent, ref t, 6f, true, true, Middle);
        bool quiet = !silent.BridgeChecked;
        silent.Key(t, true);
        AttuneTicks(silent, ref t, t + 3.1f, true, true, Middle);
        Check(quiet && silent.Phase == QuestAttunePhase.NoBridge && QuestAttuneLink.ForGame() != null,
              "attune: with the silent link (autopilot, -quest-ignore-bridge) nothing is pinged, C shows NoBridge");

        // A bridge that stops answering the pings is noticed (logged once each way).
        QuestAttune.Reset();
        link = new FakeAttuneLink();
        flow = new QuestAttuneFlow(link);
        t = 0f;
        AttuneTicks(flow, ref t, 5f, true, true, Middle);
        bool silentBridge = flow.BridgeChecked && !flow.BridgeAnswers;
        link.Inbox.Enqueue(AttuneJson("off", 0));
        AttuneTicks(flow, ref t, 5.1f, true, true, Middle);
        Check(silentBridge && flow.BridgeAnswers && link.Count("ping") == 3,
              "attune: pings every 2 s; two unanswered: wand pointing is off; an answer: it is on");
        QuestAttune.Reset();
    }

    /// <summary>The hub: Reset is Off with no listeners and the menu's values back to 0.</summary>
    private static void AttuneHub()
    {
        QuestAttune.Reset();
        int calls = 0;
        QuestAttune.Changed += _ => calls++;
        QuestAttune.PhaseChanged += (a, b) => calls++;
        QuestAttune.Publish(new QuestAttuneState { Phase = QuestAttunePhase.Hold });
        bool heard = calls == 2 && QuestAttune.Active;
        QuestAttune.MenuVisible = true;
        QuestAttune.MenuHot = true;
        QuestAttune.MenuDwell = 0.5f;
        QuestAttune.Reset();
        QuestAttune.Publish(new QuestAttuneState { Phase = QuestAttunePhase.Move });
        QuestAttune.Publish(null);
        Check(heard && calls == 2 && QuestAttune.Current.Phase == QuestAttunePhase.Move && !QuestAttune.MenuVisible && !QuestAttune.MenuHot && QuestAttune.MenuDwell == 0f,
              "attune: QuestAttune.Reset (each scene load): no listeners, the menu's values 0; Publish(null) is ignored");
        QuestAttune.Reset();
        Check(!QuestAttune.Active && QuestAttune.Current.Phase == QuestAttunePhase.Off && QuestAttune.Current.QualityCm < 0f,
              "attune: after Reset the state is Off (not active)");
        Check(QuestHud.PointerPhase(QuestPhase.Aiming, false) && QuestHud.PointerPhase(QuestPhase.Window, false) && QuestHud.PointerPhase(QuestPhase.Steering, false) &&
              !QuestHud.PointerPhase(QuestPhase.Aiming, true) && !QuestHud.PointerPhase(QuestPhase.Title, false) && !QuestHud.PointerPhase(QuestPhase.Title, true),
              "attune: the HUD's pointer ring is hidden while attuning (and off at the title anyway)");
        Check(QuestKeys.IsAttuneKey(KeyCode.C) && !QuestKeys.IsAttuneKey(KeyCode.N) && !QuestKeys.IsSkipKey(KeyCode.C) && QuestKeys.CodeChar(KeyCode.C) == '\0',
              "attune: C is the attunement's key, no skip key and no code key");
    }

    /// <summary>The director: the title waits while attuning (the circle and Enter do not start it), and goes on afterwards.</summary>
    private static void AttuneDirector()
    {
        QuestAttune.Reset();
        TitleHow = null;
        var root = new GameObject("AttuneDirectorSelfTest");
        QuestSpellTable table = ScriptableObject.CreateInstance<QuestSpellTable>();
        var link = new FakeAttuneLink();
        try
        {
            var order = new List<string>();
            QuestEvents events = TitleEvents(root, order);
            events.spells = table;
            var level = root.AddComponent<QuestLevel>();
            Transform station0 = new GameObject("Station0").transform, pose = new GameObject("TitlePose").transform, rig = new GameObject("Rig").transform;
            foreach (Transform x in new[] { station0, pose, rig }) x.SetParent(root.transform);
            level.stations = new[] { station0 };
            level.titlePose = pose;
            var mover = root.AddComponent<QuestCameraMover>();
            mover.rig = rig;
            mover.level = level;
            var director = root.AddComponent<QuestDirector>();
            director.events = events;
            director.level = level;
            director.mover = mover;
            QuestAttuneLink.ForTest = link;

            const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
            MethodInfo begin = typeof(QuestDirector).GetMethod("TitleBegin", Private);
            MethodInfo update = typeof(QuestDirector).GetMethod("UpdateTitle", Private);
            MethodInfo cast = typeof(QuestDirector).GetMethod("TitleCast", Private);
            if (begin == null || update == null || cast == null)
            {
                Check(false, "attune: QuestDirector has TitleBegin, UpdateTitle and TitleCast");
                return;
            }
            // The keys use Time.unscaledTime: the clock here starts there.
            float t0 = Time.unscaledTime, t = t0;
            bool plays = (bool)begin.Invoke(director, null);
            for (; t <= t0 + 1.1f; t += 0.05f) update.Invoke(director, new object[] { t });
            bool ready = plays && director.Attune != null && director.TitleFlow.Current == QuestTitleFlow.State.Ready && QuestAttune.MenuVisible && link.Count("ping") >= 1;
            director.AttuneKey();
            bool started = QuestAttune.Current.Phase == QuestAttunePhase.Connecting && link.Last == "start" && director.Attune.StartedHow == "key";
            link.Inbox.Enqueue(AttuneJson("intro"));
            update.Invoke(director, new object[] { t += 0.05f });
            cast.Invoke(director, new object[] { "circle", t });
            bool circleWaits = QuestAttune.Current.Phase == QuestAttunePhase.Intro && director.TitleFlow.Current == QuestTitleFlow.State.Ready;
            director.Skip();
            bool enterIsNext = link.Last == "next" && director.TitleFlow.Current == QuestTitleFlow.State.Ready && director.Phase == QuestPhase.Title;
            director.AttuneKey();
            bool stop = link.Last == "stop";
            link.Inbox.Enqueue(AttuneJson("done", 1, quality: 5.6f, finished: true, saved: true));
            update.Invoke(director, new object[] { t += 0.05f });
            bool done = QuestAttune.Current.Phase == QuestAttunePhase.Done;
            director.Skip();     // Enter on the Done screen: back to the title, not its start
            bool back = QuestAttune.Current.Phase == QuestAttunePhase.Off && director.TitleFlow.Current == QuestTitleFlow.State.Ready && string.Join(",", order) == "shown,ready";
            Check(ready && started && circleWaits && enterIsNext && stop && done && back,
                  "attune: the director: C starts it from the title; while it runs the circle is ignored and Enter is its next; C stops it; Enter on Done is back to the title (" +
                  string.Join(",", order) + ")");
            update.Invoke(director, new object[] { t += 0.05f });
            director.Skip();
            update.Invoke(director, new object[] { t += 0.05f });
            Check(director.TitleFlow.Current == QuestTitleFlow.State.Prologue && director.TitleFlow.StartedHow == "operator" && string.Join(",", order) == "shown,ready,started:operator" &&
                  !QuestAttune.MenuVisible,
                  "attune: afterwards the title goes on as it was: Enter starts it (" + string.Join(",", order) + "); the option is then hidden");
            director.AttuneKey();
            Check(QuestAttune.Current.Phase == QuestAttunePhase.Off && link.Last == "stop",
                  "attune: C once the title has started does nothing");
        }
        finally
        {
            QuestAttuneLink.ForTest = null;
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(table);
            QuestAttune.Reset();
        }
    }
}
