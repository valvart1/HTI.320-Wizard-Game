using System;
using System.Collections;
using System.Globalization;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Text;
using KinectWand;
using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The game plays itself (-quest-autopilot, or Force On in the Inspector): a stand-in WandBridge inside the
    /// game. It sends real protocol datagrams (kinect/PROTOCOL.md) over UDP to the game's own receiver, so
    /// everything behaves exactly as with the Kinect: WandInput's events, the wand on screen, the ribbon, the HUD.
    /// KinectWand is not changed. The receiver is moved to a private port (5066), so a real WandBridge that
    /// happens to run (it sends to 5065) is not heard.
    ///
    /// At each obstacle it waits for the obstacle to become active and a short delay (-quest-autopilot-delay,
    /// time for a screenshot), glides the pointer onto the target (following a moving one), holds, draws the
    /// gesture (cast_start, the movement, spell) and waits for the result; at a carry (the plank, the key) it then
    /// steers the object to its slot over 3 s. Six seconds after the victory it logs "[Quest] AUTOPILOT DONE" and
    /// quits (-quest-autopilot-loop: it plays on). Nothing completes a step for it (THE PLAYER DOES IT, 21 Nov 2026):
    /// it casts every spell itself, and only the stuck run presses Enter, as an operator would.
    /// -quest-autopilot-mistakes first shows the fizzles and hints: a wrong spell at the lantern (the Shield's circle), two
    /// unrecognized gestures at the crystal, a cast beside the barrier; at the code door a wrong code and a cleared
    /// entry; the first fireball and the first breath let through (ward hits), a zigzag during the second fireball;
    /// a thrust far beside the first dive (OffTarget; it pulls up and dives again).
    /// -quest-autopilot-trouble plays what the Kinect does on a bad day, to prove the game never gets stuck: two
    /// code digits typed during the walk, round trips and 50 s away at the code door; the player lost for 5 s while
    /// carrying the plank and the key (the object waits; back, the player brings it in); a gesture's result that
    /// never arrives at the barrier and at the armour (WandInput gives up after 5 s); a held and a kept shield at the
    /// young dragon; a circle in the first dive (the brief shield and its hint), then a thrust kept from the last
    /// second of the next circling; the sensor stalling for 3 s at the crystal.
    /// -quest-autopilot-stuck plays a player who cannot do the gestures (rule 7): the help times are cut to a fifth;
    /// at every stage the help levels show (by misses: gestures the bridge does not know, unanswered attacks; by
    /// time), nothing solves the step, and (QuestStageRows.TopHelpSeconds + StuckEnterSeconds) x 0.2 after the stage
    /// went live (an attack stage: its first wind-up) it presses Enter as an operator would (QuestDirector.Skip). At
    /// the code door two wrong codes bring the help, then Enter. A carried object is steered only roughly (to the edge
    /// of its zone, which grows).
    /// Without a usable keypad (-quest-keypad off, a basic box, no board) the code door stays shut: 30 s after the
    /// code showed the code is typed on the computer's keyboard (QuestKeypad.Keyboard). With the box's own keypad
    /// (-quest-keypad on: the fake box types) it waits for the door; if the box is unplugged mid-stage, the keyboard
    /// 30 s later (after a Backspace that clears what the box typed).
    /// Between obstacles the hand rests 17 cm below the shoulders, where a real player's hand rests, so the
    /// screenshots show what a player sees (the wand low in the picture).
    /// The dragon storyline's stages are played by their kind (QUEST-SPEC-ACTS-2-3.md 3.2, 3.4, 4.2, 5.1-5.5, 12.2):
    ///  - the code door: 1 s after arriving the player walks off to the box (player present=false), types the code
    ///    with injected KEY lines 0.5 s apart (QuestKeypad.Inject; the keypad is "sim" unless -quest-keypad says
    ///    otherwise) and comes back 4 s later
    ///  - an attack stage: each answer is the Shield's gesture begun at the wind-up's start (the cue), its result in
    ///    flight (a fireball: 0.4 s after the launch; the breath: 0.3 s after the fire starts); the dive: a thrust
    ///    begun 1.0 s into the dive with the pointer on the dragon's head
    /// Every gesture shape follows the gesture's name, so the sideways swipe (swipe_side) is played too when
    /// -quest-shield swipe_side makes it the Shield's.
    /// -quest-autopilot-shots &lt;folder&gt; saves a screenshot of every beat there ("[Quest] shot ..." lines).
    /// -quest-autopilot-fake plays fake mode instead of the stand-in bridge: a virtual mouse is the wand and the keys
    /// 1-4 cast (QuestAutopilot.Fake.cs; with -quest-keypad off the code is typed on the keyboard at once).
    /// The title screen comes first (QuestDirector.Title.cs) unless -quest-no-title: the player stands on the mark from
    /// the start, waits for the title's ready (present and tracked 1 s), listens to the Keeper's greeting (at least
    /// titleReadySeconds, 1.5 s), points at the screen's centre and draws the circle through the same injection as every
    /// cast (fake mode: the key 2); the stuck player's gesture fails instead and the operator presses Enter 2 s later.
    /// Then it listens to the whole prologue and the dive, as a player would. Its lines are "[Title] AUTOPILOT ..."
    /// (never "[Quest]", so gate step 6's reference logs still match). In the quest the Keeper's holds need nothing
    /// from it: the stage it waits for goes live after his line (phase 3).
    /// Automation should follow the "[Quest] ..." lines in Player.log, not the clock.
    /// </summary>
    public partial class QuestAutopilot : MonoBehaviour
    {
        /// <summary>The first private port tried; the next ones are tried when another private player already uses it.</summary>
        public const int PrivatePort = 5066;
        private const int PrivatePortsTried = 20;

        // The box in front of the shoulders that WandBridge maps onto the screen, and the point behind the hand the
        // wand points away from: the same numbers as WandInput's fake mode (PROTOCOL.md, "wand").
        private const float MinX = -0.55f, MaxX = 0.55f, MinY = -0.35f, MaxY = 0.45f, HandZ = 0.35f;
        private static readonly Vector3 Pivot = new Vector3(0f, -0.2f, -0.3f);

        // The resting hand: chest height, 17 cm below the shoulders (y = Lerp(MinY, MaxY, 0.22)).
        private static readonly Vector2 Rest = new Vector2(0.5f, 0.22f);

        [Header("Scene references")]
        public QuestEvents events;
        public QuestLevel level;
        public QuestDirector director;
        public PlankController plank;
        public Camera viewCamera;
        public QuestKeypad keypad;
        public QuestDragon dragon;

        [Header("Run")]
        [Tooltip("Play by itself without -quest-autopilot (for trying it in the editor). The other switches still come from the command line.")]
        public bool forceOn;
        public float confidence = 0.92f;

        [Header("Timing (seconds)")]
        public float aimSeconds = 1f;
        public float holdSeconds = 0.5f;
        public float gestureSeconds = 0.8f;
        public float steerSeconds = 3f;
        public float quitAfterVictorySeconds = 6f;
        [Tooltip("Wand messages per second (the Kinect's rate).")]
        public float wandRate = 30f;
        [Tooltip("Without a usable keypad (or after the box is unplugged) the door stays shut this long before the code is typed on the keyboard (rule 7).")]
        public float noKeypadWaitSeconds = 30f;
        [Tooltip("With the box's own keypad (the fake box types): if the door is still shut this long after the code showed, the keyboard.")]
        public float boxWaitSeconds = 60f;
        [Tooltip("The title: the player stands ready this long (after the title's ready) before drawing the circle.")]
        public float titleReadySeconds = 1.5f;

        private UdpClient udp;
        private IPEndPoint receiver;
        private WandInput wand;
        private bool wandConnected;
        private float lastStatusAt;
        private int seq;
        private float startedAt, nextStatus, nextWand;
        private Vector2 pointer = Rest;
        private Vector3 offset;                 // the gesture's movement of the tip, added to the pointer's pose (metres)
        private Vector3 lastPosition;
        private string sensor = "replay";       // "unavailable" while a stall is played
        private bool playerThere = true;        // false while the player is played as gone
        private float lastSentAt = -1f, speed;
        private string shots = "";
        private int shotCount;
        private Func<Vector2> follow;           // while set, the pointer follows it every frame (a moving target: the diving dragon's head)

        private void Awake()
        {
            if (!forceOn && !QuestCommandLine.Autopilot) enabled = false;    // a normal game: this does nothing at all
        }

        private void Start()
        {
            wand = WandInput.Instance;
            if (wand == null || wand.Receiver == null || events == null || director == null || level == null)
            {
                Debug.LogError("[Quest] AUTOPILOT cannot run: WandInput, QuestEvents, QuestDirector or QuestLevel is missing.");
                enabled = false;
                return;
            }
            try
            {
                // Sends from 127.0.0.1 too: no socket of a test run touches the network (see QuestTestNetwork).
                udp = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
            }
            catch (SocketException e)
            {
                Debug.LogError("[Quest] AUTOPILOT cannot open a UDP socket: " + e.Message);
                enabled = false;
                return;
            }
            int port = FreePort();
            receiver = new IPEndPoint(IPAddress.Loopback, port);
            wand.Receiver.Port = port;             // from now on only this script is heard
            startedAt = Time.unscaledTime;
            if (QuestCommandLine.AutopilotStuck)
            {
                // A fifth of the help times, so the whole ladder plays in a short run.
                director.helpTimeScale = 0.2f;
            }
            PrepareShots();
            WatchBeats();
            StartFake();          // -quest-autopilot-fake: fake mode's mouse and keys (QuestAutopilot.Fake.cs)
            Debug.Log("[Quest] AUTOPILOT on: playing by itself through 127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) +
                      (QuestCommandLine.AutopilotMistakes ? ", with mistakes" : "") + (QuestCommandLine.AutopilotTrouble ? ", with Kinect trouble" : "") +
                (QuestCommandLine.AutopilotStuck ? ", as a player whose gestures fail" : "") +
                      (QuestCommandLine.AutopilotLoop ? ", in a loop" : ""));
            if (QuestRun.Length != QuestLength.Short)
                Debug.Log("[Quest] AUTOPILOT: " + QuestRun.Name(QuestRun.Length) + ", keypad " + QuestCommandLine.Keypad.ToString().ToLowerInvariant() +
                          ", the Shield's gesture " + (events.spells.For(QuestSpell.Shield) != null ? events.spells.For(QuestSpell.Shield).gesture : "?"));
            Send(QuestDatagrams.Player(++seq, Clock, true, "autopilot"));
            Send(QuestDatagrams.Status(++seq, Clock, sensor, 30f, playerThere, WandInput.ProtocolVersion));
            nextStatus = Time.unscaledTime + 1f;
            StartCoroutine(Play());
        }

        private void OnDestroy()
        {
            StopFake();
            if (udp != null) udp.Close();
            udp = null;
            if (events != null && beatShots)
            {
                events.ActStarted -= OnActShot;
                events.ActEnded -= OnActEndedShot;
                events.RoomsSwapped -= OnRoomsShot;
                events.DragonStateChanged -= OnDragonShot;
                events.SpellSucceeded -= OnSpellShot;
            }
        }

        // ---------------------------------------------------------------- the storyline's beats as screenshots (-quest-autopilot-shots)

        private bool beatShots;

        /// <summary>The beats no stage loop waits for (the sanctum's ending, the climb, the acts, the boss's moves, the dawn) get their own pictures.</summary>
        private void WatchBeats()
        {
            if (string.IsNullOrEmpty(shots) || QuestRun.Length == QuestLength.Short) return;
            beatShots = true;
            events.ActStarted += OnActShot;
            events.ActEnded += OnActEndedShot;
            events.RoomsSwapped += OnRoomsShot;
            events.DragonStateChanged += OnDragonShot;
            events.SpellSucceeded += OnSpellShot;
        }

        private void OnActShot(int act) { if (act >= 2) StartCoroutine(ShotLater("act-" + act, 1.5f)); }

        private void OnActEndedShot(int act, bool goesOn)
        {
            if (act == 3) { StartCoroutine(ShotLater("dawn-begins", 1f)); StartCoroutine(ShotLater("dawn", 4.5f)); }
        }

        private void OnRoomsShot(int act) { StartCoroutine(ShotLater("rooms-swapped-" + act, 0.3f)); }

        private void OnDragonShot(QuestDragonState state)
        {
            if (events.Stage == QuestStage.CorridorDragon) return;     // the young dragon has its own pictures
            switch (state)
            {
                case QuestDragonState.Arriving: StartCoroutine(ShotLater("boss-arriving", 1.2f)); break;
                case QuestDragonState.Stunned: StartCoroutine(ShotLater("boss-stunned-1s", 1f)); break;
                case QuestDragonState.TakingOff: StartCoroutine(ShotLater("boss-takes-off", 1f)); break;
                case QuestDragonState.Crashing: StartCoroutine(ShotLater("boss-crashed", 2.6f)); break;
                case QuestDragonState.Pinned: StartCoroutine(ShotLater("boss-pinned", 1.5f)); break;
                case QuestDragonState.Dying: StartCoroutine(ShotLater("boss-dying", 1.2f)); StartCoroutine(ShotLater("boss-dead", 4f)); break;
            }
        }

        private void OnSpellShot(QuestCast cast)
        {
            // The sanctum's new ending (3.5): the vision (4-9 s) and the far wall opening (9-11.5 s).
            if (events.Stage != QuestStage.Crystal) return;
            StartCoroutine(ShotLater("ending-vision", 6.5f));
            StartCoroutine(ShotLater("ending-stair-door", 10.5f));
        }

        private IEnumerator ShotLater(string name, float seconds)
        {
            yield return new WaitForSecondsRealtime(seconds);
            Shot(name);
        }

        private double Clock => Time.unscaledTime - startedAt;

        // ---------------------------------------------------------------- the stream: heartbeat and wand pose

        private void Update()
        {
            float now = Time.unscaledTime;
            if (now >= nextStatus)
            {
                nextStatus = now + 1f;
                lastStatusAt = now;
                Send(QuestDatagrams.Status(++seq, Clock, sensor, sensor == "unavailable" ? 0f : 30f, playerThere, WandInput.ProtocolVersion));
            }
            if (follow != null) pointer = follow();
            if (FakeRun) FakeUpdate();
            // The bridge sends wand poses only while a player is there and the sensor delivers frames.
            if (now >= nextWand && playerThere && sensor != "unavailable")
            {
                nextWand = now + 1f / Mathf.Max(1f, wandRate);
                SendWand(now);
            }
            WatchConnection(now);
        }

        // The game should never lose this stand-in bridge (a heartbeat every second, WandInput waits 2 s). If it
        // does, say so with the timing: automation then knows a fake-input blip was the machine, not the quest.
        private void WatchConnection(float now)
        {
            bool connected = wand.IsConnected;
            if (connected == wandConnected) return;
            wandConnected = connected;
            if (connected || now - startedAt < 3f) return;
            WandReceiver r = wand.Receiver;
            Debug.LogWarning(string.Format(CultureInfo.InvariantCulture,
                "[Quest] AUTOPILOT: WandInput lost the stand-in bridge ({0:0.00} s since the last heartbeat, last frame {1:0.000} s; " +
                "receiver: port {2}, listening {3}, {4} messages, {5} malformed, last one {6:0.00} s ago; sent {7})",
                now - lastStatusAt, Time.unscaledDeltaTime, r.Port, r.IsListening, r.MessageCount, r.MalformedCount, r.SecondsSinceLastMessage, seq));
        }

        private void SendWand(float now)
        {
            Vector3 position = HandPose(pointer) + offset;
            Vector2 screen = ScreenOf(position);
            Vector3 direction = (position - Pivot).normalized;
            if (lastSentAt >= 0f && now > lastSentAt)
            {
                float raw = Vector3.Distance(position, lastPosition) / (now - lastSentAt);
                // Light smoothing, like the bridge: 0.3 per pose at its 30 poses a second, on the clock, so a low frame
                // rate (fewer poses: a recording at 15 fps) smooths over the same time (integration fix, b2w:integrate).
                speed = Mathf.Lerp(speed, raw, 1f - Mathf.Pow(0.7f, (now - lastSentAt) * 30f));
            }
            lastPosition = position;
            lastSentAt = now;
            Send(QuestDatagrams.Wand(++seq, Clock, true, position, direction, screen, speed));
        }

        /// <summary>The tip position (game space metres) that WandBridge maps onto this viewport point.</summary>
        public static Vector3 HandPose(Vector2 viewport)
        {
            return new Vector3(Mathf.Lerp(MinX, MaxX, viewport.x), Mathf.Lerp(MinY, MaxY, viewport.y), HandZ);
        }

        /// <summary>The viewport point WandBridge sends for a tip position.</summary>
        public static Vector2 ScreenOf(Vector3 position)
        {
            return new Vector2(Mathf.Clamp01((position.x - MinX) / (MaxX - MinX)), Mathf.Clamp01((position.y - MinY) / (MaxY - MinY)));
        }

        private void Send(string json)
        {
            if (udp == null) return;
            try
            {
                byte[] bytes = Encoding.UTF8.GetBytes(json);
                udp.Send(bytes, bytes.Length, receiver);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Quest] AUTOPILOT send failed: " + e.Message);
            }
        }

        // ---------------------------------------------------------------- the playthrough

        private bool Mistakes => QuestCommandLine.AutopilotMistakes;
        private bool TroubleRun => QuestCommandLine.AutopilotTrouble;
        private bool StuckRun => QuestCommandLine.AutopilotStuck;

        /// <summary>The phases in which a stage's target is live (or was just solved by a kept cast): the autopilot acts then.</summary>
        private bool Live(QuestStage stage)
        {
            if (events.Stage != stage) return false;
            QuestPhase p = director.Phase;
            return p == QuestPhase.Aiming || p == QuestPhase.Window || p == QuestPhase.Steering || p == QuestPhase.Succeeding || p == QuestPhase.Placing;
        }

        private IEnumerator Play()
        {
            // The run's stages in order (the director's list for this length; -quest-start-act cuts it), played by their kind.
            yield return new WaitUntil(() => director.RunStages.Length > 0);
            if (director.Phase == QuestPhase.Title) yield return Title();
            QuestStage[] run = director.RunStages;
            for (int i = 0; i < run.Length; i++)
            {
                QuestStage stage = run[i];
                QuestStageEntry row = events.spells.Stage(stage);
                bool carry = row != null && row.kind == QuestStageKind.Carry;
                bool last = i == run.Length - 1;
                if (row != null && row.kind == QuestStageKind.Code)
                {
                    // The code door begins with the code showing (keys count from then on, also during the walk).
                    yield return CodeDoor(stage);
                    continue;
                }
                // Arrived (a spell cast just before arriving may already have solved it: Succeeding); back from the box
                // (Waiting), a boss reaction (Reacting) and a jump are over.
                yield return new WaitUntil(() => Live(stage));
                float liveAt = Time.unscaledTime;
                float delay = QuestCommandLine.AutopilotDelay;
                if (row != null && row.kind == QuestStageKind.Attack)
                {
                    yield return AttackStage(stage, row);
                    yield return GlideTo(() => Rest, 0.9f);
                    if (!last)
                    {
                        yield return WaitFor(() => director.Phase != QuestPhase.Succeeding, 15f);
                        Shot("after-" + stage);
                    }
                    continue;
                }
                // (A stuck player who shows the help by misses acts at once: at a fifth of the help times the time
                // ladder would otherwise bring every level before the first miss.)
                bool atOnce = StuckRun && StuckByMisses(stage, row);
                if (!atOnce) yield return new WaitForSecondsRealtime(delay * 0.5f);
                Shot("stage-" + stage);
                if (!atOnce) yield return new WaitForSecondsRealtime(delay * 0.5f);

                QuestSpellEntry entry = events.spells.ForStage(stage);
                if (StuckRun)
                {
                    // A player who cannot do the gestures (rule 7): every help level shows, nothing solves the step,
                    // and an operator presses Enter a fixed time after its highest help level.
                    yield return Stuck(stage, row, liveAt);
                }
                else
                {
                    if (Mistakes) yield return MistakesAt(stage, entry);
                    if (TroubleRun) yield return TroubleAt(stage);
                    // Aim and cast until the obstacle is solved; after four tries the operator's Enter, so the run always ends.
                    for (int attempt = 1; director.Phase == QuestPhase.Aiming && events.Stage == stage; attempt++)
                    {
                        if (attempt > 4)
                        {
                            Debug.LogWarning("[Quest] AUTOPILOT: four casts did not solve " + stage + ", pressing Enter");
                            director.Skip();
                            break;
                        }
                        yield return GlideTo(TargetPoint, aimSeconds);
                        follow = TargetPoint;       // a moving target (the dragon's chest) is followed while the gesture is drawn
                        yield return new WaitForSecondsRealtime(holdSeconds);
                        if (attempt == 1) Shot("aim-" + stage);
                        yield return Gesture(entry.gesture);
                        follow = null;
                        yield return WaitFor(() => director.Phase != QuestPhase.Aiming, 3f);
                    }
                }
                // The hand goes back to rest while the effect plays.
                Coroutine rest = StartCoroutine(GlideTo(() => Rest, 0.9f));
                yield return new WaitForSecondsRealtime(0.6f);
                Shot("spell-" + stage);
                yield return rest;

                if (carry) yield return SteerCarry(StuckRun);
                else if (!last)
                {
                    // The obstacle solved, the moment before the camera moves on (the last one ends in the victory).
                    yield return WaitFor(() => director.Phase != QuestPhase.Succeeding, 10f);
                    Shot("after-" + stage);
                }
            }

            yield return new WaitUntil(() => director.Phase == QuestPhase.Victory);
            yield return new WaitForSecondsRealtime(3f);
            Shot("victory");
            yield return new WaitForSecondsRealtime(Mathf.Max(0f, quitAfterVictorySeconds - 3f));
            Debug.Log("[Quest] AUTOPILOT DONE");
            if (!QuestCommandLine.AutopilotLoop) Application.Quit();     // the editor ignores this
        }

        // ---------------------------------------------------------------- the title screen (QuestDirector.Title.cs)

        /// <summary>
        /// The title: on the mark from the start, ready after 1 s, stands ready, then the circle (the stuck player: a
        /// gesture that fails, then the operator's Enter). If the circle did not start it, Enter, so the run goes on.
        /// </summary>
        private IEnumerator Title()
        {
            if (director.TitleDemo)
            {
                Debug.Log("[Title] AUTOPILOT: -quest-title-demo keeps the title: nothing to play");
                yield break;
            }
            Debug.Log("[Title] AUTOPILOT: on the mark, waiting for the title's ready");
            yield return WaitFor(() => events.TitlePlayerIsReady || director.Phase != QuestPhase.Title, 20f);
            if (director.Phase != QuestPhase.Title) yield break;
            if (!events.TitlePlayerIsReady) Debug.LogWarning("[Title] AUTOPILOT: not ready after 20 s: the circle all the same");
            yield return new WaitForSecondsRealtime(titleReadySeconds);
            // A player listens to the Keeper's greeting before drawing (at most 15 s).
            yield return WaitFor(() => !events.NarratorSpeaking || director.Phase != QuestPhase.Title, 15f);
            yield return new WaitForSecondsRealtime(0.5f);
            Shot("title-ready");
            yield return GlideTo(() => new Vector2(0.5f, 0.5f), 0.5f);
            string gesture = QuestStageRows.TitleGesture;      // the title's rune circle (not a spell)
            if (StuckRun)
            {
                Debug.Log("[Title] AUTOPILOT stuck: the circle fails");
                yield return Gesture("", gesture);
                yield return new WaitForSecondsRealtime(2f);
                if (director.Phase == QuestPhase.Title && !TitleStarted())
                {
                    Debug.Log("[Title] AUTOPILOT stuck: Enter as the operator");
                    director.Skip();
                }
            }
            else
            {
                Debug.Log("[Title] AUTOPILOT: drawing the " + gesture);
                yield return Gesture(gesture);
                yield return WaitFor(() => TitleStarted() || director.Phase != QuestPhase.Title, 3f);
                if (director.Phase == QuestPhase.Title && !TitleStarted())
                {
                    Debug.LogWarning("[Title] AUTOPILOT: the " + gesture + " did not start the title: Enter as the operator");
                    director.Skip();
                }
            }
            yield return GlideTo(() => Rest, 0.9f);
            // The prologue (the Keeper's five lines) and the dive: the player listens and watches.
            yield return new WaitUntil(() => director.Phase != QuestPhase.Title);
        }

        /// <summary>True once the title has started: the prologue or the dive (or later).</summary>
        private bool TitleStarted() => director.TitleFlow != null && director.TitleFlow.Current != QuestTitleFlow.State.Waiting &&
                                       director.TitleFlow.Current != QuestTitleFlow.State.Ready;

        // ---------------------------------------------------------------- the code door (3.2)

        /// <summary>
        /// The code door, from the moment the code shows: the player walks to the box, types (injected KEY lines) and
        /// comes back; the mistakes, trouble and stuck runs as the class comment says. A real box (the fake box,
        /// -quest-keypad on) types by itself. Without a usable keypad (or once the box is unplugged) the door stays shut
        /// (THE PLAYER DOES IT): 30 s later the code is typed on the computer's keyboard (rule 7).
        /// </summary>
        private IEnumerator CodeDoor(QuestStage stage)
        {
            yield return new WaitUntil(() => events.Code.Length > 0);
            string code = events.Code;
            float shownAt = Time.unscaledTime;
            bool sim = keypad != null && keypad.Mode == "sim";
            int typed = 0;
            if (TroubleRun && sim)
            {
                // Two digits typed during the camera's walk to the door: they fill the slots (keys count from CodeShown).
                yield return WaitFor(() => director.Phase == QuestPhase.Travelling, 6f);
                yield return new WaitForSecondsRealtime(0.6f);
                Debug.Log("[Quest] AUTOPILOT trouble: typing two digits during the walk");
                yield return Type(code.Substring(0, 2));
                typed = 2;
            }
            yield return new WaitUntil(() => director.Phase == QuestPhase.Code || (events.Stage == stage && director.Phase != QuestPhase.Travelling) ||
                                             director.CodeDoorHow.Length > 0);
            Shot("stage-" + stage);
            if (!sim)
            {
                if (StuckRun) yield return StuckKeyboardDoor(stage, code, shownAt);
                else yield return NoKeypadDoor(code, shownAt);
                yield break;
            }
            yield return new WaitForSecondsRealtime(1f);
            yield return Away(true);
            yield return new WaitForSecondsRealtime(1f);
            Shot("code-away");
            if (Mistakes)
            {
                yield return Type(WrongCode(code));
                yield return new WaitForSecondsRealtime(1f);
                yield return Type(code.Substring(0, 2) + "*");
                yield return new WaitForSecondsRealtime(0.8f);
                yield return Type(code);
            }
            else if (StuckRun)
            {
                // Two wrong codes: the help comes (the box shows the code too). The door stays shut (it never opens by
                // itself); a fixed time after the help an operator presses Enter (rule 7).
                yield return Type(WrongCode(code));
                yield return new WaitForSecondsRealtime(1f);
                yield return Type(WrongCode(code, 1));
                yield return new WaitForSecondsRealtime(1f);
                Shot("code-help");
                yield return WaitFor(() => director.CodeDoorHow.Length > 0 || director.StuckSkipDue, 120f);
                if (director.CodeDoorHow.Length == 0) StuckEnter(stage, shownAt, "the code door");
            }
            else if (TroubleRun)
            {
                // Two round trips of 12 s away, 50 s away in all (no restart may come), then the last two digits.
                float awaySince = Time.unscaledTime;
                yield return new WaitForSecondsRealtime(11f);
                yield return Away(false);
                yield return new WaitForSecondsRealtime(3f);
                yield return Away(true);
                float trip = Time.unscaledTime;
                yield return new WaitForSecondsRealtime(12f);
                yield return Away(false);
                yield return new WaitForSecondsRealtime(3f);
                yield return Away(true);
                float awayFor = (trip - awaySince) - 3f + 12f;
                yield return new WaitForSecondsRealtime(Mathf.Max(1f, 50f - awayFor));
                Shot("code-trouble-long-away");
                yield return Type(code.Substring(typed));
            }
            else
            {
                yield return Type(code.Substring(0, 2));
                Shot("code-two-keys");
                yield return Type(code.Substring(2));
            }
            yield return new WaitForSecondsRealtime(0.4f);
            Shot("code-typed");
            yield return new WaitForSecondsRealtime(3.6f);
            yield return Away(false);
        }

        /// <summary>
        /// The code door with the box's own keypad (-quest-keypad on: the fake box types) or with none (-quest-keypad off,
        /// a basic box, no board). Without a usable keypad, or once the board drops, the door must stay shut: the
        /// player (here the autopilot) types the code on the computer's keyboard noKeypadWaitSeconds after the code
        /// showed or the board dropped, after a Backspace that clears what the box typed. A box that never types the
        /// code gets the keyboard too after boxWaitSeconds, so the run always goes on.
        /// </summary>
        private IEnumerator NoKeypadDoor(string code, float shownAt)
        {
            string mode = keypad != null ? keypad.Mode : "none";
            Debug.Log("[Quest] AUTOPILOT: keypad " + mode + (mode == "box" ? ": the box types; waiting for the door" : ": waiting " +
                      (FakeRun ? 1.5f : noKeypadWaitSeconds).ToString("0.#", CultureInfo.InvariantCulture) + " s, then typing the code on the keyboard"));
            float noneSince = mode == "none" ? shownAt : float.PositiveInfinity;
            while (director.CodeDoorHow.Length == 0)
            {
                float now = Time.unscaledTime;
                if (keypad != null && keypad.Mode == "none" && noneSince == float.PositiveInfinity)
                {
                    noneSince = now;
                    Debug.Log("[Quest] AUTOPILOT: the box is gone (keypad none): the door must stay shut; the keyboard in " +
                              noKeypadWaitSeconds.ToString("0", CultureInfo.InvariantCulture) + " s");
                }
                // (A fake-mode tester has no box: the keyboard at once.)
                bool keyboard = now - noneSince >= (FakeRun ? 1.5f : noKeypadWaitSeconds) || now - shownAt >= boxWaitSeconds;
                if (keyboard && keypad != null && keypad.Active)
                {
                    Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] AUTOPILOT: the door is still shut {0:0} s after the code showed: typing it on the keyboard",
                                            now - shownAt));
                    Shot("code-still-shut");
                    yield return FakeRun ? FakeTypeKeyboard("\b" + code) : TypeKeyboard("\b" + code);
                    yield return WaitFor(() => director.CodeDoorHow.Length > 0, 3f);
                    if (director.CodeDoorHow.Length == 0)
                    {
                        Debug.LogWarning("[Quest] AUTOPILOT: the keyboard did not open the code door, pressing Enter");
                        director.Skip();
                    }
                    yield break;
                }
                yield return null;
            }
        }

        /// <summary>
        /// The stuck run without the simulated keypad (-quest-keypad off, a basic box, no board): as with one, two wrong
        /// codes (here on the computer's keyboard), the code's help, then the operator's Enter a fixed time after it
        /// (rule 7, QuestDirector.StuckSkipDue); the right code is never typed, so the door opens "(skip)" (polish,
        /// 22 Nov: it typed the right code on the keyboard after 30 s, code=keyboard).
        /// </summary>
        private IEnumerator StuckKeyboardDoor(QuestStage stage, string code, float shownAt)
        {
            Debug.Log("[Quest] AUTOPILOT stuck: keypad " + (keypad != null ? keypad.Mode : "none") +
                      ": two wrong codes on the keyboard, the help, then Enter as the operator");
            yield return new WaitForSecondsRealtime(1f);
            yield return TypeKeyboard("\b" + WrongCode(code));
            yield return new WaitForSecondsRealtime(1f);
            yield return TypeKeyboard(WrongCode(code, 1));
            yield return new WaitForSecondsRealtime(1f);
            Shot("code-help");
            yield return WaitFor(() => director.CodeDoorHow.Length > 0 || director.StuckSkipDue, 120f);
            if (director.CodeDoorHow.Length == 0) StuckEnter(stage, shownAt, "the code door");
        }

        /// <summary>Keys on the box, 0.5 s apart (QuestKeypad.Inject: the same path as the board's KEY lines).</summary>
        private IEnumerator Type(string keys)
        {
            foreach (char key in keys)
            {
                if (keypad != null) keypad.Inject("KEY " + key);
                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        /// <summary>Keys on the computer's keyboard, 0.5 s apart ('\b' = Backspace): QuestKeypad.Keyboard, the path QuestKeys takes.</summary>
        private IEnumerator TypeKeyboard(string keys)
        {
            foreach (char key in keys)
            {
                if (keypad != null) keypad.Keyboard(key);
                yield return new WaitForSecondsRealtime(0.5f);
            }
        }

        /// <summary>A code that is not the right one: the digit at 'index' changed (so two wrong tries differ from each other too).</summary>
        private static string WrongCode(string code, int index = 0)
        {
            if (string.IsNullOrEmpty(code) || index >= code.Length) return "5555";
            char[] digits = code.ToCharArray();
            digits[index] = digits[index] == '9' ? '8' : (char)(digits[index] + 1);
            return new string(digits);
        }

        /// <summary>The player walks off to the box (away) or comes back: player present=false / true, no wand poses while away.</summary>
        private IEnumerator Away(bool away)
        {
            playerThere = !away;
            Send(QuestDatagrams.Player(++seq, Clock, !away, "autopilot"));
            Debug.Log("[Quest] AUTOPILOT: the player " + (away ? "walks to the box" : "is back on the mark"));
            yield return null;
        }

        // ---------------------------------------------------------------- an attack stage (2.4, 3.4, 5.1, 5.3)

        /// <summary>The attacks of a stage (the young dragon's fireballs, the breath, the dive), answered (or not) by the run's variant, until it is done.</summary>
        private IEnumerator AttackStage(QuestStage stage, QuestStageEntry row)
        {
            QuestStepEntry first = row.Step(0);
            QuestAttackKind kind = first != null ? first.attack : QuestAttackKind.Fireball;
            if (dragon == null)
            {
                yield return WaitFor(() => director.Phase != QuestPhase.Window, 60f);
                yield break;
            }
            if (StuckRun) { yield return StuckAttack(stage, row); yield break; }
            if (row.act >= 3 && row.usesDragon) { yield return BossStage(stage, row); yield break; }     // the long fight (QuestAutopilot.Fight.cs)
            if (kind == QuestAttackKind.Dive) { yield return DiveStage(stage); yield break; }

            QuestSpellEntry shield = events.spells.ForStep(stage, 0);
            string answer = shield != null ? shield.gesture : "circle";
            bool young = kind == QuestAttackKind.Fireball;
            // The result after the launch: in flight (the fireball 0.4 s, 3.4); 0.3 s after the fire starts (the breath, 5.1).
            float afterLaunch = kind == QuestAttackKind.Breath ? 0.3f : 0.4f;
            string what = young ? "fireball" : "breath";
            // The young dragon rests (Idle) before its first wind-up; the big one may rear at once (5.0: phase 1 goes live as it rears).
            yield return WaitFor(() => dragon.State == QuestDragonState.Idle || dragon.State == QuestDragonState.WindUp || director.Phase != QuestPhase.Window, 15f);
            Shot(young ? "dragon-landed" : "boss-landed");
            int attack = 0;
            while (director.Phase == QuestPhase.Window && events.Stage == stage)
            {
                if (TroubleRun && young && attack == 1)
                {
                    // Kept: recognized 1.2 s before the second wind-up; it turns the fireball back 0.5 s after the launch.
                    yield return WaitFor(() => dragon.SecondsToWindUp <= 1.2f + gestureSeconds || director.Phase != QuestPhase.Window, 15f);
                    if (director.Phase != QuestPhase.Window) break;
                    Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] AUTOPILOT trouble: a {0} recognized {1:0.0} s before the wind-up", answer,
                                            dragon.SecondsToWindUp - gestureSeconds));
                    yield return Gesture(answer);
                }
                yield return WaitFor(() => dragon.State == QuestDragonState.WindUp || director.Phase != QuestPhase.Window, 30f);
                if (director.Phase != QuestPhase.Window) break;
                attack++;
                if (attack == 1) Shot(what + "-windup");
                float result = dragon.SecondsToLaunch + afterLaunch;
                if (Mistakes && attack == 1)
                {
                    // Let through: the fire reaches the ward (a ward hit).
                    yield return WaitFor(() => dragon.State == QuestDragonState.Attacking, 5f);
                    yield return new WaitForSecondsRealtime(0.8f);
                    Shot(what + "-in-flight");
                    yield return WaitFor(() => dragon.State != QuestDragonState.Attacking || director.Phase != QuestPhase.Window, 15f);
                    Shot(what + "-ward-hit");
                    continue;
                }
                if (Mistakes && young && attack == 2)
                {
                    // A wrong spell in the window (a miss), then the Shield while the fireball still flies.
                    yield return Gesture("zigzag", "", result);
                    yield return new WaitForSecondsRealtime(0.2f);
                    yield return Gesture(answer);
                }
                else if (TroubleRun && young && attack == 1)
                {
                    // Held: the gesture starts in flight and its result comes 1.5 s after the fireball would have landed.
                    yield return WaitFor(() => dragon.State == QuestDragonState.Attacking, 5f);
                    float land = dragon.SecondsToLand;
                    yield return new WaitForSecondsRealtime(Mathf.Max(0.2f, land - 2.5f));
                    Debug.Log("[Quest] AUTOPILOT trouble: a gesture whose result comes 1.5 s after the fireball would have landed");
                    yield return Gesture(answer, "", Mathf.Max(0.5f, dragon.SecondsToLand) + 1.5f);
                }
                else if (TroubleRun && young && attack == 2)
                {
                    // The kept one answered it already: wait for the fireball to be turned back.
                }
                else
                {
                    // Begun at the wind-up's cue, its result in flight.
                    yield return Gesture(answer, "", result);
                }
                yield return new WaitForSecondsRealtime(0.15f);
                if (attack <= 2) Shot(what + "-answer-" + attack);
                yield return WaitFor(() => (dragon.State != QuestDragonState.Attacking && dragon.State != QuestDragonState.WindUp) || director.Phase != QuestPhase.Window, 15f);
            }
            if (young)
            {
                yield return WaitFor(() => dragon.State == QuestDragonState.Fleeing || !dragon.Playing, 5f);
                Shot("dragon-flees");
            }
            else
            {
                yield return WaitFor(() => dragon.State == QuestDragonState.Stunned, 3f);
                Shot("boss-stunned");
            }
        }

        /// <summary>
        /// The dive (5.3): the dragon takes off, circles (Hover), banks (the wind-up) and dives; the thrust begins 1.0 s
        /// into the dive with the pointer following its head. Mistakes: the first thrust more than 4 m beside it
        /// (OffTarget; it pulls up and dives again). Trouble: a circle in the first dive (the brief shield and its
        /// hint), then a thrust recognized in the last second of the next Hover (kept, judged at the dive).
        /// </summary>
        private IEnumerator DiveStage(QuestStage stage)
        {
            QuestSpellEntry ignite = events.spells.ForStep(stage, 0);
            QuestSpellEntry shield = events.spells.For(QuestSpell.Shield);
            string thrust = ignite != null ? ignite.gesture : "thrust";
            QuestStageEntry row = events.spells.Stage(stage);
            int dive = 0;
            bool kept = false;
            while (director.Phase == QuestPhase.Window && events.Stage == stage)
            {
                if (TroubleRun && dive == 1 && !kept)
                {
                    // A thrust recognized in the last second of the next Hover: kept, judged when the dive's window opens.
                    yield return WaitFor(() => dragon.State == QuestDragonState.Circling || dragon.State == QuestDragonState.WindUp ||
                                               dragon.State == QuestDragonState.Diving || director.Phase != QuestPhase.Window, 20f);
                    if (director.Phase != QuestPhase.Window) break;
                    kept = true;
                    if (dragon.State != QuestDragonState.Circling)
                    {
                        Debug.LogWarning("[Quest] AUTOPILOT trouble: no second circling to keep a thrust in (" + dragon.State + ")");
                        kept = false;
                    }
                }
                if (TroubleRun && dive == 1 && kept && dragon.State == QuestDragonState.Circling)
                {
                    float circleEnd = Time.unscaledTime + (row != null && row.circleSeconds > 0f ? row.circleSeconds : 4f);
                    float toWindUp = dragon.SecondsToWindUp;
                    if (toWindUp < float.PositiveInfinity && toWindUp > 0f) circleEnd = Time.unscaledTime + toWindUp;
                    yield return GlideTo(HeadPoint, 0.8f);
                    follow = HeadPoint;
                    float begin = circleEnd - 0.6f - gestureSeconds;
                    yield return WaitFor(() => Time.unscaledTime >= begin || dragon.State != QuestDragonState.Circling, 10f);
                    Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] AUTOPILOT trouble: kept for the dive: a {0} recognized {1:0.0} s before its wind-up",
                                            thrust, Mathf.Max(0f, circleEnd - Time.unscaledTime - gestureSeconds)));
                    yield return Gesture(thrust);
                    follow = null;
                }
                yield return WaitFor(() => dragon.State == QuestDragonState.Circling || dragon.State == QuestDragonState.WindUp ||
                                           dragon.State == QuestDragonState.Diving || director.Phase != QuestPhase.Window, 20f);
                if (director.Phase != QuestPhase.Window) break;
                if (dive == 0) Shot("dive-circling");
                yield return WaitFor(() => dragon.State == QuestDragonState.Diving || director.Phase != QuestPhase.Window, 20f);
                if (director.Phase != QuestPhase.Window) break;
                dive++;
                yield return GlideTo(HeadPoint, 0.5f);
                follow = HeadPoint;
                yield return new WaitForSecondsRealtime(0.5f);
                if (dive == 1) Shot("dive-diving");
                if (Mistakes && dive == 1)
                {
                    // More than 4 m beside the dragon: OffTarget, and the dive pulls up.
                    follow = () => Beside(HeadPoint());
                    yield return GlideTo(() => Beside(HeadPoint()), 0.25f);
                    Debug.Log("[Quest] AUTOPILOT mistakes: a thrust far beside the diving dragon");
                    yield return Gesture(thrust);
                }
                else if (TroubleRun && dive == 1)
                {
                    // The Shield's gesture in the dive: a brief shield that does not stop it, and its hint.
                    yield return Gesture(shield != null ? shield.gesture : "circle");
                }
                else if (!(TroubleRun && kept))
                {
                    yield return Gesture(thrust);
                }
                yield return new WaitForSecondsRealtime(0.15f);
                Shot("dive-answer-" + dive);
                yield return WaitFor(() => dragon.State != QuestDragonState.Diving || director.Phase != QuestPhase.Window, 8f);
                follow = null;
                if (dragon.State == QuestDragonState.PullingUp) Shot("dive-pull-up-" + dive);
                if (dive > 4)
                {
                    Debug.LogWarning("[Quest] AUTOPILOT: four dives did not end " + stage + ", pressing Enter");
                    director.Skip();
                    break;
                }
            }
            follow = null;
            yield return WaitFor(() => dragon.State == QuestDragonState.Crashing, 3f);
            Shot("dive-crash");
        }

        /// <summary>The live target's aim point on screen (the dragon's head as it dives).</summary>
        private Vector2 HeadPoint()
        {
            QuestTarget target = director.StepTarget != null ? director.StepTarget : level.TargetFor(events.Stage);
            return target != null ? Viewport(target.AimPoint) : new Vector2(0.5f, 0.5f);
        }

        /// <summary>
        /// The carried object (the plank, the key) follows the pointer: bring it over its slot and hold until it is
        /// placed ('rough': only near it). Nothing places it but the player (THE PLAYER DOES IT): the drop zone grows,
        /// that is all. Trouble: halfway over, the player is lost for 5 s; back, they bring it in.
        /// </summary>
        private IEnumerator SteerCarry(bool rough)
        {
            // Rough or trouble: the hand is over on the object's side when it is grabbed, so the object does not
            // pass through its zone on the way in (a hand straight ahead puts it right over the slot).
            if (rough || TroubleRun) yield return GlideTo(() => new Vector2(0.3f, 0.55f), 0.6f);
            yield return WaitFor(() => director.Phase != QuestPhase.Succeeding, 10f);
            PlankController carrier = director.plank != null ? director.plank : plank;     // the key's carrier at the gate (QuestDirector.Flow)
            string what = events.Stage == QuestStage.GateKey ? "key" : "plank";
            yield return new WaitForSecondsRealtime(0.8f);
            Shot(what + "-grabbed");
            if (TroubleRun)
            {
                // Halfway over, the Kinect loses the player for 5 s; back, they bring it into the zone.
                if (carrier != null)
                {
                    Vector2 partway = Vector2.Lerp(pointer, Viewport(carrier.SnapPoint), 0.3f);
                    yield return GlideTo(() => partway, steerSeconds * 0.5f);
                }
                yield return PlayerAway(5f);
                Shot("trouble-" + what + "-waits");
                if (carrier != null && director.Phase == QuestPhase.Steering) yield return GlideTo(() => Viewport(carrier.SnapPoint), steerSeconds);
            }
            else if (carrier != null && rough)
            {
                // Where the critic's player stopped: on the left part of the outline, a bit high (0.09 screen
                // heights from the snap point). The object must snap there without help.
                float grabbed = Time.unscaledTime;
                yield return GlideTo(() => Viewport(carrier.SnapPoint) + new Vector2(-0.045f, 0.05f), steerSeconds);
                yield return WaitFor(() => carrier.InSnapZone, 4f);
                Shot(what + "-in-zone");
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] AUTOPILOT: rough steering, the {0} is {1} the zone {2:0.0} s after the grab",
                                        what, carrier.InSnapZone ? "in" : "NOT in", Time.unscaledTime - grabbed));
            }
            else if (carrier != null)
            {
                yield return GlideTo(() => Viewport(carrier.SnapPoint), steerSeconds);
            }
            // Held in its zone it snaps after a moment; a rough hand gets there as the zone grows. Never by itself: if it
            // is still not placed, the hand goes right over the slot, and in the end the operator presses Enter.
            yield return WaitFor(() => director.Phase != QuestPhase.Steering, 12f);
            if (director.Phase == QuestPhase.Steering && carrier != null)
            {
                Debug.Log("[Quest] AUTOPILOT: the " + what + " is not placed yet: bringing it right over its slot");
                yield return GlideTo(() => Viewport(carrier.SnapPoint), 1f);
                yield return WaitFor(() => director.Phase != QuestPhase.Steering, 8f);
            }
            if (director.Phase == QuestPhase.Steering)
            {
                Debug.LogWarning("[Quest] AUTOPILOT: the " + what + " could not be placed, pressing Enter");
                director.Skip();
            }
            yield return new WaitForSecondsRealtime(0.5f);
            Shot(what + "-placed");
            yield return GlideTo(() => Rest, 0.9f);
        }

        // ---------------------------------------------------------------- the stuck run (THE PLAYER DOES IT, rule 7)

        /// <summary>The operator's Enter for a stuck player, with the evidence that nothing solved the step before it.</summary>
        private void StuckEnter(QuestStage stage, float from, string what)
        {
            string help = director.Phase == QuestPhase.Code ? (keypad != null && keypad.HelpShown ? "the code's help" : "no help yet")
                        : director.Phase == QuestPhase.Steering ? "the widest drop zone" : "help " + director.Help;
            Debug.Log(string.Format(CultureInfo.InvariantCulture,
                "[Quest] AUTOPILOT stuck: {0} still waits after {1:0.0} s at {2} (nothing solved it): Enter as the operator",
                what, Time.unscaledTime - from, help));
            Shot("stuck-enter-" + stage);
            director.Skip();
        }

        /// <summary>
        /// -quest-autopilot-stuck at a Single or Carry stage: a player whose gestures fail. Some stages show the help
        /// by misses (gestures the bridge does not recognize), the others by time; then the step waits (nothing solves
        /// it) until the operator's Enter, once the step has been at its highest help for StuckEnterSeconds x 0.2
        /// (QuestDirector.StuckSkipDue; when the top comes by time: (TopHelpSeconds + StuckEnterSeconds) x 0.2 after the
        /// stage went live). A carry is then steered roughly.
        /// </summary>
        /// <summary>The stuck run's stages that show their help by misses (the rest show it by time; the attack stages by unanswered attacks).</summary>
        private bool StuckByMisses(QuestStage stage, QuestStageEntry row)
        {
            // The row's help for this length: short's crystal keeps today's help by time only (shortHelp, 2.2).
            QuestHelpSet help = row != null ? row.Help(director.Length) : null;
            return help != null && help.missThresholds != null && help.missThresholds.Length > 0 && help.missThresholds[0] >= 0 &&
                   (stage == QuestStage.Crystal || stage == QuestStage.GateKey || stage == QuestStage.DragonPortcullis);
        }

        private IEnumerator Stuck(QuestStage stage, QuestStageEntry row, float liveAt)
        {
            if (director.Phase != QuestPhase.Aiming) yield break;
            bool byMisses = StuckByMisses(stage, row);
            if (byMisses)
            {
                // Misses at once, before the time ladder (x 0.2) gets there: gestures read as the wrong spell (reported
                // at once; an unknown one waits for the wand to rest). The crystal: one (Hint and AimAnywhere after 1
                // miss, 2.2); the key and the portcullis: two (Hint after 1, AimAnywhere after 2).
                QuestSpellEntry needed = events.spells.ForStage(stage);
                string wrongA = needed != null && needed.gesture == "zigzag" ? "thrust" : "zigzag";
                string wrongB = needed != null && needed.gesture == "thrust" ? "swipe_up" : "thrust";
                yield return GlideTo(TargetPoint, 0.4f);
                int casts = stage == QuestStage.Crystal ? 1 : 2;
                for (int k = 0; k < casts && director.Phase == QuestPhase.Aiming; k++)
                {
                    yield return Gesture(k == 0 ? wrongA : wrongB);
                    yield return new WaitForSecondsRealtime(0.15f);
                }
                yield return GlideTo(() => Rest, 0.9f);
                yield return WaitFor(() => director.Help >= QuestHelp.Hint, 3f);
                yield return new WaitForSecondsRealtime(0.5f);
                Shot("stuck-" + stage + "-after-misses");
                Debug.Log("[Quest] AUTOPILOT stuck: " + stage + " after " + director.StepMisses + " miss(es): help " + director.Help);
            }
            else if (stage == QuestStage.Lantern)
            {
                // Two gestures the bridge does not know: the hold-the-wand hint (Act I counts no misses: its help comes by time).
                yield return GlideTo(TargetPoint, aimSeconds);
                for (int k = 0; k < 2 && director.Phase == QuestPhase.Aiming; k++)
                {
                    yield return new WaitForSecondsRealtime(holdSeconds);
                    yield return Gesture("");
                }
                yield return GlideTo(() => Rest, 0.9f);
            }
            yield return WaitFor(() => director.Help >= QuestHelp.Hint || director.Phase != QuestPhase.Aiming, 60f);
            Shot("stuck-hint-" + stage);
            yield return WaitFor(() => director.Help >= QuestHelp.AimAnywhere || director.Phase != QuestPhase.Aiming, 60f);
            Shot("stuck-anywhere-" + stage);
            yield return WaitFor(() => director.StuckSkipDue || director.Phase != QuestPhase.Aiming || events.Stage != stage, 120f);
            if (director.Phase == QuestPhase.Aiming && events.Stage == stage) StuckEnter(stage, liveAt, stage.ToString());
            else Debug.LogWarning("[Quest] AUTOPILOT stuck: " + stage + " ended before the operator's Enter (" + director.Phase + ")");
        }

        /// <summary>
        /// -quest-autopilot-stuck at an attack stage: no casts. Every attack ends unanswered (a miss: the help by misses),
        /// the time ladder runs from the first wind-up; nothing drives the dragon off. The operator's Enter answers each
        /// step once it has been at its highest help for StuckEnterSeconds x 0.2 (QuestDirector.StuckSkipDue).
        /// </summary>
        private IEnumerator StuckAttack(QuestStage stage, QuestStageEntry row)
        {
            // (A boss phase that opens with a plate, the armour, has no wind-up first: its plate's window is open at once.)
            yield return WaitFor(() => dragon.State == QuestDragonState.WindUp || dragon.State == QuestDragonState.Circling || director.StuckSkipDue ||
                                       (dragon.Window == QuestWindow.Flight && dragon.State != QuestDragonState.Attacking) || director.Phase != QuestPhase.Window, 30f);
            float first = Time.unscaledTime;
            int step = -1, shotStep = -1;
            while (director.Phase == QuestPhase.Window && events.Stage == stage)
            {
                step = director.StepIndex;
                yield return WaitFor(() => director.StuckSkipDue || director.Phase != QuestPhase.Window || director.StepIndex != step ||
                                           (shotStep != step && (dragon.State == QuestDragonState.Attacking || dragon.State == QuestDragonState.Diving)), 120f);
                if (director.Phase != QuestPhase.Window || events.Stage != stage) break;
                if (director.StepIndex != step) continue;
                if (!director.StuckSkipDue)
                {
                    // An unanswered attack under way: its picture, then wait on.
                    shotStep = step;
                    Shot("stuck-attack-" + stage + "-" + (step + 1));
                    continue;
                }
                StuckEnter(stage, first, stage + " step " + (step + 1));
                yield return WaitFor(() => director.StepIndex != step || director.Phase != QuestPhase.Window, 6f);
            }
        }

        /// <summary>-quest-autopilot-mistakes: show the fizzles and their hints before solving the obstacle.</summary>
        private IEnumerator MistakesAt(QuestStage stage, QuestSpellEntry entry)
        {
            switch (stage)
            {
                case QuestStage.Lantern:
                {
                    // The right target, the wrong spell: the Shield's circle (pinned, so "fizzle WrongSpell (circle) at
                    // Lantern" stays in every mistakes log, and fake-quest.ps1's key 2 there matches it).
                    QuestSpellEntry wrong = events.spells.For(QuestSpell.Shield);
                    yield return GlideTo(TargetPoint, aimSeconds);
                    yield return new WaitForSecondsRealtime(holdSeconds);
                    yield return Gesture(wrong != null ? wrong.gesture : "");
                    yield return new WaitForSecondsRealtime(0.8f);
                    Shot("fizzle-wrong-spell");
                    yield return new WaitForSecondsRealtime(2f);
                    break;
                }
                case QuestStage.Barrier:
                {
                    // The right spell, cast far beside the target.
                    yield return GlideTo(() => Beside(TargetPoint()), aimSeconds);
                    yield return new WaitForSecondsRealtime(holdSeconds);
                    yield return Gesture(entry.gesture);
                    yield return new WaitForSecondsRealtime(0.8f);
                    Shot("fizzle-off-target");
                    yield return new WaitForSecondsRealtime(2f);
                    break;
                }
                case QuestStage.Crystal:
                {
                    // Two movements the recognizer does not know: the HUD advises holding the wand still.
                    yield return GlideTo(TargetPoint, aimSeconds);
                    for (int k = 0; k < 2; k++)
                    {
                        yield return new WaitForSecondsRealtime(holdSeconds);
                        yield return Gesture("");
                    }
                    yield return new WaitForSecondsRealtime(0.8f);
                    Shot("fizzle-not-recognized");
                    yield return new WaitForSecondsRealtime(2f);
                    break;
                }
            }
        }

        /// <summary>-quest-autopilot-trouble: what the Kinect does on a bad day, before the obstacle is solved.</summary>
        private IEnumerator TroubleAt(QuestStage stage)
        {
            switch (stage)
            {
                case QuestStage.Barrier:
                case QuestStage.DragonArmour:
                {
                    // A gesture whose result datagram is lost: WandInput reports lost_tracking after 5 s by itself.
                    yield return GlideTo(TargetPoint, aimSeconds);
                    Send(QuestDatagrams.CastStart(++seq, Clock));
                    Debug.Log("[Quest] AUTOPILOT trouble: a cast_start whose result never comes");
                    yield return new WaitForSecondsRealtime(6f);
                    break;
                }
                case QuestStage.Crystal:
                {
                    // The sensor stalls: no wand poses for 3 s, the heartbeat says "unavailable".
                    Debug.Log("[Quest] AUTOPILOT trouble: the sensor stalls for 3 s");
                    sensor = "unavailable";
                    yield return new WaitForSecondsRealtime(1.5f);
                    Shot("trouble-sensor-stall");
                    yield return new WaitForSecondsRealtime(1.5f);
                    sensor = "replay";
                    yield return new WaitForSecondsRealtime(1f);
                    break;
                }
            }
        }

        /// <summary>The player is lost (player left, no wand poses) for some seconds, then found again.</summary>
        private IEnumerator PlayerAway(float seconds)
        {
            Debug.Log("[Quest] AUTOPILOT trouble: the player is gone for " + seconds.ToString("0", CultureInfo.InvariantCulture) + " s");
            playerThere = false;
            Send(QuestDatagrams.Player(++seq, Clock, false, "autopilot"));
            int before = wand.Receiver.MessageCount;
            yield return new WaitForSecondsRealtime(seconds * 0.5f);
            Shot("trouble-player-gone");
            yield return new WaitForSecondsRealtime(seconds * 0.5f);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] AUTOPILOT trouble: the receiver got {0} message(s) while the player was gone",
                                    wand.Receiver.MessageCount - before));
            playerThere = true;
            Send(QuestDatagrams.Player(++seq, Clock, true, "autopilot"));
        }

        /// <summary>
        /// cast_start, the tip's movement for gestureSeconds, then the result: spell (a known gesture) or cast_fail
        /// (gesture ""), then the hand eases back. Shapes from PROTOCOL.md: thrust 25 cm forward, circle 12 cm
        /// radius, zigzag three strokes 30 cm down, swipe up 30 cm.
        /// </summary>
        private IEnumerator Gesture(string gesture, string best = "", float seconds = -1f)
        {
            // 0 thrust, 1 circle, 2 zigzag, 3 swipe up, 8 the sideways swipe, -1 none (the HUD's icon cells)
            int shape = QuestHudAtlas.GestureCell(gesture);
            float duration = seconds > 0f ? seconds : gestureSeconds;
            if (FakeRun)
            {
                yield return FakeGesture(gesture, duration);
                yield break;
            }
            Send(QuestDatagrams.CastStart(++seq, Clock));
            float start = Time.unscaledTime;
            for (float u = 0f; u < 1f; u = (Time.unscaledTime - start) / duration)
            {
                offset = GestureOffset(shape, u);
                yield return null;
            }
            offset = GestureOffset(shape, 1f);
            if (shape >= 0) Send(QuestDatagrams.Spell(++seq, Clock, gesture, confidence, duration));
            else Send(QuestDatagrams.CastFail(++seq, Clock, "unrecognized", best, 0.35f, duration));

            Vector3 from = offset;
            start = Time.unscaledTime;
            for (float u = 0f; u < 1f; u = (Time.unscaledTime - start) / 0.5f)
            {
                offset = Vector3.Lerp(from, Vector3.zero, QuestEase.Smoothstep(u));
                yield return null;
            }
            offset = Vector3.zero;
        }

        /// <summary>Where the tip is, relative to its start, at u (0..1) of a gesture.</summary>
        public static Vector3 GestureOffset(int shape, float u)
        {
            u = Mathf.Clamp01(u);
            switch (shape)
            {
                case 0: return new Vector3(0f, 0f, 0.25f * QuestEase.Smoothstep(u / 0.7f));                     // thrust: a stab forward
                case 1:                                                                                         // circle, 12 cm radius
                {
                    float a = u * Mathf.PI * 2f;
                    return new Vector3(0.12f * (1f - Mathf.Cos(a)), 0.12f * Mathf.Sin(a), 0f);
                }
                case 2:                                                                                         // zigzag: three strokes down
                {
                    float stroke = u * 3f;
                    int k = Mathf.Min(2, Mathf.FloorToInt(stroke));
                    float f = stroke - k;
                    float x0 = k % 2 == 0 ? -0.1f : 0.1f;
                    return new Vector3(Mathf.Lerp(x0, -x0, f) + 0.1f, -0.3f * u, 0f);
                }
                case 3: return new Vector3(0f, 0.3f * QuestEase.Smoothstep(u), 0f);                             // swipe up
                case QuestHudAtlas.SwipeSide:                                                                   // sideways: 32 cm across, a flat arc
                {
                    float s = QuestEase.Smoothstep(u);
                    return new Vector3(0.32f * s, 0.04f * Mathf.Sin(s * Mathf.PI), 0f);
                }
                default: return new Vector3(0.08f * Mathf.Sin(u * Mathf.PI * 3f), 0.04f * Mathf.Sin(u * Mathf.PI), 0f);  // a vague wave
            }
        }

        // ---------------------------------------------------------------- pointer helpers

        private IEnumerator GlideTo(Func<Vector2> goal, float seconds)
        {
            Vector2 from = pointer;
            float start = Time.unscaledTime;
            for (float u = 0f; u < 1f; u = (Time.unscaledTime - start) / Mathf.Max(0.01f, seconds))
            {
                pointer = Vector2.Lerp(from, goal(), QuestEase.Smoothstep(u));
                yield return null;
            }
            pointer = goal();
        }

        private static IEnumerator WaitFor(Func<bool> condition, float timeout)
        {
            float until = Time.unscaledTime + timeout;
            while (!condition() && Time.unscaledTime < until) yield return null;
        }

        private Vector2 TargetPoint()
        {
            QuestTarget target = level.TargetFor(events.Stage);
            return target != null ? Viewport(target.AimPoint) : new Vector2(0.5f, 0.5f);
        }

        /// <summary>
        /// A UDP port nobody listens on, from PrivatePort up: two private players (say two builders testing at the
        /// same time) must not share one, or neither hears its own autopilot.
        /// </summary>
        /// <summary>The first free UDP port from 5066 on (also used by QuestKeys for -quest-ignore-bridge).</summary>
        internal static int FreePort()
        {
            for (int port = PrivatePort; port < PrivatePort + PrivatePortsTried; port++)
            {
                try
                {
                    // Probed on 127.0.0.1, where the test runs listen (QuestTestNetwork): probing on every
                    // interface would itself bring up the Windows Firewall prompt.
                    using (new UdpClient(new IPEndPoint(IPAddress.Loopback, port))) return port;
                }
                catch (SocketException)
                {
                    // in use: try the next one
                }
            }
            return PrivatePort;
        }

        private Vector2 Viewport(Vector3 world)
        {
            if (viewCamera == null) return new Vector2(0.5f, 0.5f);
            Vector3 v = viewCamera.WorldToViewportPoint(world);
            // Behind the camera or off screen: as far as the hand can reach toward it.
            if (v.z <= 0f) v = new Vector3(1f - v.x, 1f - v.y, 0f);
            return new Vector2(Mathf.Clamp(v.x, 0.03f, 0.97f), Mathf.Clamp(v.y, 0.05f, 0.95f));
        }

        /// <summary>A point well beside the target: near the screen edge on its far side.</summary>
        private static Vector2 Beside(Vector2 target)
        {
            return new Vector2(target.x < 0.5f ? 0.97f : 0.03f, Mathf.Clamp(target.y, 0.2f, 0.8f));
        }

        // ---------------------------------------------------------------- screenshots (-quest-autopilot-shots)

        private void PrepareShots()
        {
            shots = QuestCommandLine.AutopilotShots;
            if (string.IsNullOrEmpty(shots)) return;
            try
            {
                Directory.CreateDirectory(shots);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Quest] AUTOPILOT: no screenshots, cannot create " + shots + ": " + e.Message);
                shots = "";
            }
        }

        private void Shot(string name)
        {
            if (string.IsNullOrEmpty(shots)) return;
            string path = Path.Combine(shots, string.Format(CultureInfo.InvariantCulture, "{0:00}-{1}.png", ++shotCount, name));
            StartCoroutine(Capture(path));
        }

        // A beat's screenshot is rare: read the finished frame (HUD included) back at once and encode it.
        private static IEnumerator Capture(string path)
        {
            yield return new WaitForEndOfFrame();
            var picture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            try
            {
                picture.ReadPixels(new Rect(0f, 0f, Screen.width, Screen.height), 0, 0, false);
                picture.Apply(false);
                File.WriteAllBytes(path, picture.EncodeToPNG());
                Debug.Log("[Quest] shot " + path);
            }
            catch (Exception e)
            {
                Debug.LogWarning("[Quest] AUTOPILOT: screenshot " + path + " failed: " + e.Message);
            }
            finally
            {
                Destroy(picture);
            }
        }
    }
}
