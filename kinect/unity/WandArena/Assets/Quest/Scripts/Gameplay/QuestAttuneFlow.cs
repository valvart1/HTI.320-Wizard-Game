using System.Globalization;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The title menu's attunement option, as plain functions (the self test checks them): the corner region and the
    /// dwell that fills it (design 2: linear over QuestAttune.MenuDwellSeconds while the pointer rests on it, held for
    /// GraceSeconds when it slips out, then drained from full in DrainSeconds).
    /// </summary>
    public static class QuestAttuneMenu
    {
        /// <summary>A pointer that slips out keeps its dwell this long (the wand trembles at the region's edge).</summary>
        public const float GraceSeconds = 0.35f;

        /// <summary>After the grace the dwell drains: from full to empty in this long.</summary>
        public const float DrainSeconds = 0.8f;

        /// <summary>
        /// True when a viewport point ((0,0) bottom-left) is in the option's region: the bottom-left
        /// QuestAttune.MenuWidth x MenuHeight of the screen, edges included. The pointer is clamped to the screen, so a
        /// wand driven toward the corner ends in it even with a poor calibration.
        /// </summary>
        public static bool Inside(Vector2 viewport) =>
            viewport.x >= -0.001f && viewport.y >= -0.001f && viewport.x <= QuestAttune.MenuWidth && viewport.y <= QuestAttune.MenuHeight;

        /// <summary>The wand tip must be at least this far in front of the shoulders (m) for the pointer to rest on the option.</summary>
        public const float MinReach = 0.20f;

        /// <summary>...and not more than this far below them (m): the bridge's rest pose, the arm hanging, starts at 0.6 m.</summary>
        public const float MaxDrop = 0.60f;

        /// <summary>
        /// Whether the pointer may rest on the option: a tracked real wand, held out ('tip' = WandInput.WandPosition, the
        /// tip from the shoulders' centre, +z toward the screen). Not a wand resting low (hanging at the side, or held low
        /// across the body: a left-handed player's lowered wand points into the bottom-left corner), not fake mode's mouse
        /// (in a test run it may lie anywhere), not the autopilot's runs (their title stays as it was). The C key starts it
        /// in every mode.
        /// </summary>
        public static bool Counts(bool tracked, bool fakeInput, bool autopilot, Vector3 tip) =>
            tracked && !fakeInput && !autopilot && HeldOut(tip);

        /// <summary>The tip is held out in front (MinReach), not hanging (MaxDrop).</summary>
        public static bool HeldOut(Vector3 tip) => tip.z >= MinReach && tip.y >= -MaxDrop;

        /// <summary>
        /// The dwell after dt seconds: rising while 'hot', held while the pointer has been out for less than the grace
        /// ('outFor'), then draining. 0..1.
        /// </summary>
        public static float Step(float dwell, bool hot, float outFor, float dt)
        {
            dt = Mathf.Max(0f, dt);
            if (hot) return Mathf.Min(1f, dwell + dt / QuestAttune.MenuDwellSeconds);
            if (outFor < GraceSeconds) return Mathf.Clamp01(dwell);
            return Mathf.Max(0f, dwell - dt / DrainSeconds);
        }
    }

    /// <summary>
    /// The wand attunement's flow on the game's side (CONTRACT "Game side"): a plain state machine on a clock it is
    /// given (QuestDirector.Title.cs ticks it every title frame with Time.unscaledTime; the self test with its own clock
    /// and a fake link). It owns QuestAttune's state: it publishes the bridge's attune_state through QuestAttune.Publish
    /// on the main thread, adds the game's own phases, and sets QuestAttune.MenuVisible / MenuHot / MenuDwell.
    ///
    ///   Off --the dwell fills, or C--> Connecting ("start" to the bridge, again every ResendSeconds)
    ///   Connecting --the bridge's first state--> Intro .. Results (the bridge's, ~30 a second)
    ///   Connecting --no answer in QuestAttune.ConnectSeconds--> NoBridge ("stop" in case it heard us) --NoBridgeSeconds--> Off
    ///   Intro .. Results --"done" (or "off": it ended unseen)--> Done --DoneSeconds--> Off
    ///   Intro .. Results --no state for LostSeconds--> Done (the bridge is gone; Saved as last known)
    ///
    /// Keys: C while attuning sends "stop" (the bridge then sends its final done; C on NoBridge or Done is back to the title
    /// at once); Enter (the operator's) sends "next" while the bridge attunes, and ends NoBridge or Done at once.
    /// On the title (Off, the menu allowed) it pings the bridge every PingSeconds, so it knows whether wand pointing runs
    /// (logged once each way), and an attunement the bridge is already running (the game restarted) is shown.
    /// The menu option is visible while the title waits or is ready ('menuAllowed'), never once it has started; it
    /// stays visible under the attunement (MenuHot false, MenuDwell 0 then). A new title's option fills wherever the
    /// pointer was before; after an attunement it fills again only once the pointer has been (tracked) out of the
    /// region, so a pointer still resting there does not start another.
    /// Every phase change is logged "[Attune] phase &lt;Phase&gt; round &lt;n&gt;", a start "[Attune] start (menu|key)", the end
    /// "[Attune] done saved=&lt;bool&gt; quality=&lt;cm&gt;".
    /// </summary>
    public sealed class QuestAttuneFlow
    {
        /// <summary>What a tick or a key did, for the director: the phase left Off (stop the greeting), or came back to it.</summary>
        public enum Step { None, Started, Ended }

        /// <summary>The Done state stays this long, then Off (FX times the title's return from that change): "the wand is
        /// attuned" is the reward for three minutes, so it stays readable (and the Keeper's line fits); Enter and C leave at once.</summary>
        public const float DoneSeconds = 4.5f;
        /// <summary>NoBridge stays this long, then Off.</summary>
        public const float NoBridgeSeconds = 4f;
        /// <summary>The title pings the bridge this often.</summary>
        public const float PingSeconds = 2f;
        /// <summary>Connecting sends "start" again this often (a lost datagram).</summary>
        public const float ResendSeconds = 1f;
        /// <summary>While the bridge attunes it sends ~30 states a second: none for this long and it is gone.</summary>
        public const float LostSeconds = 4f;
        /// <summary>This many pings in a row unanswered (the last one AnswerSeconds old): wand pointing is off.</summary>
        public const int SilentPings = 2;
        /// <summary>A ping is answered within this long (the bridge answers at once, on the same PC).</summary>
        public const float AnswerSeconds = 0.5f;
        /// <summary>A tick's step is at most this long (a hitch does not fill the dwell at once).</summary>
        public const float MaxStep = 0.25f;
        /// <summary>States taken from the link per tick, at most.</summary>
        public const int MaxPerTick = 64;

        /// <summary>NoBridge's words for the operator (QuestAttuneState.Error).</summary>
        public const string NoBridgeText = "Wand pointing is off: start the game with wand tracking 3";
        /// <summary>The Done state's Error when the bridge stopped answering.</summary>
        public const string LostText = "The bridge stopped answering";

        private readonly IQuestAttuneLink link;
        private readonly bool silent;

        public QuestAttuneFlow(IQuestAttuneLink link)
        {
            this.link = link ?? QuestAttuneLink.Silent.Instance;
            silent = this.link is QuestAttuneLink.Silent;
        }

        /// <summary>QuestAttune.Current.Phase.</summary>
        public QuestAttunePhase Phase => QuestAttune.Current.Phase;

        /// <summary>How the latest attunement started: "menu", "key", "bridge" (one was under way); "" before.</summary>
        public string StartedHow { get; private set; } = "";

        /// <summary>Attunements started (Off left) and ended (Off again) by this flow.</summary>
        public int Starts { get; private set; }
        public int Ends { get; private set; }

        /// <summary>True when the bridge answered lately (pings or states); BridgeChecked: whether that is known yet.</summary>
        public bool BridgeAnswers { get; private set; }
        public bool BridgeChecked { get; private set; }

        /// <summary>The menu option can fill: true in a new title; after an attunement once the pointer has been out of its region.</summary>
        public bool Armed { get; private set; } = true;

        /// <summary>The datagrams that were no attune_state the game knows (the first are logged).</summary>
        public int Refused { get; private set; }

        /// <summary>When the current phase began (the tick's clock).</summary>
        public float PhaseSince { get; private set; }

        private float lastTick = float.NaN;
        private float startedAt, lastSendAt, lastStateAt, lastPingAt = float.NegativeInfinity;
        private int unanswered;                              // pings in a row without an answer
        private float slipAt = float.NegativeInfinity;      // when the pointer was last hot (the grace)
        private bool stopSent;
        private bool keptSaved;                              // the latest attunement's result, carried into Off
        private float keptQuality = -1f;
        private Step pending;

        /// <summary>
        /// One title frame: the bridge's states, the phases' clocks, the pings, the menu option. 'menuAllowed': the title
        /// waits or is ready; 'tracked': the pointer counts (QuestAttuneMenu.Counts: WandInput.IsTracked and the wand held
        /// out); 'pointer': WandInput.ScreenPoint (viewport).
        /// </summary>
        public Step Tick(float now, bool menuAllowed, bool tracked, Vector2 pointer)
        {
            pending = Step.None;
            float dt = float.IsNaN(lastTick) ? 0f : Mathf.Clamp(now - lastTick, 0f, MaxStep);
            lastTick = now;

            for (int n = 0; n < MaxPerTick && link.TryReceive(out string json); n++)
                Take(json, now, menuAllowed);

            switch (Phase)
            {
                case QuestAttunePhase.Off:
                    if (silent) break;      // a test run's link: nobody to ask
                    if (menuAllowed && now - lastPingAt >= PingSeconds)
                    {
                        link.Send("ping");
                        lastPingAt = now;
                        unanswered++;
                    }
                    if (menuAllowed) NoteSilence(now);
                    break;
                case QuestAttunePhase.Connecting:
                    if (now - startedAt >= QuestAttune.ConnectSeconds) EnterNoBridge(now);
                    else if (now - lastSendAt >= ResendSeconds)
                    {
                        link.Send("start");
                        lastSendAt = now;
                    }
                    break;
                case QuestAttunePhase.NoBridge:
                    if (now - PhaseSince >= NoBridgeSeconds) EnterOff(now);
                    break;
                case QuestAttunePhase.Done:
                    if (now - PhaseSince >= DoneSeconds) EnterOff(now);
                    break;
                default:
                    if (now - lastStateAt >= LostSeconds)
                    {
                        Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Attune] no state from the bridge for {0:0.0} s: it is gone", now - lastStateAt));
                        QuestAttuneState lost = QuestAttune.Current.Clone();
                        lost.Error = LostText;
                        EnterDone(lost, now);
                    }
                    break;
            }

            Menu(now, dt, menuAllowed, tracked, pointer);
            return pending;
        }

        /// <summary>
        /// The C key. Off and the menu allowed: the attunement starts at once ("key"). While the bridge attunes (or is
        /// being asked): "stop". NoBridge or Done: back to the title now. Returns Started when it started one.
        /// </summary>
        public Step Key(float now, bool menuAllowed)
        {
            pending = Step.None;
            switch (Phase)
            {
                case QuestAttunePhase.Off:
                    if (!menuAllowed)
                    {
                        Debug.Log("[Attune] C: the attunement is only on the title, before it starts");
                        break;
                    }
                    Start(now, "key");
                    break;
                case QuestAttunePhase.Connecting:
                    link.Send("stop");
                    Debug.Log("[Attune] stop (key), before the bridge answered");
                    EnterOff(now);
                    break;
                case QuestAttunePhase.NoBridge:
                case QuestAttunePhase.Done:
                    Debug.Log("[Attune] C: back to the title");
                    EnterOff(now);
                    break;
                default:
                    link.Send("stop");
                    Debug.Log(stopSent ? "[Attune] stop again (key)" : "[Attune] stop (key): the bridge ends it, the rounds so far stay saved");
                    stopSent = true;
                    break;
            }
            return pending;
        }

        /// <summary>
        /// The operator's Enter. Not attuning: false (the title's own Enter). While the bridge attunes: "next" (start the
        /// round now / skip the results' wait). NoBridge or Done: back to the title now. Connecting: nothing yet.
        /// </summary>
        public bool Next(float now)
        {
            switch (Phase)
            {
                case QuestAttunePhase.Off:
                    return false;
                case QuestAttunePhase.Connecting:
                    Debug.Log("[Attune] Enter: the bridge has not answered yet");
                    return true;
                case QuestAttunePhase.NoBridge:
                case QuestAttunePhase.Done:
                    Debug.Log("[Attune] Enter: back to the title (operator)");
                    EnterOff(now);
                    return true;
                default:
                    link.Send("next");
                    Debug.Log("[Attune] next (operator) in " + Phase);
                    return true;
            }
        }

        /// <summary>True for the phases the bridge sends while it attunes (Intro .. Results). A plain function.</summary>
        public static bool BridgePhase(QuestAttunePhase phase) =>
            phase == QuestAttunePhase.Intro || phase == QuestAttunePhase.Countdown || phase == QuestAttunePhase.Move || phase == QuestAttunePhase.Hold ||
            phase == QuestAttunePhase.Paused || phase == QuestAttunePhase.Fitting || phase == QuestAttunePhase.Results;

        // ---------------------------------------------------------------- the bridge's states

        private void Take(string json, float now, bool menuAllowed)
        {
            if (!QuestAttuneMessage.TryParse(json, out QuestAttuneState state))
            {
                Refused++;
                if (Refused <= 3) Debug.LogWarning("[Attune] not an attune_state the game knows: " + Shorten(json));
                return;
            }
            Answered(now);
            switch (Phase)
            {
                case QuestAttunePhase.Off:
                    // An attunement the bridge is already running (the game restarted during one): shown, on the title only.
                    if (!menuAllowed || !BridgePhase(state.Phase)) return;
                    Begin(now, "bridge");
                    Debug.Log("[Attune] start (bridge): an attunement was already under way");
                    lastStateAt = now;
                    Publish(state, now);
                    return;
                case QuestAttunePhase.Connecting:
                    // Only the bridge's own phases answer the start (a late "done" or a ping's "off" are an older story).
                    if (!BridgePhase(state.Phase)) return;
                    lastStateAt = now;
                    Publish(state, now);
                    return;
                case QuestAttunePhase.NoBridge:
                case QuestAttunePhase.Done:
                    return;     // the title is coming back: nothing changes it now
                default:
                    lastStateAt = now;
                    if (state.Phase == QuestAttunePhase.Done) EnterDone(state, now);
                    else if (state.Phase == QuestAttunePhase.Off)
                    {
                        // It ended without our seeing its done (the off state carries its result).
                        Debug.Log("[Attune] the bridge is off already: done");
                        state.Phase = QuestAttunePhase.Done;
                        state.Finished = true;
                        EnterDone(state, now);
                    }
                    else Publish(state, now);
                    return;
            }
        }

        private void Answered(float now)
        {
            unanswered = 0;
            if (BridgeAnswers && BridgeChecked) return;
            BridgeAnswers = true;
            BridgeChecked = true;
            Debug.Log("[Attune] the bridge answers: wand pointing is on (the attunement can start)");
        }

        private void NoteSilence(float now)
        {
            if (unanswered < SilentPings || now - lastPingAt < AnswerSeconds) return;
            if (BridgeChecked && !BridgeAnswers) return;
            BridgeAnswers = false;
            BridgeChecked = true;
            Debug.Log("[Attune] the bridge does not answer: wand pointing is off (wand tracking 3 turns it on); the option shows NoBridge");
        }

        // ---------------------------------------------------------------- the phases

        private void Start(float now, string how)
        {
            Begin(now, how);
            lastSendAt = now;
            link.Send("start");
            Debug.Log("[Attune] start (" + how + ")");
            var connecting = new QuestAttuneState { Phase = QuestAttunePhase.Connecting, Saved = keptSaved, QualityCm = keptQuality };
            Publish(connecting, now);
        }

        private void Begin(float now, string how)
        {
            StartedHow = how;
            Starts++;
            Armed = false;
            stopSent = false;
            startedAt = now;
            pending = Step.Started;
        }

        private void EnterNoBridge(float now)
        {
            link.Send("stop");      // in case it heard the start but its answers cannot reach us
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Attune] no answer from the bridge in {0:0} s: {1}", QuestAttune.ConnectSeconds, NoBridgeText));
            BridgeAnswers = false;
            BridgeChecked = true;
            var none = new QuestAttuneState { Phase = QuestAttunePhase.NoBridge, Error = NoBridgeText, Saved = keptSaved, QualityCm = keptQuality };
            Publish(none, now);
        }

        private void EnterDone(QuestAttuneState state, float now)
        {
            state.Phase = QuestAttunePhase.Done;
            state.Finished = true;
            state.Dot = -1;
            state.Progress = 0f;
            state.SecondsLeft = 0;
            keptSaved = state.Saved || keptSaved;
            if (state.Saved && state.QualityCm >= 0f) keptQuality = state.QualityCm;
            Publish(state, now);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Attune] done saved={0} quality={1:0.0}", state.Saved ? "true" : "false", state.QualityCm));
        }

        private void EnterOff(float now)
        {
            QuestAttuneState before = QuestAttune.Current;
            var off = new QuestAttuneState { Phase = QuestAttunePhase.Off, Round = before.Round, Saved = keptSaved, QualityCm = keptQuality };
            Publish(off, now);
            Ends++;
            pending = Step.Ended;
            lastPingAt = now;       // the next ping a moment later
        }

        private void Publish(QuestAttuneState state, float now)
        {
            QuestAttunePhase before = QuestAttune.Current.Phase;
            QuestAttune.Publish(state);
            if (state.Phase == before) return;
            PhaseSince = now;
            Debug.Log("[Attune] phase " + state.Phase + " round " + state.Round.ToString(CultureInfo.InvariantCulture));
        }

        // ---------------------------------------------------------------- the menu option

        private void Menu(float now, float dt, bool allowed, bool tracked, Vector2 pointer)
        {
            QuestAttune.MenuVisible = allowed;
            if (!allowed || Phase != QuestAttunePhase.Off)
            {
                QuestAttune.MenuHot = false;
                QuestAttune.MenuDwell = 0f;
                slipAt = float.NegativeInfinity;
                return;
            }
            bool inside = tracked && QuestAttuneMenu.Inside(pointer);
            if (tracked && !inside) Armed = true;      // an untracked pointer keeps its last place: that is no leaving
            bool hot = inside && Armed;
            QuestAttune.MenuHot = hot;
            if (hot) slipAt = now;
            QuestAttune.MenuDwell = QuestAttuneMenu.Step(QuestAttune.MenuDwell, hot, now - slipAt, dt);
            if (QuestAttune.MenuDwell >= 1f)
            {
                QuestAttune.MenuHot = false;
                Start(now, "menu");     // MenuDwell stays 1 for this frame (FX sees it full), 0 from the next
            }
        }

        private static string Shorten(string text) => text == null ? "(null)" : text.Length <= 80 ? text : text.Substring(0, 80) + "...";
    }
}
