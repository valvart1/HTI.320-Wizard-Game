using System.Globalization;
using KinectWand;
using UnityEngine;

namespace WandDemo
{
    /// <summary>
    /// Screen text drawn with IMGUI (no UI package needed): the big spell name that fades out, the wand
    /// cursor, and the help line at the bottom. The connection/sensor/fps panel in the top-left corner is
    /// KinectWand's WandDebugView.
    /// </summary>
    public class DemoHud : MonoBehaviour
    {
        // The big spell name covers the band where targets float (a levitated one rises right into it), so it
        // stays at full strength only briefly and is gone before the effect is over.
        private const float BigTextSeconds = 1.5f;
        private const float BigTextHoldSeconds = 0.5f;

        private WandInput wand;
        private string bigText = "";
        private string smallText = "";
        private Color bigColor = Color.white;
        private float bigTextTime = -100f;
        private bool bigTextIsFail;

        private GUIStyle bigStyle;
        private GUIStyle smallStyle;
        private GUIStyle helpStyle;
        private GUIStyle titleStyle;
        private int stylesForHeight;

        public void Init(WandInput wandInput)
        {
            wand = wandInput;
        }

        public void ShowSpell(string spell, string gesture, float confidence, Color color)
        {
            bigText = spell.ToUpperInvariant();
            smallText = gesture + "  " + Mathf.RoundToInt(confidence * 100f).ToString(CultureInfo.InvariantCulture) + " %";
            bigColor = color;
            bigTextTime = Time.unscaledTime;
            bigTextIsFail = false;
        }

        public void ShowFail(string reason, string best)
        {
            bigText = "fizzle...";
            smallText = reason.Replace('_', ' ') + (string.IsNullOrEmpty(best) ? "" : "   (closest: " + best + ")");
            bigColor = DemoSpells.FailColor;
            bigTextTime = Time.unscaledTime;
            bigTextIsFail = true;
        }

        private void OnGUI()
        {
            if (Event.current.type != EventType.Repaint || wand == null) return;
            EnsureStyles();
            DrawCursor();
            DrawBigText();
            DrawHelp();
        }

        private void DrawCursor()
        {
            if (!wand.PlayerPresent || !(wand.IsConnected || wand.IsFakeActive)) return;
            float size = Mathf.Round(Screen.height * 0.05f);
            Vector2 p = wand.ScreenPoint;
            var rect = new Rect(p.x * Screen.width - size * 0.5f, (1f - p.y) * Screen.height - size * 0.5f, size, size);
            Color previous = GUI.color;
            GUI.color = wand.IsTracked ? new Color(1f, 0.9f, 0.6f, 0.75f) : new Color(0.6f, 0.6f, 0.6f, 0.4f);
            GUI.DrawTexture(rect, DemoArt.Reticle);
            GUI.color = previous;
        }

        private void DrawBigText()
        {
            float age = Time.unscaledTime - bigTextTime;
            if (age > BigTextSeconds || bigText.Length == 0) return;

            float alpha = age < BigTextHoldSeconds ? 1f : 1f - (age - BigTextHoldSeconds) / (BigTextSeconds - BigTextHoldSeconds);
            float pop = 1f + 0.35f * Mathf.Pow(1f - Mathf.Clamp01(age / 0.2f), 2f); // starts big, settles quickly
            if (bigTextIsFail) pop = 1f;

            float w = Screen.width, h = Screen.height;
            var bigRect = new Rect(0f, h * 0.22f, w, h * 0.2f);
            var smallRect = new Rect(0f, h * 0.40f, w, h * 0.06f);

            Matrix4x4 previousMatrix = GUI.matrix;
            GUIUtility.ScaleAroundPivot(new Vector2(pop, pop), bigRect.center);
            Shadowed(bigRect, bigText, bigStyle, bigColor, alpha);
            GUI.matrix = previousMatrix;
            Shadowed(smallRect, smallText, smallStyle, new Color(0.9f, 0.9f, 0.9f), alpha * 0.9f);
        }

        private void DrawHelp()
        {
            float w = Screen.width, h = Screen.height;
            string help;
            if (wand.IsFakeActive)
                help = "Fake mode: move mouse = wand, keys 1-4 = spells, 0 = fail\n1 bolt     2 shield     3 lightning     4 levitate";
            else if (!wand.IsConnected)
                help = "Waiting for WandBridge on UDP port " + (wand.Receiver != null ? wand.Receiver.Port : 5065) + " ...";
            else if (!wand.PlayerPresent)
                help = "WandBridge connected. Step in front of the Kinect.";
            else
                help = "thrust = bolt     circle = shield     zigzag = lightning     swipe up = levitate";

            Shadowed(new Rect(0f, h * 0.86f, w, h * 0.12f), help, helpStyle, new Color(0.85f, 0.88f, 1f), 0.9f);
            Shadowed(new Rect(0f, h * 0.015f, w - h * 0.02f, h * 0.05f), "Kinect Wand Demo", titleStyle,
                     new Color(0.7f, 0.72f, 0.85f), 0.6f);
        }

        private static void Shadowed(Rect rect, string text, GUIStyle style, Color color, float alpha)
        {
            Color previous = GUI.color;
            float offset = Mathf.Max(1f, style.fontSize * 0.04f);
            GUI.color = new Color(0f, 0f, 0f, alpha * 0.8f);
            GUI.Label(new Rect(rect.x + offset, rect.y + offset, rect.width, rect.height), text, style);
            GUI.color = new Color(color.r, color.g, color.b, alpha);
            GUI.Label(rect, text, style);
            GUI.color = previous;
        }

        private void EnsureStyles()
        {
            int h = Screen.height;
            if (bigStyle != null && stylesForHeight == h) return;
            stylesForHeight = h;
            bigStyle = MakeStyle(Mathf.RoundToInt(h * 0.13f), FontStyle.Bold, TextAnchor.MiddleCenter);
            smallStyle = MakeStyle(Mathf.RoundToInt(h * 0.035f), FontStyle.Normal, TextAnchor.MiddleCenter);
            helpStyle = MakeStyle(Mathf.RoundToInt(h * 0.03f), FontStyle.Normal, TextAnchor.MiddleCenter);
            titleStyle = MakeStyle(Mathf.RoundToInt(h * 0.025f), FontStyle.Bold, TextAnchor.UpperRight);
        }

        private static GUIStyle MakeStyle(int fontSize, FontStyle fontStyle, TextAnchor alignment)
        {
            var style = new GUIStyle(GUI.skin.label)
            {
                fontSize = Mathf.Max(8, fontSize),
                fontStyle = fontStyle,
                alignment = alignment,
                wordWrap = false,
                richText = false,
            };
            style.normal.textColor = Color.white; // GUI.color tints it
            return style;
        }
    }
}
