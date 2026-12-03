using System;
using System.Collections.Generic;
using System.Linq;

namespace Wand.Gestures.Ml
{
    /// <summary>
    /// The bridge's default classifier (WandBridge --classifier combined): the template classifier names the
    /// movement and decides whether it is a spell, exactly as it does on its own; then a small trained model,
    /// the "veto" (models\veto.txt, made by kinect/ml/model/train_veto.py), may say "this is not a spell":
    /// if "none" is the veto model's most likely class, the spell is not accepted.
    /// <para>
    /// The veto only ever turns a spell into "no spell". It never casts a spell the templates rejected and never
    /// changes which spell it is, so it can only remove false spells (and, rarely, a real one).
    /// </para>
    /// <para>
    /// Why: the templates compare only the shape of a movement, so an arm raised straight up looks like a swipe
    /// up. The veto model also knows where the movement starts and ends and which way it travels. In the
    /// agreed evaluation (kinect/ml/README.md) the combination kept every spell the templates recognized and
    /// cast no spell on the recorded non-spell movements, while the templates alone cast 1-2.
    /// </para>
    /// <para>
    /// The returned <see cref="Classification"/> is the templates' one; when the veto model ran, its
    /// <see cref="Classification.Scores"/> also hold <see cref="VetoScore"/> = the veto model's probability for
    /// "none" (WandBridge eval prints it). Like <see cref="GestureClassifier"/>, not thread-safe.
    /// </para>
    /// </summary>
    public sealed class TemplatesWithVeto : IStrokeClassifier
    {
        /// <summary>The key of the veto model's "none" probability in <see cref="Classification.Scores"/>.</summary>
        public const string VetoScore = "veto";

        private readonly int _none; // the index of "none" in the veto model's classes

        public TemplatesWithVeto(GestureClassifier templates, MlStrokeClassifier veto)
        {
            Templates = templates ?? throw new ArgumentNullException(nameof(templates));
            Veto = veto ?? throw new ArgumentNullException(nameof(veto));
            _none = veto.Model.Classes.ToList().IndexOf(MlStrokeClassifier.NoneClass); // MlStrokeClassifier checked that it exists
        }

        /// <summary>The template classifier that names the spell.</summary>
        public GestureClassifier Templates { get; }

        /// <summary>The trained model that may veto it (only its probabilities are used, not its threshold).</summary>
        public MlStrokeClassifier Veto { get; }

        /// <summary>
        /// True if the veto model thinks the movement is not a spell: "none" is its most likely class (a tie
        /// counts as "none"). False if the movement had no real extent (the templates reject that anyway).
        /// </summary>
        public bool Vetoes(GestureSegment segment)
        {
            double[] p = Veto.Probabilities(segment);
            return p != null && IsNoneMostLikely(p);
        }

        public Classification Classify(GestureSegment segment)
        {
            Classification c = Templates.Classify(segment.Points);
            if (!c.Accepted)
                return c; // no spell: nothing to veto

            double[] p = Veto.Probabilities(segment);
            if (p == null)
                return c;
            var scores = new Dictionary<string, float>();
            foreach (var pair in c.Scores)
                scores[pair.Key] = pair.Value;
            scores[VetoScore] = (float)p[_none];

            bool accepted = !IsNoneMostLikely(p);
            return new Classification(c.Gesture, c.Confidence, c.RunnerUp, c.RunnerUpConfidence, accepted, scores,
                c.Distance, c.TrimmedStart, c.TrimmedEnd, c.NotASpellConfidence);
        }

        private bool IsNoneMostLikely(double[] p)
        {
            for (int k = 0; k < p.Length; k++)
            {
                if (k != _none && p[k] > p[_none])
                    return false;
            }
            return true;
        }
    }
}
