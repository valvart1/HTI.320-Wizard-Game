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
    /// time for a screenshot), glides the pointer onto the target, holds, draws the gesture (cast_start, the
    /// movement, spell) and waits for the result; at the chasm it then steers the plank to the slot. Six seconds
    /// after the victory it logs "[Quest] AUTOPILOT DONE" and quits (-quest-autopilot-loop: it plays on).
    /// -quest-autopilot-mistakes first shows the fizzles and hints: a wrong spell at the lantern, two
    /// unrecognized gestures at the crystal and a cast beside the barrier.
    /// -quest-autopilot-trouble plays what the Kinect does on a bad day, to prove the game never gets stuck: the
    /// player is lost for 5 s while carrying the plank and then leaves it to its own help (it goes in by itself),
    /// a gesture's result never arrives at the barrier (WandInput gives up after 5 s), the sensor stalls for 3 s
    /// at the crystal.
    /// -quest-autopilot-stuck plays a player whose gestures do not work, to prove the help gets everyone through:
    /// the help times are cut to a fifth, the lantern is solved by a near miss, the chasm by a wrong spell once
    /// any gesture counts, the barrier by itself; the plank is steered only roughly (to the edge of its zone)
    /// and the crystal's spell is cast just before the camera arrives there.
    /// Between obstacles the hand rests 17 cm below the shoulders, where a real player's hand rests, so the
    /// screenshots show what a player sees (the wand low in the picture).
    /// -quest-autopilot-shots &lt;folder&gt; saves a screenshot of every beat there ("[Quest] shot ..." lines).
    /// Automation should follow the "[Quest] ..." lines in Player.log, not the clock.
    /// </summary>
    public class QuestAutopilot : MonoBehaviour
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
                director.stuckHintSeconds *= 0.2f;
                director.stuckAssistSeconds *= 0.2f;
                director.anyCastSeconds *= 0.2f;
                director.solveItselfSeconds *= 0.2f;
            }
            PrepareShots();
            Debug.Log("[Quest] AUTOPILOT on: playing by itself through 127.0.0.1:" + port.ToString(CultureInfo.InvariantCulture) +
                      (QuestCommandLine.AutopilotMistakes ? ", with mistakes" : "") + (QuestCommandLine.AutopilotTrouble ? ", with Kinect trouble" : "") +
                (QuestCommandLine.AutopilotStuck ? ", as a player whose gestures fail" : "") +
                      (QuestCommandLine.AutopilotLoop ? ", in a loop" : ""));
            Send(QuestDatagrams.Player(++seq, Clock, true, "autopilot"));
            Send(QuestDatagrams.Status(++seq, Clock, sensor, 30f, playerThere, WandInput.ProtocolVersion));
            nextStatus = Time.unscaledTime + 1f;
            StartCoroutine(Play());
        }

        private void OnDestroy()
        {
            if (udp != null) udp.Close();
            udp = null;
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
                speed = Mathf.Lerp(speed, raw, 0.3f);       // light smoothing, like the bridge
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

        private IEnumerator Play()
        {
            bool mistakes = QuestCommandLine.AutopilotMistakes, stuck = QuestCommandLine.AutopilotStuck;
            for (int i = 0; i < 4; i++)
            {
                var stage = (QuestStage)i;
                // Arrived (a spell cast just before arriving may already have solved it: Succeeding).
                yield return new WaitUntil(() => events.Stage == stage && director.Phase != QuestPhase.Starting && director.Phase != QuestPhase.Travelling);
                float delay = QuestCommandLine.AutopilotDelay;
                yield return new WaitForSecondsRealtime(delay * 0.5f);
                Shot("stage-" + stage);
                yield return new WaitForSecondsRealtime(delay * 0.5f);

                QuestSpellEntry entry = events.spells.ForStage(stage);
                if (mistakes) yield return Mistakes(stage, entry);
                if (QuestCommandLine.AutopilotTrouble) yield return Trouble(stage);
                if (stuck) yield return Stuck(stage);

                // Aim and cast until the obstacle is solved; after four tries skip it, so the run always ends.
                for (int attempt = 1; director.Phase == QuestPhase.Aiming && events.Stage == stage; attempt++)
                {
                    if (attempt > 4)
                    {
                        Debug.LogWarning("[Quest] AUTOPILOT: four casts did not solve " + stage + ", skipping it");
                        director.Skip();
                        break;
                    }
                    yield return GlideTo(TargetPoint, aimSeconds);
                    yield return new WaitForSecondsRealtime(holdSeconds);
                    if (attempt == 1) Shot("aim-" + stage);
                    yield return Gesture(entry.gesture);
                    yield return WaitFor(() => director.Phase != QuestPhase.Aiming, 3f);
                }
                // The hand goes back to rest while the effect plays.
                Coroutine rest = StartCoroutine(GlideTo(() => Rest, 0.9f));
                yield return new WaitForSecondsRealtime(0.6f);
                Shot("spell-" + stage);
                yield return rest;

                if (stage == QuestStage.Chasm) yield return SteerPlank(stuck);
                else if (stage != QuestStage.Crystal)
                {
                    // The obstacle solved, the moment before the camera moves on (the crystal ends in the victory).
                    yield return WaitFor(() => director.Phase != QuestPhase.Succeeding, 10f);
                    Shot("after-" + stage);
                    if (stuck && stage == QuestStage.Barrier) yield return CastBeforeArriving();
                }
            }

            yield return new WaitUntil(() => director.Phase == QuestPhase.Victory);
            yield return new WaitForSecondsRealtime(3f);
            Shot("victory");
            yield return new WaitForSecondsRealtime(Mathf.Max(0f, quitAfterVictorySeconds - 3f));
            Debug.Log("[Quest] AUTOPILOT DONE");
            if (!QuestCommandLine.AutopilotLoop) Application.Quit();     // the editor ignores this
        }

        /// <summary>The plank follows the pointer: bring it over the slot and hold until it is placed ('rough': only near it).</summary>
        private IEnumerator SteerPlank(bool rough)
        {
            // Rough or trouble: the hand is over on the plank's side when it is grabbed, so the plank does not
            // pass through its zone on the way in (a hand straight ahead puts it right over the slot).
            if (rough || QuestCommandLine.AutopilotTrouble) yield return GlideTo(() => new Vector2(0.3f, 0.55f), 0.6f);
            yield return WaitFor(() => director.Phase != QuestPhase.Succeeding, 10f);
            yield return new WaitForSecondsRealtime(0.8f);
            Shot("plank-grabbed");
            if (QuestCommandLine.AutopilotTrouble)
            {
                // Halfway over, the Kinect loses the player for 5 s; back, they leave the plank to its own help.
                if (plank != null)
                {
                    Vector2 partway = Vector2.Lerp(pointer, Viewport(plank.SnapPoint), 0.3f);
                    yield return GlideTo(() => partway, steerSeconds * 0.5f);
                }
                yield return PlayerAway(5f);
                Shot("trouble-plank-left-alone");
            }
            else if (plank != null && rough)
            {
                // Where the critic's player stopped: on the left part of the outline, a bit high (0.09 screen
                // heights from the snap point). The plank must snap there without help.
                float grabbed = Time.unscaledTime;
                yield return GlideTo(() => Viewport(plank.SnapPoint) + new Vector2(-0.045f, 0.05f), steerSeconds);
                yield return WaitFor(() => plank.InSnapZone, 4f);
                Shot("plank-in-zone");
                Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] AUTOPILOT: rough steering, the plank is {0} the zone {1:0.0} s after the grab",
                                        plank.InSnapZone ? "in" : "NOT in", Time.unscaledTime - grabbed));
            }
            else if (plank != null)
            {
                yield return GlideTo(() => Viewport(plank.SnapPoint), steerSeconds);
            }
            // The plank snaps after a moment in its zone; its own help puts it in by itself after 28 s at most.
            yield return WaitFor(() => director.Phase != QuestPhase.Steering, 40f);
            yield return new WaitForSecondsRealtime(0.5f);
            Shot("plank-placed");
            yield return GlideTo(() => Rest, 0.9f);
        }

        /// <summary>
        /// -quest-autopilot-stuck: gestures that do not work until the help solves the obstacle. Lantern: a near
        /// miss (cast_fail whose best is thrust) once the aim covers the screen. Chasm: a wrong spell once any
        /// gesture counts. Barrier: nothing at all, until it solves itself. The crystal is cast on arrival (below).
        /// </summary>
        private IEnumerator Stuck(QuestStage stage)
        {
            if (director.Phase != QuestPhase.Aiming) yield break;
            switch (stage)
            {
                case QuestStage.Lantern:
                    yield return GlideTo(TargetPoint, aimSeconds);
                    for (int k = 0; k < 2; k++)
                    {
                        yield return new WaitForSecondsRealtime(holdSeconds);
                        yield return Gesture("");
                    }
                    yield return GlideTo(() => Rest, 0.9f);
                    yield return new WaitUntil(() => director.Help >= QuestHelp.Hint);
                    yield return new WaitForSecondsRealtime(1f);
                    Shot("stuck-hint");
                    yield return new WaitUntil(() => director.Help >= QuestHelp.AimAnywhere);
                    yield return Gesture("", "thrust");
                    break;
                case QuestStage.Chasm:
                    yield return new WaitUntil(() => director.Help >= QuestHelp.AnyCast);
                    yield return new WaitForSecondsRealtime(1f);
                    Shot("stuck-any-spell-hint");
                    yield return Gesture("zigzag");
                    break;
                case QuestStage.Barrier:
                    yield return WaitFor(() => director.Phase != QuestPhase.Aiming, director.solveItselfSeconds + 5f);
                    break;
            }
            yield return WaitFor(() => director.Phase != QuestPhase.Aiming, 3f);
            Debug.Log("[Quest] AUTOPILOT stuck: " + stage + (director.Phase == QuestPhase.Aiming ? " is NOT solved by the help" : " solved by the help"));
        }

        /// <summary>-quest-autopilot-stuck: the crystal's spell, recognized a moment before the camera arrives.</summary>
        private IEnumerator CastBeforeArriving()
        {
            QuestCameraMover mover = director.mover;
            QuestSpellEntry entry = events.spells.ForStage(QuestStage.Crystal);
            if (mover == null || entry == null) yield break;
            yield return WaitFor(() => mover.IsMoving, 5f);
            // Aim at where the crystal will be, then draw so that the result comes about 0.3 s before arrival.
            yield return WaitFor(() => mover.SecondsLeft <= gestureSeconds + 1.3f, 10f);
            yield return GlideTo(() => Viewport(level.crystal.AimPoint), 1f);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] AUTOPILOT stuck: casting {0} {1:0.0} s before arriving", entry.gesture, mover.SecondsLeft));
            yield return Gesture(entry.gesture);
        }

        /// <summary>-quest-autopilot-mistakes: show the fizzles and their hints before solving the obstacle.</summary>
        private IEnumerator Mistakes(QuestStage stage, QuestSpellEntry entry)
        {
            switch (stage)
            {
                case QuestStage.Lantern:
                {
                    // The right target, the wrong spell (the chasm's).
                    QuestSpellEntry wrong = events.spells.ForStage(QuestStage.Chasm);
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
        private IEnumerator Trouble(QuestStage stage)
        {
            switch (stage)
            {
                case QuestStage.Barrier:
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
        private IEnumerator Gesture(string gesture, string best = "")
        {
            int shape = ArenaAssets.SpellGlyph(gesture);     // 0 thrust, 1 circle, 2 zigzag, 3 swipe up, -1 none
            Send(QuestDatagrams.CastStart(++seq, Clock));
            float start = Time.unscaledTime;
            for (float u = 0f; u < 1f; u = (Time.unscaledTime - start) / gestureSeconds)
            {
                offset = GestureOffset(shape, u);
                yield return null;
            }
            offset = GestureOffset(shape, 1f);
            if (shape >= 0) Send(QuestDatagrams.Spell(++seq, Clock, gesture, confidence, gestureSeconds));
            else Send(QuestDatagrams.CastFail(++seq, Clock, "unrecognized", best, 0.35f, gestureSeconds));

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
