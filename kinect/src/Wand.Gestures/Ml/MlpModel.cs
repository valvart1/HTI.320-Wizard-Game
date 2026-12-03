using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;

namespace Wand.Gestures.Ml
{
    /// <summary>
    /// A small trained neural network (multi-layer perceptron) that turns stroke features into class
    /// probabilities, loaded from the text file written by kinect/ml/model/train_final.py. Logistic
    /// regression is the same thing with no hidden layer. No libraries: a forward pass is only a few
    /// multiplications and additions per weight.
    /// <para>
    /// The file (text, '.' as the decimal separator, '#' lines are comments):
    /// <code>
    /// # Wand gesture model v1
    /// classes none thrust circle zigzag swipe_up
    /// threshold 0.6
    /// features start_x start_y ...            (StrokeFeatures.Names, in this order)
    /// mean 0.12 -0.3 ...                       (per feature: x_scaled = (x - mean) / scale)
    /// scale 0.2 0.4 ...
    /// layer relu 78 16                         (activation, inputs, outputs)
    /// w 0.1 -0.2 ...                           (one line per output: its weight for each input)
    /// ...
    /// b 0.01 ...                               (one bias per output)
    /// layer softmax 16 5                       (the last layer: probabilities that sum to 1)
    /// ...
    /// </code>
    /// </para>
    /// </summary>
    public sealed class MlpModel
    {
        public const string Header = "# Wand gesture model v1";

        private sealed class Layer
        {
            public string Activation;   // relu, tanh, logistic, identity or softmax
            public int Inputs;
            public double[][] Weights;  // [output][input]
            public double[] Bias;       // [output]
        }

        private readonly List<Layer> _layers = new List<Layer>();
        private double[] _mean;
        private double[] _scale;

        private MlpModel() { }

        /// <summary>The class names in output order, e.g. none, thrust, circle, zigzag, swipe_up.</summary>
        public IReadOnlyList<string> Classes { get; private set; }

        /// <summary>The feature names the model expects, in order (must equal <see cref="StrokeFeatures.Names"/>).</summary>
        public IReadOnlyList<string> FeatureNames { get; private set; }

        /// <summary>A spell is only cast if its probability is at least this (chosen when the model was trained).</summary>
        public double Threshold { get; private set; }

        /// <summary>The comment lines of the file (how and when the model was made).</summary>
        public IReadOnlyList<string> Comments { get; private set; }

        /// <summary>Number of weights and biases, e.g. for a log line.</summary>
        public int ParameterCount => _layers.Sum(l => l.Bias.Length * (l.Inputs + 1));

        /// <summary>The hidden layer sizes, e.g. "16" or "" for logistic regression.</summary>
        public string HiddenLayers => string.Join("x", _layers.Take(_layers.Count - 1).Select(l => l.Bias.Length));

        /// <summary>Class probabilities (in <see cref="Classes"/> order) for one feature vector.</summary>
        public double[] Probabilities(IReadOnlyList<double> features)
        {
            if (features == null || features.Count != _mean.Length)
                throw new ArgumentException("expected " + _mean.Length + " features", nameof(features));
            var x = new double[features.Count];
            for (int i = 0; i < x.Length; i++)
                x[i] = (features[i] - _mean[i]) / _scale[i];

            foreach (Layer layer in _layers)
            {
                var y = new double[layer.Bias.Length];
                for (int o = 0; o < y.Length; o++)
                {
                    double sum = layer.Bias[o];
                    double[] w = layer.Weights[o];
                    for (int i = 0; i < x.Length; i++)
                        sum += w[i] * x[i];
                    y[o] = sum;
                }
                Activate(layer.Activation, y);
                x = y;
            }
            return x;
        }

        private static void Activate(string activation, double[] v)
        {
            switch (activation)
            {
                case "relu":
                    for (int i = 0; i < v.Length; i++) v[i] = Math.Max(0, v[i]);
                    break;
                case "tanh":
                    for (int i = 0; i < v.Length; i++) v[i] = Math.Tanh(v[i]);
                    break;
                case "logistic":
                    for (int i = 0; i < v.Length; i++) v[i] = 1 / (1 + Math.Exp(-v[i]));
                    break;
                case "softmax":
                    double max = v.Max(), total = 0;
                    for (int i = 0; i < v.Length; i++) { v[i] = Math.Exp(v[i] - max); total += v[i]; }
                    for (int i = 0; i < v.Length; i++) v[i] /= total;
                    break;
                // identity: nothing to do
            }
        }

        // ------------------------------------------------------------------ loading

        public static MlpModel LoadFromFile(string path)
        {
            using (var reader = new StreamReader(path))
                return Load(reader);
        }

        /// <summary>Reads a model file. A broken or incomplete file throws InvalidDataException with its line number.</summary>
        public static MlpModel Load(TextReader reader)
        {
            var model = new MlpModel();
            var comments = new List<string>();
            int lineNumber = 0;
            string first = reader.ReadLine();
            lineNumber++;
            if (first == null || first.Trim().TrimStart('﻿') != Header)
                throw new InvalidDataException("not a gesture model: the first line must be '" + Header + "'");

            Layer layer = null;
            int rowsExpected = 0;
            var rows = new List<double[]>();
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                lineNumber++;
                string text = line.Trim();
                if (text.Length == 0)
                    continue;
                if (text.StartsWith("#", StringComparison.Ordinal))
                {
                    comments.Add(text.TrimStart('#').Trim());
                    continue;
                }
                string[] parts = text.Split((char[])null, StringSplitOptions.RemoveEmptyEntries);
                string key = parts[0];
                string[] values = parts.Skip(1).ToArray();
                try
                {
                    switch (key)
                    {
                        case "classes": model.Classes = values; break;
                        case "features": model.FeatureNames = values; break;
                        case "threshold": model.Threshold = Numbers(values, 1)[0]; break;
                        case "mean": model._mean = Numbers(values, -1); break;
                        case "scale": model._scale = Numbers(values, -1); break;
                        case "layer":
                            if (layer != null)
                                throw new InvalidDataException("the previous layer has no 'b' line");
                            if (values.Length != 3)
                                throw new InvalidDataException("expected 'layer ACTIVATION INPUTS OUTPUTS'");
                            int inputs = (int)Numbers(values.Skip(1).Take(1).ToArray(), 1)[0];
                            rowsExpected = (int)Numbers(values.Skip(2).ToArray(), 1)[0];
                            layer = new Layer { Activation = values[0], Inputs = inputs };
                            rows.Clear();
                            if (!new[] { "relu", "tanh", "logistic", "identity", "softmax" }.Contains(layer.Activation))
                                throw new InvalidDataException("unknown activation '" + layer.Activation + "'");
                            if (inputs <= 0 || rowsExpected <= 0)
                                throw new InvalidDataException("a layer needs at least one input and one output");
                            break;
                        case "w":
                            if (layer == null || rows.Count >= rowsExpected)
                                throw new InvalidDataException("a 'w' line outside a layer, or too many of them");
                            rows.Add(Numbers(values, layer.Inputs));
                            break;
                        case "b":
                            if (layer == null || rows.Count != rowsExpected)
                                throw new InvalidDataException("'b' must follow the layer's " + rowsExpected + " 'w' lines");
                            layer.Weights = rows.ToArray();
                            layer.Bias = Numbers(values, rowsExpected);
                            model._layers.Add(layer);
                            layer = null;
                            break;
                        default:
                            throw new InvalidDataException("unknown line '" + key + "'");
                    }
                }
                catch (InvalidDataException ex)
                {
                    throw new InvalidDataException("model line " + lineNumber + ": " + ex.Message, ex);
                }
            }

            model.Comments = comments;
            model.Check(layer);
            return model;
        }

        /// <summary>Is the model complete and consistent (sizes match from features to classes)?</summary>
        private void Check(Layer unfinished)
        {
            if (unfinished != null)
                throw new InvalidDataException("the model file ends in the middle of a layer");
            if (Classes == null || Classes.Count < 2 || FeatureNames == null || _mean == null || _scale == null || _layers.Count == 0)
                throw new InvalidDataException("the model file is incomplete (classes, features, mean, scale and at least one layer are needed)");
            if (_mean.Length != FeatureNames.Count || _scale.Length != FeatureNames.Count)
                throw new InvalidDataException("mean and scale need one number per feature");
            if (_scale.Any(s => !(s > 0)))
                throw new InvalidDataException("every scale must be greater than 0");
            int width = FeatureNames.Count;
            foreach (Layer l in _layers)
            {
                if (l.Inputs != width)
                    throw new InvalidDataException("a layer has " + l.Inputs + " inputs, but there are " + width + " numbers going into it");
                width = l.Bias.Length;
            }
            if (width != Classes.Count)
                throw new InvalidDataException("the last layer has " + width + " outputs for " + Classes.Count + " classes");
            if (_layers[_layers.Count - 1].Activation != "softmax")
                throw new InvalidDataException("the last layer must be softmax (probabilities)");
        }

        /// <summary>Parses invariant-culture numbers; <paramref name="count"/> -1 = any number of them.</summary>
        private static double[] Numbers(string[] values, int count)
        {
            if (count >= 0 && values.Length != count)
                throw new InvalidDataException("expected " + count + " number(s), got " + values.Length);
            var result = new double[values.Length];
            for (int i = 0; i < values.Length; i++)
            {
                if (!double.TryParse(values[i], NumberStyles.Float, CultureInfo.InvariantCulture, out result[i])
                    || double.IsNaN(result[i]) || double.IsInfinity(result[i]))
                    throw new InvalidDataException("'" + values[i] + "' is not a number");
            }
            return result;
        }
    }
}
