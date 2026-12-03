using UnityEngine;
using UnityEngine.UI;

namespace WandQuest
{
    /// <summary>
    /// The title menu's option (a part of QuestAttuneFx; design 2): a small crystal in a rune ring in the bottom-left
    /// corner, "Attune the wand", "point here and hold" and a [C] key cap. It reads only QuestAttune.MenuVisible, MenuHot
    /// and MenuDwell: idle it is quiet (silver and violet, one teal spark, breathing with the title's prompts); with the
    /// pointer on it it wakes ("hold steady..."); the dwell fills the ring clockwise and the crystal with light from its
    /// heart, exactly as an attunement crystal fills; at full (or the C key: the phase leaves Off) it flashes, the ring
    /// jumps outward and the crystal glides to the screen's centre. After an attunement its heart stays lit and it
    /// says "attuned: three cm" until the scene reloads. Positions are pixels of the 1280 x 720 reference from the
    /// bottom-left corner; the block (x 20..294, y 38..134) lies inside the contract's region, which is never drawn.
    ///
    /// The pointer star: the HUD and its pointer ring are off on the title, so without it the option is found blind.
    /// While the title offers the option and the wand's pointer (WandInput.ScreenPoint, the pointer GAMEPLAY's menu
    /// uses) is in the lower left part of the screen, on its way to the corner, a small cold-white star shows where it
    /// is; and for TryAimSeconds after an attunement that was saved it shows everywhere, so the new aim can be tried.
    /// Never while attuning (the crystals are what to look at).
    /// </summary>
    public partial class QuestAttuneFx
    {
        /// <summary>The emblem's centre (px from the bottom-left corner) and its crystal's half-height (60 px high).</summary>
        private const float EmblemX = 68f, EmblemY = 86f, EmblemUnit = 30f, EmblemRing = 48f;
        /// <summary>The hint under the label: its left edge, its line, its size, and how wide it may be (the title's prompt begins at x 322).</summary>
        private const float HintX = 130f, HintY = 52f, HintWidth = 176f;
        private const int HintSize = 24;
        /// <summary>The [C] key cap: right of the label's two lines (the 24 px hint has the third line to itself).</summary>
        private const float KeyX = 272f, KeyY = 94f;
        /// <summary>After an attunement that was saved, the pointer star shows everywhere for this long ("try your new aim").</summary>
        public const float TryAimSeconds = 10f;
        /// <summary>The pointer star shows while the pointer is left of / below this (the way to the corner), and until it is a little further out.</summary>
        private const float PointerZoneU = 0.5f, PointerZoneV = 0.55f, PointerZoneEdge = 0.04f;

        private RectTransform menu, mEmblem;
        private CanvasGroup menuGroup;
        private RawImage mBack, mGlass, mLight, mLines, mStar, mFlash, mKey;
        private QuestAttuneShapeFx mRing, mArc, mJump;
        private Text mLabel1, mLabel2, mHintIdle, mHintHot, mKeyText;
        private float menuIn, menuHot, menuDwellA, menuFiredAt = -100f, menuArrivedAt = -100f, menuShown;
        private bool menuFull, menuCrystalAway;
        private int attunedCm = -1;         // -1: not attuned since the scene loaded; 0: attuned, no number; else the cm
        private int hintCm = -2;

        // the pointer star
        private RectTransform pointer;
        private RawImage pBack, pGlow, pStar;
        private float pointerA, pointerFull = 1f, tryAimUntil = -100f;
        private Vector2 pointerAt = new Vector2(0.5f, 0.5f);
        private bool pointerHad, pointerInZone;

        private static void At(RectTransform rect, float x, float y)
        {
            rect.anchorMin = rect.anchorMax = Vector2.zero;
            rect.anchoredPosition = new Vector2(x, y);
        }

        private void BuildMenu()
        {
            // the clouds behind are bright on a projector: a soft dark backing under the whole block
            mBack = Picture("MenuBacking", root, QuestAttuneArt.Shade, With(AsPainted, 0f));
            At(mBack.rectTransform, 140f, EmblemY);
            Size(mBack, 340f, 200f);
            mBack.gameObject.SetActive(false);

            menu = Node("Menu", root);
            menu.anchorMin = menu.anchorMax = menu.pivot = Vector2.zero;
            menu.sizeDelta = new Vector2(QuestAttune.MenuWidth * 1280f, QuestAttune.MenuHeight * 720f);
            menuGroup = Group(menu);

            mEmblem = Node("Emblem", menu);
            At(mEmblem, EmblemX, EmblemY);
            mRing = Ring("Ring", mEmblem, With(Violet, 0.75f));
            mArc = Ring("Arc", mEmblem, With(Teal, 0f));
            mGlass = Picture("Glass", mEmblem, QuestAttuneArt.Body, With(Smoky, 0.85f));
            Glyph(mGlass, EmblemUnit);
            mLight = Picture("Light", mEmblem, QuestAttuneArt.Body, With(Teal, 0f));
            Glyph(mLight, EmblemUnit);
            mLines = Picture("Lines", mEmblem, QuestAttuneArt.Lines, With(GlassLine, 0.9f));
            Glyph(mLines, EmblemUnit);
            mStar = Picture("Star", mEmblem, QuestAttuneArt.Star, Teal);

            mJump = Ring("Jump", menu, With(TealWhite, 0f));
            At(mJump.rectTransform, EmblemX, EmblemY);
            mFlash = Picture("Flash", menu, QuestAttuneArt.Glow, With(TealWhite, 0f));
            At(mFlash.rectTransform, EmblemX, EmblemY);
            Size(mFlash, 190f, 190f);

            mLabel1 = MenuWords("Attune", smallCaps, 27, ColdWhite, 130f, 108f, "Attune");
            mLabel2 = MenuWords("TheWand", smallCaps, 27, ColdWhite, 130f, 80f, "the wand");
            foreach (Text label in new[] { mLabel1, mLabel2 })
            {
                // the title prompts' soft cold glow instead of the dark outline
                var glow = label.GetComponent<Outline>();
                glow.effectColor = new Color(0.5f, 0.6f, 1f, 0.16f);     // (the prompts' 0.32, as it shows in the linear colour space)
                glow.effectDistance = new Vector2(1.6f, -1.6f);
            }
            // (24 px and cold white: the design's 20 px in dim grey was lost on a projector)
            mHintIdle = MenuWords("Hint", italic, HintSize, ColdWhite, HintX, HintY, "point here and hold");
            mHintHot = MenuWords("HintHot", italic, HintSize, Teal, HintX, HintY, "hold steady...");
            mKey = Picture("KeyCap", menu, QuestAttuneArt.KeyCap, Hex(0xC4D0E6));
            At(mKey.rectTransform, KeyX, KeyY);
            Size(mKey, 27f, 27f);
            mKeyText = MenuWords("Key", sans, 16, Hex(0xDCE6F7), KeyX, KeyY, "C");
            mKeyText.fontStyle = FontStyle.Bold;
            mKeyText.alignment = TextAnchor.MiddleCenter;
            mKeyText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
            mKeyText.rectTransform.sizeDelta = new Vector2(24f, 24f);
            menu.gameObject.SetActive(false);

            // the pointer star: over the option, under the veil
            pointer = Node("Pointer", root);
            pBack = Picture("Backing", pointer, QuestAttuneArt.Shade, With(AsPainted, 0f));
            Size(pBack, 96f, 96f);
            pGlow = Picture("Glow", pointer, QuestAttuneArt.Glow, With(ColdWhite, 0f));
            Size(pGlow, 70f, 70f);
            pStar = Picture("Star", pointer, QuestAttuneArt.Star, With(Color.white, 0f));
            Size(pStar, 26f, 26f);
            pointer.gameObject.SetActive(false);
        }

        private Text MenuWords(string name, Font font, int size, Color color, float left, float y, string words)
        {
            Text text = Words(name, menu, font, size, color, TextAnchor.MiddleLeft);
            text.rectTransform.pivot = new Vector2(0f, 0.5f);
            text.rectTransform.sizeDelta = new Vector2(240f, size * 1.4f);
            At(text.rectTransform, left, y);
            text.text = words;
            return text;
        }

        /// <summary>The phase left Off (the dwell was full, or the C key): the emblem's moment.</summary>
        private void MenuFired(float t)
        {
            menuFiredAt = t;
            menuFull = true;
            if (menuGroup != null && menuGroup.alpha > 0.25f)
            {
                menuCrystalAway = true;
                TravelToCentre(t);
            }
        }

        /// <summary>The great crystal came back into the emblem.</summary>
        private void MenuArrived(float t)
        {
            menuArrivedAt = t;
        }

        private void UpdateMenu()
        {
            bool visible = QuestAttune.MenuVisible;
            bool off = phase == QuestAttunePhase.Off;
            if (off && menuFull) menuFull = false;
            if (off && menuCrystalAway && travelKind == 0) menuCrystalAway = false;
            menuIn = Toward(menuIn, visible ? 1f : 0f, visible ? 0.5f : 0.3f);
            // It comes in with the title's prompts (2.2 s after the title shows, over 1.2 s) and leaves with them.
            float title = 1f;
            if (titleFx != null && titleFx.isActiveAndEnabled && titleFx.Showing && titleFx.prompts != null) title = Mathf.Clamp01(titleFx.prompts.alpha);
            float shown = menuIn * title * (1f - Veil);
            menuShown = shown;
            if (shown <= 0.001f)
            {
                menuGroup.alpha = 0f;
                Show(menu, false);
                Show(mBack, false);
                return;
            }
            Show(menu, true);
            Show(mBack, true);

            bool hot = menuFull || (off && visible && QuestAttune.MenuHot);
            float dwell = menuFull ? 1f : off ? Mathf.Clamp01(QuestAttune.MenuDwell) : 0f;
            menuHot = Toward(menuHot, hot ? 1f : 0f, 0.15f);
            menuDwellA = Toward(menuDwellA, dwell <= 0f ? 0f : hot ? 1f : 0.5f, 0.15f);      // slipping: the arc and the light at half
            bool attuned = attunedCm >= 0;

            // (the block is light on a middling ground, clouds under a dark backing: its alpha is converted less than on the black veil)
            // (idle it breathes between 0.80 and 0.92: the design's 0.64 .. 0.80 was too faint on a projector)
            float block = shown * Mathf.Lerp(Breathe(0.80f, 0.92f, 3.2f), 1f, menuHot);
            menuGroup.alpha = QuestAttuneArt.LinearSpace ? Mathf.Pow(block, 1.8f) : block;
            Shade(mBack, AsPainted, Mathf.Lerp(0.55f, 0.70f, menuHot) * block);

            // ---- the ring and the crystal (1.06 x about the ring's centre when hot)
            Scale(mEmblem, 1f + 0.06f * menuHot);
            mRing.Set(EmblemRing, 2.5f);
            Paint(mRing, Color.Lerp(Violet, Hex(0xEFE6FF), menuHot), Mathf.Lerp(0.75f, 1f, menuHot));
            mArc.Set(EmblemRing, 5f, dwell, 0, 0.6f, true);
            Paint(mArc, Teal, menuDwellA);
            float away = menuCrystalAway ? 0f : 1f;
            Shade(mGlass, Smoky, 0.85f * away);
            Scale(mLight.transform, 0.16f + 0.84f * dwell);
            Paint(mLight, Teal, 0.85f * menuDwellA * away);
            Paint(mLines, Color.Lerp(GlassLine, TealWhite, menuHot), Mathf.Lerp(0.9f, 1f, menuHot) * away);
            float star = Mathf.Lerp(attuned ? 18f : 14f, 20f, dwell);
            Size(mStar, star, star);
            float spark = attuned ? 1f : Mathf.Lerp(Breathe(0.5f, 1f, 3.2f, 1.3f), 1f, menuHot);
            Paint(mStar, Color.Lerp(Teal, Color.white, dwell), spark * away);

            // ---- the words
            Color label = Color.Lerp(ColdWhite, Color.white, menuHot);
            Paint(mLabel1, label, 1f);
            Paint(mLabel2, label, 1f);
            if (hintCm != attunedCm)
            {
                hintCm = attunedCm;
                // (the number in words: IM Fell's "1" reads as an I; a long one is set a little smaller, to stay left of the title's prompt)
                mHintIdle.text = attunedCm > 0 ? "attuned: " + Count(attunedCm) + " cm" : attunedCm == 0 ? "the wand is attuned" : "point here and hold";
                mHintIdle.fontSize = HintSize;
                float wide = mHintIdle.preferredWidth;
                if (wide > HintWidth) mHintIdle.fontSize = Mathf.Max(18, Mathf.FloorToInt(HintSize * HintWidth / wide));
            }
            Paint(mHintIdle, attuned ? Teal : ColdWhite, 1f - menuHot);
            Paint(mHintHot, Teal, menuHot);

            // ---- the moment it fires: a flash, the ring jumps outward; and the flash when the great crystal comes home
            float tf = now - menuFiredAt, ta = now - menuArrivedAt;
            // (the fire's flash at 0.35: at 0.9 it was a flat grey-green disc over the emblem; the ring's jump carries the moment)
            float flashA = Mathf.Max(tf < 0.24f ? 0.35f * (1f - Smooth((tf - 0.04f) / 0.2f)) : 0f, ta < 0.4f ? 0.8f * (1f - Smooth(ta / 0.4f)) : 0f);
            float bloom = Mathf.Lerp(150f, 250f, EaseOut(Mathf.Min(tf, ta) / 0.3f));     // it spreads as it fades
            Size(mFlash, bloom, bloom);
            Paint(mFlash, Color.Lerp(TealWhite, Teal, 0.5f), flashA);
            float kj = Mathf.Clamp01(tf / 0.4f);
            mJump.Set(EmblemRing * Mathf.Lerp(1f, 1.7f, EaseOut(kj)), 2.5f);
            Paint(mJump, TealWhite, tf < 0.4f ? 1f - Smooth(kj) : 0f);
        }

        // ------------------------------------------------------------------ the pointer star

        /// <summary>
        /// The wand's pointer as the title menu takes it: a tracked real wand (not fake mode's mouse, not the autopilot's
        /// runs). 'counts': the menu would let it rest on the option (GAMEPLAY's rule: the wand is held out, not hanging).
        /// </summary>
        private static bool WandPointer(out Vector2 at, out bool counts)
        {
            at = new Vector2(0.5f, 0.5f);
            counts = true;
            if (DemoPointer.HasValue)
            {
                at = DemoPointer.Value;
                return true;
            }
            KinectWand.WandInput wand = KinectWand.WandInput.Instance;
            if (wand == null || !wand.IsTracked || wand.IsFakeActive || QuestCommandLine.Autopilot) return false;
            at = wand.ScreenPoint;
            counts = QuestAttuneMenu.HeldOut(wand.WandPosition);
            return true;
        }

        private void UpdatePointer()
        {
            bool has = WandPointer(out Vector2 at, out bool counts);
            bool title = QuestAttune.MenuVisible && phase == QuestAttunePhase.Off && menuShown > 0.001f;
            if (has)
            {
                at = new Vector2(Mathf.Clamp01(at.x), Mathf.Clamp01(at.y));
                // the bridge sends the pointer 30 times a second: eased a little, so the star glides (a jump is taken at once)
                bool glide = pointerHad && pointerA > 0f && (at - pointerAt).sqrMagnitude < 0.2f * 0.2f;
                pointerAt = glide ? Vector2.Lerp(pointerAt, at, 1f - Mathf.Exp(-dt / 0.045f)) : at;
                float edge = pointerInZone ? PointerZoneEdge : 0f;
                pointerInZone = at.x < PointerZoneU + edge && at.y < PointerZoneV + edge;
            }
            pointerHad = has;
            bool trying = now < tryAimUntil;
            bool show = has && title && (pointerInZone || trying || QuestAttune.MenuHot || QuestAttune.MenuDwell > 0f);
            pointerA = Toward(pointerA, show ? 1f : 0f, 0.2f);
            // a wand that is seen but hangs low (the option does not take it) has only a faint star
            pointerFull = Toward(pointerFull, counts ? 1f : 0f, 0.25f);
            float a = pointerA * Mathf.Clamp01(menuShown * 1.5f) * Mathf.Lerp(0.4f, 1f, pointerFull);
            if (a <= 0.001f)
            {
                Show(pointer, false);
                return;
            }
            Show(pointer, true);
            Place(pointer, pointerAt.x, pointerAt.y);
            // (on the title's bright clouds: a soft dark ground under it, and its alphas as they are, not converted for the black veil)
            Raw(pBack, AsPainted, 0.5f * a);
            Raw(pGlow, ColdWhite, 0.45f * a * pointerFull);
            Raw(pStar, Color.white, 0.9f * a);
        }
    }
}
