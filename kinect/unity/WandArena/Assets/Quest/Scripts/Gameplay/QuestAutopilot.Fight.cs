using System.Collections;
using System.Globalization;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The autopilot's long fight (phase 3): every boss phase step by step, each step answered by its own attack
    /// (QuestStepEntry.attack, read live, so the rage's shuffled order is played as it comes):
    ///  - a breath or a fire slash: the Shield's gesture begun at the wind-up's cue, its result just after the launch
    ///    (the breath 0.3 s after the fire starts, the slash 0.25 s after it leaves the wing);
    ///  - a plate (no attack): the pointer onto the chest, the zigzag;
    ///  - a dive (the dive's, the rage's leaps): the thrust begun 0.35 s into the dive with the pointer following its head.
    /// Variants (the plain run casts each right the first time):
    ///  - mistakes: the first breath let through (a ward hit); the first dive's thrust far beside it (OffTarget; it rakes
    ///    the ward and dives again); the rage's first dive answered with a circle (a wrong spell: the brief shield), then
    ///    the thrust;
    ///  - trouble: a lost result at the first plate (WandInput gives up after 5 s); the armour's first slash let through
    ///    four times, so the ward breaks, the player is knocked back and the armour starts again (the plates mended);
    ///    a circle in the first dive (the brief shield), then a thrust kept from the end of the next circling;
    ///  - stuck: QuestAutopilot.StuckAttack (no casts; the operator's Enter skips each whole phase after its top help).
    /// A step that six tries did not end gets the operator's Enter, so the run always ends.
    /// </summary>
    public partial class QuestAutopilot
    {
        private bool troubleLostDone, troubleKnockDone, troubleKeptDone, mistakeRageDone;

        /// <summary>A boss phase of the long fight, step by step.</summary>
        private IEnumerator BossStage(QuestStage stage, QuestStageEntry row)
        {
            // The fire's dragon drops in first; the later phases go on from the dragon's reaction.
            yield return WaitFor(() => (dragon.State != QuestDragonState.Hidden && dragon.State != QuestDragonState.Arriving) || director.Phase != QuestPhase.Window, 15f);
            Shot("boss-" + stage);
            int lastStep = -1, tries = 0;
            while (director.Phase == QuestPhase.Window && events.Stage == stage)
            {
                int step = events.Step;
                if (step != lastStep) { lastStep = step; tries = 0; }
                if (++tries > 6)
                {
                    Debug.LogWarning("[Quest] AUTOPILOT: six tries did not end " + stage + " step " + (step + 1) + ", pressing Enter");
                    director.Skip();
                    break;
                }
                QuestStageEntry live = events.spells.Stage(stage);
                QuestStepEntry entry = live != null ? live.Step(step) : null;
                QuestSpellEntry spell = events.spells.ForStep(stage, step);
                string gesture = spell != null ? spell.gesture : "circle";
                QuestAttackKind kind = entry != null ? entry.attack : QuestAttackKind.None;
                if (kind == QuestAttackKind.None) yield return BossPlate(stage, step, gesture, tries);
                else if (kind == QuestAttackKind.Dive) yield return BossDive(stage, step, gesture, tries);
                else yield return BossShield(stage, step, kind, gesture, tries);
                // The attempt is over (answered, missed, or the ward broke): on with whatever step is live now.
                yield return WaitFor(() => director.Phase != QuestPhase.Window || events.Stage != stage ||
                                           (dragon.State != QuestDragonState.Attacking && dragon.State != QuestDragonState.Diving), 15f);
                if (dragon.KnockedBack) yield return WaitFor(() => !dragon.KnockedBack || director.Phase != QuestPhase.Window, 6f);
            }
            follow = null;
        }

        /// <summary>The live step's target on screen (the chest for a plate, the head in a dive).</summary>
        private Vector2 StepPoint()
        {
            QuestTarget target = level.TargetFor(events.Stage, events.Step);
            return target != null ? Viewport(target.AimPoint) : new Vector2(0.5f, 0.5f);
        }

        /// <summary>A breath or a fire slash: the Shield at the wind-up's cue, its result just after the launch (or let through).</summary>
        private IEnumerator BossShield(QuestStage stage, int step, QuestAttackKind kind, string gesture, int tries)
        {
            yield return WaitFor(() => dragon.State == QuestDragonState.WindUp || director.Phase != QuestPhase.Window || events.Stage != stage ||
                                       events.Step != step || dragon.KnockedBack, 30f);
            if (dragon.State != QuestDragonState.WindUp || director.Phase != QuestPhase.Window || events.Step != step) yield break;
            string what = kind == QuestAttackKind.Breath ? "breath" : "slash";
            if (tries == 1)
            {
                Shot(stage + "-" + what + "-windup-" + (step + 1));
                StartCoroutine(ShotLater(stage + "-" + what + "-windup-late-" + (step + 1), Mathf.Max(0.2f, dragon.SecondsToLaunch - 0.12f)));
            }
            bool letThrough = (Mistakes && stage == QuestStage.DragonFire && step == 0 && tries == 1) ||
                              (TroubleRun && stage == QuestStage.DragonArmour && kind == QuestAttackKind.Swipe && !troubleKnockDone);
            if (letThrough)
            {
                if (TroubleRun && !Mistakes) Debug.Log("[Quest] AUTOPILOT trouble: the " + what + " is let through (the ward weakens)");
                yield return WaitFor(() => dragon.State == QuestDragonState.Attacking, 5f);
                yield return new WaitForSecondsRealtime(0.6f);
                Shot(stage + "-" + what + "-in-flight");
                yield return WaitFor(() => dragon.State != QuestDragonState.Attacking || director.Phase != QuestPhase.Window, 15f);
                Shot(stage + "-" + what + "-ward-hit");
                if (dragon.KnockedBack)
                {
                    troubleKnockDone = true;
                    Debug.Log("[Quest] AUTOPILOT trouble: the ward broke: knocked back, " + stage + " starts again");
                    yield return new WaitForSecondsRealtime(0.3f);
                    Shot("trouble-knockback");
                }
                yield break;
            }
            float afterLaunch = kind == QuestAttackKind.Breath ? 0.3f : 0.25f;
            float result = dragon.SecondsToLaunch + afterLaunch;
            yield return Gesture(gesture, "", Mathf.Max(0.5f, result));
            yield return new WaitForSecondsRealtime(0.15f);
            if (tries == 1) Shot(stage + "-" + what + "-answer-" + (step + 1));
            if (tries == 1 && kind == QuestAttackKind.Swipe) StartCoroutine(ShotLater(stage + "-slash-back-" + (step + 1), 0.25f));
            yield return WaitFor(() => (dragon.State != QuestDragonState.Attacking && dragon.State != QuestDragonState.WindUp) || director.Phase != QuestPhase.Window, 15f);
        }

        /// <summary>A plate: the pointer onto its chest, the zigzag (trouble: first a cast whose result never comes).</summary>
        private IEnumerator BossPlate(QuestStage stage, int step, string gesture, int tries)
        {
            yield return WaitFor(() => dragon.Window == QuestWindow.Flight || director.Phase != QuestPhase.Window || events.Step != step, 10f);
            if (director.Phase != QuestPhase.Window || events.Step != step) yield break;
            if (TroubleRun && stage == QuestStage.DragonArmour && !troubleLostDone)
            {
                // A gesture whose result datagram is lost: WandInput reports lost_tracking after 5 s by itself.
                troubleLostDone = true;
                yield return GlideTo(StepPoint, aimSeconds);
                Send(QuestDatagrams.CastStart(++seq, Clock));
                Debug.Log("[Quest] AUTOPILOT trouble: a cast_start whose result never comes");
                yield return new WaitForSecondsRealtime(6f);
                if (director.Phase != QuestPhase.Window || events.Step != step) yield break;
            }
            yield return GlideTo(StepPoint, aimSeconds);
            follow = StepPoint;
            yield return new WaitForSecondsRealtime(holdSeconds);
            if (tries == 1) Shot(stage + "-aim-plate-" + (step + 1));
            yield return Gesture(gesture);
            follow = null;
            yield return WaitFor(() => events.Step != step || director.Phase != QuestPhase.Window, 4f);
            if (tries == 1) Shot(stage + "-plate-" + (step + 1));
        }

        /// <summary>A dive: the thrust 0.35 s into it, following its head (the variants' mistakes and the kept thrust as documented).</summary>
        private IEnumerator BossDive(QuestStage stage, int step, string gesture, int tries)
        {
            QuestSpellEntry shield = events.spells.For(QuestSpell.Shield);
            string circle = shield != null ? shield.gesture : "circle";
            if (TroubleRun && stage == QuestStage.DragonDive && step == 0 && tries == 2 && !troubleKeptDone)
            {
                // A thrust recognized in the last moment of the next circling: kept, judged when the dive's window opens.
                troubleKeptDone = true;
                yield return WaitFor(() => dragon.SecondsToWindUp < 30f || dragon.State == QuestDragonState.WindUp || dragon.State == QuestDragonState.Diving ||
                                           director.Phase != QuestPhase.Window, 20f);
                float toWindUp = dragon.SecondsToWindUp;
                if (toWindUp < 30f && toWindUp > gestureSeconds + 0.7f)
                {
                    float circleEnd = Time.unscaledTime + toWindUp;
                    yield return GlideTo(HeadPoint, 0.8f);
                    follow = HeadPoint;
                    float begin = circleEnd - 0.6f - gestureSeconds;
                    yield return WaitFor(() => Time.unscaledTime >= begin || dragon.State == QuestDragonState.WindUp, 10f);
                    Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] AUTOPILOT trouble: kept for the dive: a {0} recognized {1:0.0} s before its wind-up",
                                            gesture, Mathf.Max(0f, circleEnd - Time.unscaledTime - gestureSeconds)));
                    yield return Gesture(gesture);
                    follow = null;
                    yield return WaitFor(() => dragon.State == QuestDragonState.Diving || director.Phase != QuestPhase.Window || events.Step != step, 10f);
                    yield return WaitFor(() => dragon.State != QuestDragonState.Diving || director.Phase != QuestPhase.Window, 8f);
                    yield break;
                }
                Debug.LogWarning("[Quest] AUTOPILOT trouble: no circling to keep a thrust in (" + dragon.State + ")");
            }
            yield return WaitFor(() => dragon.State == QuestDragonState.Diving || director.Phase != QuestPhase.Window || events.Step != step || dragon.KnockedBack, 30f);
            if (dragon.State != QuestDragonState.Diving || director.Phase != QuestPhase.Window || events.Step != step) yield break;
            yield return GlideTo(HeadPoint, 0.35f);
            follow = HeadPoint;
            yield return new WaitForSecondsRealtime(0.15f);
            if (tries == 1) Shot(stage + "-diving-" + (step + 1));
            if (Mistakes && stage == QuestStage.DragonDive && step == 0 && tries == 1)
            {
                // More than 4 m beside the dragon: OffTarget, and the dive rakes the ward as it pulls up.
                follow = () => Beside(HeadPoint());
                yield return GlideTo(() => Beside(HeadPoint()), 0.2f);
                Debug.Log("[Quest] AUTOPILOT mistakes: a thrust far beside the diving dragon");
                yield return Gesture(gesture);
            }
            else if (Mistakes && stage == QuestStage.DragonRage && !mistakeRageDone)
            {
                mistakeRageDone = true;
                Debug.Log("[Quest] AUTOPILOT mistakes: a circle at the leaping dragon (the wrong spell)");
                yield return Gesture(circle);
            }
            else if (TroubleRun && stage == QuestStage.DragonDive && step == 0 && tries == 1)
            {
                // The Shield's gesture in the dive: a brief shield that does not stop it, and its hint.
                yield return Gesture(circle);
            }
            else
            {
                yield return Gesture(gesture);
            }
            yield return new WaitForSecondsRealtime(0.15f);
            if (tries == 1) Shot(stage + "-dive-answer-" + (step + 1));
            yield return WaitFor(() => dragon.State != QuestDragonState.Diving || director.Phase != QuestPhase.Window, 8f);
            follow = null;
            if (dragon.State == QuestDragonState.PullingUp) Shot(stage + "-dive-rake-" + (step + 1));
        }
    }
}
