using KinectWand;
using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// Decides which target a spell goes to. The bridge's ScreenPoint is where the hand is, and a gesture
    /// moves the hand (a zigzag ends low, a swipe ends high), so the aim is latched when the gesture
    /// starts (CastStarted) and that point is used for the spell. Without a recent cast_start the current
    /// point is used. A showcase should always hit: the nearest target is always picked.
    /// </summary>
    public class AimService : MonoBehaviour
    {
        public ArenaTarget[] targets;
        public Camera viewCamera;
        [Tooltip("Seconds a latched aim stays valid.")]
        public float latchSeconds = 2.5f;
        [Tooltip("Vertical distance counts this much less than horizontal (the targets stand side by side).")]
        public float verticalWeight = 0.35f;

        /// <summary>The screen point (viewport 0..1) the last pick used.</summary>
        public Vector2 LatchedPoint { get; private set; } = new Vector2(0.5f, 0.5f);

        private WandInput wand;
        private float latchedAt = float.NegativeInfinity;

        private void Start()
        {
            wand = WandInput.Instance;
            if (wand != null) wand.CastStarted += OnCastStarted;
        }

        private void OnDestroy()
        {
            if (wand != null) wand.CastStarted -= OnCastStarted;
        }

        private void OnCastStarted()
        {
            LatchedPoint = wand.ScreenPoint;
            latchedAt = Time.unscaledTime;
        }

        /// <summary>True while a gesture is being drawn (the aim is latched).</summary>
        public bool IsLatched => Time.unscaledTime - latchedAt < latchSeconds;

        /// <summary>The target for a spell that was just recognized.</summary>
        public ArenaTarget PickForSpell()
        {
            if (!IsLatched) LatchedPoint = wand.ScreenPoint;
            latchedAt = float.NegativeInfinity;     // one spell per latch
            return Nearest(LatchedPoint);
        }

        /// <summary>The target the wand points at right now (for the aim cue).</summary>
        public ArenaTarget Current()
        {
            return Nearest(IsLatched ? LatchedPoint : wand.ScreenPoint);
        }

        public ArenaTarget Nearest(Vector2 viewportPoint)
        {
            ArenaTarget best = null;
            float bestDistance = float.MaxValue;
            foreach (ArenaTarget target in targets)
            {
                Vector3 v = viewCamera.WorldToViewportPoint(target.RestAimPoint);
                float dx = v.x - viewportPoint.x, dy = (v.y - viewportPoint.y) * verticalWeight;
                float d = dx * dx + dy * dy;
                if (d < bestDistance) { bestDistance = d; best = target; }
            }
            return best;
        }
    }
}
