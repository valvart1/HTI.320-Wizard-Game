using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Wand.Gestures;
using Wand.Gestures.Ml;

namespace WandBridge.Tests
{
    /// <summary>
    /// --classifier combined|templates|ml: the default "combined" (the templates with the veto model
    /// src/WandBridge/models/veto.txt), the templates alone, or the trained stroke classifier
    /// (src/WandBridge/models/gesture-mlp.txt) instead of the templates. The model files are copied next to the
    /// tests as next to WandBridge.exe.
    /// </summary>
    public class MlClassifierTests
    {
        private static IStrokeClassifier Load(params string[] args) => ClassifierOption.Load(CommandLine.Parse(args));

        [Fact]
        public void ClassifierOption_CombinedByDefault_TemplatesAndMlCanBeChosen()
        {
            // The default is the templates with the veto model (kinect/ml/README.md, "The decision").
            var combined = Assert.IsType<TemplatesWithVeto>(Load("run"));
            Assert.Equal(new[] { "none", "thrust", "circle", "zigzag", "swipe_up" }, combined.Veto.Model.Classes);
            Assert.IsType<TemplatesWithVeto>(Load("eval", "x.rec", "--classifier", "Combined"));
            Assert.StartsWith("veto model ", ClassifierOption.Describe(combined, CommandLine.Parse(new[] { "run" })));
            // train_veto.py's selection picks the model type (with sessions 1-2 a logistic regression, with 1-3 an MLP).
            Assert.Matches(@"veto\.txt \((no hidden layer|\d+ hidden units)\)$", ClassifierOption.Describe(combined, CommandLine.Parse(new[] { "run" })));

            Assert.Null(Load("run", "--classifier", "templates"));
            Assert.Null(Load("eval", "x.rec", "--classifier", "templates"));

            IStrokeClassifier ml = Load("eval", "x.rec", "--classifier", "ml");
            var model = Assert.IsType<MlStrokeClassifier>(ml);
            Assert.Equal(new[] { "none", "thrust", "circle", "zigzag", "swipe_up" }, model.Model.Classes);
            Assert.StartsWith("ML model ", ClassifierOption.Describe(ml, CommandLine.Parse(new[] { "run", "--classifier", "ML" })));

            // Every command that runs the recognizer takes it.
            foreach (string[] args in new[]
                     {
                         new[] { "run", "--classifier=ml" },
                         new[] { "replay", "x.rec", "--classifier", "ml" },
                         new[] { "record", "x.rec", "--classifier", "ml" },
                         new[] { "segments", "x.rec", "--out", "y.jsonl", "--classifier", "ml" },
                     })
            {
                Assert.IsType<MlStrokeClassifier>(Load(args));
            }
        }

        [Fact]
        public void ClassifierOption_Mistakes_AreUsageErrorsOrNameTheFile()
        {
            Assert.Contains("must be 'combined', 'templates' or 'ml'", Assert.Throws<UsageException>(() => Load("run", "--classifier", "mlp")).Message);
            Assert.Contains("--model only goes with --classifier combined or ml",
                Assert.Throws<UsageException>(() => Load("run", "--classifier", "templates", "--model", "m.txt")).Message);
            Assert.Throws<UsageException>(() => CommandLine.Parse(new[] { "train", "out.txt", "x.rec", "--classifier", "ml" }));

            var ex = Assert.Throws<InvalidDataException>(() => Load("eval", "x.rec", "--classifier", "ml", "--model", "no_such_model.txt"));
            Assert.Contains("no_such_model.txt", ex.Message);
            ex = Assert.Throws<InvalidDataException>(() => Load("eval", "x.rec", "--model", "no_such_veto.txt")); // the default, combined
            Assert.Contains("no_such_veto.txt", ex.Message);

            string notAModel = Path.Combine(AppContext.BaseDirectory, "templates", "gestures.txt");
            ex = Assert.Throws<InvalidDataException>(() => Load("eval", "x.rec", "--classifier", "ml", "--model", notAModel));
            Assert.Contains("not a gesture model", ex.Message);
        }

        [Theory]
        [InlineData("idle_162804.rec")]
        [InlineData("empty_162804.rec")]
        public void ShippedModel_NoSpellWhenThePlayerCastsNone(string file)
        {
            // These two recordings are part of the model's training data, so this is a check that the bridge runs
            // the model as trained (the honest numbers are in kinect/ml/README.md), not an accuracy test.
            ListSink sent = EvalWithModel(file);

            Assert.Empty(sent.Spells);
            Assert.Equal(sent.OfType("cast_start").Count, sent.OfType("cast_fail").Count);
            Assert.InRange(sent.OfType("cast_start").Count, 0, 2); // as with the templates (RealRecordingTests)
        }

        [Fact]
        public void StrokeExport_WithTheModel_AgreesWithWhatEvalSends()
        {
            const string file = "idle_162804.rec";
            ListSink sent = EvalWithModel(file);
            OfflineRecording recording = OfflineRecording.Load(Path.Combine(AppContext.BaseDirectory, "TestData", "real", file));

            List<ExportedStroke> strokes = StrokeExport.Run(recording, null, false, Load("segments", "x", "--out", "y", "--classifier", "ml"));

            Assert.NotEmpty(strokes);
            Assert.Equal(sent.Spells, strokes.Where(s => s.Bridge == "spell").Select(s => s.Gesture));
            Assert.Equal(sent.OfType("cast_fail").Select(m => m.Raw("reason")), strokes.Where(s => s.Bridge == "cast_fail").Select(s => s.Reason));
            // Every completed stroke was classified by the model: its best guess is a spell name, never "none".
            Assert.All(strokes.Where(s => s.Segmenter == "completed"), s => Assert.Contains(s.Gesture, new[] { "thrust", "circle", "zigzag", "swipe_up" }));
        }

        [Fact]
        public void Combined_UsesTheTemplatesTheRecognizerUses()
        {
            GestureTemplates shipped = Bridge.ShippedTemplates();
            var combined = Assert.IsType<TemplatesWithVeto>(ClassifierOption.Load(CommandLine.Parse(new[] { "run" }), shipped));
            Assert.Same(shipped, combined.Templates.Templates);

            // Without a templates file the recognizer uses the built-in templates, and so does the combination.
            combined = Assert.IsType<TemplatesWithVeto>(ClassifierOption.Load(CommandLine.Parse(new[] { "run" }), null));
            Assert.Equal(GestureTemplates.CreateDefault().Count, combined.Templates.Templates.Count);
        }

        [Theory]
        [InlineData("idle_162804.rec")]
        [InlineData("empty_162804.rec")]
        public void DefaultClassifier_NoSpellWhenThePlayerCastsNone(string file)
        {
            // In-sample (both files are training data of the templates and the veto model): checks the wiring.
            ListSink sent = EvalWithDefaultClassifier(file);

            Assert.Empty(sent.Spells);
            Assert.Equal(sent.OfType("cast_start").Count, sent.OfType("cast_fail").Count);
            Assert.InRange(sent.OfType("cast_start").Count, 0, 2); // as with the templates alone (RealRecordingTests)
        }

        [Fact]
        public void StrokeExport_WithTheDefaultClassifier_AgreesWithWhatEvalSends()
        {
            const string file = "idle_162804.rec";
            ListSink sent = EvalWithDefaultClassifier(file);
            OfflineRecording recording = OfflineRecording.Load(Path.Combine(AppContext.BaseDirectory, "TestData", "real", file));

            GestureTemplates shipped = Bridge.ShippedTemplates();
            List<ExportedStroke> strokes = StrokeExport.Run(recording, shipped, false, ClassifierOption.Load(CommandLine.Parse(new[] { "segments", "x", "--out", "y" }), shipped));

            Assert.NotEmpty(strokes);
            Assert.Equal(sent.Spells, strokes.Where(s => s.Bridge == "spell").Select(s => s.Gesture));
            Assert.Equal(sent.OfType("cast_fail").Select(m => m.Raw("reason")), strokes.Where(s => s.Bridge == "cast_fail").Select(s => s.Reason));
        }

        private static ListSink EvalWithModel(string file) =>
            Eval(file, () => new PipelineSettings { Replay = true, StrokeClassifier = Load("eval", file, "--classifier", "ml") });

        /// <summary>What the bridge does by default: the shipped templates with the shipped veto model.</summary>
        private static ListSink EvalWithDefaultClassifier(string file) => Eval(file, () =>
        {
            GestureTemplates shipped = Bridge.ShippedTemplates();
            IStrokeClassifier combined = ClassifierOption.Load(CommandLine.Parse(new[] { "eval", file }), shipped);
            return new PipelineSettings { Replay = true, Templates = shipped, StrokeClassifier = combined };
        });

        /// <summary>Loads (under the Finnish culture, like the laptop) and runs one real recording through the bridge.</summary>
        private static ListSink Eval(string file, Func<PipelineSettings> settings)
        {
            var sink = new ListSink();
            using (CultureScope.Finnish())
            {
                var pipeline = new BridgePipeline(settings(), new[] { sink });
                OfflineRecording.Load(Path.Combine(AppContext.BaseDirectory, "TestData", "real", file)).RunThrough(pipeline);
            }
            return sink;
        }
    }
}
