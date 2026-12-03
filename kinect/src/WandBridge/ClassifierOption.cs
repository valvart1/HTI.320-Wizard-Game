using System;
using System.IO;
using Wand.Gestures;
using Wand.Gestures.Ml;
using static System.FormattableString;

namespace WandBridge
{
    /// <summary>
    /// --classifier combined|templates|ml [--model FILE]: which classifier names the movements.
    /// <list type="bullet">
    /// <item><c>combined</c> (the default): the templates (templates\gestures.txt, see --templates) name the spell,
    /// and the small trained veto model in models\veto.txt (or --model FILE) may say "not a spell"
    /// (<see cref="TemplatesWithVeto"/>, made by kinect/ml/model/train_veto.py).</item>
    /// <item><c>templates</c>: the templates alone.</item>
    /// <item><c>ml</c>: the trained stroke classifier in models\gesture-mlp.txt (or --model FILE) alone, made by
    /// kinect/ml/model/train_final.py.</item>
    /// </list>
    /// Everything else (segmenting, quiet casts, the rest pose, the minimum spell size, the messages) is the
    /// same for all three. Why combined is the default: kinect/ml/README.md, "The decision".
    /// </summary>
    internal static class ClassifierOption
    {
        public const string Combined = "combined";
        public const string Templates = "templates";
        public const string Ml = "ml";

        /// <summary>The veto model shipped with the bridge (the build copies src\WandBridge\models there).</summary>
        public static string DefaultVetoFile =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "models", "veto.txt");

        /// <summary>The trained stroke classifier shipped with the bridge, for --classifier ml.</summary>
        public static string DefaultModelFile =>
            Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "models", "gesture-mlp.txt");

        /// <summary>"combined", "templates" or "ml" (a usage error for anything else, or for --model with templates).</summary>
        public static string Kind(CommandLine cmd)
        {
            string kind = cmd.GetString("classifier", Combined).Trim().ToLowerInvariant();
            if (kind != Combined && kind != Templates && kind != Ml)
                throw new UsageException("--classifier must be 'combined', 'templates' or 'ml', not '" + cmd.GetString("classifier", "") + "'");
            if (kind == Templates && cmd.HasValue("model"))
                throw new UsageException("--model only goes with --classifier combined or ml (the templates have --templates)");
            return kind;
        }

        /// <summary>The model file: --model FILE, else the shipped one for this kind (null for templates).</summary>
        public static string ModelPath(CommandLine cmd)
        {
            string kind = Kind(cmd);
            if (kind == Templates)
                return null;
            return cmd.GetString("model", kind == Ml ? DefaultModelFile : DefaultVetoFile);
        }

        /// <summary>
        /// The stroke classifier the command line asks for: null for the templates alone (the recognizer's own
        /// classifier), the templates with the veto model, or the trained model alone. <paramref name="templates"/>
        /// are the ones the recognizer uses (null = the built-in ones). A missing or broken model file gives an
        /// error with its path.
        /// </summary>
        public static IStrokeClassifier Load(CommandLine cmd, GestureTemplates templates = null)
        {
            string kind = Kind(cmd);
            if (kind == Templates)
                return null;
            MlStrokeClassifier model = LoadModel(ModelPath(cmd));
            if (kind == Ml)
                return model;
            // The same templates and options as the recognizer would use on its own.
            var templateClassifier = new GestureClassifier(templates ?? GestureTemplates.CreateDefault(), new RecognizerOptions());
            return new TemplatesWithVeto(templateClassifier, model);
        }

        private static MlStrokeClassifier LoadModel(string path)
        {
            CommandLine.CheckPath(path);
            try
            {
                return MlStrokeClassifier.LoadFromFile(path);
            }
            catch (Exception ex) when (OfflineRecording.IsFileProblem(ex))
            {
                throw new InvalidDataException("cannot load the gesture model from " + path + ": " + ex.Message, ex);
            }
        }

        /// <summary>
        /// For the start-up line, e.g. "veto model models\veto.txt (no hidden layer)" or
        /// "ML model models\gesture-mlp.txt (16 hidden units, threshold 0.55)"; null for the templates alone.
        /// </summary>
        public static string Describe(IStrokeClassifier classifier, CommandLine cmd)
        {
            MlStrokeClassifier ml = classifier as MlStrokeClassifier ?? (classifier as TemplatesWithVeto)?.Veto;
            if (ml == null)
                return null;
            string hidden = ml.Model.HiddenLayers.Length > 0 ? ml.Model.HiddenLayers + " hidden units" : "no hidden layer";
            return classifier is TemplatesWithVeto
                ? Invariant($"veto model {ModelPath(cmd)} ({hidden})")
                : Invariant($"ML model {ModelPath(cmd)} ({hidden}, threshold {ml.Threshold:0.##})");
        }
    }
}
