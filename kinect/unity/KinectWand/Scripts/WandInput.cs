using System;
using UnityEngine;
using UnityEngine.Events;

namespace KinectWand
{
    /// <summary>What WandInput does when there is no Kinect: fake the wand with the mouse and number keys.</summary>
    public enum FakeMode
    {
        /// <summary>Fake input whenever WandBridge is not connected (the default).</summary>
        Auto,

        /// <summary>Never fake; only real WandBridge data.</summary>
        Off,

        /// <summary>Always fake; real WandBridge data is ignored (IsConnected still tells whether the bridge runs).</summary>
        Always,
    }

    /// <summary>
    /// The wand, as the game sees it. Put one on a GameObject in the scene (it adds a WandReceiver).
    /// Read the properties whenever you like (WandPosition, ScreenPoint, IsTracked, ...) and subscribe to the
    /// events (SpellCast, CastStarted, CastFailed, PlayerChanged, ConnectionChanged) from code or in the Inspector.
    /// Without WandBridge it fakes everything with the mouse and number keys (see FakeMode); fake input goes
    /// through exactly the same code and events as real input. Everything runs on Unity's main thread.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(WandReceiver))]
    [DefaultExecutionOrder(-90)] // after WandReceiver (-100) and before game scripts (0), so they see fresh data
    [AddComponentMenu("Kinect Wand/Wand Input")]
    public class WandInput : MonoBehaviour
    {
        // UnityEvent subclasses so the events show up in the Inspector in every Unity version.
        [Serializable] public class SpellEvent : UnityEvent<string, string, float> { }
        [Serializable] public class CastFailEvent : UnityEvent<string, string> { }
        [Serializable] public class BoolEvent : UnityEvent<bool> { }

        /// <summary>Seconds without any message after which the bridge counts as disconnected (PROTOCOL.md).</summary>
        public const float ConnectionTimeout = 2f;

        /// <summary>The protocol version this code speaks (kinect/PROTOCOL.md). WandBridge sends its own in "status".</summary>
        public const string ProtocolVersion = "1";

        private const float WandStaleTime = 0.5f;  // no wand message for this long (sensor stall) = not tracked
        private const float AutoFakeDelay = 1.5f;  // at startup, give a running bridge time to say hello first

        // Fake mode maps the mouse into the same box (game space meters) that the bridge maps onto the screen.
        private const float FakeMinX = -0.55f, FakeMaxX = 0.55f;
        private const float FakeMinY = -0.35f, FakeMaxY = 0.45f;
        private const float FakeZ = 0.35f;
        // The fake wand points away from this point (chest height, behind the hand), i.e. forward and a bit
        // toward the mouse, like a wand held out in front of you.
        private static readonly Vector3 FakePivot = new Vector3(0f, -0.2f, -0.3f);
        // Index = number key. 0 is the failed cast.
        private static readonly string[] FakeGestures = { "", "thrust", "circle", "zigzag", "swipe_up" };
        private static readonly string[] FakeSpells = { "", "bolt", "shield", "lightning", "levitate" };

        [Header("Fake input (develop without the Kinect)")]
        [Tooltip("Auto: mouse + number keys whenever WandBridge is not connected. Off: never. Always: ignore WandBridge.")]
        [SerializeField] private FakeMode fakeMode = FakeMode.Auto;

        [Tooltip("Seconds between the fake cast start and its result, like a real gesture. 0 = same frame.")]
        [SerializeField, Range(0f, 2f)] private float fakeCastDelay = 0.4f;

        [Header("Lost results")]
        [Tooltip("Seconds (bridge clock) to wait for a gesture's result after CastStarted. WandBridge answers within " +
                 "about 4 s, because a gesture may last up to 4 s. If no result has come after this long, the result " +
                 "message was lost and WandInput reports CastFailed(\"lost_tracking\") itself.")]
        [SerializeField, Range(4.5f, 10f)] private float castResultTimeout = 5f;

        [Header("Events (Inspector wiring; code can use the C# events instead)")]
        [Tooltip("A spell was recognized: (spell, gesture, confidence 0..1).")]
        public SpellEvent onSpellCast = new SpellEvent();

        [Tooltip("The player started a gesture. A spell or a failed cast follows.")]
        public UnityEvent onCastStart = new UnityEvent();

        [Tooltip("A gesture was not accepted: (reason, closest gesture or \"\").")]
        public CastFailEvent onCastFail = new CastFailEvent();

        [Tooltip("A player stepped in (true) or left (false).")]
        public BoolEvent onPlayerChanged = new BoolEvent();

        [Tooltip("WandBridge connected (true) or went silent for 2 s (false).")]
        public BoolEvent onConnectionChanged = new BoolEvent();

        /// <summary>The first active WandInput in the scene (null if there is none).</summary>
        public static WandInput Instance { get; private set; }

        /// <summary>A spell was recognized: (spell, gesture, confidence 0..1). Spells: bolt, shield, lightning, levitate.</summary>
        public event Action<string, string, float> SpellCast;

        /// <summary>
        /// The player started a gesture. Exactly one SpellCast or CastFailed follows. If the bridge's result
        /// cannot arrive (bridge stopped or restarted, player gone, or the result datagram lost: no result
        /// within Cast Result Timeout, 5 s), WandInput reports CastFailed("lost_tracking") itself.
        /// </summary>
        public event Action CastStarted;

        /// <summary>
        /// A gesture was not accepted: (reason, closest gesture or ""). Reasons: unrecognized, too_short,
        /// too_long, lost_tracking.
        /// </summary>
        public event Action<string, string> CastFailed;

        /// <summary>A player stepped in (true) or left (false).</summary>
        public event Action<bool> PlayerChanged;

        /// <summary>WandBridge connected (true) or went silent for ConnectionTimeout seconds (false).</summary>
        public event Action<bool> ConnectionChanged;

        /// <summary>
        /// Wand tip in game space meters, relative to the player's shoulder center: +x = player's right, +y = up,
        /// +z = toward the screen. Same axes as Unity, so it can be used directly as a local offset.
        /// Keeps the last good value while not tracked.
        /// </summary>
        public Vector3 WandPosition { get; private set; } = new Vector3(0f, 0f, FakeZ);

        /// <summary>Unit vector the wand points along, game space. Keeps the last good value while not tracked.</summary>
        public Vector3 WandDirection { get; private set; } = Vector3.forward;

        /// <summary>
        /// The wand tip's position mapped onto the screen, viewport coordinates: (0,0) bottom-left, (1,1) top-right.
        /// A 1.1 m x 0.8 m area in front of the shoulders (0.55 m to each side, 0.35 m down, 0.45 m up) covers
        /// the whole screen. It follows where the tip is, not where it points: turning the wrist barely moves it.
        /// Keeps the last good value while not tracked.
        /// </summary>
        public Vector2 ScreenPoint { get; private set; } = new Vector2(0.5f, 0.5f);

        /// <summary>True while the wand hand is tracked and wand data is fresh (false during a sensor stall).</summary>
        public bool IsTracked => tracked && Time.unscaledTime - lastWandTime < WandStaleTime;

        /// <summary>Smoothed wand tip speed in m/s (0 while not tracked).</summary>
        public float Speed => IsTracked ? speed : 0f;

        /// <summary>True if a message from WandBridge arrived within the last ConnectionTimeout (2) seconds.</summary>
        public bool IsConnected { get; private set; }

        /// <summary>"ok", "unavailable" (Kinect missing or stalled), "replay", "unknown" or "disconnected".</summary>
        public string SensorStatus => IsConnected ? (sensor.Length > 0 ? sensor : "unknown") : "disconnected";

        /// <summary>Kinect frames per second reported by WandBridge (0 when unknown).</summary>
        public float BridgeFps { get; private set; }

        /// <summary>The protocol version WandBridge reports in its heartbeat ("" until the first one arrives).</summary>
        public string BridgeVersion { get; private set; } = "";

        /// <summary>True while a connected WandBridge reports a different protocol version than ProtocolVersion.</summary>
        public bool IsVersionMismatch => IsConnected && BridgeVersion.Length > 0 && BridgeVersion != ProtocolVersion;

        /// <summary>True while someone is in front of the Kinect (always true in fake mode).</summary>
        public bool PlayerPresent { get; private set; }

        /// <summary>The most recent spell, or "" if none yet.</summary>
        public string LastSpell { get; private set; } = "";

        /// <summary>True while the mouse and keyboard drive the wand instead of WandBridge.</summary>
        public bool IsFakeActive { get; private set; }

        /// <summary>When to fake input. Changes take effect on the next frame.</summary>
        public FakeMode FakeMode
        {
            get { return fakeMode; }
            set { fakeMode = value; }
        }

        /// <summary>The WandReceiver this component reads from.</summary>
        public WandReceiver Receiver => receiver;

        private WandReceiver receiver;
        private float enabledTime;
        private bool tracked;
        private float speed;
        private float lastWandTime = float.NegativeInfinity;
        private string sensor = "";
        private bool castInProgress;
        private double castStartBridgeTime;  // the bridge clock "t" of the open cast's cast_start
        private bool dropNextResult;         // see AbandonCast
        private bool versionWarned;
        private bool noCameraWarned;

        // Fake mode state.
        private bool fakeCastPending;
        private int fakeCastDigit;
        private float fakeCastDue;
        private bool hasFakePosition;
        private Vector3 lastFakePosition;
        private float fakeSpeed;
        private readonly WandMessage fakeWand = new WandMessage
        {
            type = WandMessage.TypeWand, pos = new float[3], dir = new float[3], screen = new float[2],
        };

        // ---------------------------------------------------------------- helpers for the game

        /// <summary>
        /// Ray from the camera through ScreenPoint, e.g. for Physics.Raycast to find what is under the wand
        /// cursor. cam = null uses Camera.main.
        /// </summary>
        public Ray GetScreenRay(Camera cam = null)
        {
            if (cam == null) cam = Camera.main;
            if (cam == null)
            {
                if (!noCameraWarned)
                {
                    noCameraWarned = true;
                    Debug.LogWarning("[WandInput] GetScreenRay: no camera given and no camera tagged MainCamera.", this);
                }
                return new Ray(Vector3.zero, Vector3.forward);
            }
            return cam.ViewportPointToRay(new Vector3(ScreenPoint.x, ScreenPoint.y, 0f));
        }

        /// <summary>
        /// Wand tip in world space. anchor = a Transform standing for the player's shoulder center, its +z facing
        /// the screen (the anchor's rotation and scale apply). scale multiplies the real-world meters.
        /// anchor = null returns the game space position times scale.
        /// </summary>
        public Vector3 GetWorldTip(Transform anchor, float scale = 1f)
        {
            Vector3 local = WandPosition * scale;
            return anchor != null ? anchor.TransformPoint(local) : local;
        }

        /// <summary>WandDirection in world space (rotated like anchor). anchor = null returns WandDirection.</summary>
        public Vector3 GetWorldDirection(Transform anchor)
        {
            return anchor != null ? anchor.TransformDirection(WandDirection) : WandDirection;
        }

        // ---------------------------------------------------------------- Unity lifecycle

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStaticState()
        {
            // With "Enter Play Mode Options" (no domain reload) statics survive between Play sessions.
            Instance = null;
        }

        private void Awake()
        {
            receiver = GetComponent<WandReceiver>();
            if (receiver == null) receiver = gameObject.AddComponent<WandReceiver>(); // RequireComponent normally did it
        }

        private void OnEnable()
        {
            if (Instance == null)
                Instance = this;
            else if (Instance != this)
                Debug.LogWarning("[WandInput] More than one WandInput is active. WandInput.Instance stays the first one.", this);

            enabledTime = Time.unscaledTime;
            receiver.MessageReceived += OnBridgeMessage;
            receiver.BridgeRestarted += OnBridgeRestarted;
        }

        private void OnDisable()
        {
            if (receiver != null)
            {
                receiver.MessageReceived -= OnBridgeMessage;
                receiver.BridgeRestarted -= OnBridgeRestarted;
            }
            if (Instance == this) Instance = null;

            // Forget any fake session; a fresh one starts when enabled again.
            IsFakeActive = false;
            fakeCastPending = false;
            hasFakePosition = false;
            castInProgress = false;
            dropNextResult = false;
        }

        private void Update()
        {
            try
            {
                UpdateConnection();
                UpdateFakeActive();
                if (IsFakeActive) UpdateFakeInput();
            }
            catch (Exception e)
            {
                // A game event handler threw. Log it; the next frame carries on normally.
                Debug.LogException(e, this);
            }
        }

        /// <summary>Called by WandReceiver (main thread) for every valid message from WandBridge.</summary>
        private void OnBridgeMessage(WandMessage msg)
        {
            // The first message after a silence connects right away, which also ends Auto fake mode
            // before the real data is applied.
            UpdateConnection();
            UpdateFakeActive();
            if (IsFakeActive) return; // FakeMode.Always: real data is ignored
            if (!KeepCastPairing(msg)) return;
            Apply(msg);
        }

        /// <summary>Called by WandReceiver when a new WandBridge run starts talking.</summary>
        private void OnBridgeRestarted()
        {
            // The old run can never finish its cast. (While fake input is active, an open cast is a fake one.)
            if (!IsFakeActive) AbandonCast();
        }

        /// <summary>
        /// Keeps the promise that every CastStarted gets exactly one SpellCast or CastFailed, even when a
        /// datagram is lost. Returns false if msg is a result that must not reach the game.
        /// </summary>
        private bool KeepCastPairing(WandMessage msg)
        {
            if (msg.type == WandMessage.TypeSpell || msg.type == WandMessage.TypeCastFail)
            {
                if (!dropNextResult) return true;
                // The bridge's own result for a cast that AbandonCast already ended: the game has its result.
                dropNextResult = false;
                return false;
            }

            if (msg.type == WandMessage.TypeCastStart)
            {
                AbandonCast();          // a cast still open here lost its result datagram
                castStartBridgeTime = msg.t;
                dropNextResult = false; // results from now on belong to this new cast
            }
            else if (castInProgress && msg.t - castStartBridgeTime > castResultTimeout)
            {
                // No result in time: its datagram was lost. Measured with the bridge clock, so a Unity hitch
                // (result still waiting in the receive queue) cannot end a cast that actually succeeded.
                AbandonCast();
            }
            return true;
        }

        /// <summary>
        /// Ends the open cast with CastFailed("lost_tracking") when its real result can no longer reach the
        /// game, so the game is never left waiting after CastStarted. Should the bridge's own result turn up
        /// after all (it was only delayed), it is dropped (dropNextResult), so the game never gets two results.
        /// </summary>
        private void AbandonCast()
        {
            if (!castInProgress) return;
            dropNextResult = true; // set first: a throwing CastFailed handler must not skip it
            Apply(FailMessage("lost_tracking"));
        }

        // ---------------------------------------------------------------- connection and fake mode switching

        private void UpdateConnection()
        {
            bool connected = receiver != null && receiver.isActiveAndEnabled &&
                             receiver.SecondsSinceLastMessage < ConnectionTimeout;
            if (connected == IsConnected) return;
            IsConnected = connected;

            if (!connected)
            {
                sensor = "";
                BridgeFps = 0f;
                BridgeVersion = "";
                if (!IsFakeActive) ForgetBridgeData();
            }

            ConnectionChanged?.Invoke(connected);
            onConnectionChanged?.Invoke(connected);
        }

        /// <summary>The bridge went silent: end what it can no longer finish.</summary>
        private void ForgetBridgeData()
        {
            tracked = false;
            AbandonCast();
            // In Auto mode fake input takes over right away and reports its own player: don't flicker.
            if (!WantsFake()) SetPlayerPresent(false);
        }

        private bool WantsFake()
        {
            switch (fakeMode)
            {
                case FakeMode.Always:
                    return true;
                case FakeMode.Auto:
                    return !IsConnected && Time.unscaledTime - enabledTime >= AutoFakeDelay;
                default:
                    return false;
            }
        }

        private void UpdateFakeActive()
        {
            bool want = WantsFake();
            if (want == IsFakeActive) return;

            if (want)
            {
                // A real cast in progress: its result would be ignored from now on, so end it here.
                AbandonCast();
                IsFakeActive = true;
                hasFakePosition = false;
                Debug.Log("[WandInput] Fake input ON (" + fakeMode + " mode): the mouse moves the wand, keys 1-4 cast " +
                          "bolt/shield/lightning/levitate, 0 = failed cast." +
                          (FakeInputDevices.IsAvailable ? "" : " But no input backend is enabled, so nothing will move."),
                          this);
                Apply(new WandMessage { type = WandMessage.TypePlayer, present = true, id = "fake" });
            }
            else
            {
                IsFakeActive = false;
                fakeCastPending = false;
                tracked = false;
                // Never leave the game waiting for the result of a fake gesture.
                if (castInProgress) Apply(FailMessage("lost_tracking"));
                // Connected: the bridge's next message (at most 1 s away) says whether a player is there.
                if (!IsConnected) SetPlayerPresent(false);
                Debug.Log("[WandInput] Fake input OFF" + (IsConnected ? ": WandBridge is connected." : "."), this);
            }
        }

        // ---------------------------------------------------------------- fake input

        private void UpdateFakeInput()
        {
            // Mouse -> wand. The viewport position is mapped into the box the bridge maps onto the screen.
            if (FakeInputDevices.TryGetMousePosition(out Vector2 pixels) && Screen.width > 0 && Screen.height > 0)
            {
                var viewport = new Vector2(Mathf.Clamp01(pixels.x / Screen.width), Mathf.Clamp01(pixels.y / Screen.height));
                var position = new Vector3(Mathf.Lerp(FakeMinX, FakeMaxX, viewport.x),
                                           Mathf.Lerp(FakeMinY, FakeMaxY, viewport.y),
                                           FakeZ);
                Vector3 direction = (position - FakePivot).normalized;

                float dt = Time.unscaledDeltaTime;
                float rawSpeed = hasFakePosition && dt > 0f ? Vector3.Distance(position, lastFakePosition) / dt : 0f;
                fakeSpeed = Mathf.Lerp(fakeSpeed, rawSpeed, 0.3f); // light smoothing, like the bridge
                lastFakePosition = position;
                hasFakePosition = true;

                fakeWand.tracked = true;
                CopyTo(fakeWand.pos, position);
                CopyTo(fakeWand.dir, direction);
                fakeWand.screen[0] = viewport.x;
                fakeWand.screen[1] = viewport.y;
                fakeWand.speed = fakeSpeed;
                Apply(fakeWand);
            }

            // Keys 1-4 = spells, 0 = failed cast. Like a real gesture: cast_start now, the result a moment later.
            if (!fakeCastPending)
            {
                int digit = FakeInputDevices.GetPressedDigit(FakeSpells.Length - 1);
                if (digit >= 0)
                {
                    fakeCastPending = true;
                    fakeCastDigit = digit;
                    fakeCastDue = Time.unscaledTime + fakeCastDelay;
                    Apply(new WandMessage { type = WandMessage.TypeCastStart });
                }
            }

            if (fakeCastPending && Time.unscaledTime >= fakeCastDue)
            {
                fakeCastPending = false;
                if (fakeCastDigit == 0)
                {
                    WandMessage fail = FailMessage("unrecognized");
                    fail.confidence = 0.3f;
                    fail.duration = fakeCastDelay;
                    Apply(fail);
                }
                else
                {
                    Apply(new WandMessage
                    {
                        type = WandMessage.TypeSpell,
                        gesture = FakeGestures[fakeCastDigit],
                        spell = FakeSpells[fakeCastDigit],
                        confidence = 0.9f,
                        duration = fakeCastDelay,
                    });
                }
            }
        }

        // ---------------------------------------------------------------- applying messages (real and fake)

        private void Apply(WandMessage msg)
        {
            switch (msg.type)
            {
                case WandMessage.TypeWand:
                    ApplyWand(msg);
                    break;

                case WandMessage.TypeCastStart:
                    castInProgress = true;
                    CastStarted?.Invoke();
                    onCastStart?.Invoke();
                    break;

                case WandMessage.TypeSpell:
                {
                    castInProgress = false;
                    string gesture = msg.gesture ?? "";
                    string spell = string.IsNullOrEmpty(msg.spell) ? gesture : msg.spell;
                    float confidence = Mathf.Clamp01(Finite(msg.confidence));
                    LastSpell = spell;
                    SpellCast?.Invoke(spell, gesture, confidence);
                    onSpellCast?.Invoke(spell, gesture, confidence);
                    break;
                }

                case WandMessage.TypeCastFail:
                {
                    castInProgress = false;
                    string reason = string.IsNullOrEmpty(msg.reason) ? "unrecognized" : msg.reason;
                    string best = msg.best ?? "";
                    CastFailed?.Invoke(reason, best);
                    onCastFail?.Invoke(reason, best);
                    break;
                }

                case WandMessage.TypePlayer:
                    SetPlayerPresent(msg.present);
                    break;

                case WandMessage.TypeStatus:
                    ApplyStatus(msg);
                    break;
            }
        }

        private void ApplyWand(WandMessage msg)
        {
            // Only a tracked pose is taken. An untracked message's pose is at best a repeat of the last good
            // one, and right after the bridge reset its tracking (new player, sensor back) only a placeholder
            // (tip at the shoulders), so the last good values are kept instead.
            if (msg.tracked)
            {
                // A broken message is dropped rather than teleporting the wand to NaN.
                if (!TryGetVector3(msg.pos, out Vector3 position) ||
                    !TryGetVector3(msg.dir, out Vector3 direction) ||
                    !TryGetVector2(msg.screen, out Vector2 screen))
                {
                    return;
                }

                WandPosition = position;
                if (direction.sqrMagnitude > 1e-6f) WandDirection = direction.normalized;
                ScreenPoint = new Vector2(Mathf.Clamp01(screen.x), Mathf.Clamp01(screen.y));
            }
            speed = Mathf.Max(0f, Finite(msg.speed));
            tracked = msg.tracked;
            lastWandTime = Time.unscaledTime;

            // Wand messages only come while a player is present (this also repairs a lost "player" datagram).
            SetPlayerPresent(true);
        }

        private void ApplyStatus(WandMessage msg)
        {
            sensor = msg.sensor ?? "";
            BridgeFps = Mathf.Max(0f, Finite(msg.fps));
            BridgeVersion = msg.version ?? "";

            if (!versionWarned && IsVersionMismatch)
            {
                versionWarned = true;
                Debug.LogWarning("[WandInput] WandBridge speaks protocol version \"" + msg.version + "\" but this Unity " +
                                 "code expects \"" + ProtocolVersion + "\". Update one of them if something misbehaves.", this);
            }

            // The heartbeat repeats whether a player is there, which repairs a lost "player" datagram.
            SetPlayerPresent(msg.player);
        }

        private void SetPlayerPresent(bool present)
        {
            if (!present)
            {
                tracked = false;
                // No player, no gesture. The bridge sends a cast's result before "player left", so a cast
                // still open here lost that datagram.
                AbandonCast();
            }
            if (present == PlayerPresent) return;
            PlayerPresent = present;
            PlayerChanged?.Invoke(present);
            onPlayerChanged?.Invoke(present);
        }

        // ---------------------------------------------------------------- small utilities

        private static WandMessage FailMessage(string reason)
        {
            return new WandMessage { type = WandMessage.TypeCastFail, reason = reason, best = "" };
        }

        private static bool IsFinite(float value) => !float.IsNaN(value) && !float.IsInfinity(value);

        private static float Finite(float value) => IsFinite(value) ? value : 0f;

        private static bool TryGetVector3(float[] values, out Vector3 vector)
        {
            vector = Vector3.zero;
            if (values == null || values.Length < 3) return false;
            if (!IsFinite(values[0]) || !IsFinite(values[1]) || !IsFinite(values[2])) return false;
            vector = new Vector3(values[0], values[1], values[2]);
            return true;
        }

        private static bool TryGetVector2(float[] values, out Vector2 vector)
        {
            vector = Vector2.zero;
            if (values == null || values.Length < 2) return false;
            if (!IsFinite(values[0]) || !IsFinite(values[1])) return false;
            vector = new Vector2(values[0], values[1]);
            return true;
        }

        private static void CopyTo(float[] target, Vector3 v)
        {
            target[0] = v.x;
            target[1] = v.y;
            target[2] = v.z;
        }
    }
}
