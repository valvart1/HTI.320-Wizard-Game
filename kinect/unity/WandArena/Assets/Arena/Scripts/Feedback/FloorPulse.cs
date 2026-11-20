using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// The room answering a spell: a ring of light runs out over the floor from the impact; when it reaches
    /// the Moonwell the rune ring takes the spell's colour for a moment, and the spell's glyph flares on the
    /// grimoire page.
    /// </summary>
    public class FloorPulse : MonoBehaviour
    {
        public static FloorPulse Instance { get; private set; }

        public RoomReactions room;
        public Grimoire grimoire;
        public Vector3 moonwellCentre = new Vector3(0f, 0f, 9f);
        public float ringSpeed = 15f;       // metres per second (9 m in 0.6 s)

        private Vector4 pendingColor;
        private float pendingAt = -1f;

        private void Awake()
        {
            Instance = this;
        }

        /// <summary>Starts a pulse at a floor position in a spell's colour.</summary>
        public void Pulse(Vector3 position, Tint tint, string spell)
        {
            FxLibrary fx = FxLibrary.Instance;
            if (fx != null) fx.FloorRing(position, tint.Scaled(0.35f), 0.4f, 9f, 0.6f);

            // The Moonwell's brass ring is 3 m from its centre: the runes answer when the ring gets there.
            float distance = Mathf.Max(0f, Vector3.Distance(position, moonwellCentre) - 3f);
            pendingColor = tint.Scaled(0.6f);
            pendingAt = Time.time + distance / ringSpeed;

            if (grimoire != null) grimoire.Flare(ArenaAssets.SpellGlyph(spell), tint.Hdr);
        }

        private void Update()
        {
            if (pendingAt >= 0f && Time.time >= pendingAt)
            {
                pendingAt = -1f;
                if (room != null) room.PulseRunes(pendingColor);
            }
        }
    }
}
