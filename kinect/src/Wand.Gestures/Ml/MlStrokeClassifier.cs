using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Wand.Gestures.Ml
{
    /// <summary>
    /// The trained stroke classifier: <see cref="StrokeFeatures"/> describe the movement, a small neural
    /// network (<see cref="MlpModel"/>, trained in kinect/ml/model) gives a probability for each class
    /// (none, thrust, circle, zigzag, swipe_up), and the most likely spell is accepted if it is more likely
    /// than "none" and at least as likely as the model's threshold. Use it in the recognizer with
    /// <see cref="TemplateGestureRecognizer.StrokeClassifier"/> (WandBridge: --classifier ml).
    /// <para>
    /// The Classification it returns: Gesture = the most likely spell (never "none", so cast_fail's "best"
    /// is a real gesture), Confidence = its probability, RunnerUp = the next most likely class (may be
    /// "none"), Scores = every class's probability. Thread-safe (nothing changes after loading).
    /// </para>
    /// </summary>
    public sealed class MlStrokeClassifier : IStrokeClassifier
    {
        public const string NoneClass = "none";

        private readonly int _none;

        public MlStrokeClassifier(MlpModel model, double? threshold = null)
        {
            Model = model ?? throw new ArgumentNullException(nameof(model));
            if (!model.FeatureNames.SequenceEqual(StrokeFeatures.Names))
                throw new InvalidDataException("the model was trained with other features than StrokeFeatures computes "
                                               + "(retrain it with kinect/ml/model/train_final.py)");
            _none = model.Classes.ToList().IndexOf(NoneClass);
            if (_none < 0)
                throw new InvalidDataException("the model has no '" + NoneClass + "' class");
            Threshold = threshold ?? model.Threshold;
        }

        public MlpModel Model { get; }

        /// <summary>The smallest probability a spell needs (default: the model's own threshold).</summary>
        public double Threshold { get; }

        /// <summary>Loads a model file written by kinect/ml/model/train_final.py.</summary>
        public static MlStrokeClassifier LoadFromFile(string path) => new MlStrokeClassifier(MlpModel.LoadFromFile(path));

        /// <summary>The class probabilities of a movement (in <see cref="MlpModel.Classes"/> order), or null if it did not really move.</summary>
        public double[] Probabilities(GestureSegment segment)
        {
            double[] features = segment == null ? null : StrokeFeatures.Compute(segment.Points, segment.Times);
            return features == null ? null : Model.Probabilities(features);
        }

        public Classification Classify(GestureSegment segment)
        {
            double[] p = Probabilities(segment);
            if (p == null)
                return new Classification("", 0f, "", 0f, false, new Dictionary<string, float>());

            // The most likely spell (the first one wins a tie), and the most likely other class.
            int best = -1;
            for (int k = 0; k < p.Length; k++)
            {
                if (k != _none && (best < 0 || p[k] > p[best]))
                    best = k;
            }
            int runnerUp = -1;
            for (int k = 0; k < p.Length; k++)
            {
                if (k != best && (runnerUp < 0 || p[k] > p[runnerUp]))
                    runnerUp = k;
            }

            // "none" wins a tie with the best spell (as numpy's argmax: none is the first class).
            bool accepted = p[best] > p[_none] && p[best] >= Threshold;
            var scores = new Dictionary<string, float>();
            for (int k = 0; k < p.Length; k++)
                scores[Model.Classes[k]] = (float)p[k];
            return new Classification(Model.Classes[best], (float)p[best], Model.Classes[runnerUp], (float)p[runnerUp], accepted, scores);
        }
    }
}
