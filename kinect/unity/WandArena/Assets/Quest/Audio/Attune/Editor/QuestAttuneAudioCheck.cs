using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using UnityEngine;
using WandQuest;
using Object = UnityEngine.Object;

/// <summary>
/// AUDIO's checks of the attunement's sound (QuestAttuneAudio.cs), batch mode:
///  - <see cref="Run"/> (-executeMethod QuestAttuneAudioCheck.Run): QuestAttuneAudioPlan on whole simulated attunements
///    (three rounds with a pause, a lost tape, a crystal shown again; no bridge; stopped; the verdicts; the bridge sending
///    the finished round in Intro) and the line table against AttuneLines.txt. Logs "[AttuneAudio] check ..." per rule
///    and throws (exit code 1) when one fails.
///  - <see cref="Render"/> (-executeMethod QuestAttuneAudioCheck.Render): every attunement sound as a WAV in
///    QUEST_ATTUNE_DIR (default Library/QuestAttune) with its length, peak and RMS logged, and the simulated three-round
///    attunement as one mix (sim-attune.wav, the cues in sim-cues.txt), made the way the game plays it (the plan's cues,
///    the fill loop's levels from the holds), to listen to and to measure.
/// </summary>
public static class QuestAttuneAudioCheck
{
    private const int Rate = 44100;
    private const float Frame = 1f / 30f;     // the bridge's ~30 states a second
    private static int passed, failed;
    private static readonly List<string> failures = new List<string>();

    // ------------------------------------------------------------------ the simulated attunement

    private sealed class Options
    {
        public int Rounds = 3;
        public bool Saved = true;
        public bool NoBridge;
        public int StopInRound;                   // C in this round's 4th hold (0: never)
        public int PauseRound = 2, PauseDot = 5;  // the player leaves for 3 s before this dot's hold
        public int TapeLossRound = 1, TapeLossDot = 3;    // the tape gone for 1.0 s of 2.0 (50 % seen: still lit)
        public int RepeatRound = 3, RepeatDot = 8;        // the tape seen for 0.4 s only: hollow, shown again at the end
        public float[] Quality = { 6.4f, 4.6f, 3.9f, 3.5f, 3.2f };
        public int DroppedInRound;                // DroppedRound = this round from its Results on (0: none)
        public bool FinishedRoundInIntro;         // the bridge sends the finished round's number in the next Intro
        public float DwellBefore = 1.6f;          // the option fills over this long before Connecting
    }

    private struct Timed
    {
        public float T;
        public QuestAttuneState S;
        public float Dwell;
    }

    private static List<Timed> Simulate(Options o)
    {
        var list = new List<Timed>();
        float t = 0f;
        void Hold(QuestAttuneState s, float seconds, Action<QuestAttuneState, float> each = null, float dwellFrom = -1f)
        {
            int frames = Mathf.Max(1, Mathf.RoundToInt(seconds / Frame));
            for (int f = 0; f < frames; f++)
            {
                QuestAttuneState c = s.Clone();
                float k = frames > 1 ? f / (float)(frames - 1) : 1f;
                c.Progress = k;
                c.SecondsLeft = Mathf.CeilToInt(seconds * (1f - k));
                each?.Invoke(c, f * Frame);
                float dwell = dwellFrom >= 0f ? Mathf.Clamp01((f * Frame - dwellFrom) / Mathf.Max(0.01f, o.DwellBefore)) : 0f;
                list.Add(new Timed { T = t, S = c, Dwell = dwell });
                t += Frame;
            }
        }
        var off = new QuestAttuneState();
        Hold(off, 1.5f + o.DwellBefore, null, 1.5f);
        Hold(new QuestAttuneState { Phase = QuestAttunePhase.Connecting }, o.NoBridge ? 3f : 0.1f);
        if (o.NoBridge)
        {
            Hold(new QuestAttuneState { Phase = QuestAttunePhase.NoBridge, Error = "Wand pointing is off" }, 4f);
            Hold(off, 2f);
            return list;
        }
        bool saved = false, stopped = false;
        int dropped = 0;
        for (int r = 1; r <= o.Rounds && !stopped; r++)
        {
            int introRound = o.FinishedRoundInIntro && r > 1 ? r - 1 : r;
            Hold(new QuestAttuneState { Phase = QuestAttunePhase.Intro, Round = introRound, PlayerSeen = true, TapeSeen = true, Distance = 2.2f, Saved = saved, DroppedRound = dropped, QualityCm = saved ? o.Quality[r - 2] : -1f }, 6f);
            var basis = new QuestAttuneState { Round = r, PlayerSeen = true, TapeSeen = true, Distance = 2.2f, Saved = saved, DroppedRound = dropped, QualityCm = saved ? o.Quality[r - 2] : -1f };
            QuestAttuneState Make(QuestAttunePhase p, int done, int total, int dot)
            {
                QuestAttuneState s = basis.Clone();
                s.Phase = p;
                s.DotsDone = done;
                s.DotsTotal = total;
                s.Dot = dot;
                return s;
            }
            Hold(Make(QuestAttunePhase.Countdown, 0, 13, 0), 4f);
            int totalDots = 13;
            for (int k = 0; k < totalDots; k++)
            {
                Hold(Make(QuestAttunePhase.Move, k, totalDots, k % 13), 1.2f);
                if (r == o.PauseRound && k == o.PauseDot)
                {
                    QuestAttuneState p = Make(QuestAttunePhase.Paused, k, totalDots, k % 13);
                    p.PlayerSeen = p.TapeSeen = false;
                    Hold(p, 3f);
                    Hold(Make(QuestAttunePhase.Move, k, totalDots, k % 13), 1.2f);
                }
                bool loss = r == o.TapeLossRound && k == o.TapeLossDot, repeat = r == o.RepeatRound && k == o.RepeatDot;
                if (r == o.StopInRound && k == 3)
                {
                    stopped = true;
                    break;
                }
                Hold(Make(QuestAttunePhase.Hold, k, totalDots, k % 13), 2f, (s, at) =>
                {
                    if (loss && at >= 0.6f && at < 1.6f) s.TapeSeen = false;
                    if (repeat && at >= 0.4f) s.TapeSeen = false;
                });
                if (repeat) totalDots++;    // the bridge queues it again (DotsTotal grows as the hold ends; the next Move carries it)
            }
            if (stopped) break;
            Hold(Make(QuestAttunePhase.Fitting, totalDots, totalDots, -1), 0.8f);
            saved = true;
            if (r == o.DroppedInRound) dropped = r;
            QuestAttuneState res = Make(QuestAttunePhase.Results, totalDots, totalDots, -1);
            res.QualityCm = o.Quality[r - 1];
            res.Saved = true;
            res.DroppedRound = dropped;
            res.Finished = r == o.Rounds;
            res.Headline = "round " + r;
            Hold(res, 6f);
        }
        Hold(new QuestAttuneState { Phase = QuestAttunePhase.Done, Saved = o.Saved && saved, QualityCm = saved ? 3.9f : -1f, Finished = true }, 3f);
        Hold(off, 3f);
        return list;
    }

    private sealed class Played
    {
        public readonly List<QuestAttuneAudioSound> Cues = new List<QuestAttuneAudioSound>();
        public readonly List<string> Said = new List<string>();     // the lines that would be heard (key@time)
        public readonly List<string> Dropped = new List<string>();
    }

    /// <summary>Feeds the states to a plan as the game does (each state, then Tick and Due); the Keeper's lines go
    /// through MaySpeak and "nobody is speaking" as QuestAttuneAudio.Say does, with his pace for their lengths.</summary>
    private static Played Play(List<Timed> states)
    {
        var plan = new QuestAttuneAudioPlan();
        var p = new Played();
        var due = new List<QuestAttuneAudioSound>();
        float speakingUntil = -1f;
        foreach (Timed x in states)
        {
            plan.Observe(x.S, x.T, true);
            plan.Tick(x.T);
            due.Clear();
            plan.Due(x.T, due);
            foreach (QuestAttuneAudioSound s in due)
            {
                p.Cues.Add(s);
                if (s.Cue == QuestAttuneAudioCue.Hush) speakingUntil = -1f;
                if (s.Cue != QuestAttuneAudioCue.Line) continue;
                if (!QuestAttuneAudioPlan.MaySpeak(s.Line, x.S.Phase) || x.T < speakingUntil)
                {
                    p.Dropped.Add(s.Line + "@" + x.T.ToString("0.0", CultureInfo.InvariantCulture) + " " + x.S.Phase);
                    continue;
                }
                p.Said.Add(s.Line);
                speakingUntil = x.T + Words(QuestAttuneAudioLines.Subtitle(s.Line)) / 2.05f + 0.15f;
            }
        }
        return p;
    }

    private static int Words(string s) => string.IsNullOrEmpty(s) ? 0 : s.Split(' ').Length;

    private static float PhaseStart(List<Timed> states, QuestAttunePhase phase, int nth)
    {
        int seen = 0;
        QuestAttunePhase before = QuestAttunePhase.Off;
        foreach (Timed x in states)
        {
            if (x.S.Phase == phase && before != phase && seen++ == nth) return x.T;
            before = x.S.Phase;
        }
        return -1f;
    }

    private static QuestAttunePhase PhaseAt(List<Timed> states, float t)
    {
        QuestAttunePhase p = QuestAttunePhase.Off;
        foreach (Timed x in states)
        {
            if (x.T > t + 1e-4f) break;
            p = x.S.Phase;
        }
        return p;
    }

    // ------------------------------------------------------------------ Run

    public static void Run()
    {
        passed = failed = 0;
        failures.Clear();

        // ---- A: three rounds, a pause in round 2, a lost tape in round 1, a crystal shown again in round 3
        List<Timed> a = Simulate(new Options());
        Played pa = Play(a);
        int Count(Played p, QuestAttuneAudioCue c) => p.Cues.Count(s => s.Cue == c);
        Check(Count(pa, QuestAttuneAudioCue.Open) == 1 && Count(pa, QuestAttuneAudioCue.Hush) == 1, "A: one Open (and one Hush) as the option fires");
        Check(Count(pa, QuestAttuneAudioCue.No) == 0, "A: no No in a good attunement");
        Check(Count(pa, QuestAttuneAudioCue.Done) == 1, "A: one Done");
        Check(Count(pa, QuestAttuneAudioCue.RoundDone) == 3, "A: RoundDone once a round (" + Count(pa, QuestAttuneAudioCue.RoundDone) + ")");
        Check(Count(pa, QuestAttuneAudioCue.ResultGood) == 3, "A: three good verdicts");
        Check(Count(pa, QuestAttuneAudioCue.RingLock) == 13 + 13 + 14, "A: a RingLock per hold (" + Count(pa, QuestAttuneAudioCue.RingLock) + " of 40)");
        Check(Count(pa, QuestAttuneAudioCue.Appear) == 4, "A: Appear for each round's first crystal and after the pause only (" + Count(pa, QuestAttuneAudioCue.Appear) + " of 4)");
        int lits = Count(pa, QuestAttuneAudioCue.Lit) + Count(pa, QuestAttuneAudioCue.LitHollow);
        Check(lits == 13 + 13 + 14, "A: a lit note per finished hold (" + lits + " of 40)");
        Check(Count(pa, QuestAttuneAudioCue.LitHollow) == 1, "A: one hollow note (the crystal shown again; 50 % tape is still lit) (" + Count(pa, QuestAttuneAudioCue.LitHollow) + ")");
        List<int> notes = pa.Cues.Where(s => s.Cue == QuestAttuneAudioCue.Lit || s.Cue == QuestAttuneAudioCue.LitHollow).Select(s => s.Note).ToList();
        var round1 = notes.Take(13).ToList();
        Check(round1.SequenceEqual(Enumerable.Range(1, 13)), "A: round 1 sings the melody 1..12 and the chord (" + string.Join(",", round1) + ")");
        var round3 = notes.Skip(26).ToList();
        Check(round3.Count == 14 && round3[12] == 12 && round3[13] == QuestAttuneAudioPlan.ChordNote,
              "A: round 3 (14 crystals): the 13th keeps the 12th note, the last is the chord (" + string.Join(",", round3) + ")");
        float intro1 = PhaseStart(a, QuestAttunePhase.Intro, 0), connect = PhaseStart(a, QuestAttunePhase.Connecting, 0);
        QuestAttuneAudioSound a01 = pa.Cues.FirstOrDefault(s => s.Line == QuestAttuneAudioLines.Start);
        Check(a01.Line != null && a01.At >= connect + 0.6f + 0.4f - 0.05f && a01.At >= intro1 + 0.4f - 0.05f && a01.At < intro1 + 1.2f,
              string.Format(CultureInfo.InvariantCulture, "A: a01 0.4 s after the veil is up ({0:0.00} s; Connecting {1:0.00}, Intro {2:0.00})", a01.At, connect, intro1));
        for (int r = 2; r <= 3; r++)
        {
            float intro = PhaseStart(a, QuestAttunePhase.Intro, r - 1);
            QuestAttuneAudioSound line = pa.Cues.FirstOrDefault(s => s.Line == QuestAttuneAudioLines.RoundLine(r));
            Check(line.Line != null && Mathf.Abs(line.At - intro - QuestAttuneAudioPlan.RoundLineDelay) < 0.05f, "A: round " + r + "'s line as its Intro appears");
        }
        Check(pa.Said.Count(k => k == QuestAttuneAudioLines.Paused) == 1, "A: the paused line once (round 2's 3 s pause)");
        float done = PhaseStart(a, QuestAttunePhase.Done, 0);
        QuestAttuneAudioSound a06 = pa.Cues.FirstOrDefault(s => s.Line == QuestAttuneAudioLines.Done);
        Check(a06.Line != null && Mathf.Abs(a06.At - done - QuestAttuneAudioPlan.DoneLineDelay) < 0.05f, "A: a06 1.2 s into Done");
        Check(pa.Dropped.Count == 0, "A: no line dropped (" + string.Join("; ", pa.Dropped) + ")");
        Check(pa.Said.SequenceEqual(new[] { QuestAttuneAudioLines.Start, "a02-attune-round-2", QuestAttuneAudioLines.Paused, "a04-attune-round-4", QuestAttuneAudioLines.Done }),
              "A: the Keeper says a01, a02, a07, a04 (round 3 is the step left since 30 Nov), a06 (" + string.Join(", ", pa.Said) + ")");
        bool linesClear = pa.Cues.Where(s => s.Cue == QuestAttuneAudioCue.Line).All(s =>
        {
            QuestAttunePhase ph = PhaseAt(a, s.At);
            return ph != QuestAttunePhase.Move && ph != QuestAttunePhase.Hold;
        });
        Check(linesClear, "A: no line begins during a Move or a Hold");
        for (int r = 0; r < 3; r++)
        {
            float fit = PhaseStart(a, QuestAttunePhase.Fitting, r);
            QuestAttuneAudioSound rd = pa.Cues.Where(s => s.Cue == QuestAttuneAudioCue.RoundDone).ElementAt(r);
            QuestAttuneAudioSound v = pa.Cues.Where(s => s.Cue == QuestAttuneAudioCue.ResultGood).ElementAt(r);
            Check(Mathf.Abs(rd.At - fit - QuestAttuneAudioPlan.RoundDoneDelay) < 0.05f && v.At >= fit + QuestAttuneAudioPlan.VerdictNotBefore - 0.05f,
                  string.Format(CultureInfo.InvariantCulture, "A: round {0}: RoundDone 0.3 s into Fitting, the verdict not before 1.3 s ({1:0.00} / {2:0.00} s after)", r + 1, rd.At - fit, v.At - fit));
        }
        // calm: in any second of the rounds at most three one-shots begin (a lit note, the next ring's tick, ...)
        var shots = pa.Cues.Where(s => s.Cue != QuestAttuneAudioCue.Line && s.Cue != QuestAttuneAudioCue.Hush).Select(s => s.At).OrderBy(x => x).ToList();
        int busiest = 0;
        for (int i = 0; i < shots.Count; i++) busiest = Mathf.Max(busiest, shots.Count(x => x >= shots[i] && x < shots[i] + 1f));
        Check(busiest <= 3, "A: at most three sounds begin in any second (" + busiest + ")");
        float meanGap = (shots.Last() - shots.First()) / Mathf.Max(1, shots.Count - 1);
        Check(meanGap > 1.2f, string.Format(CultureInfo.InvariantCulture, "A: a sound every {0:0.0} s on average ({1} in {2:0} s)", meanGap, shots.Count, shots.Last() - shots.First()));

        // ---- B: no bridge
        Played pb = Play(Simulate(new Options { NoBridge = true }));
        Check(string.Join(",", pb.Cues.Select(s => s.Cue)) == "Hush,Open,No", "B: no bridge: Open, then No (" + string.Join(",", pb.Cues.Select(s => s.Cue)) + ")");

        // ---- C: stopped (C) in round 1, nothing saved
        Played pc = Play(Simulate(new Options { StopInRound = 1, Saved = false }));
        Check(Count(pc, QuestAttuneAudioCue.No) == 1 && Count(pc, QuestAttuneAudioCue.Done) == 0 && pc.Said.Contains(QuestAttuneAudioLines.Unsaved) &&
              Count(pc, QuestAttuneAudioCue.RoundDone) == 0, "C: stopped unsaved: No and a08, no RoundDone, no Done");

        // ---- D: the verdicts
        Played pd = Play(Simulate(new Options { Quality = new[] { 12f, -1f, 5f }, DroppedInRound = 0 }));
        string verdicts = string.Join(",", pd.Cues.Where(s => s.Cue == QuestAttuneAudioCue.ResultGood || s.Cue == QuestAttuneAudioCue.ResultFair || s.Cue == QuestAttuneAudioCue.No).Select(s => s.Cue));
        Check(verdicts == "ResultFair,No,ResultGood", "D: 12 cm Fair, no fit No, 5 cm Good (" + verdicts + ")");
        Played pd2 = Play(Simulate(new Options { DroppedInRound = 2 }));
        verdicts = string.Join(",", pd2.Cues.Where(s => s.Cue == QuestAttuneAudioCue.ResultGood || s.Cue == QuestAttuneAudioCue.ResultFair || s.Cue == QuestAttuneAudioCue.No).Select(s => s.Cue));
        Check(verdicts == "ResultGood,No,ResultGood", "D: a round set aside: No for it only (" + verdicts + ")");
        Check(QuestAttuneAudioPlanQ(8.4f) == QuestAttuneAudioCue.ResultGood && QuestAttuneAudioPlanQ(8.6f) == QuestAttuneAudioCue.ResultFair,
              "D: 8.4 cm rounds to 8 (Good), 8.6 to 9 (Fair)");

        // ---- E: the bridge sends the finished round's number in the next Intro: the next round's line anyway
        Played pe = Play(Simulate(new Options { FinishedRoundInIntro = true, PauseRound = 0 }));
        Check(pe.Said.SequenceEqual(new[] { QuestAttuneAudioLines.Start, "a02-attune-round-2", "a04-attune-round-4", QuestAttuneAudioLines.Done }),
              "E: Intro with the finished round's number: a01, a02, a04 (" + string.Join(", ", pe.Said) + ")");

        // ---- F: the rules as plain functions
        QuestAttuneAudioPlan.FillLevels(0f, true, out float l0, out float h0);
        QuestAttuneAudioPlan.FillLevels(1f, true, out float l1, out float h1);
        QuestAttuneAudioPlan.FillLevels(1f, false, out float l2, out float h2);
        QuestAttuneAudioPlan.FillLevels(0.5f, true, out float lm, out float hm);
        Check(Near(l0, 0.08f) && Near(h0, 0f) && Near(l1, 0.27f) && Near(h1, 0.10f) && Near(l2, 0.0945f) && Near(h2, 0f) && Near(lm, 0.175f) && Near(hm, 0.025f),
              "F: the fill: 0.08 at the start, 0.175 at the middle of the hold, 0.27 + 0.10 full, 0.35 of the tone and no octave without the tape");
        var steady = new QuestAttuneSteady();
        bool flicker = true;
        int lostAfter = 0, backAfter = 0;       // in states, 30 a second
        for (int i = 0; i < 300; i++) flicker &= steady.Step(i % 10 != 3, 1f / 30f, 0.7f, 0.2f);          // one state in ten missed
        for (int i = 1; i <= 30; i++) if (!steady.Step(false, 1f / 30f, 0.7f, 0.2f) && lostAfter == 0) lostAfter = i;
        for (int i = 1; i <= 10; i++) if (steady.Step(true, 1f / 30f, 0.7f, 0.2f) && backAfter == 0) backAfter = i;
        Check(flicker && lostAfter >= 20 && lostAfter <= 22 && backAfter >= 5 && backAfter <= 7,
              "F: the steady tape flag: single missed states change nothing, lost after 0.7 s, back after 0.2 s (" + flicker + ", " + lostAfter + " and " + backAfter + " states)");
        Check(QuestAttuneAudioPlan.NoteFor(1, 13) == 1 && QuestAttuneAudioPlan.NoteFor(12, 13) == 12 && QuestAttuneAudioPlan.NoteFor(13, 13) == 13 &&
              QuestAttuneAudioPlan.NoteFor(13, 14) == 12 && QuestAttuneAudioPlan.NoteFor(14, 14) == 13, "F: the melody's notes");
        bool onlyDEA = QuestAttuneAudioPlan.MelodyHz.All(hz => new[] { 587.33f, 659.26f, 880f, 1174.66f, 1318.51f, 1760f }.Contains(hz));
        Check(onlyDEA && QuestAttuneAudioPlan.MelodyHz.Length == 12, "F: the melody is D, E and A only (D5 E5 A5 D6 E6 A6)");
        Check(!QuestAttuneAudioPlan.MaySpeak(QuestAttuneAudioLines.Start, QuestAttunePhase.Move) && !QuestAttuneAudioPlan.MaySpeak("a02-attune-round-2", QuestAttunePhase.Hold) &&
              QuestAttuneAudioPlan.MaySpeak("a02-attune-round-2", QuestAttunePhase.Intro) && QuestAttuneAudioPlan.MaySpeak(QuestAttuneAudioLines.Paused, QuestAttunePhase.Paused) &&
              !QuestAttuneAudioPlan.MaySpeak(QuestAttuneAudioLines.Paused, QuestAttunePhase.Hold) && QuestAttuneAudioPlan.MaySpeak(QuestAttuneAudioLines.Done, QuestAttunePhase.Done),
              "F: he never begins during Move or Hold");

        // ---- G: the lines' table is the file's
        const string file = "Assets/Quest/Audio/Attune/AttuneLines.txt";
        var rows = new List<string[]>();
        if (File.Exists(file))
            foreach (string raw in File.ReadAllLines(file))
            {
                string line = raw.Trim();
                if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
                string[] parts = line.Split('|');
                if (parts.Length >= 3) rows.Add(new[] { parts[0].Trim(), parts[2].Trim() });
            }
        bool same = rows.Count == QuestAttuneAudioLines.All.Length;
        for (int i = 0; same && i < rows.Count; i++) same = rows[i][0] == QuestAttuneAudioLines.All[i].Key && rows[i][1] == QuestAttuneAudioLines.All[i].Value;
        Check(same, "G: the code's eight lines are AttuneLines.txt's (" + rows.Count + " in the file)");
        Check(QuestAttuneAudioLines.RoundLine(1) == QuestAttuneAudioLines.Start && QuestAttuneAudioLines.RoundLine(3) == "a04-attune-round-4" &&
              QuestAttuneAudioLines.RoundLine(4) == "a05-attune-round-5" && QuestAttuneAudioLines.RoundLine(5) == "" &&
              QuestAttuneAudioLines.Subtitle("k01-title-greeting") == "", "G: round lines 1..4 (no chest round since 30 Nov), none after; the Keeper's own lines are not these");
        int clips = 0;
        foreach (KeyValuePair<string, string> line in QuestAttuneAudioLines.All)
            if (Resources.Load<AudioClip>(QuestAttuneAudioLines.Folder + line.Key) != null) clips++;
        Debug.Log("[AttuneAudio] check: " + clips + " of " + QuestAttuneAudioLines.All.Length + " Keeper clips in Resources/" + QuestAttuneAudioLines.Folder +
                  (clips < QuestAttuneAudioLines.All.Length ? " (a line without its clip is not said)" : ""));

        // ---- I: the component itself (edit mode: its Awake and Start run by hand, fed on the check's clock)
        Component();

        // ---- H: the synthesised sounds: lengths, no clipping, the loops' seams
        var made = new List<KeyValuePair<string, AudioClip>>(Sounds());
        foreach (KeyValuePair<string, AudioClip> s in made)
        {
            float[] d = Data(s.Value);
            float peak = d.Length > 0 ? d.Max(v => Mathf.Abs(v)) : 0f;
            Check(peak > 0.01f && peak < 0.9f, string.Format(CultureInfo.InvariantCulture, "H: {0}: {1:0.00} s, peak {2:0.000} (under 0.9)", s.Key, s.Value.length, peak));
        }
        foreach (bool upper in new[] { false, true })
        {
            float[] d = Data(upper ? QuestSynth.AttuneFillHigh() : QuestSynth.AttuneFillLow());
            float seam = Mathf.Abs(d[0] - d[d.Length - 1]), step = 0f;
            for (int i = 1; i < d.Length; i++) step = Mathf.Max(step, Mathf.Abs(d[i] - d[i - 1]));
            Check(Mathf.Abs(d.Length - 2f * Rate) < 1 && seam <= step * 1.05f,
                  string.Format(CultureInfo.InvariantCulture, "H: the fill loop ({0}) is 2.0 s and seamless (the seam's step {1:0.0000}, the largest step inside {2:0.0000})", upper ? "upper" : "lower", seam, step));
        }
        foreach (KeyValuePair<string, AudioClip> s in made) Object.DestroyImmediate(s.Value);

        Debug.Log("[AttuneAudio] check: " + passed + " passed, " + failed + " failed");
        if (failed > 0) throw new InvalidOperationException("[AttuneAudio] check failed:\n  " + string.Join("\n  ", failures));
    }

    /// <summary>QuestAttuneAudio with its sources and clips, fed the simulated attunement A (and a second, shorter one):
    /// the sounds it plays, the fill loop's levels, the Keeper's lines with a stand-in clip (subtitle events, the end,
    /// Enter, another line taking over) and a line without a clip (not said).</summary>
    private static void Component()
    {
        var root = new GameObject("AttuneAudioCheck");
        AudioClip standIn = null;
        try
        {
            var events = root.AddComponent<QuestEvents>();
            var heard = new List<string>();
            events.NarratorLine += (k, sub, sec) => heard.Add("say:" + k);
            events.NarratorDone += (k, skipped) => heard.Add("done:" + k + (skipped ? ":skipped" : ""));
            var audio = root.AddComponent<QuestAttuneAudio>();
            audio.events = events;
            audio.Listening = false;
            const System.Reflection.BindingFlags Private = System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic;
            typeof(QuestAttuneAudio).GetMethod("Awake", Private).Invoke(audio, null);
            typeof(QuestAttuneAudio).GetMethod("Start", Private).Invoke(audio, null);
            Check(root.GetComponentsInChildren<AudioSource>().Length == 9 && QuestAttuneAudio.ClipOf(QuestAttuneAudioCue.Lit, 13) != null &&
                  QuestAttuneAudio.FillClip(true) != null && root.GetComponentsInChildren<AudioSource>().All(a => a.spatialBlend == 0f && a.bypassReverbZones),
                  "I: nine 2D sources (the voice, two fill layers, six one-shots), dry of reverb zones; the clips synthesised");
            standIn = QuestSynth.AttuneDone();      // 3.0 s, standing in for a01's and a06's clips (not recorded yet)
            audio.SetLineClip(QuestAttuneAudioLines.Start, standIn);
            audio.SetLineClip(QuestAttuneAudioLines.Done, standIn);
            QuestAttune.Reset();
            float last = 0f, fillFull = 0f, fillGap = 0f, fillLostLow = 1f, fillLostHigh = 1f, dwellFill = 0f, a01At = -1f;
            bool speakingInA01 = false, speakingAfter = true;
            void Run(List<Timed> states, float offset, Func<float, QuestAttuneState, bool> key)
            {
                QuestAttunePhase before = QuestAttunePhase.Off;
                float holdEnd = -1f;
                foreach (Timed x in states)
                {
                    float t = x.T + offset;
                    QuestAttune.Publish(x.S);
                    QuestAttune.MenuVisible = x.S.Phase == QuestAttunePhase.Off;
                    QuestAttune.MenuDwell = x.Dwell;
                    audio.Feed(x.S, t);
                    audio.Frame(t, Mathf.Max(0.001f, t - last), key != null && key(t, x.S));
                    last = t;
                    if (before == QuestAttunePhase.Hold && x.S.Phase != QuestAttunePhase.Hold) holdEnd = t;
                    before = x.S.Phase;
                    Vector2 f = audio.FillLevel;
                    if (x.S.Phase == QuestAttunePhase.Hold && x.S.TapeSeen && x.S.Progress >= 0.99f) fillFull = Mathf.Max(fillFull, f.x);
                    if (x.S.Phase == QuestAttunePhase.Move && holdEnd >= 0f && t - holdEnd >= 0.45f) fillGap = Mathf.Max(fillGap, f.x + f.y);
                    if (x.S.Phase == QuestAttunePhase.Hold && !x.S.TapeSeen && x.S.Round == 1 && x.S.DotsDone == 3 && x.S.Progress > 0.5f && x.S.Progress < 0.8f)
                    {
                        fillLostLow = Mathf.Min(fillLostLow, f.x);
                        fillLostHigh = Mathf.Min(fillLostHigh, f.y);
                    }
                    if (x.S.Phase == QuestAttunePhase.Off && x.Dwell > 0.9f) dwellFill = Mathf.Max(dwellFill, f.x);
                    if (audio.Speaking == QuestAttuneAudioLines.Start && a01At < 0f) a01At = t;
                    if (a01At >= 0f && t > a01At + 1f && t < a01At + 2f) speakingInA01 |= events.NarratorSpeaking;
                    if (a01At >= 0f && t > a01At + 3.4f && t < a01At + 5f && audio.Speaking.Length == 0) speakingAfter &= events.NarratorSpeaking;
                }
            }
            Run(Simulate(new Options()), 0f, null);
            int litPlayed = audio.Played.Count(p => p.StartsWith("Lit", StringComparison.Ordinal));
            Check(audio.Played.Contains("Open") && audio.Played.Contains("Done") && litPlayed == 40 && audio.Played.Count(p => p == "RoundDone") == 3,
                  "I: it plays Open, 40 lit notes, 3 RoundDone and Done (" + audio.Played.Count + " sounds)");
            Check(fillFull > 0.24f && fillFull < 0.28f, string.Format(CultureInfo.InvariantCulture, "I: the fill swells to {0:0.000} at a full hold (0.27, smoothed 80 ms)", fillFull));
            Check(fillGap < 0.01f, string.Format(CultureInfo.InvariantCulture, "I: the fill is gone 0.45 s after a hold ({0:0.0000})", fillGap));
            Check(fillLostHigh < 0.005f && fillLostLow < 0.10f, string.Format(CultureInfo.InvariantCulture, "I: 0.7 s without the tape the octave goes and the tone drops (lower {0:0.000}, upper {1:0.000})", fillLostLow, fillLostHigh));
            Check(dwellFill > 0.08f && dwellFill < 0.16f, string.Format(CultureInfo.InvariantCulture, "I: the title option's dwell sounds the fill at half ({0:0.000})", dwellFill));
            string said = string.Join(",", heard);
            Check(said == "say:a01-attune-start,done:a01-attune-start,say:a06-attune-done,done:a06-attune-done",
                  "I: with clips for a01 and a06 only: those two are said and end by themselves; the others are not said (" + said + ")");
            Check(speakingInA01 && speakingAfter == false, "I: NarratorSpeaking (the subtitles, the music's duck) while a01 plays, not after it");

            // a second attunement: Enter during a01 ends it; a line of QuestNarrator's takes over from a06
            heard.Clear();
            audio.Played.Clear();
            float offset = last + 5f;
            List<Timed> second = Simulate(new Options { Rounds = 1, PauseRound = 0, RepeatRound = 0 });
            float a01Start = PhaseStart(second, QuestAttunePhase.Intro, 0) + offset + 0.5f;
            float a06Start = PhaseStart(second, QuestAttunePhase.Done, 0) + offset + QuestAttuneAudioPlan.DoneLineDelay;
            bool greeted = false;
            Run(second, offset, (t, st) =>
            {
                if (!greeted && t > a06Start + 0.5f)
                {
                    greeted = true;
                    events.RaiseNarratorLine(QuestKeeperLines.Greeting, "a stand-in", 2f);     // QuestNarrator begins a line
                }
                return t > a01Start + 1f && t < a01Start + 1.05f;
            });
            said = string.Join(",", heard);
            Check(said.StartsWith("say:a01-attune-start,done:a01-attune-start:skipped,say:a06-attune-done,say:k01-title-greeting", StringComparison.Ordinal) &&
                  !said.Contains("done:a06") && audio.Speaking.Length == 0,
                  "I: Enter ends his line (skipped); another line takes over from a06 without a Done of its own (" + said + ")");
        }
        finally
        {
            QuestAttune.Reset();
            Object.DestroyImmediate(root);
            if (standIn != null) Object.DestroyImmediate(standIn);
        }
    }

    private static QuestAttuneAudioCue QuestAttuneAudioPlanQ(float q)
    {
        var plan = new QuestAttuneAudioPlan();
        var due = new List<QuestAttuneAudioSound>();
        plan.Observe(new QuestAttuneState { Phase = QuestAttunePhase.Connecting }, 0f, true);
        plan.Observe(new QuestAttuneState { Phase = QuestAttunePhase.Results, Round = 1, QualityCm = q }, 1f, true);
        plan.Due(5f, due);
        return due.Last().Cue;
    }

    private static bool Near(float a, float b) => Mathf.Abs(a - b) < 1e-4f;

    private static void Check(bool ok, string what)
    {
        if (ok) passed++;
        else
        {
            failed++;
            failures.Add(what);
        }
        Debug.Log("[AttuneAudio] check " + (ok ? "ok   " : "FAIL ") + what);
    }

    // ------------------------------------------------------------------ the sounds

    private static IEnumerable<KeyValuePair<string, AudioClip>> Sounds()
    {
        yield return new KeyValuePair<string, AudioClip>("AttuneOpen", QuestSynth.AttuneOpen());
        yield return new KeyValuePair<string, AudioClip>("RingLock", QuestSynth.AttuneRingLock());
        yield return new KeyValuePair<string, AudioClip>("FillLow", QuestSynth.AttuneFillLow());
        yield return new KeyValuePair<string, AudioClip>("FillHigh", QuestSynth.AttuneFillHigh());
        yield return new KeyValuePair<string, AudioClip>("RoundDone", QuestSynth.AttuneRoundDone());
        yield return new KeyValuePair<string, AudioClip>("ResultGood", QuestSynth.AttuneResultGood());
        yield return new KeyValuePair<string, AudioClip>("ResultFair", QuestSynth.AttuneResultFair());
        yield return new KeyValuePair<string, AudioClip>("AttuneNo", QuestSynth.AttuneNo());
        yield return new KeyValuePair<string, AudioClip>("AttuneDone", QuestSynth.AttuneDone());
        var seen = new HashSet<string>();
        for (int n = 1; n <= QuestAttuneAudioPlan.ChordNote; n++)
        {
            string name = QuestAttuneAudioPlan.NoteName(n).Replace("+", "");
            if (!seen.Add(name)) continue;
            yield return new KeyValuePair<string, AudioClip>("CrystalLit-" + name, QuestSynth.AttuneLit(n));
            yield return new KeyValuePair<string, AudioClip>("CrystalLitHollow-" + name, QuestSynth.AttuneHollow(n));
            yield return new KeyValuePair<string, AudioClip>("CrystalAppear-" + name, QuestSynth.AttuneAppear(n));
        }
    }

    private static float[] Data(AudioClip clip)
    {
        var d = new float[clip.samples * clip.channels];
        clip.GetData(d, 0);
        return d;
    }

    // ------------------------------------------------------------------ Render

    public static void Render()
    {
        string dir = Environment.GetEnvironmentVariable("QUEST_ATTUNE_DIR");
        if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Directory.GetCurrentDirectory(), "Library", "QuestAttune");
        Directory.CreateDirectory(dir);
        foreach (KeyValuePair<string, AudioClip> s in Sounds())
        {
            float[] d = Data(s.Value);
            WriteWav(Path.Combine(dir, s.Key + ".wav"), d);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[AttuneAudio] sound {0}: {1:0.00} s, peak {2:0.000}, rms {3:0.0} dBFS",
                                    s.Key, s.Value.length, d.Max(v => Mathf.Abs(v)), Db(Rms(d, 0, d.Length))));
            Object.DestroyImmediate(s.Value);
        }

        // the simulated attunement (A of Run), mixed as the game plays it
        List<Timed> states = Simulate(new Options());
        Played played = Play(states);
        float length = states.Last().T + 4f;
        var mix = new float[(int)(length * Rate)];
        var clips = new Dictionary<string, float[]>();
        float[] Get(QuestAttuneAudioCue cue, int note)
        {
            string key = cue + ":" + note;
            if (clips.TryGetValue(key, out float[] d)) return d;
            AudioClip c = cue == QuestAttuneAudioCue.Open ? QuestSynth.AttuneOpen() : cue == QuestAttuneAudioCue.RingLock ? QuestSynth.AttuneRingLock()
                : cue == QuestAttuneAudioCue.Appear ? QuestSynth.AttuneAppear(note) : cue == QuestAttuneAudioCue.Lit ? QuestSynth.AttuneLit(note)
                : cue == QuestAttuneAudioCue.LitHollow ? QuestSynth.AttuneHollow(note) : cue == QuestAttuneAudioCue.RoundDone ? QuestSynth.AttuneRoundDone()
                : cue == QuestAttuneAudioCue.ResultGood ? QuestSynth.AttuneResultGood() : cue == QuestAttuneAudioCue.ResultFair ? QuestSynth.AttuneResultFair()
                : cue == QuestAttuneAudioCue.No ? QuestSynth.AttuneNo() : cue == QuestAttuneAudioCue.Done ? QuestSynth.AttuneDone() : null;
            d = c != null ? Data(c) : null;
            if (c != null) Object.DestroyImmediate(c);
            clips[key] = d;
            return d;
        }
        var cueLines = new List<string>();
        foreach (QuestAttuneAudioSound s in played.Cues)
        {
            cueLines.Add(s + "  (" + PhaseAt(states, s.At) + ")");
            float[] d = Get(s.Cue, s.Note);
            if (d == null) continue;
            int at = (int)(s.At * Rate);
            for (int i = 0; i < d.Length && at + i < mix.Length; i++) mix[at + i] += d[i];
        }
        // the fill loop, as QuestAttuneAudio.UpdateFill holds it (100 updates a second here)
        float[] low = Data(QuestSynth.AttuneFillLow()), high = Data(QuestSynth.AttuneFillHigh());
        float lowLevel = 0f, highLevel = 0f;
        var tapeSteady = new QuestAttuneSteady();
        int pos = 0, block = Rate / 100, si = 0;
        bool playing = false;
        for (int b = 0; b * block < mix.Length; b++)
        {
            float t = b * block / (float)Rate;
            while (si + 1 < states.Count && states[si + 1].T <= t) si++;
            QuestAttuneState s = states[si].S;
            float lo = 0f, hi = 0f;
            if (s.Phase == QuestAttunePhase.Move || s.Phase == QuestAttunePhase.Hold)
                tapeSteady.Step(s.TapeSeen || !s.PlayerSeen, 0.01f, QuestAttuneFx.TapeLostSeconds, QuestAttuneFx.TapeBackSeconds);
            else tapeSteady.Set(true);
            if (s.Phase == QuestAttunePhase.Hold) QuestAttuneAudioPlan.FillLevels(s.Progress, tapeSteady.On, out lo, out hi);
            else if (s.Phase == QuestAttunePhase.Off && states[si].Dwell > 0f)
            {
                QuestAttuneAudioPlan.FillLevels(states[si].Dwell, true, out lo, out hi);
                lo *= 0.5f;
                hi *= 0.5f;
            }
            float k = 1f - Mathf.Exp(-0.01f / 0.08f);
            lowLevel += (lo - lowLevel) * k;
            highLevel += (hi - highLevel) * k;
            if (lo > 0f && lowLevel > 0.001f && !playing) { playing = true; pos = 0; }
            else if (lo <= 0f && lowLevel < 0.002f) playing = false;
            if (!playing) continue;
            for (int i = 0; i < block && b * block + i < mix.Length; i++, pos++)
                mix[b * block + i] += low[pos % low.Length] * lowLevel + high[pos % high.Length] * highLevel;
        }
        WriteWav(Path.Combine(dir, "sim-attune.wav"), mix);
        File.WriteAllLines(Path.Combine(dir, "sim-cues.txt"), cueLines);
        // the phases' times, to read the mix against
        var phases = new List<string>();
        QuestAttunePhase last = (QuestAttunePhase)(-1);
        foreach (Timed x in states)
            if (x.S.Phase != last)
            {
                phases.Add(x.T.ToString("0.00", CultureInfo.InvariantCulture) + " " + x.S.Phase + " round " + x.S.Round + " dots " + x.S.DotsDone + "/" + x.S.DotsTotal);
                last = x.S.Phase;
            }
        File.WriteAllLines(Path.Combine(dir, "sim-phases.txt"), phases);
        Debug.Log(string.Format(CultureInfo.InvariantCulture, "[AttuneAudio] sim-attune.wav: {0:0.0} s, {1} cues, peak {2:0.000}, lines {3}", length,
                                played.Cues.Count, mix.Max(v => Mathf.Abs(v)), string.Join(", ", played.Said)));
        Debug.Log("[AttuneAudio] rendered to " + dir);
    }

    private static float Rms(float[] d, int from, int to)
    {
        double sum = 0;
        for (int i = from; i < to; i++) sum += d[i] * d[i];
        return (float)Math.Sqrt(sum / Mathf.Max(1, to - from));
    }

    private static float Db(float x) => 20f * Mathf.Log10(Mathf.Max(x, 1e-6f));

    private static void WriteWav(string path, float[] data)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            int bytes = data.Length * 2;
            w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + bytes); w.Write(new[] { 'W', 'A', 'V', 'E' });
            w.Write(new[] { 'f', 'm', 't', ' ' }); w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(Rate);
            w.Write(Rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(bytes);
            foreach (float v in data) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32768, 32767));
        }
    }
}
