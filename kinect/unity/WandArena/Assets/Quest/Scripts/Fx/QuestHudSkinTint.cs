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
    ///  - the pips' sockets and glints show only while their pip does (the HUD shows six pips in medium's Act I)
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
        [Tooltip("The pips' sockets and glints (QuestHudSkin), each shown only while its pip (same index in pipOf) is: the HUD shows more or fewer pips by act.")]
        public GameObject[] pipDecor = new GameObject[0];
        public GameObject[] pipOf = new GameObject[0];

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
            // The first step's spell (Build 1: per step, with StepChanged).
            QuestSpellEntry spell = QuestEvents.Instance.spells.ForStage(stage);
            return spell != null ? spell.tint.color : Color.white;
        }

        private void OnStageChanged(QuestStage stage)
        {
            BlendTo(ColorFor(stage));
        }

        // The walk to the next stage already shows that stage's card (QuestEvents.NextStage). The victory's
        // push-in keeps the last stage's colour.
        private void OnCameraMoveStarted(int fromStation, int toStation, float seconds)
        {
            QuestStage next = QuestEvents.Instance != null ? QuestEvents.Instance.NextStage : QuestStage.Victory;
            if (next == QuestStage.Victory) return;
            BlendTo(ColorFor(next));
        }

        private void BlendTo(Color color)
        {
            if (color == to) return;
            from = Color.Lerp(from, to, blend);
            to = color;
            blend = 0f;
        }

        private void LateUpdate()
        {
            for (int i = 0; i < pipDecor.Length && i < pipOf.Length; i++)
            {
                if (pipDecor[i] == null || pipOf[i] == null) continue;
                bool on = pipOf[i].activeSelf;
                if (pipDecor[i].activeSelf != on) pipDecor[i].SetActive(on);
            }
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
