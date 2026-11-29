using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;

namespace Wand.Core.Pointing
{
    /// <summary>Settings for <see cref="PointingFitter.Fit"/>.</summary>
    public sealed class PointingFitOptions
    {
        /// <summary>The TV's diagonal (inches): fixes the screen's size.</summary>
        public float DiagonalInches = 65f;

        /// <summary>The TV's width / height.</summary>
        public float Aspect = 16f / 9f;

        /// <summary>Where the Kinect is: true below the TV, false above it, null = try both and keep the better fit.</summary>
        public bool? KinectBelowTv = null;

        /// <summary>A dot hold needs at least this many usable frames for a model.</summary>
        public int MinFramesPerDot = 5;

        /// <summary>Huber threshold of the robust fit (cm on the TV).</summary>
        public float HuberCm = 5f;

        /// <summary>Compute the leave-one-dot-out errors (and choose by them); false: choose by the fit's own error.</summary>
        public bool LeaveOneDotOut = true;

        /// <summary>The models to try (null: all).</summary>
        public AimModelKind[] Models = null;

        /// <summary>
        /// On a near tie (within this many cm of the best score) eye-tape is chosen, and a tape model is always chosen over
        /// the bare forearm (which ignores the wrist). One round of dots cannot tell the models apart well: on 29 Nov a
        /// round pointed with the wand straight at the dots chose the forearm (4.1 cm vs elbow-tape 4.7, eye-tape 6.2),
        /// while across three rounds with different grips eye-tape held up best (leave-one-round-out 7.6 cm, elbow-tape
        /// 14.4, hand-tape 22, forearm 25: the Kinect's hand joint moves with the grip; the head does not). 0: the best
        /// score wins.
        /// </summary>
        public float PreferEyeTapeCm = 1.5f;

        /// <summary>
        /// Fit a yaw/pitch bias per person (around a shared one) when the samples have several people. The screen and the
        /// model then do not bend toward one person's habit, but the file keeps one bias (the shared one plus the people's
        /// mean), and people with different habits (eye vs hand aimers) are each off by their own bias: the reported errors
        /// are with the file's bias. Off by default: one shared fit is the best single calibration for a mixed group.
        /// </summary>
        public bool PersonBias = false;

        /// <summary>
        /// Several people: the file keeps this person's own bias (the shared one + theirs; implies
        /// <see cref="PersonBias"/>), and the reported errors are this person's. Null: the shared + the mean bias.
        /// </summary>
        public string BiasPerson = null;

        /// <summary>Levenberg-Marquardt iterations of a full fit.</summary>
        public int MaxIterations = 80;
    }

    /// <summary>One model's fit.</summary>
    public sealed class PointingModelReport
    {
        /// <summary>The model.</summary>
        public AimModelKind Model;

        /// <summary>True when the model could be fitted (enough dots).</summary>
        public bool Ok;

        /// <summary>Why not, or a remark.</summary>
        public string Note = "";

        /// <summary>Frames and dot holds used.</summary>
        public int Frames, Dots;

        /// <summary>Per-dot errors of the fit (cm on the TV, degrees at the player's distance): median and 90th percentile.</summary>
        public float MedianCm, P90Cm, MedianDegrees, P90Degrees;

        /// <summary>Leave-one-dot-out errors (each dot predicted by a fit without it): median and 90th percentile.</summary>
        public float LooMedianCm, LooP90Cm, LooMedianDegrees;

        /// <summary>
        /// Leave-one-round-out errors (each round, a person at one place, predicted by a fit without it): how well the
        /// model carries over to another distance or place. 0 with a single round.
        /// </summary>
        public float LoroMedianCm, LoroP90Cm;

        /// <summary>
        /// Per frame (every frame the model can aim at, the dot's place as the truth), with the saved calibration: the
        /// number <c>PointingTool eval</c> gives for the file. Larger than the per-dot errors (one median frame per dot hold),
        /// which are closer to the smoothed pointer.
        /// </summary>
        public float FrameMedianCm, FrameP90Cm;

        /// <summary>Whether the Kinect came out below the TV.</summary>
        public bool KinectBelowTv;

        /// <summary>This model's calibration (null when not Ok).</summary>
        public PointingCalibration Calibration;

        /// <summary>
        /// Where this model points for one frame (u, v not clamped, no live filtering), or false when it cannot aim or was
        /// not fitted. The pred_&lt;model&gt;_u/v columns of the predictions file.
        /// </summary>
        public bool TryPredict(in AimInput input, out float u, out float v)
        {
            u = v = 0f;
            if (!Ok || Calibration == null) return false;
            return AimModels.TryAim(Model, Model == AimModelKind.Forearm ? Calibration.Forearm : Calibration.Params,
                Calibration.Screen, input, out u, out v);
        }

        /// <summary>
        /// The error the models are compared by (cm): the leave-one-dot-out median, averaged with the leave-one-round-out
        /// median when there are several rounds; the fit's own median when neither is known.
        /// </summary>
        public float Score => LooMedianCm > 0f ? (LoroMedianCm > 0f ? 0.5f * (LooMedianCm + LoroMedianCm) : LooMedianCm) : MedianCm;
    }

    /// <summary>The result of <see cref="PointingFitter.Fit"/>.</summary>
    public sealed class PointingFitResult
    {
        /// <summary>The chosen calibration (screen, best model, forearm fallback, stats); null when nothing could be fitted.</summary>
        public PointingCalibration Best;

        /// <summary>Every model tried, in <see cref="AimModels.All"/> order.</summary>
        public readonly List<PointingModelReport> Models = new List<PointingModelReport>();

        /// <summary>Frames read, dot holds formed.</summary>
        public int Samples, Holds;

        /// <summary>The mean distance of the players from the TV (m).</summary>
        public float MeanDistance;

        /// <summary>True when a bias was fitted per person (the file keeps one: <see cref="BiasPerson"/>'s, else the mean).</summary>
        public bool PersonBias;

        /// <summary>The person whose own bias the file keeps (null: the shared + mean bias, or a single person's own).</summary>
        public string BiasPerson;

        /// <summary>Remarks for the summary.</summary>
        public readonly List<string> Notes = new List<string>();

        /// <summary>
        /// The chosen model's pointer error (cm on the TV): its leave-one-dot-out median, else its fit median; 0 without Best.
        /// </summary>
        public float BestErrorCm
        {
            get
            {
                if (Best == null) return 0f;
                PointingModelReport r = Report(Best.Model);
                if (r == null) return Best.LooMedianCm > 0f ? Best.LooMedianCm : Best.MedianErrorCm;
                return r.LooMedianCm > 0f ? r.LooMedianCm : r.MedianCm;
            }
        }

        /// <summary>
        /// Writes the predictions file: the samples' metadata lines (when given) and the chosen screen
        /// (<c># screen_center=x y z</c>, <c># screen_right</c>, <c># screen_up</c>, <c># screen_size=w h</c>,
        /// <c># best_model=</c>), then the samples' columns + <c>pred_&lt;model&gt;_u pred_&lt;model&gt;_v</c> for every model
        /// (NaN where it cannot aim) + <c>best_model</c>. Needs <see cref="Best"/>.
        /// </summary>
        public void WritePredictions(string path, IEnumerable<PointingSample> samples, IEnumerable<KeyValuePair<string, string>> metadata = null)
        {
            if (Best == null) throw new InvalidOperationException("No calibration was fitted: nothing to predict with.");
            var ci = CultureInfo.InvariantCulture;
            using (var w = new StreamWriter(path, false, new UTF8Encoding(false)))
            {
                if (metadata != null)
                    foreach (var kv in metadata)
                        if (!kv.Key.StartsWith("screen_", StringComparison.Ordinal) || kv.Key == "screen_inches")
                            if (kv.Key != "best_model")
                                w.WriteLine("# " + kv.Key + "=" + kv.Value);
                ScreenGeometry s = Best.Screen;
                w.WriteLine("# screen_center=" + V(s.Center));
                w.WriteLine("# screen_right=" + V(s.Right));
                w.WriteLine("# screen_up=" + V(s.Up));
                w.WriteLine("# screen_size=" + s.Width.ToString("F4", ci) + " " + s.Height.ToString("F4", ci));
                w.WriteLine("# best_model=" + AimModels.Name(Best.Model));
                var header = new StringBuilder(PointingSamplesTsv.Header);
                foreach (var m in Models)
                    header.Append("\tpred_").Append(AimModels.Name(m.Model)).Append("_u\tpred_").Append(AimModels.Name(m.Model)).Append("_v");
                header.Append("\tbest_model");
                w.WriteLine(header.ToString());
                string best = AimModels.Name(Best.Model);
                var line = new StringBuilder(1024);
                foreach (PointingSample row in samples)
                {
                    line.Clear();
                    line.Append(PointingSamplesTsv.FormatRow(row));
                    foreach (var m in Models)
                    {
                        bool ok = m.TryPredict(row.Input, out float u, out float v);
                        line.Append('\t').Append(N(ok, u)).Append('\t').Append(N(ok, v));
                    }
                    line.Append('\t').Append(best);
                    w.WriteLine(line.ToString());
                }
            }
        }

        private static string V(Vec3 v) =>
            v.X.ToString("F4", CultureInfo.InvariantCulture) + " " + v.Y.ToString("F4", CultureInfo.InvariantCulture) + " " + v.Z.ToString("F4", CultureInfo.InvariantCulture);

        private static string N(bool ok, float x) =>
            !ok || float.IsNaN(x) || float.IsInfinity(x) ? "NaN" : x.ToString("F6", CultureInfo.InvariantCulture);

        /// <summary>The report of one model, or null.</summary>
        public PointingModelReport Report(AimModelKind kind)
        {
            foreach (var r in Models)
                if (r.Model == kind) return r;
            return null;
        }

        /// <summary>A small table: per model the holds used, errors in cm and degrees, leave-one-dot-out; then the choice.</summary>
        public string Summary()
        {
            var sb = new StringBuilder();
            var ci = CultureInfo.InvariantCulture;
            sb.AppendFormat(ci, "{0} frames, {1} dot holds, players {2:F1} m from the TV on average", Samples, Holds, MeanDistance).AppendLine();
            if (PersonBias)
                sb.AppendLine(BiasPerson != null
                    ? "a bias per person was fitted; the file keeps " + BiasPerson + "'s: the errors below are " + BiasPerson + "'s with it"
                    : "a bias per person was fitted; the file keeps the shared + the people's mean bias: the errors below are with it");
            foreach (string note in Notes) sb.AppendLine(note);
            sb.AppendLine("model        dots  median cm  90th cm  median deg  leave-dot-out cm (90th)  leave-round-out cm (90th)  per frame cm (90th)");
            foreach (var r in Models)
            {
                if (!r.Ok)
                {
                    sb.AppendFormat(ci, "{0,-11}  {1,4}  not fitted: {2}", AimModels.Name(r.Model), r.Dots, r.Note).AppendLine();
                    continue;
                }
                sb.AppendFormat(ci, "{0,-11}  {1,4}  {2,9:F1}  {3,7:F1}  {4,10:F2}  {5,9:F1} ({6,5:F1})        {7,12}     {8,7:F1} ({9,5:F1}){10}",
                    AimModels.Name(r.Model), r.Dots, r.MedianCm, r.P90Cm, r.MedianDegrees, r.LooMedianCm, r.LooP90Cm,
                    r.LoroMedianCm > 0f ? string.Format(ci, "{0:F1} ({1,5:F1})", r.LoroMedianCm, r.LoroP90Cm) : "-",
                    r.FrameMedianCm, r.FrameP90Cm,
                    Best != null && Best.Model == r.Model ? "    <- best" : "").AppendLine();
            }
            if (Best == null)
                sb.AppendLine("no calibration: not enough dots with the player (and the tape) seen.");
            else
                sb.Append("chosen: ").AppendLine(Best.Describe());
            return sb.ToString();
        }
    }

    /// <summary>
    /// Fits the screen's pose and the aim models to calibration samples (see the class remarks in the source).
    /// </summary>
    public static partial class PointingFitter
    {
        /// <summary>
        /// Fits every model to <paramref name="samples"/> (all people and rounds), compares them by the leave-one-dot-out
        /// error and returns the best with its forearm fallback. Never throws for bad data: a result without Best then.
        /// </summary>
        public static PointingFitResult Fit(IReadOnlyList<PointingSample> samples, PointingFitOptions options)
        {
            return FitCore(samples, options ?? new PointingFitOptions());
        }
    }
}
