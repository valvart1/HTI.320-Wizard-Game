namespace Wand.Gestures
{
    /// <summary>
    /// Names one finished movement (a <see cref="GestureSegment"/>: tip positions and their times).
    /// <see cref="TemplateGestureRecognizer"/> uses its template <see cref="GestureClassifier"/> unless one of
    /// these is set as its <see cref="TemplateGestureRecognizer.StrokeClassifier"/>, e.g. the trained model
    /// <see cref="Ml.MlStrokeClassifier"/>. Everything else the recognizer does (quiet casts, the rest pose,
    /// the minimum spell size) stays the same.
    /// </summary>
    public interface IStrokeClassifier
    {
        /// <summary>
        /// The best gesture and whether it is accepted as a spell. Gesture "" (not accepted) means the
        /// movement had no real extent.
        /// </summary>
        Classification Classify(GestureSegment segment);
    }
}
