using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The night coming in through the gate (QUEST-SPEC-ACTS-2-3.md 8.3 point 4: "where the gate opens, a painted patch
    /// of moonlight on the chamber's floor"): the gate chamber is on its own rendering layer, so the yard's moon does
    /// not light it, and that moon shines away from the gate anyway. These cards (a cool spill on the floor inside the
    /// gate, a faint haze in the opening) follow how far the gate's leaves stand open, whoever opens them (FX's
    /// QuestGateFx, a jump past the key, the tour). Shut, they are switched off and cost nothing.
    /// </summary>
    public class QuestGateNight : MonoBehaviour
    {
        [Tooltip("GateLeaves (its LeafL is read).")]
        public Transform leaves;
        [Tooltip("The cards shown with the opening (their material's _Color is scaled).")]
        public Renderer[] cards = new Renderer[0];
        [Tooltip("Degrees of the leaf at which the cards are at full strength.")]
        public float fullAt = 70f;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private Transform leaf;
        private Color[] full;
        private MaterialPropertyBlock block;
        private float shown = -1f;

        private void Awake()
        {
            leaf = leaves != null ? leaves.Find(QuestNames.LeafL) : null;
            block = new MaterialPropertyBlock();
            full = new Color[cards.Length];
            for (int i = 0; i < cards.Length; i++)
                full[i] = cards[i] != null && cards[i].sharedMaterial != null && cards[i].sharedMaterial.HasProperty(ColorId) ? cards[i].sharedMaterial.GetColor(ColorId) : Color.white;
            Apply(0f);
        }

        private void LateUpdate()
        {
            if (leaf == null) return;
            float angle = Mathf.Abs(Mathf.DeltaAngle(0f, leaf.localEulerAngles.y));
            Apply(Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(angle / Mathf.Max(fullAt, 1f))));
        }

        private void Apply(float amount)
        {
            if (Mathf.Approximately(amount, shown)) return;
            shown = amount;
            for (int i = 0; i < cards.Length; i++)
            {
                if (cards[i] == null) continue;
                cards[i].enabled = amount > 0.001f;
                if (!cards[i].enabled) continue;
                block.SetColor(ColorId, full[i] * amount);
                cards[i].SetPropertyBlock(block);
            }
        }
    }
}
