using System.Collections.Generic;

namespace Wand.Gestures
{
    /// <summary>Settings for <see cref="GestureClassifier"/> and <see cref="TemplateGestureRecognizer"/>.</summary>
    public sealed class RecognizerOptions
    {
        /// <summary>
        /// A gesture is accepted only if its confidence is at least this (0..1). With "none" templates
        /// (<see cref="GestureTemplates.NotASpell"/>) a gesture may have a lower minimum of its own,
        /// <see cref="GestureMinConfidence"/>.
        /// </summary>
        public float MinConfidence { get; set; } = 0.65f;

        /// <summary>
        /// Only with "none" templates (<see cref="GestureTemplates.NotASpell"/>, as in the shipped template file): per
        /// gesture, its own minimum confidence instead of <see cref="MinConfidence"/> (missing = MinConfidence). Lower
        /// only for gestures whose real repetitions keep landing just below MinConfidence while the "none" templates
        /// (<see cref="RejectMargin"/>) and the veto model, not the confidence, keep the non-spell movements of that
        /// shape out. Without "none" templates the confidence is the main guard and MinConfidence applies to every
        /// gesture: with the built-in templates alone, 0.58 made 39 of 100 synthetic swipes down a zigzag and 18 of 100
        /// synthetic arm raises from the side a swipe up (RejectionTests, AdversarialTests).
        /// <para>
        /// Measured by leaving one session out through the bridge (kinect/ml/bridge_loso.sh with --swipe-from-rest, as
        /// the game runs it; one adult player, 104 spells, 152 non-spell strokes). Zigzag: all 5 zigzags that were
        /// missed were raised from the hanging arm, drawn and lowered in one movement; the templates found a zigzag at
        /// 0.600-0.642 (the lowering trimmed off) with no rival (next gesture at most 0.24, "none" templates 0, veto
        /// model 0.00). The most zigzag-like non-spell strokes (the wand brought down after a swipe up) reached 0.58-0.59,
        /// and the "none" templates (0.61-0.71) and the veto model (0.99) reject each of them. Swipe up: two swipes
        /// started at the chest with a dip before the sweep reached 0.587 and 0.608 (the dip and the end trimmed off,
        /// nothing else against them); the most swipe-like non-spell strokes, arm raises from the hanging arm (0.57-0.87),
        /// are rejected by the "none" templates (0.72-0.89) and the veto model (0.70-1.00), not by the confidence.
        /// With 0.58 for both: zigzag 19 -> 24 of 24, swipe up 13 -> 15 of 25 (all spells 78 -> 85 of 104; without
        /// --swipe-from-rest 75 -> 82), no false or wrong spell on the 152 non-spell strokes. 0.55 casts the same, and
        /// 0.60 keeps the weakest zigzag (0.600) only by a hair. The synthetic report (TemplatesWithVetoTests,
        /// ThreeClassifiers_OnSyntheticMovements) does not change at all: 0 spells on the 1100 everyday and non-gesture
        /// movements, 375 of 400 textbook gestures, the same spells on movements from the hanging arm.
        /// </para>
        /// </summary>
        public Dictionary<string, float> GestureMinConfidence { get; set; } = new Dictionary<string, float>
        {
            // 29 Nov evening: for the demo every spell should work as well as possible (no false spell was seen all evening
            // with the retrained templates C1-arm): all four spells from 0.50 (the "none" margin, MinMargin and the veto
            // stay). Replayed with C1-arm: the evening's games 194 -> 244 spells (circle 58 -> 78, thrust 49 -> 72); the
            // class takes: the same spells, one more false (a raise as zigzag: 3 in 128 idle/raise movements) and one
            // swipe up taken for a circle.
            [SpellBook.Zigzag] = 0.50f,
            [SpellBook.SwipeUp] = 0.50f,
            [SpellBook.Circle] = 0.50f,
            // 29 Nov evening: a player's real thrusts kept landing at 0.42-0.57 for his first minute (the Kinect's arm fit
            // still settling: forearm 34 cm, later 30 cm), and no false spell was seen all evening with the retrained
            // templates (C1-arm): thrust lowered from MinConfidence 0.65 to 0.50 (the "none" margin and the veto stay).
            [SpellBook.Thrust] = 0.50f,
        };

        /// <summary>
        /// The minimum confidence of <paramref name="gesture"/> when there are "none" templates: its
        /// <see cref="GestureMinConfidence"/>, else <see cref="MinConfidence"/>.
        /// </summary>
        public float MinConfidenceFor(string gesture) =>
            gesture != null && GestureMinConfidence != null && GestureMinConfidence.TryGetValue(gesture, out float min) ? min : MinConfidence;

        /// <summary>
        /// A movement that was announced (it did not start with the arm hanging, nor right after a cast) and that the
        /// templates accept as a thrust is a thrust unless the veto model (models\veto.txt) gives "none" at least this
        /// probability. 0 = the veto decides as for every other spell ("none" its most likely class).
        /// <para>
        /// Why (1 Dec 2026 user study): a new player's short jabs at the lantern were accepted by the templates (thrust
        /// 0.66-0.77) and vetoed (none 0.66-0.91), so she kept trying. On the labeled strokes (kinect/ml/data) this keeps
        /// all 140 recognized thrusts and adds no false spell: the false thrusts the veto stops are arm raises from the
        /// hanging arm and follow-throughs, which are never announced; the one announced non-spell the templates take
        /// for a thrust has none = 1.00.
        /// </para>
        /// </summary>
        public float AnnouncedThrustVetoLimit { get; set; } = 0.95f;

        /// <summary>... and it beats the best *different* gesture by at least this much confidence.</summary>
        public float MinMargin { get; set; } = 0.1f;

        /// <summary>
        /// Match distance at which confidence drops to 0: confidence = 1 - distance / DistanceScale.
        /// The distance is in normalized units (gesture size = 1), see <see cref="GestureClassifier"/>.
        /// </summary>
        public float DistanceScale { get; set; } = 0.5f;

        /// <summary>
        /// Per-gesture multiplier for <see cref="DistanceScale"/> (missing = 1). Some gestures vary more
        /// between repetitions than others: zigzag corners land anywhere, while a swipe up is just an arc.
        /// A tolerance of 1.3 means the gesture may be 1.3 times as far from its templates for the same confidence.
        /// Tuned on real recordings (kinect/recordings/real, leave-one-out): a real thrust is pulled back
        /// along a different path every time (1.2), and real zigzags vary even more than circles (1.5).
        /// </summary>
        public Dictionary<string, float> Tolerance { get; set; } = new Dictionary<string, float>
        {
            [SpellBook.Thrust] = 1.2f,
            [SpellBook.Circle] = 1.3f,
            [SpellBook.Zigzag] = 1.5f,
        };

        /// <summary>
        /// Only with negative templates (<see cref="GestureTemplates.NotASpell"/>, "none": recorded arm raises,
        /// lowerings, return strokes): a spell is accepted only if its confidence is at least this much higher
        /// than the best "none" template's. Without "none" templates it has no effect.
        /// <para>
        /// Tuned on the labeled real strokes (kinect/ml/templates/protocol.py, strategy "whole+neg/reject"): with
        /// all other options at their defaults, 0.1 was the single best value of -0.05..0.2 (correct spells
        /// minus 2x wrong and 4x false spells, leave-one-repetition-out). The other thresholds were tuned too,
        /// but much lower ones (MinConfidence 0.35) only looked better because the recorded "none" strokes did
        /// all the rejecting; they let everyday movements the recordings do not have through (the synthetic
        /// RejectionTests and AdversarialTests fail), so they were left as they are.
        /// </para>
        /// </summary>
        public float RejectMargin { get; set; } = 0.1f;

        /// <summary>Weight of the travel-direction difference in the match distance (0 = positions only).</summary>
        public float DirectionWeight { get; set; } = 0.3f;

        /// <summary>Paths are compared at this many evenly spaced points.</summary>
        public int ResampleCount { get; set; } = 32;

        /// <summary>
        /// How many points the pairing between path and template may slip (dynamic time warping band;
        /// 0 = strict point-by-point). Lets zigzag corners and circle ends land a little earlier or later.
        /// </summary>
        public int WarpBand { get; set; } = 2;

        /// <summary>Also match every template mirrored left/right (left-handed players, either circle direction, either zigzag side).</summary>
        public bool MirrorInvariant { get; set; } = true;

        /// <summary>
        /// Gestures whose templates are also tried rotated about the z axis (toward the screen) in
        /// <see cref="SpinStepDegrees"/> steps, so it does not matter where a circle starts.
        /// </summary>
        public string[] SpinInvariantGestures { get; set; } = { SpellBook.Circle };

        public double SpinStepDegrees { get; set; } = 15;

        /// <summary>
        /// Every template is also tried tilted by +-this angle about each axis (0 = off), so gestures drawn
        /// at a slight angle still match well: strokes up to about 25 degrees off the thrust axis and 20
        /// degrees off the swipe axis still count. Not more: in the real recordings 15 degrees made the arm
        /// being raised into position a spell (raised to the upper left before a zigzag, about 25 degrees
        /// off vertical: a swipe up; raised forward to chest height, about 40 degrees: a thrust).
        /// </summary>
        public double TiltToleranceDegrees { get; set; } = 10;

        /// <summary>
        /// Per gesture: templates are also tried turned +-this many degrees about the vertical (y) axis, on
        /// top of <see cref="TiltToleranceDegrees"/>. Game space uses the sensor's axes, so a player standing
        /// at the side of the Kinect's view (up to ~35 degrees off its centre line) who faces the screen
        /// thrusts at that angle. Only the thrust needs it: the other gestures are drawn across the screen
        /// plane and still match when turned.
        /// </summary>
        public Dictionary<string, double> ExtraYawDegrees { get; set; } = new Dictionary<string, double>
        {
            [SpellBook.Thrust] = 10,
        };

        /// <summary>
        /// Per gesture: the smallest size (diagonal of the path's bounding box, meters) that counts as that
        /// spell (missing = no minimum). Paths are matched size-free, so without this a quick 15 cm upward
        /// flick, e.g. re-aiming the wand higher on the screen, is a perfect little swipe up. A smaller
        /// match fails with "too_short". About half the nominal sizes (thrust 35 cm, swipe up 45 cm).
        /// </summary>
        public Dictionary<string, float> MinSize { get; set; } = new Dictionary<string, float>
        {
            [SpellBook.Thrust] = 0.17f,
            [SpellBook.SwipeUp] = 0.22f,
        };

        /// <summary>
        /// Lead-in and follow-through: people often raise the arm into position right before a gesture and
        /// lower it right after, without stopping in between, so the movement contains more than the
        /// gesture. If the whole movement is not accepted, the classifier also tries it without its first
        /// and/or last part, in steps of <see cref="TrimStep"/> of the path length up to this fraction at
        /// each end (0 = off). A shortened match loses <see cref="TrimPenalty"/> confidence per trimmed
        /// fraction, so a gesture that fits as a whole always wins.
        /// </summary>
        public float MaxTrim { get; set; } = 0.3f;

        /// <summary>See <see cref="MaxTrim"/>.</summary>
        public float TrimStep { get; set; } = 0.1f;

        /// <summary>See <see cref="MaxTrim"/>: e.g. 0.5 means cutting off 20% of the path costs 0.1 confidence.</summary>
        public float TrimPenalty { get; set; } = 0.5f;

        /// <summary>
        /// Follow-through movements: a movement that starts less than this many seconds after the end of the
        /// previous cast (a spell or a cast_fail; e.g. bringing the arm back after a spell) is not announced
        /// with CastStarted. It is reported only if it turns out to be a spell (CastStarted and Recognized
        /// then come together); anything else it does is dropped silently. 0 = off.
        /// </summary>
        public double FollowThroughTime { get; set; } = 1.0;

        /// <summary>
        /// Getting ready: a movement that starts with the wand tip lower than this (meters, game space y,
        /// so relative to the shoulder center) starts from the rest pose, with the arm hanging. Raising the
        /// arm into position is not a spell, so such a movement is a quiet cast, like a follow-through: no
        /// CastStarted, and only if it turns out to be a spell are CastStarted and Recognized sent together
        /// (the arm may be raised straight into a gesture). Otherwise nothing at all is sent for it, and it
        /// counts as a cast for <see cref="FollowThroughTime"/>, so lowering the arm right after it is
        /// quiet too. NaN = off.
        /// <para>
        /// Measured in the real recordings (kinect/recordings/real, one adult player): movements from the
        /// hanging arm started with the tip at -0.66 to -1.04 m (mostly -0.75 to -0.87 m; the SpineBase joint
        /// at the hips is about -0.55 m), movements with the wand in front of the chest at -0.45 m or higher.
        /// -0.6 m lies between the two. A small child's hanging arm may end above it: raise it (e.g. -0.5).
        /// </para>
        /// <para>
        /// Leaving one session out through the bridge (24 Nov 2026), -0.5 or -0.45 cast exactly the same spells and
        /// send cast_start / cast_fail for 2 fewer non-spell movements (a fidget and walking out, starting at -0.56 and
        /// -0.52 m): no recorded spell needs it. Every movement starting below it fails silently, so a player whose
        /// wand rests higher than the recorded -0.72 to -0.89 m would get no fizzle (and the game no miss) for it.
        /// </para>
        /// </summary>
        public double RestPoseMaxY { get; set; } = -0.6;

        /// <summary>
        /// Return strokes: a movement that starts less than this many seconds after the previous cast ended (a
        /// spell or a cast_fail), where that cast ended, and that heads back toward where the cast started (the
        /// wand pulled back after a thrust, brought down after a swipe up, back to the start after a zigzag) is
        /// a quiet cast like a follow-through (<see cref="FollowThroughTime"/>): announced only together with a
        /// spell, otherwise nothing is sent. Such a silent return still counts for the follow-through time (a
        /// movement less than <see cref="FollowThroughTime"/> after it is quiet, as it was when the return was
        /// announced), but nothing can "go back" from it, so the next spell in the cast's own direction (another
        /// thrust) is announced as usual. 0 = off.
        /// <para>
        /// Measured in the real recordings (kinect/ml/data): with a paper wand the player held the wand still for
        /// 1.1-2.1 s after a thrust or a swipe up before bringing it back, longer than the 1 s follow-through,
        /// so every way back sent cast_start + cast_fail. One hold lasted 3.5 s. A spell is never lost by this:
        /// a quiet movement that is a spell is still cast.
        /// </para>
        /// </summary>
        public double ReturnTime { get; set; } = 3.0;

        /// <summary>
        /// Pieces of one gesture: a movement that is not a spell is also classified joined with the movements
        /// right before it that were no spell either, if each began at most this many seconds after the previous
        /// one ended. If such a join is a spell, it is cast (the join may last at most
        /// <see cref="SegmenterOptions.MaxDuration"/>). 0 = off.
        /// <para>
        /// Why: a player who stops briefly at the corners of a zigzag ends a movement at every corner (the
        /// segmenter ends a movement after <see cref="SegmenterOptions.EndHoldTime"/> of rest), so the zigzag
        /// arrives in pieces, none of which is a zigzag. In the real recordings (kinect/ml/data, session 3) 9 of
        /// 13 zigzags came in 2-3 pieces 0.20-0.30 s apart (the gap includes the next movement's pre-roll); every
        /// gap from 0.25 to 1.0 s joined exactly these 9 and nothing else. Waiting longer before ending every
        /// movement instead would delay every spell and glue a spell to the lowering or return right after it.
        /// Leaving one session out through the bridge (24 Nov 2026) all 9 were cast, and 0.6 or 1.0 cast nothing more:
        /// no zigzag was missed because of its pieces.
        /// </para>
        /// </summary>
        public double JoinGap { get; set; } = 0.4;

        /// <summary>
        /// Swipe up from the rest pose (off by default; WandBridge --swipe-from-rest). Raising the arm from the
        /// hanging position has the shape of a swipe up, so the recorded arm raises among the "none" templates
        /// (<see cref="GestureTemplates.NotASpell"/>) usually veto a swipe up that starts with the arm hanging.
        /// When this is on, a movement from the rest pose (<see cref="RestPoseMaxY"/>) that sweeps up fast and ends
        /// clearly above the head (<see cref="SwipeFromRestMinEndY"/>, <see cref="SwipeFromRestMinRise"/>,
        /// <see cref="SwipeFromRestMinSpeed"/>) is a swipe up if the templates find a swipe up good enough apart
        /// from the "none" templates and the veto model (if any) does not object. Every other movement from the
        /// rest pose stays a quiet "getting ready".
        /// <para>
        /// Off by default because other big upward movements (stretching, waving above the head, raising a hand
        /// to ask a question) can then become a levitate. kinect/SPELL-ACTIVATION.md proposes a safer way.
        /// </para>
        /// <para>
        /// Synthetic movements from the hanging arm (100 each, the shipped templates and veto model): a hand raised
        /// straight up above the head in 0.6-1.2 s becomes a levitate 100 times with this option (56 without it), the
        /// same raise in 1.2-2.2 s (stretching) 99 (54), a quick raise of the hand to the face 30 (29); a raise to the
        /// upper left and waving from the side never. No real recording has such a raise held above the head, so these are not in the "none" templates.
        /// </para>
        /// </summary>
        public bool SwipeFromRest { get; set; }

        /// <summary>
        /// <see cref="SwipeFromRest"/>: the movement must end at least this high (game space y, meters above the
        /// shoulder centre; the top of the head is about +0.25). In the real recordings the swipes from the hanging
        /// arm ended at +0.42 to +0.66 m, the arm raises at -0.04 to +0.29 m (the highest: raised to the upper left
        /// where a zigzag starts, and raised straight up in front of the face).
        /// <para>
        /// Leaving one session out through the bridge (24 Nov 2026): every swipe from the hanging arm was cast (7 of 7),
        /// and lowering this to 0.30, 0.25, 0.20 or 0.15 casts no more spells. From 0.25 down, two arm raises pass
        /// every test of the rule (raised to the upper left before a zigzag: +0.29 m, rise 1.08 m, 4.6 m/s; raised in
        /// front of the face: +0.26 m, rise 1.00 m, 2.4 m/s), and only the veto model (p(none) 0.88 and 0.70) keeps
        /// them from being a levitate; without it both are. The veto model is no safe guard here: it gave a raise above
        /// the head p(none) 0.01. In the synthetic report (movements from the hanging arm, 100 each) 0.25 makes a quick
        /// raise of the hand to the face a levitate 90 times instead of 30 (0.15: 100), just as it makes a swipe that
        /// stops at the face one 92 times instead of 21: the two are the same movement, apart from speed.
        /// </para>
        /// </summary>
        public double SwipeFromRestMinEndY { get; set; } = 0.35;

        /// <summary>
        /// <see cref="SwipeFromRest"/>: the movement must end at least this much higher than it started, meters. The
        /// recorded swipes from the hanging arm rose 1.14-1.48 m, the arm raises up to 1.08 m. Leaving one session out
        /// through the bridge, 0.9 or 0.8 changes nothing (the end height decides).
        /// </summary>
        public double SwipeFromRestMinRise { get; set; } = 1.0;

        /// <summary>
        /// <see cref="SwipeFromRest"/>: the tip must reach at least this speed (m/s, over 0.1 s), so slowly raising
        /// the arm above the head (stretching) stays quiet. The recorded swipes from the hanging arm peaked at
        /// 2.2-7.0 m/s; arm raises at 1.5-3.4 m/s, so speed alone cannot tell them apart. Leaving one session out
        /// through the bridge, 1.5 changes nothing.
        /// </summary>
        public double SwipeFromRestMinSpeed { get; set; } = 2.0;

        /// <summary>How the pose stream is cut into gestures.</summary>
        public SegmenterOptions Segmenter { get; set; } = new SegmenterOptions();
    }
}
