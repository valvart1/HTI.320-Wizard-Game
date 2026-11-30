using System;
using Wand;
using Wand.Core.IrTip;
using Wand.Core.Pointing;

namespace WandBridge
{
    /// <summary>Settings of the demo player (run --demo-aimer).</summary>
    internal sealed class DemoAimerOptions
    {
        /// <summary>The TV in Kinect camera space (the --pointing file's, else <see cref="DefaultScreen"/>).</summary>
        public ScreenGeometry Screen;

        /// <summary>The infrared detector's fixed wand length (m), which places the tip on its camera ray.</summary>
        public float WandLength = IrTipSettings.PointingWandLength;

        public bool LeftHanded;

        /// <summary>Seconds after the first frame when the player points at the title's bottom-left option.</summary>
        public double CornerAfter = 6.0;

        public int Seed = 7;
        public double FrameRate = 30;

        /// <summary>The player's distance from the TV (m), and the TV centre's height above the floor (m).</summary>
        public float Distance = 2.2f, CentreHeight = 1.2f;

        /// <summary>
        /// The aiming errors times this (each crystal's own error, each grip's own bias, the tremor). 1 = an ideal player,
        /// whose attunement ends at about 3 cm; 3 = about real players' errors (7-8 cm across grips, as on 29 Nov), so a
        /// "fair" verdict can be filmed too (run --demo-error F).
        /// </summary>
        public float ErrorScale = 1f;

        /// <summary>A 65" TV (or <paramref name="inches"/>) with the Kinect 0.65 m below its centre, 5 cm in front, looking up 4 degrees.</summary>
        public static ScreenGeometry DefaultScreen(float inches = 65f)
        {
            ScreenGeometry.SizeFromDiagonal(inches, 16f / 9f, out float w, out float h);
            double tilt = 4.0 * Math.PI / 180.0;
            float c = (float)Math.Cos(tilt), s = (float)Math.Sin(tilt);
            var up = new Vec3(0f, c, s);          // the room's up, in camera space
            var toward = new Vec3(0f, -s, c);     // the room's "toward the player", in camera space
            return new ScreenGeometry { Center = up * 0.65f - toward * 0.05f, Right = new Vec3(1f, 0f, 0f), Up = up, Width = w, Height = h };
        }
    }

    /// <summary>
    /// The demo player of run --demo-aimer (videos and tests without a Kinect): a person about 2.2 m in front of the TV
    /// whose whole skeleton and infrared tape tip are made 30 times a second. It aims the way people do in the real data
    /// (the tape on the line from the eye to the target, with a personal bias, a small error per crystal and a tremor;
    /// now and then a little more off), and it moves to a new target in about 0.5-0.8 s after a short reaction time.
    /// <list type="number">
    /// <item>For <see cref="DemoAimerOptions.CornerAfter"/> seconds it points around the screen's centre, then at the
    ///   title's bottom-left option and keeps the pointer there (it watches the pointer the bridge sends and pushes on
    ///   past the corner until the pointer is in it, as a person does with a pointer that is off) until an attunement
    ///   starts.</item>
    /// <item>During an attunement it points at the crystal that is up, with another grip each round (as the round's
    ///   instruction says: the way you play, the arm stretched out, a step to the left, to the right).</item>
    /// <item>Afterwards it points around the screen (never at the corner option).</item>
    /// </list>
    /// Deterministic for a seed and the same sequence of calls.
    /// </summary>
    internal sealed class DemoAimer
    {
        public const ulong TrackingId = 72057594037927936UL + 4242;
        private const double Rad = Math.PI / 180.0;

        private struct Grip
        {
            public float Reach, WandPitch, WandYaw, WristBend, BiasYaw, BiasPitch;

            public Grip(float reach, float wandPitch, float wandYaw, float wristBend, float biasYaw, float biasPitch)
            {
                Reach = reach; WandPitch = wandPitch; WandYaw = wandYaw; WristBend = wristBend; BiasYaw = biasYaw; BiasPitch = biasPitch;
            }

            public static Grip Lerp(Grip a, Grip b, float k) => new Grip(
                a.Reach + (b.Reach - a.Reach) * k, a.WandPitch + (b.WandPitch - a.WandPitch) * k, a.WandYaw + (b.WandYaw - a.WandYaw) * k,
                a.WristBend + (b.WristBend - a.WristBend) * k, a.BiasYaw + (b.BiasYaw - a.BiasYaw) * k, a.BiasPitch + (b.BiasPitch - a.BiasPitch) * k);
        }

        // Eye to tape (m), the wand's tilt against the shoulder-to-tape line, the wrist's bend, and the grip's own aim bias (degrees).
        private static readonly Grip Play = new Grip(0.62f, 6f, 2f, 14f, 0f, 0f);
        private static readonly Grip Stretched = new Grip(0.90f, 1f, 0f, 4f, 0.5f, -0.4f);
        private static readonly Grip Reaching = new Grip(0.80f, 3f, 1f, 8f, 0f, 0f);

        private enum Mode { Warmup, Corner, Attune, After }

        private readonly DemoAimerOptions _o;
        private readonly ScreenGeometry _screen;
        private readonly Random _rng;
        private readonly float _side;              // +1: the wand in the right hand
        private readonly float _height = 1.78f;
        private readonly float _length;            // the real hand joint -> tape distance
        private readonly float _biasYaw = 1.1f, _biasPitch = -0.7f;

        private double _start = double.NaN, _last = double.NaN;
        private Mode _mode = Mode.Warmup;
        private float _fromU = 0.5f, _fromV = 0.55f, _toU = 0.5f, _toV = 0.55f, _aimU = 0.5f, _aimV = 0.55f;
        private double _moveStart, _moveLength = 0.6;
        private int _attempt = int.MinValue;
        private float _holdYaw, _holdPitch;
        private Grip _grip = Play;
        private float _x0, _x0Target;
        private float _cornerU, _cornerV;
        private double _cornerSince;
        private double _nextWander;
        private bool _found = true;

        public DemoAimer(DemoAimerOptions options)
        {
            _o = options ?? new DemoAimerOptions();
            _screen = _o.Screen ?? DemoAimerOptions.DefaultScreen();
            _rng = new Random(_o.Seed);
            _side = _o.LeftHanded ? -1f : 1f;
            _length = _o.WandLength + 0.004f;
        }

        /// <summary>What the attunement shows (null: never attuning).</summary>
        public Func<AttuneTarget> Attunement { get; set; }

        /// <summary>The pointer the bridge sent last as { u, v }, or null when there is none (no player yet).</summary>
        public Func<float[]> Pointer { get; set; }

        public float WandLength => _o.WandLength;

        public double FrameRate => _o.FrameRate > 0 ? _o.FrameRate : 30;

        /// <summary>What the player does now: warmup, corner, attune or after.</summary>
        public string ModeName => _mode.ToString().ToLowerInvariant();

        /// <summary>Where the player stands across the room (m, + = the TV's right; rounds 3 and 4 step aside).</summary>
        public float StanceX => _x0;

        /// <summary>Where the player aims now (viewport; outside 0..1 when beyond the screen).</summary>
        public float AimU => _aimU;
        public float AimV => _aimV;

        /// <summary>The frame at <paramref name="time"/> (seconds, increasing) with the player, and the tip the detector would see.</summary>
        public SensorFrame Frame(double time, out IrTipObservation tip)
        {
            if (double.IsNaN(_start))
                _start = _last = time;
            double dt = Math.Max(0, Math.Min(0.25, time - _last));
            _last = time;
            double t = time - _start;

            Decide(time, t, dt);
            float s = _moveLength > 0 ? (float)Math.Max(0, Math.Min(1, (time - _moveStart) / _moveLength)) : 1f;
            float k = s * s * s * (10f - 15f * s + 6f * s * s); // minimum jerk
            _aimU = _fromU + (_toU - _fromU) * k;
            _aimV = _fromV + (_toV - _fromV) * k;

            BodyFrame body = Body(t, out Vec3 tapeCam, out Vec3 handMeasured);
            tip = Tip(tapeCam, handMeasured);
            var frame = new SensorFrame { Time = time, SensorAvailable = true };
            frame.Bodies.Add(body);
            return frame;
        }

        // ------------------------------------------------------------------ what to aim at

        private void Decide(double time, double t, double dt)
        {
            AttuneTarget a = Attunement?.Invoke() ?? default(AttuneTarget);
            Mode mode = a.Active ? Mode.Attune : a.Ended > 0 ? Mode.After : t >= _o.CornerAfter ? Mode.Corner : Mode.Warmup;
            if (mode == Mode.Corner && _mode != Mode.Corner)
            {
                _cornerU = -0.2f;   // a little past the corner, as people aim at a corner
                _cornerV = -0.25f;
                _cornerSince = time;
            }
            if (mode == Mode.After && _mode != Mode.After)
                _nextWander = time;
            _mode = mode;

            float u, v;
            Grip grip = Play;
            float x0 = 0f;
            switch (mode)
            {
                case Mode.Corner:
                    // Push on past the corner until the pointer the bridge sends is in it (the option fills there).
                    float[] p = Pointer?.Invoke();
                    if (p != null && p.Length >= 2 && time - _cornerSince > 2.5)
                    {
                        if (p[0] > 0.08f) _cornerU = Math.Max(-2.5f, _cornerU - (float)(0.5 * dt));
                        if (p[1] > 0.09f) _cornerV = Math.Max(-2.5f, _cornerV - (float)(0.5 * dt));
                    }
                    u = _cornerU;
                    v = _cornerV;
                    grip = Reaching;
                    break;
                case Mode.Attune:
                    grip = GripFor(a.Round);
                    x0 = a.Round == 3 ? -0.6f : a.Round == 4 ? 0.6f : 0f;
                    if (a.HasDot)
                    {
                        u = a.U;
                        v = a.V;
                        if (a.Attempt != _attempt)
                        {
                            // A new crystal: this hold's own small error, now and then a bigger one.
                            _attempt = a.Attempt;
                            float spread = _rng.NextDouble() < 0.12 ? 1.3f : 0.45f;
                            _holdYaw = spread * Gauss();
                            _holdPitch = spread * Gauss();
                        }
                    }
                    else
                    {
                        u = 0.5f;   // reading the instruction or the result
                        v = 0.47f;
                    }
                    break;
                case Mode.After:
                    if (time >= _nextWander)
                    {
                        _nextWander = time + 1.8 + _rng.NextDouble();
                        _wanderU = 0.30f + 0.55f * (float)_rng.NextDouble();
                        _wanderV = 0.36f + 0.50f * (float)_rng.NextDouble();
                    }
                    u = _wanderU;
                    v = _wanderV;
                    break;
                default:
                    u = 0.5f + 0.07f * (float)Math.Sin(0.5 * t);
                    v = 0.55f + 0.05f * (float)Math.Sin(0.37 * t + 1.0);
                    break;
            }
            if (mode != Mode.Attune || !a.HasDot)
            {
                _holdYaw *= 0.9f;
                _holdPitch *= 0.9f;
            }

            // A jump: a new movement after a reaction time; a small change: follow it. To a crystal in 0.5-0.8 s;
            // outside the attunement calmly (1-2 s), so moving the wand around is no spell's start (the bridge's 0.7 m/s).
            float du = u - _toU, dv = v - _toV;
            if (du * du + dv * dv > 0.04f * 0.04f)
            {
                _fromU = _aimU;
                _fromV = _aimV;
                _moveStart = time + 0.15 + 0.15 * _rng.NextDouble();
                _moveLength = mode == Mode.Attune ? 0.5 + 0.3 * _rng.NextDouble() : mode == Mode.Corner ? 2.2 + 0.3 * _rng.NextDouble() : 1.0 + 0.5 * _rng.NextDouble();
            }
            else if (time >= _moveStart + _moveLength)
            {
                _fromU = u;
                _fromV = v;
            }
            _toU = u;
            _toV = v;

            float g = (float)(1.0 - Math.Exp(-dt / 0.4));
            _grip = Grip.Lerp(_grip, grip, g);
            _x0Target = x0;
            float step = (float)(0.8 * dt); // walking at most 0.8 m/s
            _x0 += Math.Max(-step, Math.Min(step, _x0Target - _x0));
        }

        private float _wanderU = 0.6f, _wanderV = 0.6f;

        private static Grip GripFor(int round)
        {
            switch (round)
            {
                case 2: return Stretched;
                case 3: return new Grip(Play.Reach, Play.WandPitch, Play.WandYaw, Play.WristBend, 0.3f, 0.2f);
                case 4: return new Grip(Play.Reach, Play.WandPitch, Play.WandYaw, Play.WristBend, -0.3f, -0.2f);
                default: return Play;
            }
        }

        // ------------------------------------------------------------------ the body

        /// <summary>The player's skeleton (camera space, with the Kinect's noise) aiming at (_aimU, _aimV).</summary>
        private BodyFrame Body(double t, out Vec3 tapeCam, out Vec3 handMeasured)
        {
            float H = _height;
            var up = new Vec3(0f, 1f, 0f);
            var basePos = new Vec3(_x0 + 0.01f * (float)Math.Sin(0.9 * t), -_o.CentreHeight, _o.Distance + 0.01f * (float)Math.Cos(0.7 * t));
            Vec3 forward = new Vec3(-0.7f * basePos.X, 0f, -basePos.Z).Normalized;
            var right = new Vec3(-forward.Z, 0f, forward.X);
            Vec3 side = right * _side;      // toward the wand arm

            Vec3 spineBase = basePos + up * (0.53f * H);
            Vec3 spineMid = basePos + up * (0.67f * H);
            Vec3 spineShoulder = basePos + up * (0.82f * H);
            Vec3 neck = basePos + up * (0.86f * H);
            Vec3 head = basePos + up * (0.935f * H);
            Vec3 shoulder = spineShoulder + side * 0.18f - up * 0.03f;
            Vec3 otherShoulder = spineShoulder - side * 0.18f - up * 0.03f;

            // The aim: the tape on the line from the eye to the target, a little off as people are.
            Vec3 eye = head + side * 0.03f - up * 0.02f + forward * 0.07f;
            var target = new Vec3((_aimU - 0.5f) * _screen.Width, (_aimV - 0.5f) * _screen.Height, 0f);
            float e = _o.ErrorScale;
            float yaw = _side * (_biasYaw + _grip.BiasYaw * e) + (_holdYaw + 0.12f * Gauss() + 0.15f * (float)Math.Sin(2.1 * t + 0.3)) * e;
            float pitch = _biasPitch + _grip.BiasPitch * e + (_holdPitch + 0.12f * Gauss() + 0.15f * (float)Math.Cos(1.7 * t)) * e;
            Vec3 sight = Deflect((target - eye).Normalized, yaw, pitch);
            Vec3 tape = eye + sight * _grip.Reach;
            Vec3 wand = Deflect((tape - shoulder).Normalized, _side * _grip.WandYaw, _grip.WandPitch);
            Vec3 hand = tape - wand * _length;
            Vec3 forearm = Deflect(wand, _side * 5f, -_grip.WristBend);
            Vec3 elbow = hand - forearm * 0.27f;
            Vec3 wrist = hand - forearm * 0.06f;
            Vec3 handTip = hand + Deflect(wand, 0f, -20f) * 0.07f;
            Vec3 thumb = hand + Deflect(wand, -_side * 35f, 0f) * 0.04f;

            // The other arm hangs at the side.
            Vec3 otherElbow = otherShoulder - up * 0.28f - side * 0.03f + forward * 0.02f;
            Vec3 otherWrist = otherElbow - up * 0.25f + forward * 0.03f;
            Vec3 otherHand = otherWrist - up * 0.06f;

            var body = new BodyFrame { TrackingId = TrackingId };
            bool rightHanded = _side > 0;
            body.RightHand = rightHanded ? HandPose.Closed : HandPose.Open;
            body.LeftHand = rightHanded ? HandPose.Open : HandPose.Closed;
            Set(body, JointId.SpineBase, spineBase, 0.006f);
            Set(body, JointId.SpineMid, spineMid, 0.006f);
            Set(body, JointId.SpineShoulder, spineShoulder, 0.005f);
            Set(body, JointId.Neck, neck, 0.005f);
            Set(body, JointId.Head, head, 0.005f);
            Set(body, rightHanded ? JointId.ShoulderRight : JointId.ShoulderLeft, shoulder, 0.007f);
            Set(body, rightHanded ? JointId.ShoulderLeft : JointId.ShoulderRight, otherShoulder, 0.007f);
            Set(body, rightHanded ? JointId.ElbowRight : JointId.ElbowLeft, elbow, 0.012f);
            Set(body, rightHanded ? JointId.WristRight : JointId.WristLeft, wrist, 0.010f);
            handMeasured = Set(body, rightHanded ? JointId.HandRight : JointId.HandLeft, hand, 0.010f);
            Set(body, rightHanded ? JointId.HandTipRight : JointId.HandTipLeft, handTip, 0.014f);
            Set(body, rightHanded ? JointId.ThumbRight : JointId.ThumbLeft, thumb, 0.014f);
            Set(body, rightHanded ? JointId.ElbowLeft : JointId.ElbowRight, otherElbow, 0.008f);
            Set(body, rightHanded ? JointId.WristLeft : JointId.WristRight, otherWrist, 0.008f);
            Set(body, rightHanded ? JointId.HandLeft : JointId.HandRight, otherHand, 0.008f);
            Set(body, rightHanded ? JointId.HandTipLeft : JointId.HandTipRight, otherHand - up * 0.07f, 0.01f);
            Set(body, rightHanded ? JointId.ThumbLeft : JointId.ThumbRight, otherHand + forward * 0.03f, 0.01f);
            for (int leg = -1; leg <= 1; leg += 2)
            {
                Vec3 out_ = right * (0.09f * leg);
                Set(body, leg < 0 ? JointId.HipLeft : JointId.HipRight, basePos + up * (0.52f * H) + out_, 0.007f);
                Set(body, leg < 0 ? JointId.KneeLeft : JointId.KneeRight, basePos + up * (0.285f * H) + out_ * 1.1f + forward * 0.02f, 0.01f);
                Vec3 ankle = basePos + up * (0.045f * H) + out_ * 1.2f;
                Set(body, leg < 0 ? JointId.AnkleLeft : JointId.AnkleRight, ankle, 0.012f);
                Set(body, leg < 0 ? JointId.FootLeft : JointId.FootRight, ankle + forward * 0.1f - up * 0.03f, 0.015f);
            }
            tapeCam = Camera(tape);
            return body;
        }

        /// <summary>What the infrared detector would report: the tape seen in runs, the tip on its camera ray at the fixed wand length.</summary>
        private IrTipObservation Tip(Vec3 tapeCam, Vec3 handMeasured)
        {
            _found = _found ? _rng.NextDouble() < 0.97 : _rng.NextDouble() < 0.30;
            var none = new IrTipObservation { Found = false, WandLength = _o.WandLength };
            if (!_found || !(tapeCam.Z > 0.3f))
                return none;
            Vec3 ray = (tapeCam.Normalized + new Vec3(Gauss(), Gauss(), Gauss()) * 0.0005f).Normalized;   // as the real tape: 0.085 deg frame to frame (90th)
            if (!IrTipDetector.TryTipOnRay(ray, handMeasured, _o.WandLength, out Vec3 point))
                return none;
            const float Fx = 365.5f;
            return new IrTipObservation
            {
                Found = true,
                PixelX = 256f + Fx * ray.X / ray.Z,
                PixelY = 212f - Fx * ray.Y / ray.Z,
                Size = 6 + _rng.Next(6),
                Peak = 65535,
                TipCamera = point,
                ImpliedLength = Vec3.Distance(point, handMeasured),
                WandLength = _o.WandLength,
                SpotLength = 0.06f,
            };
        }

        private Vec3 Set(BodyFrame body, JointId joint, Vec3 room, float sigma)
        {
            Vec3 p = Camera(room) + new Vec3(sigma * Gauss(), sigma * Gauss(), 1.6f * sigma * Gauss());
            body[joint] = new JointSample(p, TrackingLevel.Tracked);
            return p;
        }

        /// <summary>A point of the room (relative to the TV's centre, in the TV's axes: right, up, toward the player) in camera space.</summary>
        private Vec3 Camera(Vec3 room) => _screen.Center + _screen.Right * room.X + _screen.Up * room.Y + _screen.Normal * room.Z;

        /// <summary>Turns a direction right by yaw and up by pitch (degrees), about the room's up and the direction's right.</summary>
        private static Vec3 Deflect(Vec3 d, float yawDegrees, float pitchDegrees)
        {
            var up = new Vec3(0f, 1f, 0f);
            d = Rotate(d, up, -yawDegrees * Rad);
            Vec3 right = Vec3.Cross(d, up).Normalized;
            if (right == Vec3.Zero)
                return d;
            return Rotate(d, right, pitchDegrees * Rad).Normalized;
        }

        private static Vec3 Rotate(Vec3 v, Vec3 axis, double angle)
        {
            float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
            return v * cos + Vec3.Cross(axis, v) * sin + axis * (Vec3.Dot(axis, v) * (1f - cos));
        }

        private float Gauss()
        {
            double u1 = Math.Max(_rng.NextDouble(), 1e-300), u2 = _rng.NextDouble();
            return (float)(Math.Sqrt(-2.0 * Math.Log(u1)) * Math.Cos(2 * Math.PI * u2));
        }
    }

    /// <summary>
    /// The demo player as the live sensor's body + infrared source: a frame every 1/30 s of <paramref name="clock"/>
    /// (bridge seconds; a test passes its own simulated clock), always with "infrared".
    /// </summary>
    internal sealed class DemoAimerSource : IInfraredBodySource
    {
        private readonly Func<double> _clock;
        private double _next = double.NaN;
        private SensorFrame _last;
        private IrTipObservation _lastTip;
        private bool _again;

        public DemoAimerSource(DemoAimer aimer, Func<double> clock)
        {
            Aimer = aimer ?? throw new ArgumentNullException(nameof(aimer));
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        public DemoAimer Aimer { get; }
        public string Name => "demo-aimer";
        public bool IsAvailable => true;
        public bool IsFinished => false;
        public bool LastFrameHasInfrared => _last != null;
        public int ReadErrors => 0;
        public int FramesWithoutInfrared => 0;
        public int TipErrors => 0;
        public string FirstError => null;
        public float? WandLength => Aimer.WandLength;
        public int? StuckPixelCount => 0;
        public int Delivered { get; private set; }

        public void ReturnLastFrameAgain() => _again = _last != null;

        public bool TryGetFrame(out SensorFrame frame)
        {
            frame = null;
            if (_again)
            {
                _again = false;
                frame = _last;
                return true;
            }
            double now = _clock();
            if (double.IsNaN(_next))
                _next = now;
            if (now < _next)
                return false;
            if (now - _next > 0.25)
                _next = now; // fell behind (the process was paused): no burst of old frames
            double time = _next;
            _next += 1.0 / Aimer.FrameRate;
            _last = Aimer.Frame(time, out _lastTip);
            Delivered++;
            frame = _last;
            return true;
        }

        public IrTipObservation? TipFor(SensorFrame frame, BodyFrame player, JointId hand)
        {
            if (frame == null || !ReferenceEquals(frame, _last) || player == null || player.TrackingId != DemoAimer.TrackingId)
                return null;
            return _lastTip;
        }

        public void Dispose() { }
    }

    /// <summary>run --demo-aimer: the live sensor is the demo player (no Kinect is opened, no microphone check).</summary>
    internal sealed class DemoAimerSensor : ILiveSensor
    {
        private readonly DemoAimerOptions _options;
        private readonly Func<double> _clock;

        public DemoAimerSensor(DemoAimerOptions options, Func<double> clock)
        {
            _options = options ?? new DemoAimerOptions();
            _clock = clock ?? throw new ArgumentNullException(nameof(clock));
        }

        /// <summary>The source opened last (null before).</summary>
        public DemoAimerSource Source { get; private set; }

        public void CheckMicrophone(ConsoleOutput console) { }

        public IBodySource OpenBodies(Action<string> log) => Open(null);

        public IInfraredBodySource OpenInfrared(IrTipOptions options, Action<string> log) => Open(options);

        public void PrintErrors(ConsoleOutput console, IBodySource source) { }

        private DemoAimerSource Open(IrTipOptions ir)
        {
            var o = new DemoAimerOptions
            {
                Screen = _options.Screen, LeftHanded = _options.LeftHanded, CornerAfter = _options.CornerAfter, Seed = _options.Seed,
                FrameRate = _options.FrameRate, Distance = _options.Distance, CentreHeight = _options.CentreHeight,
                WandLength = ir?.FixedWandLength ?? _options.WandLength, ErrorScale = _options.ErrorScale,
            };
            Source = new DemoAimerSource(new DemoAimer(o), _clock);
            return Source;
        }
    }
}
