using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.SceneManagement;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The Keeper's eight attunement lines (design 6.1). The clips are Assets/Quest/Audio/Attune/Resources/QuestAttune/
    /// &lt;key&gt;.wav (his voice, ElevenLabs "Spuds Oxley - Grandpa", finished with Tools/sound/voice/clean.sh: no echo);
    /// the same rows are in Assets/Quest/Audio/Attune/AttuneLines.txt (QuestAttuneAudioCheck compares them). A line whose
    /// clip is missing is not said at all: the screen carries every instruction by itself.
    /// </summary>
    public static class QuestAttuneAudioLines
    {
        /// <summary>The clips' folder under a Resources folder.</summary>
        public const string Folder = "QuestAttune/";
        public const string Start = "a01-attune-start";
        public const string Done = "a06-attune-done";
        public const string Paused = "a07-attune-paused";
        public const string Unsaved = "a08-attune-unsaved";

        /// <summary>The round lines, round 1 to 4 (round 1's is the start line; a03, the old "wand near the chest" round, is not said since 30 Nov).</summary>
        public static readonly string[] Rounds = { Start, "a02-attune-round-2", "a04-attune-round-4", "a05-attune-round-5" };

        /// <summary>Every line: (key, subtitle), in the file's order.</summary>
        public static readonly KeyValuePair<string, string>[] All =
        {
            new KeyValuePair<string, string>(Start, "Your wand must learn the crystals, wizard. Point at the heart of each, and hold until it wakes."),
            new KeyValuePair<string, string>("a02-attune-round-2", "Now stretch out your arm, and point as if with a finger."),
            new KeyValuePair<string, string>("a03-attune-round-3", "Now keep the wand close to your chest, and aim with your wrist alone."),
            new KeyValuePair<string, string>("a04-attune-round-4", "Now one long step to the left. Hold your wand as you would to cast."),
            new KeyValuePair<string, string>("a05-attune-round-5", "Now the other side. One long step to the right of the middle."),
            new KeyValuePair<string, string>(Done, "It is done. Your wand knows the crystals now."),
            new KeyValuePair<string, string>(Paused, "I cannot see you, wizard. Step back into my sight."),
            new KeyValuePair<string, string>(Unsaved, "The crystals did not hold. We shall try again."),
        };

        /// <summary>A line's subtitle ("" for a key that is not one of the eight).</summary>
        public static string Subtitle(string key)
        {
            foreach (KeyValuePair<string, string> line in All)
                if (line.Key == key) return line.Value;
            return "";
        }

        /// <summary>The line said as a round's Intro appears (1..4), "" for other rounds.</summary>
        public static string RoundLine(int round) => round >= 1 && round <= Rounds.Length ? Rounds[round - 1] : "";
    }

    /// <summary>The attunement's sounds (design 6.2); Line is one of the Keeper's, Hush ends the line of an earlier attunement.</summary>
    public enum QuestAttuneAudioCue { Hush, Open, Appear, RingLock, Lit, LitHollow, RoundDone, ResultGood, ResultFair, No, Done, Line }

    /// <summary>One sound the plan asks for: what, which note (Appear / Lit / LitHollow: 1..13, 13 = the round's chord), when.</summary>
    public struct QuestAttuneAudioSound
    {
        public QuestAttuneAudioCue Cue;
        public int Note;
        public string Line;
        public float At;

        public override string ToString() =>
            string.Format(CultureInfo.InvariantCulture, "{0:0.00} {1}{2}", At, Cue,
                          Cue == QuestAttuneAudioCue.Line ? " " + Line : Note > 0 ? " " + QuestAttuneAudioPlan.NoteName(Note) : "");
    }

    /// <summary>
    /// Which change of QuestAttune's state starts which sound (design 6.3), as a plain class (no Unity objects; the
    /// editor check QuestAttuneAudioCheck feeds it whole simulated attunements). Observe every state (QuestAttune.Changed)
    /// and once a frame (the same state again changes nothing), Tick once a frame, then take what is Due.
    ///   Off -&gt; anything: Hush (an older line ends), Open.          NoBridge: No.
    ///   Intro: the round's line (round 1: 0.4 s after the veil is up; the others 0.3 s in), once per round.
    ///   Countdown: Appear (the round's first crystal fades in).  Move: Appear only when no crystal was lit in the same
    ///   change (a lit note and a breath at the same moment would only blur each other: in practice after Paused).
    ///   Hold: RingLock (the fill loop is the player's, from the state).  DotsDone went up (or Hold -&gt; Fitting): Lit with
    ///   the melody's note, LitHollow if the tape was seen in under 30 % of the hold after its first 0.3 s (FX's rule) or
    ///   the bridge queued the crystal again.  Paused for 1.5 s: the Keeper's a07, at most once a round.
    ///   Fitting: RoundDone 0.3 s in.  Results: the verdict (Good q &lt;= 8 cm, Fair above, No without a fit or when a round
    ///   was set aside), not before 1.3 s after Fitting began.  Done: saved: Done and a06 1.2 s in; else No and a08.
    /// One soft note per crystal (3.2 s apart), a tick and a swelling tone under it: the thirteen never become noise.
    /// </summary>
    public sealed class QuestAttuneAudioPlan
    {
        public const float VeilSeconds = 0.6f, StartLineAfterVeil = 0.4f, RoundLineDelay = 0.3f;
        public const float RoundDoneDelay = 0.3f, VerdictNotBefore = 1.3f, DoneLineDelay = 1.2f, UnsavedLineDelay = 0.6f;
        public const float PausedLineAfter = 1.5f, HollowSkip = 0.3f, HollowShare = 0.3f;
        public const int ChordNote = 13;

        /// <summary>The round's melody (Hz), crystal 1 to 12; the 13th is the chord D6 + A6 + D7. Only D, E and A: the
        /// title theme keeps looping under the attunement and those three sit on every chord of its loop.</summary>
        public static readonly float[] MelodyHz = { 587.33f, 659.26f, 880f, 659.26f, 880f, 1174.66f, 880f, 1174.66f, 1318.51f, 1174.66f, 1318.51f, 1760f };
        public const float ChordRootHz = 1174.66f;

        /// <summary>The note of the crystal lit as number 'lit' of 'total' in its round: the last one is the chord (it
        /// comes home on D); crystals past the twelfth that are not the last (one shown again) keep the twelfth's note.</summary>
        public static int NoteFor(int lit, int total) => lit >= Mathf.Max(1, total) ? ChordNote : Mathf.Clamp(lit, 1, MelodyHz.Length);

        /// <summary>A note's pitch (the chord's root for the chord).</summary>
        public static float Hz(int note) => note >= ChordNote ? ChordRootHz : MelodyHz[Mathf.Clamp(note, 1, MelodyHz.Length) - 1];

        public static string NoteName(int note)
        {
            if (note >= ChordNote) return "D6+A6+D7";
            float hz = Hz(note);
            return hz < 600f ? "D5" : hz < 700f ? "E5" : hz < 1000f ? "A5" : hz < 1200f ? "D6" : hz < 1500f ? "E6" : "A6";
        }

        /// <summary>The fill loop's two layers (AudioSource volumes) for a hold's progress: the glass tone swells evenly
        /// with Progress, so it is heard from the middle of the hold (with 0.05 + 0.22 x Progress^2 it rose over the title
        /// music only in the last 0.6 s), and an octave joins it late; at a full hold it stays about 3 dB under the lit
        /// note it leads to. Without the tape the octave goes and the tone drops to 0.35 (hollow).</summary>
        public static void FillLevels(float progress, bool tape, out float low, out float high)
        {
            float p = Mathf.Clamp01(progress), p2 = p * p;
            low = 0.08f + 0.19f * p;
            high = 0.10f * p2;
            if (tape) return;
            low *= 0.35f;
            high = 0f;
        }

        /// <summary>
        /// May the Keeper begin this line now? Never during Move or Hold (his subtitle covers the bottom 30 % of the
        /// screen, where crystals stand): the round lines in Intro or Countdown, a07 while Paused, a06 and a08 in Done
        /// or after it.
        /// </summary>
        public static bool MaySpeak(string key, QuestAttunePhase phase)
        {
            if (key == QuestAttuneAudioLines.Paused) return phase == QuestAttunePhase.Paused;
            if (key == QuestAttuneAudioLines.Done || key == QuestAttuneAudioLines.Unsaved) return phase == QuestAttunePhase.Done || phase == QuestAttunePhase.Off;
            return phase == QuestAttunePhase.Intro || phase == QuestAttunePhase.Countdown;
        }

        private readonly List<QuestAttuneAudioSound> queue = new List<QuestAttuneAudioSound>();
        private QuestAttunePhase phase = QuestAttunePhase.Off;
        private int dotsDone, dotsTotal = 13, round, resultsRound, linedRound, pausedLineRound, lastDropped;
        private float holdAt, pausedAt, fittingAt, leftOffAt = -99f;
        private bool litThisHold, fittedThisRound;
        private int holdStates, holdTape;

        /// <summary>The phase of the last state observed.</summary>
        public QuestAttunePhase Phase => phase;

        /// <summary>The round the plan counts (the Intro's, at least 1).</summary>
        public int Round => round;

        /// <summary>
        /// One state. 'counted': it is one of the bridge's states (QuestAttune.Changed), so it counts for the hold's tape
        /// share; the once-a-frame look at QuestAttune.Current passes false.
        /// </summary>
        public void Observe(QuestAttuneState s, float now, bool counted)
        {
            if (s == null) return;
            QuestAttunePhase before = phase;
            bool attuning = before != QuestAttunePhase.Off && s.Phase != QuestAttunePhase.Off;

            if (counted && before == QuestAttunePhase.Hold && s.Phase == QuestAttunePhase.Hold && now - holdAt >= HollowSkip)
            {
                holdStates++;
                if (s.TapeSeen) holdTape++;
            }

            // ---- a crystal lit: DotsDone went up, or a hold ended in Fitting without it
            bool lit = false;
            if (attuning && InRound(s.Phase) && s.DotsDone > dotsDone)
            {
                lit = true;
                Lit(NoteFor(s.DotsDone, s.DotsTotal), Hollow(s), now);
            }
            else if (before == QuestAttunePhase.Hold && s.Phase == QuestAttunePhase.Fitting && !litThisHold)
            {
                lit = true;
                Lit(ChordNote, Hollow(s), now);
            }
            if (lit) litThisHold = true;

            if (s.Phase != before)
            {
                phase = s.Phase;
                if (before == QuestAttunePhase.Off)
                {
                    // the option fired (or C): a new attunement. Hush and Open go first.
                    leftOffAt = now;
                    linedRound = pausedLineRound = lastDropped = resultsRound = 0;
                    round = Mathf.Max(0, s.Round);
                    Push(QuestAttuneAudioCue.Hush, now);
                    Push(QuestAttuneAudioCue.Open, now);
                }
                switch (s.Phase)
                {
                    case QuestAttunePhase.Off:
                        queue.Clear();
                        break;
                    case QuestAttunePhase.NoBridge:
                        Push(QuestAttuneAudioCue.No, now);
                        break;
                    case QuestAttunePhase.Intro:
                    {
                        int r = Mathf.Max(1, s.Round);
                        if ((before == QuestAttunePhase.Results || before == QuestAttunePhase.Fitting) && r <= resultsRound) r = resultsRound + 1;
                        round = r;
                        fittedThisRound = false;
                        string key = QuestAttuneAudioLines.RoundLine(r);
                        if (key.Length > 0 && linedRound != r)
                        {
                            float at = r == 1 ? Mathf.Max(now, leftOffAt + VeilSeconds) + StartLineAfterVeil : now + RoundLineDelay;
                            queue.Add(new QuestAttuneAudioSound { Cue = QuestAttuneAudioCue.Line, Line = key, At = at });
                            linedRound = r;
                        }
                        break;
                    }
                    case QuestAttunePhase.Countdown:
                        Push(QuestAttuneAudioCue.Appear, now, NoteFor(s.DotsDone + 1, s.DotsTotal));
                        break;
                    case QuestAttunePhase.Move:
                        if (!lit && before != QuestAttunePhase.Countdown) Push(QuestAttuneAudioCue.Appear, now, NoteFor(s.DotsDone + 1, s.DotsTotal));
                        break;
                    case QuestAttunePhase.Hold:
                        Push(QuestAttuneAudioCue.RingLock, now);
                        holdAt = now;
                        holdStates = holdTape = 0;
                        litThisHold = false;
                        break;
                    case QuestAttunePhase.Paused:
                        pausedAt = now;
                        break;
                    case QuestAttunePhase.Fitting:
                        fittingAt = now;
                        fittedThisRound = true;
                        Push(QuestAttuneAudioCue.RoundDone, now + RoundDoneDelay);
                        break;
                    case QuestAttunePhase.Results:
                    {
                        resultsRound = Mathf.Max(round, s.Round);
                        bool dropped = s.DroppedRound > 0 && s.DroppedRound != lastDropped;
                        lastDropped = s.DroppedRound;
                        QuestAttuneAudioCue verdict = s.QualityCm < 0f || dropped ? QuestAttuneAudioCue.No
                            : Mathf.Max(1, Mathf.RoundToInt(s.QualityCm)) <= 8 ? QuestAttuneAudioCue.ResultGood : QuestAttuneAudioCue.ResultFair;
                        Push(verdict, fittedThisRound ? Mathf.Max(now, fittingAt + VerdictNotBefore) : now);
                        break;
                    }
                    case QuestAttunePhase.Done:
                        queue.Clear();
                        if (s.Saved)
                        {
                            Push(QuestAttuneAudioCue.Done, now);
                            queue.Add(new QuestAttuneAudioSound { Cue = QuestAttuneAudioCue.Line, Line = QuestAttuneAudioLines.Done, At = now + DoneLineDelay });
                        }
                        else
                        {
                            Push(QuestAttuneAudioCue.No, now);
                            queue.Add(new QuestAttuneAudioSound { Cue = QuestAttuneAudioCue.Line, Line = QuestAttuneAudioLines.Unsaved, At = now + UnsavedLineDelay });
                        }
                        break;
                }
            }
            // the bridge's own counts (a new round's reset to 0 is a step down: never a lit crystal)
            dotsDone = s.DotsDone;
            dotsTotal = s.DotsTotal;
        }

        /// <summary>Once a frame: the Keeper's a07 when Paused has lasted 1.5 s (once a round).</summary>
        public void Tick(float now)
        {
            if (phase == QuestAttunePhase.Paused && pausedLineRound != round && now - pausedAt >= PausedLineAfter)
            {
                pausedLineRound = round;
                queue.Add(new QuestAttuneAudioSound { Cue = QuestAttuneAudioCue.Line, Line = QuestAttuneAudioLines.Paused, At = now });
            }
        }

        /// <summary>Moves every sound that is due by 'now' into 'into' (in the order asked).</summary>
        public void Due(float now, List<QuestAttuneAudioSound> into)
        {
            for (int i = 0; i < queue.Count;)
            {
                if (queue[i].At <= now)
                {
                    into.Add(queue[i]);
                    queue.RemoveAt(i);
                }
                else i++;
            }
        }

        /// <summary>Sounds asked for but not yet due.</summary>
        public int Pending => queue.Count;

        private static bool InRound(QuestAttunePhase p) =>
            p == QuestAttunePhase.Move || p == QuestAttunePhase.Hold || p == QuestAttunePhase.Paused || p == QuestAttunePhase.Fitting ||
            p == QuestAttunePhase.Results || p == QuestAttunePhase.Countdown;

        private bool Hollow(QuestAttuneState s) =>
            (holdStates >= 3 && holdTape < HollowShare * holdStates) || s.DotsTotal > dotsTotal;

        private void Lit(int note, bool hollow, float now) =>
            Push(hollow ? QuestAttuneAudioCue.LitHollow : QuestAttuneAudioCue.Lit, now, note);

        private void Push(QuestAttuneAudioCue cue, float at, int note = 0) =>
            queue.Add(new QuestAttuneAudioSound { Cue = cue, Note = note, At = at });
    }

    /// <summary>
    /// The attunement's sound (design section 6), all 2D: the crystal sounds (synthesised once, below: soft harmonic
    /// chimes on D, E and A over the title theme, a glass tone that swells while a crystal fills) and the Keeper's lines
    /// (his clips, on a dry 2D source of its own, with QuestEvents.RaiseNarratorLine / RaiseNarratorDone around each so
    /// his subtitles show and the title music ducks exactly as for his other lines). It reads QuestAttune only:
    /// QuestAttune.Changed (every state) and QuestAttune.Current once a frame; QuestAttuneAudioPlan decides.
    /// A line is never cut by the next (if anyone still speaks, the next is dropped); Enter and C end the line he is
    /// speaking while attuning; a line of another kind (QuestNarrator's) takes over at once. The title's greeting k01 is
    /// skipped when an attunement starts. While the pointer rests on the title's option the fill loop sounds at half
    /// its level (QuestAttune.MenuDwell).
    /// It installs itself in a quest scene (an "AttuneAudio" object, when the scene has none). -arena-mute: no sound (the
    /// Keeper's lines still raise their events with the clip's length, as QuestNarrator does); -quest-no-narrator: no
    /// lines. Logs "[AttuneAudio] ..." for the lines and the round's moments. Unscaled time.
    /// </summary>
    [DefaultExecutionOrder(70)]
    public class QuestAttuneAudio : MonoBehaviour
    {
        [Header("Scene references (found at run time when empty)")]
        public QuestEvents events;
        public QuestNarrator narrator;

        [Header("Levels")]
        [Tooltip("The crystal sounds (their levels are mixed in; 1 = about 6 dB under the Keeper).")]
        [Range(0f, 1f)] public float volume = 1f;
        [Tooltip("The Keeper's lines (his other lines play at QuestNarrator.volume, 1).")]
        [Range(0f, 1f)] public float voiceVolume = 1f;
        [Tooltip("A line counts as over this long after its clip ends (as QuestNarrator.tailSeconds).")]
        public float lineTail = 0.15f;
        [Tooltip("How fast the fill loop follows the hold (seconds).")]
        public float fillSmoothing = 0.08f;
        [Tooltip("The tape must be missing this long before the fill sounds hollow, and seen again this long before it is whole (FX's look waits as long: QuestAttuneFx.TapeLostSeconds).")]
        public float tapeLostSeconds = QuestAttuneFx.TapeLostSeconds;
        public float tapeBackSeconds = QuestAttuneFx.TapeBackSeconds;

        private static AudioClip open, ringLock, fillLow, fillHigh, roundDone, resultGood, resultFair, no, done;
        private static readonly AudioClip[] lit = new AudioClip[QuestAttuneAudioPlan.ChordNote + 1];
        private static readonly AudioClip[] hollow = new AudioClip[QuestAttuneAudioPlan.ChordNote + 1];
        private static readonly AudioClip[] appear = new AudioClip[QuestAttuneAudioPlan.ChordNote + 1];

        private readonly QuestAttuneAudioPlan plan = new QuestAttuneAudioPlan();
        private readonly List<QuestAttuneAudioSound> due = new List<QuestAttuneAudioSound>();
        private readonly Dictionary<string, AudioClip> lineClips = new Dictionary<string, AudioClip>();
        private AudioSource voice, fillLowSource, fillHighSource;
        private AudioSource[] shots;
        private int nextShot;
        private bool mute, noLines;
        private float fillLowLevel, fillHighLevel, nextSubscribe;
        private readonly QuestAttuneSteady tapeSteady = new QuestAttuneSteady();     // the bridge's raw flag drops for single frames
        private string lineKey = "";
        private float lineEndsAt;

        /// <summary>The Keeper's attunement line playing now ("" when none).</summary>
        public string Speaking => lineKey;

        // ---------------------------------------------------------------- the object in the quest scene

        private static bool installed;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            installed = false;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        private static void Install()
        {
            if (!installed)
            {
                installed = true;
                SceneManager.sceneLoaded += (scene, mode) => Ensure();
            }
            Ensure();
        }

        /// <summary>One per quest scene (the scene has QuestEvents): made here unless a builder placed it.</summary>
        private static void Ensure()
        {
            if (QuestEvents.Instance == null || FindAnyObjectByType<QuestAttuneAudio>() != null) return;
            new GameObject("AttuneAudio").AddComponent<QuestAttuneAudio>();
        }

        private void Awake()
        {
            mute = ArenaCommandLine.Mute;
            noLines = QuestCommandLine.NoNarrator;
            if (mute) return;
            if (open == null) Synthesise();      // kept for the whole run (a restart reloads the scene); again if Unity unloaded them
            voice = MakeSource("AttuneKeeperVoice", 0);
            QuestNarrator.Dry(voice);            // his voice is dry, wherever the camera is
            fillLowSource = MakeSource("AttuneFillLow", 8);
            fillHighSource = MakeSource("AttuneFillHigh", 8);
            fillLowSource.clip = fillLow;
            fillHighSource.clip = fillHigh;
            fillLowSource.loop = fillHighSource.loop = true;
            shots = new AudioSource[6];
            for (int i = 0; i < shots.Length; i++) shots[i] = MakeSource("AttuneShot" + i, 6);
        }

        private AudioSource MakeSource(string name, int priority)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var source = go.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.spatialBlend = 0f;           // 2D: the attunement is on the screen, not in the world
            source.priority = priority;         // never stolen by the effects' voices
            source.dopplerLevel = 0f;
            source.bypassReverbZones = true;    // the light room is in the sounds already
            source.volume = 0f;
            return source;
        }

        private void Start()
        {
            if (events == null) events = QuestEvents.Instance;
            if (narrator == null) narrator = FindAnyObjectByType<QuestNarrator>();
            if (events != null)
            {
                events.Restarting += OnRestarting;
                events.NarratorLine += OnNarratorLine;
            }
            if (Listening) Subscribe();
        }

        /// <summary>False: QuestAttune.Changed is not listened to (the editor check feeds the states on its own clock).</summary>
        public bool Listening { get; set; } = true;

        private void OnDestroy()
        {
            QuestAttune.Changed -= OnChanged;
            if (events == null) return;
            events.Restarting -= OnRestarting;
            events.NarratorLine -= OnNarratorLine;
        }

        // QuestAttune.Reset() (every scene load) drops the listeners: subscribe again now and then (-= first: never twice).
        private void Subscribe()
        {
            QuestAttune.Changed -= OnChanged;
            QuestAttune.Changed += OnChanged;
        }

        private void OnChanged(QuestAttuneState state) => Feed(state, Time.unscaledTime);

        private void Update()
        {
            bool key = false;
#if ENABLE_LEGACY_INPUT_MANAGER
            // the operator's Enter (next) and C (stop) end the line he is speaking (QuestKeys / the attunement act on them)
            key = Input.GetKeyDown(KeyCode.Return) || Input.GetKeyDown(KeyCode.KeypadEnter) || Input.GetKeyDown(KeyCode.N) || Input.GetKeyDown(KeyCode.C);
#endif
            Frame(Time.unscaledTime, Time.unscaledDeltaTime, key);
        }

        /// <summary>One of the bridge's states (QuestAttune.Changed calls it; the editor check calls it on its own clock).</summary>
        public void Feed(QuestAttuneState state, float now)
        {
            plan.Observe(state, now, true);
            Flush(now);
        }

        /// <summary>One frame on a given clock (Update calls it with Time.unscaledTime): 'operatorKey' = Enter or C this frame.</summary>
        public void Frame(float now, float dt, bool operatorKey)
        {
            if (Listening && now >= nextSubscribe)
            {
                Subscribe();
                nextSubscribe = now + 1f;
            }
            plan.Observe(QuestAttune.Current, now, false);
            plan.Tick(now);
            if (operatorKey && lineKey.Length > 0 && QuestAttune.Active) EndLine(true);
            Flush(now);
            UpdateFill(now, dt);
            if (lineKey.Length > 0 && now >= lineEndsAt) EndLine(false);
        }

        /// <summary>The last sounds played, newest last (for the editor check and the presenter: "Lit D5", "Line a01-...").</summary>
        public readonly List<string> Played = new List<string>();

        /// <summary>The fill loop's two levels now (lower, upper), before 'volume'.</summary>
        public Vector2 FillLevel => new Vector2(fillLowLevel, fillHighLevel);

        private void Flush(float now)
        {
            due.Clear();
            plan.Due(now, due);
            foreach (QuestAttuneAudioSound sound in due) Play(sound, now);
            due.Clear();
        }

        private void Play(QuestAttuneAudioSound sound, float now)
        {
            Played.Add(sound.Cue == QuestAttuneAudioCue.Line ? "Line " + sound.Line : sound.Note > 0 ? sound.Cue + " " + QuestAttuneAudioPlan.NoteName(sound.Note) : sound.Cue.ToString());
            if (Played.Count > 200) Played.RemoveAt(0);
            switch (sound.Cue)
            {
                case QuestAttuneAudioCue.Hush:
                    if (lineKey.Length > 0) EndLine(true);
                    if (narrator != null && narrator.Skip(QuestKeeperLines.Greeting)) Debug.Log("[AttuneAudio] the greeting stops: the attunement begins");
                    return;
                case QuestAttuneAudioCue.Line:
                    Say(sound.Line, now);
                    return;
                case QuestAttuneAudioCue.Lit:
                case QuestAttuneAudioCue.LitHollow:
                    Debug.Log("[AttuneAudio] " + (sound.Cue == QuestAttuneAudioCue.Lit ? "lit " : "lit (hollow) ") + QuestAttuneAudioPlan.NoteName(sound.Note) +
                              " round " + plan.Round);
                    break;
                case QuestAttuneAudioCue.Appear:
                case QuestAttuneAudioCue.RingLock:
                    break;
                default:
                    Debug.Log("[AttuneAudio] " + sound.Cue + " round " + plan.Round);
                    break;
            }
            Shot(ClipOf(sound.Cue, sound.Note));
        }

        /// <summary>A crystal sound's clip (null for Hush and Line, or before synthesis).</summary>
        public static AudioClip ClipOf(QuestAttuneAudioCue cue, int note = 0)
        {
            int n = Mathf.Clamp(note, 1, QuestAttuneAudioPlan.ChordNote);
            switch (cue)
            {
                case QuestAttuneAudioCue.Open: return open;
                case QuestAttuneAudioCue.Appear: return appear[n];
                case QuestAttuneAudioCue.RingLock: return ringLock;
                case QuestAttuneAudioCue.Lit: return lit[n];
                case QuestAttuneAudioCue.LitHollow: return hollow[n];
                case QuestAttuneAudioCue.RoundDone: return roundDone;
                case QuestAttuneAudioCue.ResultGood: return resultGood;
                case QuestAttuneAudioCue.ResultFair: return resultFair;
                case QuestAttuneAudioCue.No: return no;
                case QuestAttuneAudioCue.Done: return done;
                default: return null;
            }
        }

        /// <summary>The fill loop's two layers (lower: the glass tone on A; upper: an octave above it).</summary>
        public static AudioClip FillClip(bool upper) => upper ? fillHigh : fillLow;

        private void Shot(AudioClip clip)
        {
            if (mute || clip == null || shots == null) return;
            AudioSource s = shots[nextShot];
            nextShot = (nextShot + 1) % shots.Length;
            s.Stop();
            s.clip = clip;
            s.volume = volume;
            s.pitch = 1f;        // tuned to the title theme: never varied
            s.Play();
        }

        // ---------------------------------------------------------------- the fill loop

        private void UpdateFill(float now, float dt)
        {
            if (mute || fillLowSource == null) return;
            QuestAttuneState s = QuestAttune.Current;
            float low = 0f, high = 0f;
            // The fill sounds hollow only once the tape is lost steadily (as the crystal turns amber): in a round the
            // flag is followed all the time, so a tip lost on the way to a crystal is hollow from the hold's start.
            if (s.Phase == QuestAttunePhase.Move || s.Phase == QuestAttunePhase.Hold)
                tapeSteady.Step(s.TapeSeen || !s.PlayerSeen, dt, tapeLostSeconds, tapeBackSeconds);
            else tapeSteady.Set(true);
            if (s.Phase == QuestAttunePhase.Hold)
                QuestAttuneAudioPlan.FillLevels(s.Progress, tapeSteady.On, out low, out high);
            else
            {
                if (s.Phase == QuestAttunePhase.Off && QuestAttune.MenuVisible && QuestAttune.MenuDwell > 0f)
                {
                    // the title's option fills: the same glass tone, at half its level
                    QuestAttuneAudioPlan.FillLevels(QuestAttune.MenuDwell, true, out low, out high);
                    low *= 0.5f;
                    high *= 0.5f;
                }
            }
            float k = 1f - Mathf.Exp(-dt / Mathf.Max(0.01f, fillSmoothing));
            fillLowLevel += (low - fillLowLevel) * k;
            fillHighLevel += (high - fillHighLevel) * k;
            HoldLoop(fillLowSource, fillLowLevel, low);
            HoldLoop(fillHighSource, fillHighLevel, high);
        }

        private void HoldLoop(AudioSource source, float level, float target)
        {
            source.volume = level * volume;
            if (target > 0f && level > 0.001f && !source.isPlaying) source.Play();
            else if (target <= 0f && level < 0.002f && source.isPlaying) source.Stop();
        }

        // ---------------------------------------------------------------- the Keeper's lines

        /// <summary>The editor check: a stand-in clip for a line (null: back to Resources).</summary>
        public void SetLineClip(string key, AudioClip clip)
        {
            if (clip == null) lineClips.Remove(key);
            else lineClips[key] = clip;
        }

        private AudioClip LineClip(string key)
        {
            if (!lineClips.TryGetValue(key, out AudioClip clip))
            {
                clip = Resources.Load<AudioClip>(QuestAttuneAudioLines.Folder + key);
                if (clip == null) Debug.Log("[AttuneAudio] no clip for " + key + " (Resources/" + QuestAttuneAudioLines.Folder + key + "): the line is not said");
                lineClips[key] = clip;
            }
            return clip;
        }

        private void Say(string key, float now)
        {
            if (noLines) return;
            QuestAttunePhase phase = QuestAttune.Current.Phase;
            if (!QuestAttuneAudioPlan.MaySpeak(key, phase))
            {
                Debug.Log("[AttuneAudio] " + key + " dropped: " + phase + " (he never begins during a crystal)");
                return;
            }
            if (lineKey.Length > 0 || (narrator != null && narrator.Speaking) || (events != null && events.NarratorSpeaking))
            {
                Debug.Log("[AttuneAudio] " + key + " dropped: he is still speaking");
                return;
            }
            AudioClip clip = LineClip(key);
            if (clip == null) return;
            lineKey = key;
            float seconds = clip.length + lineTail;
            lineEndsAt = now + seconds;
            if (voice != null && !mute)
            {
                voice.Stop();
                voice.clip = clip;
                voice.volume = voiceVolume;
                voice.Play();
            }
            Debug.Log("[AttuneAudio] the Keeper: " + key);
            if (events != null) events.RaiseNarratorLine(key, QuestAttuneAudioLines.Subtitle(key), seconds);
        }

        private void EndLine(bool skipped)
        {
            string key = lineKey;
            lineKey = "";
            if (skipped && voice != null) voice.Stop();
            if (events != null) events.RaiseNarratorDone(key, skipped);
        }

        // Another line began (QuestNarrator's): it has the subtitles and NarratorSpeaking now; mine stops without a Done.
        private void OnNarratorLine(string key, string subtitle, float seconds)
        {
            if (lineKey.Length == 0 || key == lineKey) return;
            Debug.Log("[AttuneAudio] " + lineKey + " gives way to " + key);
            lineKey = "";
            if (voice != null) voice.Stop();
        }

        private void OnRestarting()
        {
            lineKey = "";
            if (voice != null) voice.Stop();
            if (shots != null) foreach (AudioSource s in shots) s.Stop();
            if (fillLowSource != null) fillLowSource.Stop();
            if (fillHighSource != null) fillHighSource.Stop();
        }

        // ---------------------------------------------------------------- synthesis

        private static void Synthesise()
        {
            open = QuestSynth.AttuneOpen();
            ringLock = QuestSynth.AttuneRingLock();
            fillLow = QuestSynth.AttuneFillLow();
            fillHigh = QuestSynth.AttuneFillHigh();
            roundDone = QuestSynth.AttuneRoundDone();
            resultGood = QuestSynth.AttuneResultGood();
            resultFair = QuestSynth.AttuneResultFair();
            no = QuestSynth.AttuneNo();
            done = QuestSynth.AttuneDone();
            // the melody has six notes and the chord: one clip each, shared by the crystals that sing it
            var made = new Dictionary<int, int>();
            for (int n = 1; n <= QuestAttuneAudioPlan.ChordNote; n++)
            {
                int key = n == QuestAttuneAudioPlan.ChordNote ? -1 : Mathf.RoundToInt(QuestAttuneAudioPlan.Hz(n));
                if (made.TryGetValue(key, out int first))
                {
                    lit[n] = lit[first];
                    hollow[n] = hollow[first];
                    appear[n] = appear[first];
                    continue;
                }
                made[key] = n;
                lit[n] = QuestSynth.AttuneLit(n);
                hollow[n] = QuestSynth.AttuneHollow(n);
                appear[n] = QuestSynth.AttuneAppear(n);
            }
        }
    }

    /// <summary>
    /// The attunement's sounds (design 6.2), in the family of the title's rune circle release (QuestSynth.Title.cs):
    /// soft harmonic chimes (Chime: a sine with weak 2nd and 3rd harmonics, no inharmonic bell partials), a breath of
    /// band-passed air, open fifths; only D, E and A (the title theme loops under the attunement); a light room on
    /// them (Room), never on the Keeper. Every clip is built at the design's levels and then scaled by one AttuneGain,
    /// so the sounds keep their balance with each other (the set sits about 6 dB under the Keeper's -15 LUFS). Their
    /// noise is their own (seeded per clip): the shared generator's sequence, and so every other sound, stays as it was.
    /// </summary>
    public static partial class QuestSynth
    {
        /// <summary>The whole set's level. Measured (QuestAttuneAudioCheck.Render, ffmpeg ebur128): a lit crystal's loudest
        /// 400 ms at about -18 to -21 LUFS, 6 to 8 dB under the Keeper's (-11 to -13; his lines -15 LUFS integrated) and
        /// above the title music's -22 (at its 0.5).</summary>
        public const float AttuneGain = 1.3f;

        /// <summary>The fill loop's own level, with the volumes of FillLevels (0.27 + 0.10 at a full hold). Raised from
        /// 0.35: in the game's mix the tone was hardly there under the title music. Measured in the simulated mix: the
        /// middle of a hold -32 LUFS momentary (was -38), its last 400 ms -21, the lit note that follows -18.</summary>
        private const float AttuneFillLevel = 0.45f;

        /// <summary>The soft verdicts' trim (AttuneNo, ResultFair): gentle, but heard over the title music (-22 LUFS).</summary>
        private const float AttuneSoftTrim = 1.4f;

        /// <summary>The hollow note's trim: dull and short, but not lost under the music.</summary>
        private const float AttuneHollowTrim = 1.6f;

        /// <summary>AttuneDone's trim: the finale is the biggest sound (at 0.6 it was no louder than one lit crystal),
        /// still under the Keeper, whose a06 follows it.</summary>
        private const float AttuneDoneTrim = 0.75f;

        private const float AtD3 = 146.83f, AtA3 = 220f, AtD4 = 293.66f, AtA4 = 440f, AtD5 = 587.33f, AtE5 = 659.26f, AtA5 = 880f,
                            AtD6 = 1174.66f, AtE6 = 1318.51f, AtA6 = 1760f, AtD7 = 2349.32f, AtE7 = 2637.02f, AtA7 = 3520f;

        /// <summary>The attunement opens (1.4 s, the option fired): air drawn in for 0.35 s, then three chimes climbing
        /// D5 A5 D6 over an open fifth D3 + A3 that swells in 80 ms. A small sibling of the rune circle's release.</summary>
        public static AudioClip AttuneOpen()
        {
            const float seconds = 1.4f, at = 0.35f;
            float[] d = SynthClips.Samples(seconds);
            var rng = new System.Random(7101);
            AttuneInhale(d, at, 500f, 1800f, 0.2f, rng);
            Chime(d, at, AtD5, 0.10f, 4f);
            Chime(d, at + 0.12f, AtA5, 0.09f, 4f);
            Chime(d, at + 0.24f, AtD6, 0.08f, 4f);
            AttuneFifths(d, at, new[] { AtD3, AtA3 }, new[] { 0.25f, 0.17f }, 0.08f, 0.4f);
            float[] wet = Room(d, 1.3f, 0.25f, 0.45f, 0f);
            AttuneFadeOut(wet, 0.35f);
            return AttuneClip("QuestAttuneOpen", wet);
        }

        /// <summary>A crystal appears (0.9 s; P2): almost nothing, a breath falling from 1.8 kHz to 900 Hz (up in 0.18 s,
        /// gone by 0.5 s) and one low chime an octave under the crystal's note, left to ring out.</summary>
        public static AudioClip AttuneAppear(int note)
        {
            const float seconds = 0.9f;
            float[] d = SynthClips.Samples(seconds);
            var rng = new System.Random(7200 + note);
            var air = new SynthClips.BandPass();
            int n = (int)(0.5f * Rate);
            for (int i = 0; i < n; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.SmoothStep(0f, 1f, t / 0.18f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 0.18f) / 0.32f));
                float c = Mathf.Lerp(1800f, 900f, t / 0.5f);
                d[i] += air.Step(AttuneNoise(rng), c, 0.7f) * AttuneAirNorm(c, 0.7f) * 0.05f * env;
            }
            Chime(d, 0.02f, QuestAttuneAudioPlan.Hz(note) * 0.5f, 0.04f, 5f);
            AttuneFadeOut(d, 0.3f);
            return AttuneClip("QuestAttuneAppear" + note, d);
        }

        /// <summary>The ring locks (0.12 s; P2): a small glass tick, A6 up in 4 ms and gone at 40 a second, over a 10 ms
        /// click of noise band-passed at 3 kHz. It says "now hold".</summary>
        public static AudioClip AttuneRingLock()
        {
            const float seconds = 0.12f;
            float[] d = SynthClips.Samples(seconds);
            var rng = new System.Random(7301);
            var click = new SynthClips.BandPass();
            double p = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float tick = SynthClips.Sine(ref p, AtA6) * Mathf.Clamp01(t / 0.004f) * Mathf.Exp(-t * 40f) * 0.05f;
                float c = t < 0.01f ? click.Step(AttuneNoise(rng), 3000f, 0.5f) * AttuneAirNorm(3000f, 0.5f) * 0.02f * Mathf.Sin(Mathf.PI * t / 0.01f) : 0f;
                d[i] = tick + c;
            }
            return AttuneClip("QuestAttuneRingLock", d);
        }

        /// <summary>The fill, lower layer (a seamless 2.0 s loop): a glass tone on A, 220 and 440 Hz each doubled a
        /// little sharp (a slow beating), the 440 at 0.4 of the 220, a 4.5 Hz tremolo of depth 0.12, a breath of air
        /// near 1.4 kHz. The player holds its volume from the hold's progress (no pitch bend: it would leave D minor).</summary>
        public static AudioClip AttuneFillLow() => AttuneClip("QuestAttuneFillLow", AttuneFillLoop(AtA3, 220.5f, AtA4, 441.5f, 0.06f, 7401), false);

        /// <summary>The fill, upper layer: the same loop an octave up (440 + 880 Hz), which joins as the crystal fills.</summary>
        public static AudioClip AttuneFillHigh() => AttuneClip("QuestAttuneFillHigh", AttuneFillLoop(AtA4, 441f, AtA5, 882.5f, 0.03f, 7402), false);

        /// <summary>
        /// A crystal is lit (1.6 s): its note of the round's melody (QuestAttuneAudioPlan.MelodyHz) as a chime with its
        /// octave 6 ms later, two sparkles (D7 at 40 ms, A7 at 90 ms), a soft bloom on D3 under it and a puff of air
        /// falling from 2.5 kHz to 800 Hz; the thirteenth is a small chord, D6 + A6 + D7. Light room.
        /// </summary>
        public static AudioClip AttuneLit(int note)
        {
            const float seconds = 1.6f;
            float[] d = SynthClips.Samples(seconds);
            var rng = new System.Random(7500 + note);
            if (note >= QuestAttuneAudioPlan.ChordNote)
            {
                Chime(d, 0f, AtD6, 0.14f, 3.2f);
                Chime(d, 0.006f, AtA6, 0.08f, 3.6f);
                Chime(d, 0.012f, AtD7, 0.05f, 4.2f);
            }
            else
            {
                float hz = QuestAttuneAudioPlan.Hz(note);
                Chime(d, 0f, hz, 0.16f, 3.2f);
                Chime(d, 0.006f, hz * 2f, 0.05f, 5f);
            }
            Chime(d, 0.04f, AtD7, 0.03f, 8f);
            Chime(d, 0.09f, AtA7, 0.02f, 9f);
            var puff = new SynthClips.BandPass();
            double bloom = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                d[i] += SynthClips.Sine(ref bloom, AtD3) * Mathf.Clamp01(t / 0.015f) * Mathf.Exp(-t * 9f) * 0.10f;
                if (t < 0.3f)
                {
                    float c = Mathf.Lerp(2500f, 800f, Mathf.Clamp01(t / 0.25f));
                    d[i] += puff.Step(AttuneNoise(rng), c, 0.8f) * AttuneAirNorm(c, 0.8f) * 0.05f * Mathf.Clamp01(t / 0.005f) * Mathf.Exp(-t / 0.07f);
                }
            }
            float[] wet = Room(d, 1.3f, 0.25f, 0.45f, 0f);
            AttuneFadeOut(wet, 0.3f);
            return AttuneClip("QuestAttuneLit" + note, wet);
        }

        /// <summary>A crystal lit with too little of the tape seen (0.8 s; P2): only a dull, short chime an octave under
        /// its note, no sparkle.</summary>
        public static AudioClip AttuneHollow(int note)
        {
            const float seconds = 0.8f;
            float[] d = SynthClips.Samples(seconds);
            Chime(d, 0f, QuestAttuneAudioPlan.Hz(note) * 0.5f, 0.07f, 9f);
            AttuneFadeOut(d, 0.2f);
            return AttuneClip("QuestAttuneHollow" + note, d, true, AttuneHollowTrim);
        }

        /// <summary>The round is over (1.8 s; P2, 0.3 s into Fitting, with the web): a harp-like run up D4 A4 D5 E5 A5
        /// D6, 0.11 s apart, over D3 + A3 that come up in 0.3 s and fade over 1.2 s.</summary>
        public static AudioClip AttuneRoundDone()
        {
            const float seconds = 1.8f;
            float[] d = SynthClips.Samples(seconds);
            float[] run = { AtD4, AtA4, AtD5, AtE5, AtA5, AtD6 };
            for (int n = 0; n < run.Length; n++) Chime(d, 0.01f + n * 0.11f, run[n], Mathf.Lerp(0.10f, 0.07f, n / 5f), 3f);
            double a = 0, b = 0;
            for (int i = 0; i < d.Length; i++)
            {
                float t = i / (float)Rate;
                float env = Mathf.SmoothStep(0f, 1f, t / 0.3f) * (1f - Mathf.SmoothStep(0f, 1f, (t - 0.3f) / 1.2f));
                d[i] += (SynthClips.Sine(ref a, AtD3) + SynthClips.Sine(ref b, AtA3) * 0.7f) * 0.08f * env;
            }
            float[] wet = Room(d, 1.3f, 0.25f, 0.45f, 0f);
            AttuneFadeOut(wet, 0.35f);
            return AttuneClip("QuestAttuneRoundDone", wet);
        }

        /// <summary>A good result (1.5 s; within 8 cm): two chimes rising, A5 then D6, 0.18 s apart, with D4 under the second.</summary>
        public static AudioClip AttuneResultGood()
        {
            const float seconds = 1.5f;
            float[] d = SynthClips.Samples(seconds);
            Chime(d, 0f, AtA5, 0.14f, 3f);
            Chime(d, 0.18f, AtD6, 0.14f, 3f);
            Chime(d, 0.18f, AtD4, 0.05f, 2.5f);
            float[] wet = Room(d, 1.3f, 0.25f, 0.45f, 0f);
            AttuneFadeOut(wet, 0.35f);
            return AttuneClip("QuestAttuneResultGood", wet);
        }

        /// <summary>A fair result (1.2 s; over 8 cm; P2): one chime, A5, softer.</summary>
        public static AudioClip AttuneResultFair()
        {
            const float seconds = 1.2f;
            float[] d = SynthClips.Samples(seconds);
            Chime(d, 0f, AtA5, 0.10f, 3f);
            float[] wet = Room(d, 1.3f, 0.25f, 0.45f, 0f);
            AttuneFadeOut(wet, 0.35f);
            return AttuneClip("QuestAttuneResultFair", wet, true, AttuneSoftTrim);
        }

        /// <summary>"Not this time" (0.9 s: no bridge, no fit, a round set aside, nothing saved): two soft notes going
        /// down, E5 then D5, 0.2 s apart. A shake of the head, not a buzzer (QuestSynth.Wrong is the model).</summary>
        public static AudioClip AttuneNo()
        {
            const float seconds = 0.9f;
            float[] d = SynthClips.Samples(seconds);
            Chime(d, 0f, AtE5, 0.08f, 5f);
            Chime(d, 0.2f, AtD5, 0.08f, 5f);
            float[] wet = Room(d, 1.3f, 0.25f, 0.45f, 0f);
            AttuneFadeOut(wet, 0.25f);
            return AttuneClip("QuestAttuneNo", wet, true, AttuneSoftTrim);
        }

        /// <summary>
        /// The wand is attuned (3.0 s, Done with a saved calibration): air drawn in for 0.5 s while the lights gather,
        /// then the release: open fifths D3 A3 D4 A4 swelling in 80 ms, the chord D5 A5 E6 struck once, and ten chimes
        /// rising from D6 to A7, quick at first, thinning out. Warmer and shorter than the title's RuneRelease, which
        /// stays the start's own sound.
        /// </summary>
        public static AudioClip AttuneDone()
        {
            const float seconds = 3f, at = 0.5f;
            float[] d = SynthClips.Samples(seconds);
            var rng = new System.Random(7601);
            AttuneInhale(d, at, 500f, 1800f, 0.25f, rng);
            AttuneFifths(d, at, new[] { AtD3, AtA3, AtD4, AtA4 }, new[] { 0.5f, 0.34f, 0.24f, 0.1f }, 0.08f, 0.9f);     // (0.9 s: the release lasts)
            Chime(d, at, AtD5, 0.11f, 3.2f);
            Chime(d, at + 0.006f, AtA5, 0.10f, 3.2f);
            Chime(d, at + 0.012f, AtE6, 0.08f, 3.2f);
            float[] rise = { AtD6, AtE6, AtA6, AtD7, AtE7, AtA7 };
            float when = at + 0.02f;
            for (int n = 0; n < 10; n++)
            {
                int step = Mathf.RoundToInt(n * (rise.Length - 1) / 9f);
                Chime(d, when, rise[step], Mathf.Lerp(0.12f, 0.05f, n / 9f), Mathf.Lerp(4.5f, 8f, step / 5f));
                when += Mathf.Lerp(0.05f, 0.12f, n / 9f);
            }
            float[] wet = Room(d, 1.3f, 0.3f, 0.45f, 0f);
            AttuneFadeOut(wet, 0.7f);
            return AttuneClip("QuestAttuneDone", wet, true, AttuneDoneTrim);
        }

        // ---------------------------------------------------------------- building blocks (attunement)

        /// <summary>The fill's loop (2.0 s): every frequency makes whole cycles in it, the air is folded over the loop point.</summary>
        private static float[] AttuneFillLoop(float f1, float f1b, float f2, float f2b, float airLevel, int seed)
        {
            const float seconds = 2f, overlap = 0.5f;
            var raw = new float[(int)(seconds * Rate) + (int)(overlap * Rate)];
            var rng = new System.Random(seed);
            var air = new SynthClips.BandPass();
            float norm = AttuneAirNorm(1400f, 1f);
            for (int i = 0; i < raw.Length; i++)
            {
                double t = i / (double)Rate;
                double w = 2.0 * System.Math.PI * t;
                float tone = (float)(0.5 * (System.Math.Sin(w * f1) + System.Math.Sin(w * f1b)) + 0.2 * (System.Math.Sin(w * f2) + System.Math.Sin(w * f2b)));
                float tremolo = 1f - 0.12f * (0.5f + 0.5f * (float)System.Math.Sin(w * 4.5));
                raw[i] = tone * tremolo + air.Step(AttuneNoise(rng), 1400f, 1f) * norm * airLevel;
            }
            float[] loop = Fold(raw, seconds, overlap);
            for (int i = 0; i < loop.Length; i++) loop[i] *= AttuneFillLevel;
            return loop;
        }

        /// <summary>Air drawn in from the start to 'until' (band-passed noise rising from lo to hi Hz and up to 'level'),
        /// cut off quickly at 'until'.</summary>
        private static void AttuneInhale(float[] d, float until, float lo, float hi, float level, System.Random rng)
        {
            var a = new SynthClips.BandPass();
            var b = new SynthClips.BandPass();
            int end = Mathf.Min(d.Length, (int)((until + 0.1f) * Rate));
            for (int i = 0; i < end; i++)
            {
                float t = i / (float)Rate, k = Mathf.Clamp01(t / until);
                float c = Mathf.Lerp(lo, hi, k * k);
                float env = k * k * (t < until ? 1f : Mathf.Exp(-(t - until) / 0.025f));
                float n = AttuneNoise(rng);
                d[i] += (a.Step(n, c, 0.6f) * AttuneAirNorm(c, 0.6f) + 0.4f * b.Step(n, c * 1.6f, 0.7f) * AttuneAirNorm(c * 1.6f, 0.7f)) * level * env;
            }
        }

        /// <summary>Open fifths from 'at': each note a pair 0.4 % apart (a slow warmth), up in 'rise' s, dying with time constant 'tau'.</summary>
        private static void AttuneFifths(float[] d, float at, float[] notes, float[] levels, float rise, float tau)
        {
            var phases = new double[notes.Length * 2];
            for (int i = (int)(at * Rate); i < d.Length; i++)
            {
                float t = i / (float)Rate - at;
                float swell = Mathf.SmoothStep(0f, 1f, t / rise) * Mathf.Exp(-t / tau);
                float sum = 0f;
                for (int v = 0; v < notes.Length; v++)
                    sum += (SynthClips.Sine(ref phases[v * 2], notes[v]) + SynthClips.Sine(ref phases[v * 2 + 1], notes[v] * 1.004f)) * 0.5f * levels[v];
                d[i] += sum * swell * 0.5f;
            }
        }

        // The band-pass (SynthClips.BandPass) of white noise at 'centre' Hz with 'damping' comes out at about
        // sqrt(pi * centre / (3 * Rate * damping)) RMS: this scales it to 0.5 RMS, so an air's level reads like a tone's.
        private static float AttuneAirNorm(float centre, float damping) => 0.5f / Mathf.Sqrt(Mathf.PI * centre / (3f * Rate * damping));

        private static float AttuneNoise(System.Random rng) => (float)(rng.NextDouble() * 2.0 - 1.0);

        private static void AttuneFadeOut(float[] d, float seconds)
        {
            int from = Mathf.Max(0, d.Length - (int)(seconds * Rate));
            for (int i = from; i < d.Length; i++)
            {
                float k = (i - from) / (float)Mathf.Max(1, d.Length - from);
                d[i] *= 1f - k * k * (3f - 2f * k);
            }
        }

        /// <summary>The clip at the set's level (AttuneGain, times 'trim'), with SynthClips.Clip's end fades unless it loops.</summary>
        private static AudioClip AttuneClip(string name, float[] d, bool fadeEnds = true, float trim = 1f)
        {
            float max = 1e-6f;
            foreach (float v in d) max = Mathf.Max(max, Mathf.Abs(v));
            return SynthClips.Clip(name, d, max * AttuneGain * trim, fadeEnds);
        }
    }
}
