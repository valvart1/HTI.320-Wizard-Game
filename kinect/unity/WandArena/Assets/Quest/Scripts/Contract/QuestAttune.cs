using System;

namespace WandQuest
{
    /// <summary>Where the wand attunement (the in-game wand pointing calibration) is. Mirrors the bridge's attune_state "phase".</summary>
    public enum QuestAttunePhase
    {
        Off,        // not attuning (the title as usual)
        Connecting, // the game asked the bridge to start; no answer yet
        NoBridge,   // no answer within QuestAttune.ConnectSeconds: the bridge does not run with wand pointing
        Intro,      // the round's instruction is up; it starts by itself once the player stands there
        Countdown,  // a few seconds to get ready; the first crystal is already shown
        Move,       // a crystal appeared: time to point at it
        Hold,       // holding the wand on the crystal: it fills (Progress)
        Paused,     // the player is not seen: the round waits
        Fitting,    // the round is over, the bridge computes the calibration
        Results,    // the round's result is up (QualityCm, Headline); then the next round or the end
        Done,       // finished (Saved says whether a calibration was saved); the title comes back
    }

    /// <summary>
    /// One snapshot of the attunement, as the bridge sent it (attune_state, PROTOCOL.md "Attunement"), plus what the game
    /// adds (NoBridge, Connecting). Viewport coordinates: (0,0) bottom-left of the screen, (1,1) top-right.
    /// </summary>
    [Serializable]
    public sealed class QuestAttuneState
    {
        public QuestAttunePhase Phase = QuestAttunePhase.Off;
        public int Round;              // 1, 2, ... (0 before the first)
        public int Dot = -1;           // the crystal's dot id 0-12 (-1: none)
        public float U = 0.5f, V = 0.5f; // where the current crystal is
        public float Progress;         // 0..1 of the current phase (Move: the ring closing; Hold: the crystal filling; Countdown)
        public int DotsDone, DotsTotal = 13;
        public bool PlayerSeen;        // the Kinect sees the player
        public bool TapeSeen;          // the wand's tip is seen right now
        public float Distance;         // the player's distance from the Kinect (m), 0 = unknown
        public string Text = "";       // the round's instruction ("Stand about 2 m from the TV and hold the wand ...")
        public int SecondsLeft;        // Intro / Countdown / Results: seconds until the next automatic step
        public float QualityCm = -1f;  // the calibration's error so far (cm on the TV; -1 = none yet)
        public string Headline = "";   // the bridge's one-line result
        public bool Finished;          // Results: this was the last round (good enough, or the rounds are used up)
        public bool Saved;             // a calibration has been saved (and is in use)
        public int DroppedRound;       // a round left out because it made the calibration worse (0 = none)
        public string Error = "";      // a problem to show ("" = none)

        public QuestAttuneState Clone() => (QuestAttuneState)MemberwiseClone();
    }

    /// <summary>
    /// The attunement's hub: GAMEPLAY (QuestAttuneLink + the title menu) writes it, FX and AUDIO read it. Static so that
    /// views need no scene wiring; QuestAttune.Reset() runs when the scene loads (the quest restarts by reloading it).
    ///
    ///   void Update() { QuestAttuneState s = QuestAttune.Current; if (s.Phase == QuestAttunePhase.Hold) ... }
    ///   void Start()  { QuestAttune.PhaseChanged += OnPhase; }   void OnDestroy() { QuestAttune.PhaseChanged -= OnPhase; }
    ///
    /// The title menu's option (bottom-left corner): MenuVisible while the title is waiting or ready (not once started),
    /// MenuDwell 0..1 while the pointer rests on it (the option starts at 1), MenuHot while the pointer is inside it.
    /// Every change of phase is logged as "[Attune] phase &lt;Phase&gt; round &lt;n&gt;" by GAMEPLAY.
    /// </summary>
    public static class QuestAttune
    {
        /// <summary>The game waits this long for the bridge's first attune_state before NoBridge.</summary>
        public const float ConnectSeconds = 3f;

        /// <summary>The title menu option's area: this fraction of the screen's width and height from the bottom-left corner.</summary>
        public const float MenuWidth = 0.24f, MenuHeight = 0.26f;

        /// <summary>Resting the pointer this long on the option starts the attunement (the C key starts it at once).
        /// 2.0 s (30 Nov polish, was 1.6): a resting wand must not start it by accident.</summary>
        public const float MenuDwellSeconds = 2.0f;

        /// <summary>The latest state (never null).</summary>
        public static QuestAttuneState Current { get; private set; } = new QuestAttuneState();

        /// <summary>True from the request until Done has been shown (the title's circle and prologue wait meanwhile).</summary>
        public static bool Active => Current.Phase != QuestAttunePhase.Off;

        public static bool MenuVisible;
        public static bool MenuHot;
        public static float MenuDwell;

        /// <summary>Raised on every new state (about 30 a second while attuning).</summary>
        public static event Action<QuestAttuneState> Changed;

        /// <summary>Raised when the phase changes: (previous, current state).</summary>
        public static event Action<QuestAttunePhase, QuestAttuneState> PhaseChanged;

        /// <summary>GAMEPLAY only: publish a new state (listeners that throw are logged and skipped).</summary>
        public static void Publish(QuestAttuneState state)
        {
            if (state == null) return;
            QuestAttunePhase before = Current.Phase;
            Current = state;
            Raise(() => Changed?.Invoke(state));
            if (state.Phase != before)
                Raise(() => PhaseChanged?.Invoke(before, state));
        }

        /// <summary>Back to Off with no listeners (scene load).</summary>
        public static void Reset()
        {
            Current = new QuestAttuneState();
            MenuVisible = false;
            MenuHot = false;
            MenuDwell = 0f;
            Changed = null;
            PhaseChanged = null;
        }

        private static void Raise(Action a)
        {
            try { a(); }
            catch (Exception ex) { UnityEngine.Debug.LogWarning("[Attune] a listener failed: " + ex); }
        }
    }
}
