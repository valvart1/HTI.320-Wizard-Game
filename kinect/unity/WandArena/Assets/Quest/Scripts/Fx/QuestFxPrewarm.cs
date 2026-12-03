using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// Takes the first-time costs behind the start fade (ArenaBootstrap calls IPrewarm), so they do not show as
    /// a stutter in the middle of the quest:
    ///  - every material of the scene is drawn once on a small sample quad. Most of the temple is switched off
    ///    or out of sight at the start, and the graphics driver only prepares a shader when something is first
    ///    drawn with it: without this, that happens on arriving in each room and at each spell's first effect.
    ///  - every letter the HUD can show is asked for in every size and style it is used in. The HUD's fonts
    ///    draw their letters into a texture on first use, and a new objective line would otherwise cost a frame.
    /// The scene builder collects the materials (QuestFxBuilder.Prewarm) and the texts.
    /// </summary>
    public class QuestFxPrewarm : MonoBehaviour, IPrewarm
    {
        public Transform viewCamera;
        [Tooltip("The parent of the sample quads: one per material, laid out in a grid. Switched off after the warm-up.")]
        public GameObject samples;
        [Tooltip("Every text of the HUD.")]
        public Text[] texts = new Text[0];
        [Tooltip("Letters the HUD may show that are not plain ASCII (collected from the spell table and the scene's texts).")]
        public string extraGlyphs = "";
        [Tooltip("Warm only if this object is active when the warm-up begins (the storyline's list: the corridor's breach, " +
                 "a length part, is shown in medium and full). Empty: always.")]
        public GameObject onlyIfActive;

        private bool warming;

        private const string Ascii = " !\"#$%&'()*+,-./0123456789:;<=>?@ABCDEFGHIJKLMNOPQRSTUVWXYZ[\\]^_`abcdefghijklmnopqrstuvwxyz{|}~";

        private void Awake()
        {
            samples.SetActive(false);
        }

        public void PrewarmBegin()
        {
            warming = onlyIfActive == null || onlyIfActive.activeInHierarchy;
            if (!warming) return;
            samples.transform.SetPositionAndRotation(viewCamera.position + viewCamera.forward * 3f, viewCamera.rotation);
            samples.SetActive(true);
            RequestGlyphs();
        }

        public void PrewarmEnd()
        {
            samples.SetActive(false);
            warming = false;
        }

        private void RequestGlyphs()
        {
            string glyphs = Ascii + extraGlyphs;
            var done = new HashSet<(Font, int)>();      // one request per font and size
            foreach (Text text in texts)
            {
                if (text == null || text.font == null || !text.font.dynamic) continue;
                // The canvas scales with the window: the letters are drawn at the size they have on screen.
                int size = Mathf.CeilToInt(text.fontSize * text.pixelsPerUnit);
                if (!done.Add((text.font, size))) continue;
                text.font.RequestCharactersInTexture(glyphs, size, FontStyle.Normal);
                text.font.RequestCharactersInTexture(glyphs, size, FontStyle.Bold);     // also what <b> in rich text asks for
            }
        }
    }
}
