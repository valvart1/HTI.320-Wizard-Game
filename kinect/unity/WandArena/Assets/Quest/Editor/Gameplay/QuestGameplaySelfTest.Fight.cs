using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using WandQuest;
using Object = UnityEngine.Object;

/// <summary>
/// The long fight's self test (phase 3: "a real fight with the dragon, 2-3 minutes"): the boss's rows (five phases, the
/// hits per phase, the attack of each step, the slash's timing, the breathers), its health (the steps' damage sums to 1,
/// the health at each phase's start), the player's ward (4 hits break it, the knockback), the rage's order (shuffled,
/// the last a dive, no attack twice in a row) and pace, which target each step aims at (QuestDragon.RouteTargets with
/// QuestLevel.TargetFor's rule), the slash's pose and way, the box's health columns and the bars' phase names.
/// Part of QuestGameplaySelfTest.Run (and RunDragon) through DragonBoss.
/// </summary>
public static partial class QuestGameplaySelfTest
{
    private static void FightRules(QuestSpellTable table)
    {
        QuestStageEntry fire = table.Stage(QuestStage.DragonFire), armour = table.Stage(QuestStage.DragonArmour), dive = table.Stage(QuestStage.DragonDive);
        QuestStageEntry rage = table.Stage(QuestStage.DragonRage), port = table.Stage(QuestStage.DragonPortcullis);
        Check(fire != null && armour != null && dive != null && rage != null && port != null && rage.usesDragon && rage.act == 3 && rage.station == 8,
              "fight: the rage's row exists: Act III, the yard's station, it plays the dragon");
        if (fire == null || armour == null || dive == null || rage == null || port == null) return;

        // ---- the phases and their hits
        Check(fire.StepCount == 3 && armour.StepCount == 5 && dive.StepCount == 2 && rage.StepCount == 5 && port.StepCount == 1,
              "fight: 3 breaths, 3 plates between 2 slashes, 2 dives, 5 rage attacks, the portcullis: 16 casts");
        Check(fire.kind == QuestStageKind.Attack && armour.kind == QuestStageKind.Attack && dive.kind == QuestStageKind.Attack && rage.kind == QuestStageKind.Attack &&
              port.kind == QuestStageKind.Single, "fight: the yard's four phases are attack stages; the portcullis a single cast");
        bool fireOk = true, diveOk = true;
        foreach (QuestStepEntry e in fire.steps) fireOk &= e.attack == QuestAttackKind.Breath && e.spell == QuestSpell.Shield;
        foreach (QuestStepEntry e in dive.steps) diveOk &= e.attack == QuestAttackKind.Dive && e.spell == QuestSpell.Ignite;
        bool armourOk = armour.steps[0].attack == QuestAttackKind.None && armour.steps[1].attack == QuestAttackKind.Swipe &&
                        armour.steps[2].attack == QuestAttackKind.None && armour.steps[3].attack == QuestAttackKind.Swipe && armour.steps[4].attack == QuestAttackKind.None &&
                        armour.steps[0].spell == QuestSpell.Disintegration && armour.steps[1].spell == QuestSpell.Shield;
        Check(fireOk && diveOk && armourOk, "fight: every breath and slash is answered with Shield, every plate with Disintegration, every dive with Ignite");
        Check(port.steps[0].spell == QuestSpell.Disintegration && port.steps[0].attack == QuestAttackKind.None && Near(port.successSeconds, 5.3f),
              "fight: Disintegration breaks the chain that holds the portcullis (one gesture, one spell); its success stays 5.3 s");
        int breaths = 0, slashes = 0, dives = 0;
        foreach (QuestStepEntry e in rage.steps)
        {
            if (e.attack == QuestAttackKind.Breath && e.spell == QuestSpell.Shield) breaths++;
            if (e.attack == QuestAttackKind.Swipe && e.spell == QuestSpell.Shield) slashes++;
            if (e.attack == QuestAttackKind.Dive && e.spell == QuestSpell.Ignite) dives++;
        }
        Check(breaths == 2 && slashes == 1 && dives == 2 && rage.steps[rage.steps.Length - 1].attack == QuestAttackKind.Dive,
              "fight: the rage mixes 2 breaths, a slash and 2 dives, the last a dive (it crashes into the gatehouse)");
        // The slash's timing (the armour's row): wind-up 1.0 s (1.8 s at the Hint speed), flight 1.2 s (2.0 s), rest 2.0 s.
        Check(Near(QuestAttackTiming.WindUpSeconds(armour, false), 1f) && Near(QuestAttackTiming.WindUpSeconds(armour, true), 1.8f) &&
              Near(QuestAttackTiming.FlightSeconds(armour, false), 1.2f) && Near(QuestAttackTiming.FlightSeconds(armour, true), 2f) && Near(armour.rest, 2f) &&
              armour.reboundSeconds > 0f, "fight: the slash's wind-up 1.0 s (1.8 s slow), its flight 1.2 s (2.0 s), thrown back in " + armour.reboundSeconds + " s");
        Check(Near(rage.rest, 1.8f) && rage.circleSeconds > 0f && rage.reactSeconds <= 0f, "fight: the rage's rest 1.8 s, its leap's circle " + rage.circleSeconds + " s, no reaction (the walk)");

        // ---- its health: the steps' damage sums to 1 over the fight
        QuestStage[] run = table.StagesOf(QuestLength.Medium);
        float total = 0f;
        foreach (QuestStage s in run)
        {
            QuestStageEntry r = table.Stage(s);
            if (r != null && r.usesDragon && r.act >= 3) total += QuestDragon.DamageThrough(r, r.steps.Length - 1);
        }
        Check(Near(total, 1f), "fight: the boss's steps take all of its health (" + total.ToString("0.00", CultureInfo.InvariantCulture) + ")");
        float h1 = QuestDragon.HealthBefore(table, run, QuestStage.DragonFire), h2 = QuestDragon.HealthBefore(table, run, QuestStage.DragonArmour);
        float h3 = QuestDragon.HealthBefore(table, run, QuestStage.DragonDive), h4 = QuestDragon.HealthBefore(table, run, QuestStage.DragonRage);
        float h5 = QuestDragon.HealthBefore(table, run, QuestStage.DragonPortcullis);
        Check(Near(h1, 1f) && Near(h2, 0.82f) && Near(h3, 0.61f) && Near(h4, 0.43f) && Near(h5, 0.13f) && h1 > h2 && h2 > h3 && h3 > h4 && h4 > h5 && h5 > 0f,
              string.Format(CultureInfo.InvariantCulture, "fight: its health at each phase's start: {0:0.00}, {1:0.00}, {2:0.00}, {3:0.00}, {4:0.00}", h1, h2, h3, h4, h5));
        Check(Near(QuestDragon.DamageThrough(armour, 1), 0.07f) && Near(QuestDragon.DamageThrough(armour, 2), 0.14f) && Near(armour.steps[1].damage, 0f),
              "fight: a slash thrown back onto the armour takes nothing; each plate 0.07");

        // ---- the player's ward and the knockback
        Check(Near(QuestStageRows.WardPerHit * 4f, 1f) && QuestStageRows.KnockbackSeconds >= 1f && QuestStageRows.KnockbackSeconds <= 3f,
              "fight: four attacks that land break the ward; the knockback lasts " + QuestStageRows.KnockbackSeconds + " s, then the phase starts again");
        Check(QuestDirector.IsBossPhase(fire) && QuestDirector.IsBossPhase(rage) && !QuestDirector.IsBossPhase(port) &&
              !QuestDirector.IsBossPhase(table.Stage(QuestStage.CorridorDragon)), "fight: Enter skips a whole boss phase of the yard (not the young dragon's, not the portcullis)");

        // ---- the rage's order and pace
        var pool = new List<QuestAttackKind>();
        foreach (QuestStepEntry e in rage.steps) pool.Add(e.attack);
        bool ordersOk = true, varied = false;
        string firstOrder = null;
        for (int seed = 0; seed < 200; seed++)
        {
            QuestAttackKind[] order = QuestDragon.RageOrder(pool, new System.Random(seed));
            var head = new List<QuestAttackKind>(order);
            head.RemoveAt(head.Count - 1);
            int b = 0, sw = 0, d = 0;
            foreach (QuestAttackKind k in order) { if (k == QuestAttackKind.Breath) b++; else if (k == QuestAttackKind.Swipe) sw++; else if (k == QuestAttackKind.Dive) d++; }
            ordersOk &= order.Length == pool.Count && order[order.Length - 1] == QuestAttackKind.Dive && b == 2 && sw == 1 && d == 2 &&
                        QuestDragon.RageOrderOk(head, order[order.Length - 1]);
            string line = string.Join(",", order);
            if (firstOrder == null) firstOrder = line;
            else if (line != firstOrder) varied = true;
        }
        Check(ordersOk && varied, "fight: the rage's order changes from run to run, always ends with a dive, never repeats an attack in a row, never opens with a dive");
        Check(Near(QuestDragon.RagePaceAt(0, QuestStageRows.RagePace, QuestStageRows.RageMinPace), 1f) &&
              Near(QuestDragon.RagePaceAt(1, QuestStageRows.RagePace, QuestStageRows.RageMinPace), QuestStageRows.RagePace) &&
              Near(QuestDragon.RagePaceAt(4, QuestStageRows.RagePace, QuestStageRows.RageMinPace), Mathf.Max(QuestStageRows.RageMinPace, Mathf.Pow(QuestStageRows.RagePace, 4f))),
              "fight: the rage comes faster each time (x" + QuestStageRows.RagePace + " a step, never below x" + QuestStageRows.RageMinPace + ")");

        // ---- which target a step aims at (QuestLevel.TargetFor's rule: the highest step at or below the asked one)
        var objects = new List<GameObject>();
        try
        {
            QuestTarget Make(string id, int step)
            {
                var go = new GameObject("SelfTestFight" + id);
                objects.Add(go);
                var t = go.AddComponent<QuestTarget>();
                t.id = id;
                t.step = step;
                t.stage = QuestStage.DragonRage;
                return t;
            }
            QuestTarget mouth = Make(QuestNames.DragonBreath, 0), headT = Make(QuestNames.DragonHead, 1);
            var targets = new List<QuestTarget> { mouth, headT };
            QuestTarget Pick(int step)
            {
                QuestTarget best = null;
                foreach (QuestTarget t in targets) if (t.step <= step && (best == null || t.step > best.step)) best = t;
                return best;
            }
            bool routed = QuestDragon.RouteTargets(targets, 3, QuestAttackKind.Dive) && Pick(3) == headT &&
                          QuestDragon.RouteTargets(targets, 4, QuestAttackKind.Breath) && Pick(4) == mouth &&
                          QuestDragon.RouteTargets(targets, 0, QuestAttackKind.Swipe) && Pick(0) == mouth &&
                          !QuestDragon.RouteTargets(targets, 2, QuestAttackKind.None);
            Check(routed && QuestDragon.TargetIdFor(QuestAttackKind.None) == QuestNames.DragonChest,
                  "fight: each step aims at its kind's target (a dive the head, a breath or a slash the noAim mouth, a plate the chest)");
        }
        finally
        {
            foreach (GameObject go in objects) Object.DestroyImmediate(go);
        }

        // ---- the slash's pose and way
        QuestDragon.SwipePose(0f, 1f, -1f, out float r0, out float s0);
        QuestDragon.SwipePose(1f, 1f, -1f, out float r1, out float s1);
        QuestDragon.SwipePose(5f, 1f, 0.3f, out float r2, out float s2);
        QuestDragon.SwipePose(5f, 1f, 1.2f, out float r3, out float s3);
        Check(Near(r0, 0f) && Near(r1, 1f) && Near(s1, 0f) && Near(r2, 0f) && Near(s2, 1f) && Near(r3, 0f) && Near(s3, 0f),
              "fight: the slash's wing rises over its wind-up, sweeps down in 0.3 s and is back at rest 0.8 s later");
        Vector3 from = new Vector3(2f, 9f, 90f), to = new Vector3(0f, 7.5f, 80f);
        float arc = 0f;
        for (int i = 0; i <= 20; i++) arc = Mathf.Max(arc, QuestDragon.SlashCurve(from, to, i / 20f, 0.9f).y - Vector3.Lerp(from, to, i / 20f).y);
        Check(Near(QuestDragon.SlashCurve(from, to, 0f, 0.9f), from) && Near(QuestDragon.SlashCurve(from, to, 1f, 0.9f), to) && arc <= 0.9001f,
              "fight: the slash flies from the wing to the ward in a flat arc (at most 0.9 m above the line)");

        // ---- the box's matrix and the bars
        Check(QuestArduino.HealthColumns(1f) == 8 && QuestArduino.HealthColumns(0.13f) == 2 && QuestArduino.HealthColumns(0.01f) == 1 && QuestArduino.HealthColumns(0f) == 0,
              "fight: the box's health bar (-quest-box-health): 8 columns whole, at least 1 while it lives, 0 dead");
        Check(!QuestArduino.BoxHealth, "fight: the box's health bar is off without -quest-box-health (the laptop's launchers pass it; older sketches do not know SHOW BAR)");
        bool names = true;
        foreach (QuestStage s in new[] { QuestStage.DragonFire, QuestStage.DragonArmour, QuestStage.DragonDive, QuestStage.DragonRage, QuestStage.DragonPortcullis })
            names &= !string.IsNullOrEmpty(QuestHud.PhaseName(s)) && QuestHud.PhaseName(s) != s.ToString();
        Check(names, "fight: the dragon's bar names each of its five phases");
    }
}
