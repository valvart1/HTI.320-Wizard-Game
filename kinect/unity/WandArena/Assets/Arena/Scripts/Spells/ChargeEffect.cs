using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// The moment between "the player started a gesture" (cast_start) and its result: the tip brightens,
    /// motes spiral into it, the candle flames lean toward the wand and the room holds its breath.
    /// If no result arrives within 2.5 s (a lost datagram) the charge simply fades.
    /// </summary>
    public class ChargeEffect : MonoBehaviour
    {
        public WandRig rig;
        public WandTip tip;
        public GestureRibbon ribbon;
        public float timeout = 2.5f;

        public bool IsCharging { get; private set; }

        private float startedAt;
        private float moteCarry;

        public void Begin()
        {
            IsCharging = true;
            startedAt = Time.unscaledTime;
            ribbon.BeginCharge();
            ArenaAudio.Play(Sfx.Charge, rig.TipPosition, 0.6f);
        }

        /// <summary>The gesture got its result (the director then tells the ribbon how to end).</summary>
        public void End()
        {
            IsCharging = false;
        }

        private void Update()
        {
            if (!IsCharging) return;
            float age = Time.unscaledTime - startedAt;
            if (age > timeout)
            {
                IsCharging = false;
                ribbon.EndFail(false);
                return;
            }

            tip.Charge = 1f;
            FxLibrary fx = FxLibrary.Instance;
            // About 35 motes spiral in from 25 cm during the first 0.4 s, then a trickle.
            float rate = age < 0.4f ? 90f : 12f;
            moteCarry += rate * Time.unscaledDeltaTime;
            int n = (int)moteCarry;
            moteCarry -= n;
            Vector3 centre = rig.TipPosition;
            for (int i = 0; i < n; i++)
            {
                Vector3 offset = Random.onUnitSphere * 0.25f;
                Vector3 inward = -offset / 0.3f;                                 // arrives in 0.3 s
                Vector3 swirl = Vector3.Cross(offset, rig.TipDirection).normalized * 0.35f;
                fx.Emit(fx.motes, 1, centre + offset, 0f, inward + swirl, 0f, 1f, 1f, fx.Palette.charge.color, 0.014f, 0.3f);
            }

            RoomReactions room = RoomReactions.Instance;
            if (room != null)
            {
                room.LeanFlames(centre, 0.06f);
                room.DimFlames(0.85f, 0.6f);
                room.BoostRunes(1f);
            }
            if (PostPulse.Instance != null) PostPulse.Instance.Hold(PostBeat.Charge, 1f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.HoldFov(-1f);
        }
    }
}
