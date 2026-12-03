using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The title screen's rules as a plain state machine on a clock it is given (QuestDirector.Title.cs ticks it every
    /// frame with Time.unscaledTime; the self test ticks it with its own clock). It raises the title's events on
    /// QuestEvents, in this order: TitleShown, then TitlePlayerReady(true / false) as players come and go, then
    /// TitleStarted once, then (phase 3) the prologue: PrologueStarted, PrologueBeat 1..5, PrologueEnded, then the dive
    /// and TitleEnded the dive's length later:
    ///
    ///   Waiting --present and tracked 1.0 s--> Ready --away 3 s--> Waiting ...
    ///   Waiting / Ready --the circle (player present) or the operator's Enter--> Prologue --5 beats--> Diving --3.2 s--> Ended
    ///
    /// The prologue (a flow made with prologue = true; -quest-no-prologue makes it without): PrologueStarted
    /// BurstSeconds after TitleStarted (TITLE FX's burst plays first), beat 1 FirstBeatSeconds later, and each next
    /// beat GapAfter(n) after the Keeper's line of the one before has ended (Tick is told whether he speaks; the
    /// director makes him say the beat's line on Step.Beat); GapAfter(5) after the fifth line PrologueEnded and the
    /// dive (Step.Dive). Only the operator's Enter during the prologue skips to the dive (Operator / SkipPrologue): the
    /// circle starts the title but never skips the prologue (Circle does nothing once started; the director ignores
    /// every gesture from the start on).
    ///
    /// Ready: the player has been present and tracked (the waiting stage's rule: WandInput.PlayerPresent and
    /// IsTracked) for ReadySeconds; the rune circle shows and the narrator speaks (once per arrival). A ready player
    /// who is away (not present, or the wand not tracked) for LeaveSeconds in a row has left. The circle starts the
    /// dive when a player is there; a circle drawn before the second is up makes the player ready first, so Ready
    /// always comes before Started. The operator's Enter starts it at any time, even with nobody there. The dive's
    /// last FadeSeconds fade to black (Tick says when: Step.FadeOut), and at its end TitleEnded is raised (Step.Ended):
    /// the director then starts the quest as before the title existed (station 0, the start fade, the lantern).
    /// </summary>
    public sealed class QuestTitleFlow
    {
        /// <summary>Where the title is.</summary>
        public enum State
        {
            Waiting,    // the castle in the sky, nobody ready
            Ready,      // a player stands ready on the mark: the rune circle, the Keeper's greeting
            Prologue,   // started: the Keeper tells the backstory in five beats, the camera at the title pose
            Diving,     // the camera dives into the castle
            Ended,      // the dive is over: the quest's own start follows
        }

        /// <summary>
        /// What a tick did, for the director: nothing, a player came or left, the prologue began, a prologue beat began
        /// (Beat: say its line), the dive began, the fade to black is due, the title ended.
        /// </summary>
        public enum Step { None, Ready, Left, Prologue, Beat, Dive, FadeOut, Ended }

        /// <summary>Present and tracked this long: the player is ready (the waiting stage's 1 s, QuestDirector.backAndTrackedSeconds).</summary>
        public const float ReadySeconds = 1f;
        /// <summary>A ready player away this long in a row has left.</summary>
        public const float LeaveSeconds = 3f;
        /// <summary>The dive's last seconds fade to black (QuestFade).</summary>
        public const float FadeSeconds = 0.5f;
        /// <summary>The prologue begins this long after TitleStarted (TITLE FX's burst: about 1.3 s).</summary>
        public const float BurstSeconds = 1.4f;
        /// <summary>Beat 1 begins this long after PrologueStarted.</summary>
        public const float FirstBeatSeconds = 0.4f;
        /// <summary>The shortest pause after one of the Keeper's prologue lines before the next beat (GapAfter).</summary>
        public const float BeatGapSeconds = 0.4f;

        /// <summary>
        /// The pause after beat n's line before the next beat (after the fifth: the dive), as a plain function: 0.8 s in
        /// the golden beats 1-2, shorter once the light is gone (polish, 23 Nov: the dark castle held for 14 s), the
        /// shortest before the dive (the camera is back at the title pose by then). His lines are never cut.
        /// </summary>
        public static float GapAfter(int beat) => beat <= 2 ? 0.8f : beat >= QuestEvents.PrologueBeats ? BeatGapSeconds : 0.5f;

        private readonly QuestEvents events;

        /// <summary>The dive's length (QuestEvents.TitleDiveSeconds).</summary>
        public float DiveSeconds { get; }

        public State Current { get; private set; } = State.Waiting;

        /// <summary>True once TitleShown was raised.</summary>
        public bool Shown { get; private set; }

        /// <summary>How the title was started ("circle", "operator"; "" before).</summary>
        public string StartedHow { get; private set; } = "";

        /// <summary>When the dive began (the clock Tick is given; -1 before).</summary>
        public float DiveStartedAt { get; private set; } = -1f;

        /// <summary>Arrivals so far (TitlePlayerReady(true)); the Keeper greets once per arrival.</summary>
        public int Arrivals { get; private set; }

        /// <summary>True when the circle leads into the prologue (false: straight into the dive).</summary>
        public bool HasPrologue { get; }

        /// <summary>The prologue's beat (0 before beat 1, 1..5).</summary>
        public int Beat { get; private set; }

        /// <summary>True from PrologueStarted until PrologueEnded.</summary>
        public bool PrologueRunning => Current == State.Prologue && prologueStarted;

        private float presentSince = -1f;     // present and tracked without a break since (Waiting)
        private float awaySince = -1f;        // away without a break since (Ready)
        private bool fadeDue;
        private bool prologueStarted;         // PrologueStarted raised (the burst is over)
        private float nextAt;                 // the prologue's next moment: PrologueStarted, or the next beat

        public QuestTitleFlow(QuestEvents events, float diveSeconds = QuestEvents.TitleDiveSeconds, bool prologue = false)
        {
            this.events = events;
            DiveSeconds = Mathf.Max(FadeSeconds, diveSeconds);
            HasPrologue = prologue;
        }

        /// <summary>The title begins: TitleShown (once).</summary>
        public void Show()
        {
            if (Shown) return;
            Shown = true;
            if (events != null) events.RaiseTitleShown();
        }

        /// <summary>
        /// One frame: 'here' is the waiting stage's rule (present and tracked), 'speaking' whether the Keeper speaks.
        /// Raises TitlePlayerReady as players come and go, the prologue's events, TitleEnded at the dive's end; returns
        /// what happened.
        /// </summary>
        public Step Tick(float now, bool here, bool speaking = false)
        {
            switch (Current)
            {
                case State.Prologue:
                    if (!prologueStarted)
                    {
                        if (now < nextAt) return Step.None;
                        prologueStarted = true;
                        nextAt = now + FirstBeatSeconds;
                        if (events != null) events.RaisePrologueStarted();
                        return Step.Prologue;
                    }
                    if (speaking)
                    {
                        nextAt = Mathf.Max(nextAt, now + GapAfter(Beat));
                        return Step.None;
                    }
                    if (now < nextAt) return Step.None;
                    if (Beat < QuestEvents.PrologueBeats)
                    {
                        Beat++;
                        nextAt = now + GapAfter(Beat);
                        if (events != null) events.RaisePrologueBeat(Beat);
                        return Step.Beat;
                    }
                    EndPrologue(now);
                    return Step.Dive;
                case State.Waiting:
                    if (!here) { presentSince = -1f; return Step.None; }
                    if (presentSince < 0f) presentSince = now;
                    if (now - presentSince < ReadySeconds) return Step.None;
                    BecomeReady();
                    return Step.Ready;
                case State.Ready:
                    if (here) { awaySince = -1f; return Step.None; }
                    if (awaySince < 0f) awaySince = now;
                    if (now - awaySince < LeaveSeconds) return Step.None;
                    Current = State.Waiting;
                    presentSince = awaySince = -1f;
                    if (events != null) events.RaiseTitlePlayerReady(false);
                    return Step.Left;
                case State.Diving:
                {
                    float into = now - DiveStartedAt;
                    if (into >= DiveSeconds)
                    {
                        Current = State.Ended;
                        if (events != null) events.RaiseTitleEnded();
                        return Step.Ended;
                    }
                    if (!fadeDue && into >= DiveSeconds - FadeSeconds)
                    {
                        fadeDue = true;
                        return Step.FadeOut;
                    }
                    return Step.None;
                }
            }
            return Step.None;
        }

        /// <summary>
        /// The circle was recognized: the dive begins when a player is there ('present'; a circle before the player was
        /// ready makes them ready first). False when it did nothing (nobody there, already started).
        /// </summary>
        public bool Circle(float now, bool present)
        {
            if (!present || (Current != State.Waiting && Current != State.Ready)) return false;
            if (Current == State.Waiting) BecomeReady();
            Begin(now, "circle");
            return true;
        }

        /// <summary>
        /// The operator's Enter: before the start the title starts at once, player or not (into the prologue or the
        /// dive); during the prologue it skips to the dive. False when the dive already began.
        /// </summary>
        public bool Operator(float now)
        {
            if (Current == State.Prologue) return SkipPrologue(now);
            if (Current != State.Waiting && Current != State.Ready) return false;
            Begin(now, "operator");
            return true;
        }

        /// <summary>The prologue is cut short (the operator's Enter during it): PrologueEnded if it had begun, then the dive.</summary>
        public bool SkipPrologue(float now)
        {
            if (Current != State.Prologue) return false;
            EndPrologue(now);
            return true;
        }

        private void EndPrologue(float now)
        {
            bool started = prologueStarted;
            prologueStarted = false;
            if (started && events != null) events.RaisePrologueEnded();
            StartDive(now);
        }

        private void StartDive(float now)
        {
            Current = State.Diving;
            DiveStartedAt = now;
            fadeDue = false;
        }

        /// <summary>How far through the dive (0..1) at 'now' (0 before it, 1 after it).</summary>
        public float DiveFraction(float now)
        {
            if (DiveStartedAt < 0f) return 0f;
            return Mathf.Clamp01((now - DiveStartedAt) / DiveSeconds);
        }

        private void BecomeReady()
        {
            Current = State.Ready;
            awaySince = -1f;
            Arrivals++;
            if (events != null) events.RaiseTitlePlayerReady(true);
        }

        private void Begin(float now, string how)
        {
            Show();
            StartedHow = how;
            if (HasPrologue)
            {
                Current = State.Prologue;
                prologueStarted = false;
                Beat = 0;
                nextAt = now + BurstSeconds;
            }
            else StartDive(now);
            if (events != null) events.RaiseTitleStarted(how);
        }

        /// <summary>
        /// The dive's pace (0..1 of the way at 0..1 of its time), as a plain function: it starts from rest and keeps
        /// accelerating into the castle, s = u^2 (0.6 + 0.4 u); the screen is black before the end.
        /// </summary>
        public static float DivePace(float u)
        {
            u = Mathf.Clamp01(u);
            return u * u * (0.6f + 0.4f * u);
        }

        /// <summary>
        /// The title's slow sway (rotation only, no motion sickness), as a plain function: yaw and pitch on two slow
        /// sines of different periods, 0 at t = 0 so the sway starts from the pose itself.
        /// </summary>
        public static Quaternion Sway(Quaternion pose, float t, float yawDegrees, float pitchDegrees, float yawSeconds, float pitchSeconds)
        {
            float yaw = yawDegrees * Mathf.Sin(t * Mathf.PI * 2f / Mathf.Max(1f, yawSeconds));
            float pitch = pitchDegrees * Mathf.Sin(t * Mathf.PI * 2f / Mathf.Max(1f, pitchSeconds));
            return Quaternion.AngleAxis(yaw, Vector3.up) * pose * Quaternion.AngleAxis(pitch, Vector3.right);
        }
    }
}
