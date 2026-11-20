using System.Collections.Generic;
using UnityEngine;

namespace WandArena
{
    /// <summary>
    /// The light ribbon the wand tip draws. At rest it is a short trail that grows with speed; while a
    /// gesture is being drawn (charging) it stays long and bright so the player sees the shape. When the
    /// spell is recognized it flashes in the spell's colour and bursts into sparks along the path; when the
    /// cast fails it turns ashen and crumbles.
    /// The points are kept in camera space, so camera shake never bends the ribbon.
    /// </summary>
    [DefaultExecutionOrder(85)]
    public class GestureRibbon : MonoBehaviour
    {
        private const int MaxPoints = 64;

        [Header("Scene references")]
        public WandRig rig;
        public LineRenderer line;           // child of the camera, useWorldSpace = false
        public Transform viewCamera;

        [Header("Look")]
        public Tint idleColor = new Tint(0xC8, 0xDA, 0xFF, 1f);
        public Tint failColor = new Tint(0x6B, 0x66, 0x60, 1f);

        private readonly Vector3[] points = new Vector3[MaxPoints];
        private readonly float[] times = new float[MaxPoints];
        private readonly Vector3[] buffer = new Vector3[MaxPoints];
        private int count;
        private bool charging;
        private float chargeLevel;
        private Color flashColor;
        private float flash;                // 1 right after a success, fades to 0
        private float fail;                 // 1 right after a fail, fades to 0
        private float droop;

        /// <summary>The player started a gesture: keep the whole stroke visible.</summary>
        public void BeginCharge()
        {
            charging = true;
        }

        /// <summary>The gesture became a spell: flash in its colour and shed sparks along the stroke.</summary>
        public void EndSuccess(Tint tint)
        {
            charging = false;
            flashColor = tint.color;
            flash = 1f;
            FxLibrary fx = FxLibrary.Instance;
            if (fx == null) return;
            // Small: these appear half a metre from the camera.
            for (int i = 0; i < count; i += 2)
                fx.Motes(viewCamera.TransformPoint(points[i]), 0.004f, Vector3.up, 180f, 1, tint.color, 0.35f, 0.012f, 0.5f);
        }

        /// <summary>The cast failed: the stroke turns to ash and falls. droopFirst = it sags before it crumbles (too_long).</summary>
        public void EndFail(bool droopFirst)
        {
            charging = false;
            fail = 1f;
            droop = droopFirst ? 0.35f : 0f;
            FxLibrary fx = FxLibrary.Instance;
            if (fx == null) return;
            for (int i = 0; i < count; i += 3)
                fx.Soot(viewCamera.TransformPoint(points[i]), 0.01f, 1, 0.04f, 0.6f);
        }

        /// <summary>The current stroke in world space (oldest point first), for fitting shapes to it.</summary>
        public void GetWorldPoints(List<Vector3> result)
        {
            result.Clear();
            for (int i = 0; i < count; i++) result.Add(viewCamera.TransformPoint(points[i]));
        }

        private void LateUpdate()
        {
            float dt = Time.unscaledDeltaTime;
            float now = Time.unscaledTime;
            chargeLevel = Mathf.MoveTowards(chargeLevel, charging ? 1f : 0f, dt * (charging ? 8f : 2.5f));
            flash = Mathf.MoveTowards(flash, 0f, dt * 2.5f);
            fail = Mathf.MoveTowards(fail, 0f, dt * 2f);

            float speed = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.15f, 1.2f, rig.Speed));
            float life = Mathf.Lerp(Mathf.Lerp(0.12f, 0.6f, speed), 0.9f, Mathf.Max(chargeLevel, flash));

            // Add the tip if it moved, drop what is too old.
            Vector3 tip = rig.TipLocal;
            if (rig.TrackedBlend > 0.5f && (count == 0 || (points[count - 1] - tip).sqrMagnitude > 0.004f * 0.004f))
            {
                if (count == MaxPoints) Shift(1);
                points[count] = tip;
                times[count] = now;
                count++;
            }
            int expired = 0;
            while (expired < count && now - times[expired] > life) expired++;
            if (expired > 0) Shift(expired);

            // A failed stroke sags, then falls.
            if (fail > 0f)
            {
                float fall = droop > 0f ? 0.05f : 0.5f * (1f - fail) + 0.1f;
                droop = Mathf.Max(0f, droop - dt);
                for (int i = 0; i < count; i++) points[i].y -= fall * dt;
            }

            // The last point follows the tip exactly, so the ribbon stays attached.
            int n = count;
            for (int i = 0; i < n; i++) buffer[i] = points[i];
            if (n > 0 && n < MaxPoints) buffer[n++] = tip;
            line.positionCount = n;
            if (n > 0) line.SetPositions(buffer);

            float brightness = Mathf.Max(Mathf.Lerp(speed * 0.7f, 1f, chargeLevel), flash * 1.6f) * rig.TrackedBlend;
            Color color = Color.Lerp(idleColor.color, flashColor, flash);
            color = Color.Lerp(color, failColor.color, fail);
            brightness = Mathf.Max(brightness, fail * 0.6f);
            line.widthMultiplier = Mathf.Lerp(Mathf.Lerp(0.004f, 0.018f, speed), 0.016f, chargeLevel) * (1f + flash);
            Color head = color * brightness;
            head.a = 1f;
            line.endColor = head;                               // newest point
            line.startColor = new Color(head.r, head.g, head.b, 0f) * 0.2f;
        }

        private void Shift(int by)
        {
            for (int i = by; i < count; i++)
            {
                points[i - by] = points[i];
                times[i - by] = times[i];
            }
            count -= by;
        }
    }
}
