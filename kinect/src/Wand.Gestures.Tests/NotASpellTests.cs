using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Wand.Gestures.Tests
{
    /// <summary>
    /// Negative templates (GestureTemplates.NotASpell, "none"): recorded movements that are not spells, such
    /// as raising the arm into position. They can only veto a spell that looks like them; they never become
    /// a gesture themselves.
    /// </summary>
    public class NotASpellTests
    {
        // A 45 cm stroke straight up: a perfect swipe up for the built-in templates.
        private static readonly List<Vec3> Upward = GestureTemplates.Line(new Vec3(0.2f, -0.3f, 0.3f), new Vec3(0.2f, 0.15f, 0.3f), Vec3.Zero);

        private static List<Vec3> Circle()
        {
            var points = new List<Vec3>();
            for (int i = 0; i <= 60; i++)
            {
                double a = 2 * Math.PI * 1.05 * i / 60;
                points.Add(new Vec3((float)(0.2 * Math.Cos(a)), (float)(0.2 * Math.Sin(a)), 0.3f));
            }
            return points;
        }

        /// <summary>The built-in templates plus one "none" template: an arm raise that goes straight up too (60 cm).</summary>
        private static GestureTemplates WithRaise()
        {
            GestureTemplates templates = GestureTemplates.CreateDefault();
            templates.AddTemplate(GestureTemplates.NotASpell, GestureTemplates.Line(new Vec3(0.25f, -0.8f, 0.25f), new Vec3(0.25f, -0.2f, 0.3f), Vec3.Zero));
            return templates;
        }

        [Fact]
        public void WithoutNegativeTemplates_NothingChanges()
        {
            Classification c = new GestureClassifier(GestureTemplates.CreateDefault()).Classify(Upward);
            Assert.True(c.Accepted && c.Gesture == SpellBook.SwipeUp, c.ToString());
            Assert.Equal(0f, c.NotASpellConfidence);
            Assert.False(c.Scores.ContainsKey(GestureTemplates.NotASpell));
        }

        [Fact]
        public void AMovementThatLooksLikeANegativeTemplate_IsRejected_ButStillNamesTheClosestSpell()
        {
            Classification c = new GestureClassifier(WithRaise()).Classify(Upward);
            Assert.False(c.Accepted, c.ToString());
            Assert.Equal(SpellBook.SwipeUp, c.Gesture); // the closest *spell* (cast_fail's "best"), never "none"
            Assert.NotEqual(GestureTemplates.NotASpell, c.RunnerUp);
            Assert.True(c.NotASpellConfidence > 0.9f, c.ToString());
            Assert.True(c.Confidence - c.NotASpellConfidence < new RecognizerOptions().RejectMargin, c.ToString());
            Assert.Equal(c.NotASpellConfidence, c.Scores[GestureTemplates.NotASpell]);
            Assert.Contains("none", c.ToString());
        }

        [Fact]
        public void RejectMargin_DecidesHowClearlyTheSpellMustWin()
        {
            // A margin of -1 can never veto: the spell is accepted as without the negative template.
            var lenient = new GestureClassifier(WithRaise(), new RecognizerOptions { RejectMargin = -1f });
            Classification c = lenient.Classify(Upward);
            Assert.True(c.Accepted && c.Gesture == SpellBook.SwipeUp, c.ToString());
        }

        [Fact]
        public void OtherSpells_AreNotAffected()
        {
            Classification c = new GestureClassifier(WithRaise()).Classify(Circle());
            Assert.True(c.Accepted && c.Gesture == SpellBook.Circle, c.ToString());
            Assert.True(c.Confidence - c.NotASpellConfidence > 0.5f, c.ToString());
        }

        [Fact]
        public void OnlyNegativeTemplates_NeverGiveAGesture()
        {
            var templates = new GestureTemplates();
            templates.AddTemplate(GestureTemplates.NotASpell, Upward);
            Classification c = new GestureClassifier(templates).Classify(Upward);
            Assert.False(c.Accepted);
            Assert.Equal("", c.Gesture);
        }

        [Fact]
        public void NegativeTemplates_AreNoGesture_AndSurviveSaveAndLoad()
        {
            GestureTemplates templates = WithRaise();
            Assert.Equal(TestUtil.AllGestures.OrderBy(g => g), templates.Gestures.OrderBy(g => g));
            Assert.Equal(1, templates.NotASpellCount);

            var text = new StringWriter();
            templates.Save(text);
            GestureTemplates loaded = GestureTemplates.Load(new StringReader(text.ToString()));
            Assert.Equal(templates.Count, loaded.Count);
            Assert.Equal(1, loaded.NotASpellCount);
            Assert.False(new GestureClassifier(loaded).Classify(Upward).Accepted);
        }
    }
}
