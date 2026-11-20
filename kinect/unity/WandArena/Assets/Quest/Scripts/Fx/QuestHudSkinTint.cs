using UnityEngine;
using UnityEngine.UI;

namespace WandQuest
{
    /// <summary>
    /// The living part of the HUD's skin (the editor script QuestHudSkin builds the rest):
    ///  - the accents of the objective card (the glow inside its frame, the medallion's ring) take the colour of
    ///    the spell the current obstacle needs, with a short blend when the stage changes; the HUD shows the next
    ///    obstacle's card as soon as the camera starts walking there, so the colour changes then too
    ///  - the spell line and the victory title are set in a serif typeface of the operating system (Palatino
    ///    Linotype or Georgia on Windows); if neither is installed they keep the built-in font
    /// It changes colours and fonts only, never positions, sizes or texts: those are the gameplay's.
    /// </summary>
    [DefaultExecutionOrder(-20)]    // the fonts are swapped before any text is drawn or prewarmed
    public class QuestHudSkinTint : MonoBehaviour
    {
        [Tooltip("Graphics that take the spell's colour (their own alpha is kept).")]
        public Graphic[] accents = new Graphic[0];
        [Tooltip("Texts set in the serif typeface.")]
        public Text[] serifTexts = new Text[0];
        [Tooltip("Typefaces to try, in this order.")]
        public string[] serifNames = { "Palatino Linotype", "Georgia" };
        [Tooltip("A serif runs smaller than the built-in font at the same size: points added to keep it as readable.")]
        public int serifExtraSize = 2;
        public bool useSerif = true;
        public float blendSeconds = 0.5f;

        private Color from = Color.white, to = Color.white;
        private float blend = 1f;

        private void Awake()
        {
            if (useSerif) ApplySerif();
        }

        private void Start()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events == null || events.spells == null)
            {
                enabled = false;
                return;
            }
            events.StageChanged += OnStageChanged;
            events.CameraMoveStarted += OnCameraMoveStarted;
            from = to = ColorFor(events.Stage);
            Apply(to);
        }

        private void OnDestroy()
        {
            if (QuestEvents.Instance == null) return;
            QuestEvents.Instance.StageChanged -= OnStageChanged;
            QuestEvents.Instance.CameraMoveStarted -= OnCameraMoveStarted;
        }

        private void ApplySerif()
        {
            string installed = null;
            string[] names = Font.GetOSInstalledFontNames();
            foreach (string wanted in serifNames)
            {
                if (System.Array.IndexOf(names, wanted) < 0) continue;
                installed = wanted;
                break;
            }
            if (installed == null) return;
            Font serif = Font.CreateDynamicFontFromOSFont(installed, 20);
            if (serif == null) return;
            foreach (Text text in serifTexts)
            {
                if (text == null) continue;
                text.font = serif;
                text.fontSize += serifExtraSize;
            }
        }

        private static Color ColorFor(QuestStage stage)
        {
            QuestSpellEntry spell = QuestEvents.Instance.spells.ForStage(stage == QuestStage.Victory ? QuestStage.Crystal : stage);
            return spell != null ? spell.tint.color : Color.white;
        }

        private void OnStageChanged(QuestStage stage)
        {
            BlendTo(ColorFor(stage));
        }

        // Station n is where stage n is played, so the walk to station n already shows stage n's card.
        private void OnCameraMoveStarted(int fromStation, int toStation, float seconds)
        {
            BlendTo(ColorFor((QuestStage)Mathf.Clamp(toStation, 0, (int)QuestStage.Victory)));
        }

        private void BlendTo(Color color)
        {
            if (color == to) return;
            from = Color.Lerp(from, to, blend);
            to = color;
            blend = 0f;
        }

        private void Update()
        {
            if (blend >= 1f) return;        // nothing changes between stages: the canvas is left alone
            blend = Mathf.MoveTowards(blend, 1f, Time.unscaledDeltaTime / Mathf.Max(blendSeconds, 0.01f));
            Apply(Color.Lerp(from, to, blend));
        }

        private void Apply(Color c)
        {
            foreach (Graphic accent in accents)
            {
                if (accent == null) continue;
                c.a = accent.color.a;
                accent.color = c;
            }
        }
    }
}
