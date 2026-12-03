using System.Globalization;
using UnityEngine;
using UnityEngine.UI;

namespace WandQuest
{
    /// <summary>
    /// The long fight's bars (phase 3), in the two top corners beside the objective card (clear of it at 1280 x 720, and
    /// of the Keeper's subtitles at the bottom), for a class watching on a projector:
    ///  - top left, THE DRAGON: its health (QuestEvents.BossHealthChanged) as an ember bar with a pale trail that drains
    ///    after each hit, notches where its phases begin, and the phase under it ("Phase 2 of 5 · The armour");
    ///  - top right, YOUR WARD: the player's ward (QuestEvents.WardChanged) as four silver segments (one per
    ///    QuestStageRows.WardPerHit); a segment lost flashes gold; at 0 "WARD BROKEN" in red, then the segments refill
    ///    with a shimmer as the phase starts again.
    /// Both fade in when the dragon has landed in the yard and out after its death. Built in code at Start under the HUD
    /// canvas (H and -arena-no-hud hide them with it); hooks in QuestHud.cs: BossHudStart, BossHudDestroy, UpdateBossHud.
    /// </summary>
    public partial class QuestHud
    {
        [Header("The long fight's bars (QuestHud.Boss.cs)")]
        public string bossName = "THE DRAGON";
        public string wardName = "YOUR WARD";
        public string wardBrokenText = "WARD BROKEN";
        public string phaseFormat = "Phase {0} of {1} · {2}";
        [Tooltip("The caption when the ward breaks (the knockback): the phase starts again.")]
        public string wardBrokenCaption = "Your ward breaks! The dragon recovers: again.";
        public Color bossBarColor = new Color(0.96f, 0.36f, 0.12f), bossTrailColor = new Color(1f, 0.88f, 0.7f, 0.95f);
        public Color wardColor = new Color(0.82f, 0.9f, 1f), wardLostColor = new Color(1f, 0.78f, 0.3f);
        [Tooltip("The blocks' size (pixels at 1280 x 720) and their margin from the screen's top and side edges.")]
        public Vector2 bossBlockSize = new Vector2(166f, 104f);
        public float bossBlockMargin = 8f;

        private const int WardSegments = 4;
        private RectTransform bossRoot;
        private CanvasGroup bossGroup;
        private RectTransform healthFill, healthTrail, healthHighlight;
        private Image healthFillImage, healthBackImage;
        private Text bossTitle, phaseLine, wardTitle;
        private Image[] wardSegments = new Image[0];
        private float[] wardFlash = new float[WardSegments];
        private float healthShown = 1f, healthGoal = 1f, trailShown = 1f, trailHoldUntil, hitFlash, wardShown = 1f, wardBrokenAt = -10f, wardRefillAt = -10f;
        private float bossBarWidth = 140f, bossDeadAt = -1f;
        private int wardCount = WardSegments;

        private void BossHudStart()
        {
            if (events == null || canvas == null) return;
            events.BossHealthChanged += OnBossHealth;
            events.WardChanged += OnWardChanged;
            events.StageChanged += OnBossStage;
            BuildBossBars();
        }

        private void BossHudDestroy()
        {
            if (events == null) return;
            events.BossHealthChanged -= OnBossHealth;
            events.WardChanged -= OnWardChanged;
            events.StageChanged -= OnBossStage;
        }

        // ---------------------------------------------------------------- the bars in code

        private void BuildBossBars()
        {
            Font serif = spellLine != null && spellLine.font != null ? spellLine.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            Font plain = objectiveLine != null && objectiveLine.font != null ? objectiveLine.font : serif;
            var root = new GameObject("BossBars", typeof(RectTransform));
            bossRoot = (RectTransform)root.transform;
            bossRoot.SetParent(canvas.transform, false);
            bossRoot.anchorMin = Vector2.zero;
            bossRoot.anchorMax = Vector2.one;
            bossRoot.offsetMin = bossRoot.offsetMax = Vector2.zero;
            root.AddComponent<Canvas>();     // the bars change every frame in a hit: their own canvas, so the HUD is not rebuilt
            bossGroup = root.AddComponent<CanvasGroup>();
            bossGroup.interactable = false;
            bossGroup.blocksRaycasts = false;
            bossGroup.alpha = 0f;

            // ---- the dragon, top left
            RectTransform left = Block("Dragon", new Vector2(0f, 1f), new Vector2(bossBlockMargin, -bossBlockMargin));
            bossTitle = Label("Name", left, serif, bossName, 22, new Color(1f, 0.66f, 0.38f), new Vector2(10f, -6f), TextAnchor.UpperLeft);
            bossBarWidth = bossBlockSize.x - 20f;
            RectTransform back = Bar("Back", left, new Vector2(10f, BarY), new Vector2(bossBarWidth, BarHeight), new Color(0.16f, 0.05f, 0.03f, 0.95f));
            healthBackImage = back.GetComponent<Image>();
            healthTrail = Bar("Trail", back, Vector2.zero, new Vector2(bossBarWidth, BarHeight), bossTrailColor);
            healthFill = Bar("Fill", back, Vector2.zero, new Vector2(bossBarWidth, BarHeight), bossBarColor);
            healthFillImage = healthFill.GetComponent<Image>();
            healthHighlight = Bar("Shine", healthFill, new Vector2(0f, 0f), new Vector2(bossBarWidth, 6f), new Color(1f, 0.85f, 0.6f, 0.45f));
            // Notches where the phases begin (the health at each boss phase's start in this length).
            QuestSpellTable table = events.spells;
            int phases = 0;
            if (table != null)
            {
                QuestStage[] run = table.StagesOf(QuestRun.Length);
                foreach (QuestStage s in run)
                {
                    QuestStageEntry r = table.Stage(s);
                    if (r == null || !r.usesDragon || r.act < 3) continue;
                    phases++;
                    float at = QuestDragon.HealthBefore(table, run, s);
                    if (at > 0.999f || at < 0.001f) continue;
                    Bar("Notch", back, new Vector2(bossBarWidth * at - 1f, 0f), new Vector2(2f, BarHeight), new Color(0.05f, 0.02f, 0.02f, 0.9f));
                }
            }
            bossPhases = Mathf.Max(1, phases);
            phaseLine = Label("Phase", left, plain, "", 15, new Color(0.92f, 0.86f, 0.78f), new Vector2(10f, BarY - BarHeight - 6f), TextAnchor.UpperLeft);
            phaseLine.fontStyle = FontStyle.Italic;

            // ---- the ward, top right
            RectTransform right = Block("Ward", new Vector2(1f, 1f), new Vector2(-bossBlockMargin, -bossBlockMargin));
            wardTitle = Label("Name", right, serif, wardName, 22, new Color(0.93f, 0.95f, 1f), new Vector2(10f, -6f), TextAnchor.UpperLeft);
            wardSegments = new Image[WardSegments];
            float gap = 5f, w = (bossBarWidth - gap * (WardSegments - 1)) / WardSegments;
            for (int i = 0; i < WardSegments; i++)
            {
                RectTransform slot = Bar("Slot" + i, right, new Vector2(10f + i * (w + gap), BarY), new Vector2(w, BarHeight), new Color(0.06f, 0.08f, 0.12f, 0.95f));
                wardSegments[i] = Bar("Charge", slot, Vector2.zero, new Vector2(w, BarHeight), wardColor).GetComponent<Image>();
            }
        }

        private int bossPhases = 5;
        private const float BarY = -38f, BarHeight = 22f;

        private RectTransform Block(string name, Vector2 corner, Vector2 offset)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(bossRoot, false);
            rect.anchorMin = rect.anchorMax = corner;
            rect.pivot = corner;
            rect.anchoredPosition = offset;
            rect.sizeDelta = bossBlockSize;
            var image = go.GetComponent<Image>();
            image.color = new Color(0.03f, 0.05f, 0.09f, 0.74f);
            image.raycastTarget = false;
            // A thin brass edge, as the card's.
            Color brass = new Color(0.69f, 0.54f, 0.24f, 0.75f);
            Edge(rect, new Vector2(0f, 1f), new Vector2(1f, 1f), new Vector2(0f, 1.5f), brass);
            Edge(rect, new Vector2(0f, 0f), new Vector2(1f, 0f), new Vector2(0f, 1.5f), brass);
            Edge(rect, new Vector2(0f, 0f), new Vector2(0f, 1f), new Vector2(1.5f, 0f), brass);
            Edge(rect, new Vector2(1f, 0f), new Vector2(1f, 1f), new Vector2(1.5f, 0f), brass);
            return rect;
        }

        private static void Edge(RectTransform parent, Vector2 min, Vector2 max, Vector2 size, Color color)
        {
            var go = new GameObject("Edge", typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = min;
            rect.anchorMax = max;
            rect.pivot = new Vector2(0.5f, 0.5f);
            rect.sizeDelta = size;
            rect.anchoredPosition = Vector2.zero;
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
        }

        /// <summary>A filled rectangle from its parent's top left (or, for a bar's parts, its left edge).</summary>
        private static RectTransform Bar(string name, RectTransform parent, Vector2 topLeft, Vector2 size, Color color)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Image));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = topLeft;
            rect.sizeDelta = size;
            var image = go.GetComponent<Image>();
            image.color = color;
            image.raycastTarget = false;
            return rect;
        }

        private static Text Label(string name, RectTransform parent, Font font, string value, int size, Color color, Vector2 topLeft, TextAnchor anchor)
        {
            var go = new GameObject(name, typeof(RectTransform), typeof(Text));
            var rect = (RectTransform)go.transform;
            rect.SetParent(parent, false);
            rect.anchorMin = rect.anchorMax = new Vector2(0f, 1f);
            rect.pivot = new Vector2(0f, 1f);
            rect.anchoredPosition = topLeft;
            rect.sizeDelta = new Vector2(parent.sizeDelta.x - 16f, size + 8f);
            var text = go.GetComponent<Text>();
            text.font = font;
            text.fontSize = size;
            text.color = color;
            text.alignment = anchor;
            text.horizontalOverflow = HorizontalWrapMode.Overflow;
            text.verticalOverflow = VerticalWrapMode.Overflow;
            text.raycastTarget = false;
            text.text = value;
            var outline = go.AddComponent<Outline>();
            outline.effectColor = new Color(0f, 0f, 0f, 0.8f);
            outline.effectDistance = new Vector2(1.2f, -1.2f);
            return text;
        }

        // ---------------------------------------------------------------- events

        private void OnBossHealth(float health)
        {
            if (health < healthGoal - 0.0005f)
            {
                hitFlash = 1f;
                trailHoldUntil = Time.unscaledTime + 0.55f;
            }
            else if (health > healthGoal + 0.0005f)
            {
                trailShown = Mathf.Max(trailShown, health);      // restored (the phase again): no trail
            }
            healthGoal = health;
        }

        private void OnWardChanged(float ward)
        {
            int count = Mathf.Clamp(Mathf.CeilToInt(ward * WardSegments - 0.001f), 0, WardSegments);
            float now = Time.unscaledTime;
            if (count < wardCount)
                for (int i = count; i < wardCount && i < wardFlash.Length; i++) wardFlash[i] = 1f;
            if (count == 0 && wardCount > 0)
            {
                wardBrokenAt = now;
                ShowCaption(wardBrokenCaption, 2.5f);
            }
            if (count > wardCount && wardCount < WardSegments) wardRefillAt = now;
            wardCount = count;
            wardShown = ward;
        }

        private void OnBossStage(QuestStage stage)
        {
            if (phaseLine == null || events.spells == null) return;
            QuestStageEntry row = events.spells.Stage(stage);
            if (row == null || !row.usesDragon || row.act < 3) return;
            int index = 0, i = 0;
            foreach (QuestStage s in events.spells.StagesOf(QuestRun.Length))
            {
                QuestStageEntry r = events.spells.Stage(s);
                if (r == null || !r.usesDragon || r.act < 3) continue;
                i++;
                if (s == stage) index = i;
            }
            phaseLine.text = string.Format(CultureInfo.InvariantCulture, phaseFormat, index, bossPhases, PhaseName(stage));
        }

        /// <summary>A phase's name under the dragon's bar.</summary>
        public static string PhaseName(QuestStage stage)
        {
            switch (stage)
            {
                case QuestStage.DragonFire: return "Its fire";
                case QuestStage.DragonArmour: return "Its armour";
                case QuestStage.DragonDive: return "Its dive";
                case QuestStage.DragonRage: return "Its rage";
                case QuestStage.DragonPortcullis: return "The portcullis";
                default: return stage.ToString();
            }
        }

        // ---------------------------------------------------------------- every frame

        private void UpdateBossHud(float dt, float now)
        {
            if (bossRoot == null) return;
            bool fight = BossBarsWanted(now);
            float goal = fight ? 1f : 0f;
            if (!Mathf.Approximately(bossGroup.alpha, goal)) bossGroup.alpha = Mathf.MoveTowards(bossGroup.alpha, goal, dt * (fight ? 2f : 0.8f));
            if (bossGroup.alpha <= 0.001f && !fight) return;

            // The health: the fill follows at once (eased), the trail drains after it.
            healthShown = Mathf.MoveTowards(healthShown, healthGoal, dt * Mathf.Max(0.6f, Mathf.Abs(healthShown - healthGoal) * 8f));
            if (healthGoal > trailShown) trailShown = healthGoal;
            if (now >= trailHoldUntil) trailShown = Mathf.MoveTowards(trailShown, healthShown, dt * 0.35f);
            hitFlash = Mathf.MoveTowards(hitFlash, 0f, dt * 2.5f);
            healthFill.sizeDelta = new Vector2(bossBarWidth * Mathf.Clamp01(healthShown), healthFill.sizeDelta.y);
            healthTrail.sizeDelta = new Vector2(bossBarWidth * Mathf.Clamp01(trailShown), healthTrail.sizeDelta.y);
            healthHighlight.sizeDelta = new Vector2(healthFill.sizeDelta.x, healthHighlight.sizeDelta.y);
            healthFillImage.color = Color.Lerp(bossBarColor, Color.white, hitFlash * 0.8f);
            float shake = hitFlash > 0.2f ? Mathf.Sin(now * 70f) * 2.5f * hitFlash : 0f;
            ((RectTransform)healthFill.parent).anchoredPosition = new Vector2(10f + shake, BarY);

            // The ward's segments: lost ones flash gold and go dark; broken, red; the refill shimmers in from the left.
            float broken = now - wardBrokenAt < 1.6f ? 1f - (now - wardBrokenAt) / 1.6f : 0f;
            for (int i = 0; i < wardSegments.Length; i++)
            {
                Image seg = wardSegments[i];
                if (seg == null) continue;
                wardFlash[i] = Mathf.MoveTowards(wardFlash[i], 0f, dt * 2.2f);
                bool on = i < wardCount;
                Color c;
                if (on)
                {
                    float refill = now - wardRefillAt;
                    float shimmer = refill >= 0f && refill < 1.2f ? Mathf.Clamp01(1f - Mathf.Abs(refill * 4f - i)) : 0f;
                    c = Color.Lerp(wardColor, Color.white, shimmer * 0.9f);
                    if (refill >= 0f && refill < 0.25f * (i + 1)) c.a = Mathf.Clamp01((refill - 0.25f * i) / 0.25f);
                }
                else
                {
                    c = Color.Lerp(new Color(wardLostColor.r, wardLostColor.g, wardLostColor.b, 0f), wardLostColor, wardFlash[i]);
                    if (broken > 0f) c = Color.Lerp(c, new Color(1f, 0.15f, 0.1f, 0.9f), broken);
                }
                seg.color = c;
            }
            if (wardTitle != null)
            {
                bool showBroken = broken > 0f || (dragon != null && dragon.KnockedBack);
                string want = showBroken ? wardBrokenText : wardName;
                if (wardTitle.text != want) wardTitle.text = want;
                wardTitle.color = showBroken ? new Color(1f, 0.3f, 0.22f) : new Color(0.93f, 0.95f, 1f);
            }
        }

        /// <summary>The bars show from the dragon's landing in the yard until a little after its death.</summary>
        private bool BossBarsWanted(float now)
        {
            if (events == null || dragon == null || director == null) return false;
            if (director.Phase == QuestPhase.Restarting || director.Phase == QuestPhase.Victory || director.Phase == QuestPhase.Title) return false;
            QuestDragonState s = dragon.State;
            if (s == QuestDragonState.Dead || s == QuestDragonState.Dying)
            {
                if (bossDeadAt < 0f) bossDeadAt = now;
                return now - bossDeadAt < 3f;
            }
            QuestStageEntry row = events.spells != null ? events.spells.Stage(events.Stage) : null;
            bool bossStage = row != null && row.usesDragon && row.act >= 3;
            return bossStage && s != QuestDragonState.Hidden && s != QuestDragonState.Arriving;
        }
    }
}
