using System;
using System.Collections.Generic;
using System.Globalization;
using System.Reflection;
using System.Text.RegularExpressions;
using UnityEngine;
using WandQuest;
using Object = UnityEngine.Object;

/// <summary>
/// The fight's self test (phase 3). Since 25 Nov 2026 the fight comes from its plan (QuestFightPlan: "make the fight
/// logic modular so adjustments can be made easily later"), so this checks the plan's INVARIANTS, not fixed counts:
/// every preset parses and round-trips, a bad spec is refused (one problem or more, and the default plan instead), and
/// for a set of plans (the presets, phases switched off, 1-step phases, other counts and orders, other knobs) the rows
/// QuestStageRows builds from each: a step per letter with its attack and spell, the health summing to 1 over the phases
/// played, the health at each phase's start equal to the boot line's (one arithmetic), the run lists without the phases
/// that are off, the exits by the next phase played, the rage's order and pace, the dives' variants. The classic preset
/// equals the long fight of 22-24 Nov row for row (a frozen copy of those rows); the default table holds the default
/// plan's rows (derived from the plan, so a preset edit needs no edit here). Then the rules no plan changes: the ward
/// and the knockback, the slash's timing, which target a step aims at, the slash's pose and way, the box's health
/// columns and the bars' phase names.
/// Part of QuestGameplaySelfTest.Run (and RunDragon) through DragonBoss.
/// </summary>
public static partial class QuestGameplaySelfTest
{
    /// <summary>The plans every invariant is checked on (README "Changing the fight": the spec's syntax).</summary>
    private static readonly string[] FightSpecs =
    {
        "demo", "classic",
        // phases off (b2-runs.sh's fight group), and all three off from the classic base
        "demo,rage=off", "demo,armour=off,dive=off", "fire=b,armour=off,dive=d,rage=off", "fire=b,armour=off,dive=d,rage=d", "demo,dive=off,rage=sbbs.fixed",
        "demo,dive=off,rage=off", "demo,armour=off,dive=off,rage=off", "classic,armour=off,dive=off,rage=off",
        // other counts and orders: a slash first, a breath among the plates, three dives, variants per phase; a 1-plate
        // armour and a 1-dive rage; the 10-spell demo of 25-29 Nov (its armour psp, its rage bsd); the longest rage (a
        // pool with one valid order) at another pace; 8 steps, 4 plates, the other knobs
        "classic,fire=sb,armour=pbpsp,dive=ddd,rage=sbsbd,variants=ab/da", "demo,armour=p,rage=d", "demo,armour=psp,rage=bsd",
        "demo,rage=bbbbsssd,rage.pace=0.9:0.7",
        "demo,fire=bsbsbsbs,armour=pspspsp,react=2.5,fire.rest=3,armour.rest=1.5,variants=a",
    };

    /// <summary>
    /// Each phase's end move per plan (QuestFightPlan.ExitBefore of the next phase played; the dive and a rage ending in a
    /// dive end in the air). Each spec names the phases its exits depend on (which are on, the rage's last letter), so an
    /// edit of a preset changes none of these; the classic preset is frozen (the long fight of 22-24 Nov).
    /// </summary>
    private static readonly Dictionary<string, string> FightExits = new Dictionary<string, string>
    {
        { "demo,armour=psp,dive=d,rage=bsd", "fire stun, armour take-off, dive crash-land, rage veer" },
        { "classic", "fire stun, armour take-off, dive crash-land, rage veer" },
        { "demo,armour=psp,dive=d,rage=off", "fire stun, armour take-off, dive veer" },
        { "demo,armour=off,dive=off,rage=bsd", "fire stun, rage veer" },
        { "fire=b,armour=off,dive=d,rage=off", "fire take-off, dive veer" },
        { "demo,armour=psp,dive=off,rage=bs.fixed", "fire stun, armour stun, rage take-off-veer" },
        { "demo,armour=psp,dive=off,rage=sbbs.fixed", "fire stun, armour stun, rage take-off-veer" },
        { "demo,armour=psp,dive=off,rage=off", "fire stun, armour take-off-veer" },
        { "demo,armour=off,dive=off,rage=off", "fire take-off-veer" },
        { "classic,armour=off,dive=off,rage=off", "fire take-off-veer" },
        { "demo,armour=p,dive=d,rage=d", "fire stun, armour take-off, dive crash-land, rage veer" },
        { "demo,armour=p,dive=d,rage=sd", "fire stun, armour take-off, dive crash-land, rage veer" },
        { "fire=b,armour=off,dive=d,rage=d", "fire take-off, dive crash-land, rage veer" },
    };

    /// <summary>Specs the plan refuses: each gives a problem or more, and the default plan instead (never a partial plan).</summary>
    private static readonly string[] RefusedFightSpecs =
    {
        "fire=off", "portcullis=off", "portcullis=cc", "armour=sps", "armour=ppppp", "dive=db", "rage=dbs", "rage=bbd", "fire=bs.shuffle",
        "rage=bsd.random", "variants=b", "variants=ab/c", "variants=e", "variants=ab/ca/da", "rage.pace=0.5:0.4", "rage.pace=1.1", "dive.rest=2",
        "fire.pace=0.9", "portcullis.rest=1", "react=1", "react=x", "fire.rest=0.2", "fire=bbbbbbbbb", "demo,fire=bb,fire=b", "fire=b b",
        "garbage", "classic,demo", "demo,,rage=off", "fire=", "fire=bp", "colour=red",
    };

    private const string PlanLinePattern = @"^\[Quest\] fight plan: (\w+) \(([a-z0-9,.:=_+/-]+)\) steps (\d+) health ([0-9./]+)$";

    private static void FightRules(QuestSpellTable table)
    {
        QuestStageEntry fire = table.Stage(QuestStage.DragonFire), armour = table.Stage(QuestStage.DragonArmour), dive = table.Stage(QuestStage.DragonDive);
        QuestStageEntry rage = table.Stage(QuestStage.DragonRage), port = table.Stage(QuestStage.DragonPortcullis);
        Check(fire != null && armour != null && dive != null && rage != null && port != null && rage.usesDragon && rage.act == 3 && rage.station == 8,
              "fight: the five rows exist (the rage's: Act III, the yard's station, it plays the dragon)");
        if (fire == null || armour == null || dive == null || rage == null || port == null) return;

        FightPresets();
        FightRefusals();
        var specs = new List<string>(FightSpecs);
        foreach (string spec in FightExits.Keys) if (!specs.Contains(spec)) specs.Add(spec);
        foreach (string spec in specs) FightPlanRows(spec);
        FightRageOrders();
        FightClassicIsToday();
        FightDemoDefault(table);

        // ---- the rules no plan changes
        Check(fire.kind == QuestStageKind.Attack && armour.kind == QuestStageKind.Attack && dive.kind == QuestStageKind.Attack && rage.kind == QuestStageKind.Attack &&
              port.kind == QuestStageKind.Single, "fight: the yard's phases are attack stages; the portcullis a single cast");
        Check(port.steps[0].spell == QuestSpell.Disintegration && port.steps[0].attack == QuestAttackKind.None && Near(port.successSeconds, 5.3f),
              "fight: Disintegration breaks the chain that holds the portcullis (one gesture, one spell); its success stays 5.3 s");
        // The slash's timing is the armour's row's (QuestDragon.AttackRow): wind-up 1.0 s (1.8 s at the Hint speed), flight
        // 1.2 s (2.0 s); the rests are the default plan's (QuestFightPlan: a knob there).
        QuestFightPlan rests = QuestFightPlan.Default;
        Check(Near(QuestAttackTiming.WindUpSeconds(armour, false), 1f) && Near(QuestAttackTiming.WindUpSeconds(armour, true), 1.8f) &&
              Near(QuestAttackTiming.FlightSeconds(armour, false), 1.2f) && Near(QuestAttackTiming.FlightSeconds(armour, true), 2f) &&
              Near(armour.rest, rests.Phase(QuestStage.DragonArmour).rest) && armour.reboundSeconds > 0f,
              "fight: the slash's wind-up 1.0 s (1.8 s slow), its flight 1.2 s (2.0 s), thrown back in " + armour.reboundSeconds + " s; the armour's rest the plan's " + armour.rest + " s");
        Check(Near(rage.rest, rests.Phase(QuestStage.DragonRage).rest) && rage.circleSeconds > 0f,
              "fight: the rage's rest the plan's " + rage.rest + " s, its leap's circle " + rage.circleSeconds + " s");
        Check(Near(QuestStageRows.WardPerHit * 4f, 1f) && QuestStageRows.KnockbackSeconds >= 1f && QuestStageRows.KnockbackSeconds <= 3f,
              "fight: four attacks that land break the ward; the knockback lasts " + QuestStageRows.KnockbackSeconds + " s, then the phase starts again");
        Check(QuestDirector.IsBossPhase(fire) && QuestDirector.IsBossPhase(rage) && !QuestDirector.IsBossPhase(port) &&
              !QuestDirector.IsBossPhase(table.Stage(QuestStage.CorridorDragon)), "fight: Enter skips a whole boss phase of the yard (not the young dragon's, not the portcullis)");
        Check(Near(QuestDragon.RagePaceAt(0, QuestStageRows.RagePace, QuestStageRows.RageMinPace), 1f) &&
              Near(QuestDragon.RagePaceAt(1, QuestStageRows.RagePace, QuestStageRows.RageMinPace), QuestStageRows.RagePace) &&
              Near(QuestDragon.RagePaceAt(4, QuestStageRows.RagePace, QuestStageRows.RageMinPace), Mathf.Max(QuestStageRows.RageMinPace, Mathf.Pow(QuestStageRows.RagePace, 4f))) &&
              Near(QuestDragon.RagePaceAt(9, 1f, 1f), 1f) && QuestStageRows.RageMinPace >= QuestFightPlan.FastestPace - 1e-4f,
              "fight: the rage comes faster each time (x" + QuestStageRows.RagePace + " a step, never below x" + QuestStageRows.RageMinPace +
              ", which the 7 m rule samples: QuestFightPlan.FastestPace " + QuestFightPlan.FastestPace + "); pace 1 is none");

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
        foreach (QuestStage s in QuestFightPlan.Stages)
            names &= !string.IsNullOrEmpty(QuestHud.PhaseName(s)) && QuestHud.PhaseName(s) != s.ToString();
        Check(names, "fight: the dragon's bar names each of its five phases");
    }

    // ---------------------------------------------------------------- the presets and the spec

    private static void FightPresets()
    {
        QuestFightPlan def = QuestFightPlan.Default;
        bool allOn = true;
        foreach (QuestStage s in QuestFightPlan.Stages) allOn &= def.Plays(s);
        Check(def != null && QuestFightPlan.DefaultPreset == "demo" && def.name == "demo" && def.NameByContent() == "demo" && allOn &&
              Array.IndexOf(QuestFightPlan.PresetNames, QuestFightPlan.DefaultPreset) >= 0 && QuestFightPlan.Stages.Length == 5,
              "fight plan: the default is the demo plan, a preset, and plays all five phases (the scene's level checks every phase's anchors)");
        foreach (string name in QuestFightPlan.PresetNames)
        {
            QuestFightPlan preset = QuestFightPlan.Preset(name);
            QuestFightPlan parsed = QuestFightPlan.Parse(name, out List<string> problems);
            QuestFightPlan again = preset != null ? QuestFightPlan.Parse(preset.ToSpec(), out List<string> problems2) : null;
            string line = preset != null ? preset.LogLine() : "";
            Match m = Regex.Match(line, PlanLinePattern);
            bool ok = preset != null && preset.Problems().Count == 0 && problems.Count == 0 && parsed.SameAs(preset) && parsed.name == name &&
                      again != null && again.SameAs(preset) && again.ToSpec() == preset.ToSpec() && preset.ToSpec().StartsWith(name + ",", StringComparison.Ordinal) &&
                      QuestFightPlan.Preset(name.ToUpperInvariant()) != null && m.Success && m.Groups[1].Value == name &&
                      m.Groups[2].Value == preset.ToSpec() && m.Groups[3].Value == preset.Steps().ToString(CultureInfo.InvariantCulture) &&
                      m.Groups[4].Value.Split('/').Length == preset.Played(QuestFightPlan.Stages).Length;
            Check(ok, "fight plan: the preset '" + name + "' is valid, parses, round-trips through its canonical spec and logs its boot line (" + line + ")");
        }
        QuestFightPlan none = QuestFightPlan.Parse("", out List<string> empty), nul = QuestFightPlan.Parse(null, out List<string> empty2);
        QuestFightPlan aliased = QuestFightPlan.Parse(" DEMO,ARMOR=" + QuestFightPlan.Demo().Phase(QuestStage.DragonArmour).moves.ToUpperInvariant() + " ",
                                                      out List<string> aliasProblems);
        QuestFightPlan plused = QuestFightPlan.Parse("classic+rage=off+dive=off", out List<string> plusProblems);
        Check(empty.Count == 0 && none.SameAs(QuestFightPlan.Default) && empty2.Count == 0 && nul.SameAs(QuestFightPlan.Default) &&
              aliasProblems.Count == 0 && aliased.SameAs(QuestFightPlan.Demo()) && aliased.name == "demo" &&
              plusProblems.Count == 0 && plused.basePreset == "classic" && !plused.Plays(QuestStage.DragonRage) && !plused.Plays(QuestStage.DragonDive) &&
              plused.Plays(QuestStage.DragonArmour),
              "fight plan: no spec is the default with no problem; case, 'armor' and spaces round the spec are fine; '+' separates items as ',' does " +
              "(PowerShell splits an unquoted a,b into two arguments)");
        QuestFightPlan named = QuestFightPlan.Parse("classic,armour=psp", out List<string> namedProblems);
        Check(namedProblems.Count == 0 && named.name == "custom" && named.basePreset == "classic" && named.Phase(QuestStage.DragonArmour).moves == "psp" &&
              named.Phase(QuestStage.DragonFire).moves == "bbb" && Near(named.Phase(QuestStage.DragonArmour).liveSeconds, 18f),
              "fight plan: a spec keeps its base's phases it does not name, is named by content (custom), and a changed phase's planned time follows its steps (30 s x 3/5)");
        Check(QuestFightPlan.ExitBefore(QuestStage.DragonPortcullis) == QuestFightExit.Gatehouse && QuestFightPlan.ExitBefore(QuestStage.DragonDive) == QuestFightExit.Air &&
              QuestFightPlan.ExitBefore(QuestStage.DragonArmour) == QuestFightExit.Ground && QuestFightPlan.ExitBefore(QuestStage.DragonRage) == QuestFightExit.Ground &&
              QuestFightPlan.ExitMove(QuestFightExit.Ground, false) == "stun" && QuestFightPlan.ExitMove(QuestFightExit.Ground, true) == "crash-land" &&
              QuestFightPlan.ExitMove(QuestFightExit.Air, false) == "take-off" && QuestFightPlan.ExitMove(QuestFightExit.Air, true) == "circle" &&
              QuestFightPlan.ExitMove(QuestFightExit.Gatehouse, false) == "take-off-veer" && QuestFightPlan.ExitMove(QuestFightExit.Gatehouse, true) == "veer",
              "fight plan: a phase's exit follows the next phase played (the portcullis: into the gatehouse; the dive: into the air; else down), its word by where it is");
        Check(QuestFightPlan.MaxSteps <= 8 && QuestFightPlan.MaxPlates <= QuestFightPlan.MaxSteps && QuestFightPlan.FastestPace > 0f && QuestFightPlan.FastestPace <= 1f &&
              QuestFightPlan.MinReact > 0f && QuestFightPlan.MinRest > 0f, "fight plan: its limits (" + QuestFightPlan.MaxSteps + " steps, " + QuestFightPlan.MaxPlates +
              " plates, pace from " + QuestFightPlan.FastestPace + ")");
    }

    private static void FightRefusals()
    {
        var accepted = new List<string>();
        foreach (string spec in RefusedFightSpecs)
        {
            QuestFightPlan plan = QuestFightPlan.Parse(spec, out List<string> problems);
            if (problems.Count == 0 || plan == null || !plan.SameAs(QuestFightPlan.Default)) accepted.Add("'" + spec + "'");
        }
        QuestFightPlan sample = QuestFightPlan.Parse("fire=x", out List<string> why);
        Check(accepted.Count == 0, "fight plan: " + RefusedFightSpecs.Length + " bad specs are refused with the default plan instead, never a partial one" +
              (accepted.Count == 0 ? " (e.g. 'fire=x': " + string.Join("; ", why) + ")" : ": not " + string.Join(", ", accepted)));
        Check(QuestFightPlan.HasValidRageOrder("bsdbd") && QuestFightPlan.HasValidRageOrder("bbbbsssd") && !QuestFightPlan.HasValidRageOrder("bbd") &&
              !QuestFightPlan.HasValidRageOrder("bbbsd") && sample != null, "fight plan: a shuffled rage needs an order that keeps its rules (bbd and bbbsd have none)");
    }

    // ---------------------------------------------------------------- the rows of each plan

    /// <summary>A plan's rows in a table (QuestStageRows.ApplyFight, as the director does on the run's copy) against the plan.</summary>
    private static void FightPlanRows(string spec)
    {
        QuestFightPlan plan = QuestFightPlan.Parse(spec, out List<string> problems);
        if (problems.Count > 0)
        {
            Check(false, "fight plan '" + spec + "': refused (" + string.Join("; ", problems) + ")");
            return;
        }
        QuestSpellTable table = ScriptableObject.CreateInstance<QuestSpellTable>();
        try
        {
            QuestStageRows.ApplyTo(table);
            QuestStageRows.ApplyFight(table, plan);
            string tag = "fight plan '" + spec + "' (" + plan.name + ")";
            QuestStage[] played = plan.Played(QuestFightPlan.Stages);
            QuestFightPlan again = QuestFightPlan.Parse(plan.ToSpec(), out List<string> againProblems);
            Match line = Regex.Match(plan.LogLine(), PlanLinePattern);
            Check(againProblems.Count == 0 && again.SameAs(plan) && again.ToSpec() == plan.ToSpec() && line.Success && line.Groups[2].Value == plan.ToSpec() &&
                  line.Groups[4].Value.Split('/').Length == played.Length && table.fightPlan == plan.ToSpec() && table.diveOrder == plan.DiveOrder &&
                  played.Length >= 2 && played[0] == QuestStage.DragonFire && played[played.Length - 1] == QuestStage.DragonPortcullis,
                  tag + ": round-trips, logs " + plan.LogLine() + "; the table says which plan it holds; the fire first, the portcullis last");

            // A step per letter, its attack and spell; its damage the plan's share.
            var rowProblems = new List<string>();
            foreach (QuestStage s in QuestFightPlan.Stages)
            {
                QuestStageEntry row = table.Stage(s);
                QuestFightPhase phase = plan.Phase(s);
                if (row == null || phase == null) { rowProblems.Add(s + ": no row"); continue; }
                if (row.StepCount != phase.Count) rowProblems.Add(s + ": " + row.StepCount + " steps for '" + phase.moves + "'");
                for (int i = 0; i < Mathf.Min(row.StepCount, phase.Count); i++)
                {
                    QuestFightMove move = phase.Move(i);
                    QuestStepEntry step = row.steps[i];
                    if (step.attack != QuestFightPlan.AttackOf(move) || step.spell != QuestFightPlan.SpellOf(move) || !Near(step.damage, plan.Share(s, i), 1e-6f))
                        rowProblems.Add(s + " step " + (i + 1) + " (" + QuestFightPlan.Letter(move) + "): " + step.attack + "/" + step.spell + "/" + step.damage);
                }
                if (!row.usesDragon || row.act != 3 || row.station != (s == QuestStage.DragonPortcullis ? 9 : 8) ||
                    row.kind != (s == QuestStage.DragonPortcullis ? QuestStageKind.Single : QuestStageKind.Attack)) rowProblems.Add(s + ": not a boss row of its station");
                if (!Near(row.liveSeconds, phase.liveSeconds) || row.shuffle != phase.shuffle || !Near(row.pacePerStep, phase.pacePerStep) || !Near(row.paceMin, phase.paceMin) ||
                    (s != QuestStage.DragonPortcullis && !Near(row.rest, phase.rest))) rowProblems.Add(s + ": its knobs are not the plan's");
            }
            Check(rowProblems.Count == 0, tag + ": a step per letter with its attack, spell and share; the plan's rest, pace, shuffle and planned time" +
                  (rowProblems.Count == 0 ? "" : ": " + string.Join("; ", rowProblems)));

            // The health: the steps of the phases played take all of it; at each phase's start the boot line's numbers.
            QuestStage[] run = table.StagesOf(QuestLength.Medium);
            float total = 0f;
            foreach (QuestStage s in played) total += QuestDragon.DamageThrough(table.Stage(s), table.Stage(s).StepCount - 1);
            float[] starts = plan.PhaseStarts();
            bool same = starts.Length == played.Length, falls = true;
            var shown = new List<string>();
            for (int i = 0; i < played.Length && same; i++)
            {
                float h = QuestDragon.HealthBefore(table, run, played[i]);
                same &= Mathf.Abs(h - starts[i]) <= 1e-6f;
                if (i > 0) falls &= h < QuestDragon.HealthBefore(table, run, played[i - 1]);
                shown.Add(h.ToString("0.00", CultureInfo.InvariantCulture));
            }
            float last = QuestDragon.HealthBefore(table, run, QuestStage.DragonPortcullis);
            Check(Mathf.Abs(total - 1f) <= 1e-4f && same && falls && last > 0f && Near(starts[0], 1f),
                  tag + ": its steps take all of the health (" + total.ToString("0.0000", CultureInfo.InvariantCulture) + "), " + string.Join("/", shown) +
                  " at the phases' starts (the boot line's numbers), falling, above 0 at the portcullis");

            // The run lists: the phases that are off are left out of medium and full (every other stage as before).
            bool lists = true;
            foreach (QuestStage s in QuestFightPlan.Stages)
                lists &= (Array.IndexOf(table.mediumStages, s) >= 0) == plan.Plays(s) && (Array.IndexOf(table.fullStages, s) >= 0) == plan.Plays(s);
            lists &= SameStages(table.mediumStages, plan.Played(QuestStageRows.MediumStages())) && SameStages(table.fullStages, plan.Played(QuestStageRows.FullStages())) &&
                     SameStages(QuestDirector.RunOf(table, QuestLength.Medium), table.mediumStages) && SameStages(table.shortStages, QuestStageRows.ShortStages()) &&
                     QuestFightPlan.PlaysFight(table, QuestLength.Medium) && QuestFightPlan.PlaysFight(table, QuestLength.Full) && !QuestFightPlan.PlaysFight(table, QuestLength.Short);
            Check(lists, tag + ": medium and full play " + string.Join(", ", played) + " (the others left out, short untouched)");

            // The yard phases: a reaction between two of them, none before the walk to the gatehouse; the exit by the next phase.
            var reactions = new List<string>();
            var exits = new List<string>();
            bool reactOk = true, nextOk = true;
            for (int i = 0; i + 1 < played.Length; i++)
            {
                QuestStage s = played[i], next = played[i + 1];
                QuestStageEntry row = table.Stage(s), nextRow = table.Stage(next);
                nextOk &= plan.NextPlayed(s) == next && QuestFightPlan.NextFightStage(table, run, s) == next;
                if (next == QuestStage.DragonPortcullis)
                    reactOk &= row.successSeconds <= 0.1f && Near(row.reactSeconds, 0f) && !QuestDirector.ReactsBetween(row, nextRow);
                else
                    reactOk &= QuestDirector.ReactsBetween(row, nextRow) && Near(row.reactSeconds, plan.reactSeconds) && row.reactSeconds >= QuestFightPlan.MinReact;
                reactions.Add(row.reactSeconds.ToString("0.0", CultureInfo.InvariantCulture));
                bool airborne = s == QuestStage.DragonDive || (s == QuestStage.DragonRage && plan.Phase(s).moves.EndsWith("d", StringComparison.Ordinal));
                exits.Add(QuestFightPlan.KeyOf(s) + " " + QuestFightPlan.ExitMove(QuestFightPlan.ExitBefore(next), airborne));
            }
            nextOk &= plan.NextPlayed(QuestStage.DragonPortcullis) == QuestStage.Victory;
            string exitLine = string.Join(", ", exits);
            bool exitsOk = !FightExits.TryGetValue(spec, out string wantExits) || exitLine == wantExits;
            Check(reactOk && nextOk && exitsOk, tag + ": the next phase from the table is the plan's; the dragon reacts " + string.Join(" / ", reactions) +
                  " s between yard phases, not before the gatehouse; its ends: " + exitLine + (exitsOk ? "" : " (want " + wantExits + ")"));

            // The rage: its row's order is the plan's letters (the shuffle is ShuffleRage's, per run); a dive last when it has one.
            if (plan.Plays(QuestStage.DragonRage))
            {
                QuestStageEntry rage = table.Stage(QuestStage.DragonRage);
                string letters = "";
                foreach (QuestStepEntry e in rage.steps) letters += e.attack == QuestAttackKind.Breath ? "b" : e.attack == QuestAttackKind.Swipe ? "s" : e.attack == QuestAttackKind.Dive ? "d" : "?";
                string moves = plan.Phase(QuestStage.DragonRage).moves;
                Check(letters == moves && (moves.IndexOf('d') < 0 || moves.EndsWith("d", StringComparison.Ordinal)) &&
                      rage.shuffle == plan.Phase(QuestStage.DragonRage).shuffle && rage.pacePerStep <= 1f && rage.paceMin >= QuestFightPlan.FastestPace - 1e-4f,
                      tag + ": the rage's row holds its attacks (" + letters + ", " + (rage.shuffle ? "shuffled per run" : "fixed") + ", pace " +
                      rage.pacePerStep.ToString("0.00", CultureInfo.InvariantCulture) + " at least " + rage.paceMin.ToString("0.00", CultureInfo.InvariantCulture) + ")");
            }

            // The dives' variants: the table's order reads back as the plan's lists, each with A (the only on-circle dive).
            string[] lists2 = plan.diveVariants.Split('/');
            string Names(QuestDragonFlight.DiveVariant[] order)
            {
                var n = new List<string>();
                foreach (QuestDragonFlight.DiveVariant v in order) n.Add(v.name);
                return string.Join(",", n);
            }
            string Want(string list)
            {
                var n = new List<string>();
                foreach (char c in list) n.Add(char.ToUpperInvariant(c).ToString());
                return string.Join(",", n);
            }
            string divePhase = Names(QuestDragonFlight.Order(table.diveOrder, false)), ragePhase = Names(QuestDragonFlight.Order(table.diveOrder, true));
            Check(divePhase == Want(lists2[0]) && ragePhase == Want(lists2[lists2.Length - 1]) && QuestDragonFlight.PerPhase(table.diveOrder) == (lists2.Length == 2) &&
                  divePhase.Contains("A") && ragePhase.Contains("A"),
                  tag + ": the dives' variants " + divePhase + (lists2.Length == 2 ? " in the dive phase, " + ragePhase + " in the rage (its own count)" : " for both, one count"));
        }
        finally
        {
            Object.DestroyImmediate(table);
        }
    }

    // ---------------------------------------------------------------- the rage's order

    private static void FightRageOrders()
    {
        // Every shuffled rage of the plans above: over 200 seeds its attacks stay, the last stays last, and the rules hold
        // whenever an order can keep them; it varies when it has two orders or more.
        foreach (string spec in FightSpecs)
        {
            QuestFightPlan plan = QuestFightPlan.Parse(spec, out List<string> problems);
            QuestFightPhase phase = plan.Phase(QuestStage.DragonRage);
            if (problems.Count > 0 || phase == null || !phase.on || !phase.shuffle || phase.Count < 3) continue;
            var pool = new List<QuestAttackKind>();
            for (int i = 0; i < phase.Count; i++) pool.Add(QuestFightPlan.AttackOf(phase.Move(i)));
            var head = new List<QuestAttackKind>(pool);
            head.RemoveAt(head.Count - 1);
            int valid = QuestDragon.ValidRageHeads(head, pool[pool.Count - 1]).Count;
            bool ok = true;
            var seen = new HashSet<string>();
            for (int seed = 0; seed < 200; seed++)
            {
                QuestAttackKind[] order = QuestDragon.RageOrder(pool, new System.Random(seed));
                var sortedA = new List<QuestAttackKind>(order);
                var sortedB = new List<QuestAttackKind>(pool);
                sortedA.Sort();
                sortedB.Sort();
                var orderHead = new List<QuestAttackKind>(order);
                orderHead.RemoveAt(orderHead.Count - 1);
                ok &= order.Length == pool.Count && string.Join(",", sortedA) == string.Join(",", sortedB) && order[order.Length - 1] == pool[pool.Count - 1] &&
                      (valid == 0 || QuestDragon.RageOrderOk(orderHead, order[order.Length - 1]));
                seen.Add(string.Join(",", order));
            }
            Check(ok && valid > 0 && (valid < 2 || seen.Count >= 2),
                  "fight plan '" + spec + "': the rage's order keeps its " + pool.Count + " attacks, the last last, no attack twice in a row, never a dive first (" +
                  seen.Count + " of " + valid + " valid order(s) over 200 runs)");
        }
        // The fight group's fixed rage (b2-runs.sh act3-groundveer, rage=sbbs.fixed): shuffled, it could only ever play
        // b,s,b,s, so the run's logged s,b,b,s proves a fixed rage is played as written.
        var fixedPool = new List<QuestAttackKind> { QuestAttackKind.Swipe, QuestAttackKind.Breath, QuestAttackKind.Breath, QuestAttackKind.Swipe };
        bool onlyOne = true;
        for (int seed = 0; seed < 200; seed++) onlyOne &= string.Join(",", QuestDragon.RageOrder(fixedPool, new System.Random(seed))) == "Breath,Swipe,Breath,Swipe";
        Check(onlyOne, "fight: a shuffled s,b,b,s always plays b,s,b,s, so b2's fixed rage (sbbs.fixed, logged as written) proves the plan's 'fixed'");
        // A pool with one valid order in about 3% of random tries (four breaths, three slashes, a dive): always that order.
        var skewed = new List<QuestAttackKind>();
        foreach (char c in "bbbbsssd") { QuestFightPlan.TryMove(c, out QuestFightMove m); skewed.Add(QuestFightPlan.AttackOf(m)); }
        bool always = true;
        for (int seed = 0; seed < 500; seed++) always &= string.Join(",", QuestDragon.RageOrder(skewed, new System.Random(seed))) == "Breath,Swipe,Breath,Swipe,Breath,Swipe,Breath,Dive";
        Check(always, "fight: a rage of four breaths, three slashes and a dive always gets its one valid order (b,s,b,s,b,s,b,d) over 500 runs (RageOrder's fallback)");
        // ValidRageHeads against a brute force over every permutation of the classic rage's head.
        var classicHead = new[] { QuestAttackKind.Breath, QuestAttackKind.Swipe, QuestAttackKind.Dive, QuestAttackKind.Breath };
        var brute = new HashSet<string>();
        foreach (int[] p in Permutations(classicHead.Length))
        {
            var order = new List<QuestAttackKind>();
            foreach (int i in p) order.Add(classicHead[i]);
            if (QuestDragon.RageOrderOk(order, QuestAttackKind.Dive)) brute.Add(string.Join(",", order));
        }
        List<QuestAttackKind[]> listed = QuestDragon.ValidRageHeads(classicHead, QuestAttackKind.Dive);
        var listedSet = new HashSet<string>();
        foreach (QuestAttackKind[] o in listed) listedSet.Add(string.Join(",", o));
        Check(listed.Count == listedSet.Count && listedSet.SetEquals(brute) && brute.Count > 0,
              "fight: ValidRageHeads lists each valid order once, exactly the brute force's (" + string.Join(" | ", brute) + ")");
    }

    private static IEnumerable<int[]> Permutations(int n)
    {
        var a = new int[n];
        for (int i = 0; i < n; i++) a[i] = i;
        var results = new List<int[]>();
        void Permute(int k)
        {
            if (k == n) { results.Add((int[])a.Clone()); return; }
            for (int i = k; i < n; i++)
            {
                (a[k], a[i]) = (a[i], a[k]);
                Permute(k + 1);
                (a[k], a[i]) = (a[i], a[k]);
            }
        }
        Permute(0);
        return results;
    }

    // ---------------------------------------------------------------- classic is the long fight of 22-24 Nov, row for row

    private static void FightClassicIsToday()
    {
        QuestStageEntry[] today;
        try
        {
            today = TodayFightRows();
        }
        catch (Exception e)
        {
            Check(false, "fight: the classic plan's regression could not build the long fight's rows (" + e.GetType().Name + ": " + e.Message + ")");
            return;
        }
        QuestStageEntry[] built = QuestStageRows.FightRows(QuestFightPlan.Classic());
        var differ = new List<string>();
        for (int i = 0; i < today.Length; i++)
        {
            string a = JsonUtility.ToJson(today[i]), b = i < built.Length && built[i] != null ? JsonUtility.ToJson(built[i]) : "";
            if (a == b) continue;
            int at = 0;
            while (at < a.Length && at < b.Length && a[at] == b[at]) at++;
            int from = Mathf.Max(0, at - 40);
            differ.Add(today[i].stage + " differs at '" + a.Substring(from, Mathf.Min(80, a.Length - from)) + "' / '" + (b.Length > from ? b.Substring(from, Mathf.Min(80, b.Length - from)) : "") + "'");
        }
        Check(built.Length == 5 && differ.Count == 0, "fight: the classic plan's five rows equal the long fight's of 22-24 Nov field for field (JSON)" +
              (differ.Count == 0 ? "" : ": " + string.Join("; ", differ)));
        QuestFightPlan classic = QuestFightPlan.Classic();
        bool variants = classic.DiveOrder == "A,B,D,C" && !QuestDragonFlight.PerPhase(classic.DiveOrder);
        QuestDragonFlight.DiveVariant[] order = QuestDragonFlight.Order(classic.DiveOrder, false), rageOrder = QuestDragonFlight.Order(classic.DiveOrder, true);
        for (int n = 0; n < 8; n++) variants &= QuestDragonFlight.Variant(n, order).name == QuestDragonFlight.Variant(n).name && QuestDragonFlight.Variant(n, rageOrder).name == QuestDragonFlight.Variant(n).name;
        Check(variants, "fight: the classic plan's dives are A, B, D, C with one count for the run, DiveVariants' own order (Variant(n))");
        float[] h = classic.PhaseStarts();
        Check(h.Length == 5 && Near(h[0], 1f) && Near(h[1], 0.82f) && Near(h[2], 0.61f) && Near(h[3], 0.43f) && Near(h[4], 0.13f) && Mathf.Abs(classic.TotalWeight() - 1f) <= 1e-4f &&
              Near(classic.Share(QuestStage.DragonRage, 0), 0.06f, 1e-6f), "fight: the classic plan's weights sum to 1, so its health is the long fight's exact 1.00/0.82/0.61/0.43/0.13");
    }

    /// <summary>
    /// The five fight rows of HEAD bccbf85 (QuestStageRows.cs, 24 Nov 2026), copied verbatim through QuestStageRows' own
    /// builders (by reflection: Row, Hit, NewHelp, Attack, Boss, LightHelps), with the three fields the fight plan added
    /// at the classic values (the rage: pace 0.88 at least 0.65, shuffled). Frozen: never edit these numbers.
    /// </summary>
    private static QuestStageEntry[] TodayFightRows()
    {
        string LightHelps = (string)typeof(QuestStageRows).GetField("LightHelps", RowsFlags).GetRawConstantValue();

        QuestStageEntry dragonFire = TodayRow(QuestStage.DragonFire, 3, QuestStageKind.Attack, 8, 1.0f, 28f,
            TodayHit(QuestSpell.Shield, "fire", "Turn its fire back", QuestAttackKind.Breath, 0.06f),
            TodayHit(QuestSpell.Shield, "fire", "Turn its fire back", QuestAttackKind.Breath, 0.06f),
            TodayHit(QuestSpell.Shield, "fire", "Turn its fire back", QuestAttackKind.Breath, 0.06f))
            .TodayNewHelp(LightHelps).TodayAttack(1.2f, 2.4f, 2.0f, 2.0f, 2.5f, 7f).TodayBoss();
        dragonFire.reactSeconds = 3.5f;     // stunned, it shakes it off
        dragonFire.landsBeforeFireEnds = 0.6f;

        QuestStageEntry dragonArmour = TodayRow(QuestStage.DragonArmour, 3, QuestStageKind.Attack, 8, 2.0f, 30f,
            TodayHit(QuestSpell.Disintegration, "armour", "Shatter its armour", QuestAttackKind.None, 0.07f),
            TodayHit(QuestSpell.Shield, "fire", "Throw its fire slash back", QuestAttackKind.Swipe, 0f),
            TodayHit(QuestSpell.Disintegration, "armour", "Shatter its armour", QuestAttackKind.None, 0.07f),
            TodayHit(QuestSpell.Shield, "fire", "Throw its fire slash back", QuestAttackKind.Swipe, 0f),
            TodayHit(QuestSpell.Disintegration, "armour", "Shatter its last plates", QuestAttackKind.None, 0.07f))
            .TodayNewHelp(LightHelps).TodayAttack(1.0f, 1.8f, 1.2f, 2.0f, 2.0f, 7f).TodayBoss();
        dragonArmour.reactSeconds = 3.5f;   // it shrieks and takes to the air
        dragonArmour.reboundSeconds = 0.5f; // a slash thrown back reaches its chest in this time

        QuestStageEntry dragonDive = TodayRow(QuestStage.DragonDive, 3, QuestStageKind.Attack, 8, 1.0f, 26f,
            TodayHit(QuestSpell.Ignite, "dragon", "Blind it as it dives", QuestAttackKind.Dive, 0.09f),
            TodayHit(QuestSpell.Ignite, "dragon", "Blind it as it dives", QuestAttackKind.Dive, 0.09f))
            .TodayNewHelp(LightHelps).TodayAttack(1.0f, 1.0f, 3.0f, 4.5f, 4.0f, 7f).TodayBoss();
        dragonDive.reactSeconds = 3.5f;     // the hard landing, then it rises in fury
        dragonDive.circleSeconds = 4f;
        dragonDive.busyCircleSeconds = 2.5f;

        QuestStageEntry dragonRage = TodayRow(QuestStage.DragonRage, 3, QuestStageKind.Attack, 8, 0.1f, 36f,
            TodayHit(QuestSpell.Shield, "fire", "Turn its fire back", QuestAttackKind.Breath, 0.06f),
            TodayHit(QuestSpell.Shield, "fire", "Throw its fire slash back", QuestAttackKind.Swipe, 0.06f),
            TodayHit(QuestSpell.Ignite, "dragon", "Blind it as it leaps", QuestAttackKind.Dive, 0.06f),
            TodayHit(QuestSpell.Shield, "fire", "Turn its fire back", QuestAttackKind.Breath, 0.06f),
            TodayHit(QuestSpell.Ignite, "dragon", "Blind it as it leaps", QuestAttackKind.Dive, 0.06f))
            .TodayNewHelp(LightHelps).TodayAttack(1.2f, 2.4f, 2.0f, 2.0f, 1.8f, 7f).TodayBoss();
        dragonRage.reactSeconds = 0f;
        dragonRage.reboundSeconds = 0.5f;
        dragonRage.circleSeconds = 1.5f;    // a leap: from the top of its climb to the bank
        dragonRage.busyCircleSeconds = 0f;
        // The fight plan's fields (25 Nov 2026) at the classic values; HEAD read them from QuestStageRows' constants.
        dragonRage.pacePerStep = QuestStageRows.RagePace;
        dragonRage.paceMin = QuestStageRows.RageMinPace;
        dragonRage.shuffle = true;

        QuestStageEntry portcullis = TodayRow(QuestStage.DragonPortcullis, 3, QuestStageKind.Single, 9, 5.3f, 27f,
            TodayHit(QuestSpell.Disintegration, "chain", "Break the chain that holds the portcullis", QuestAttackKind.None, 0.13f)).TodayNewHelp(LightHelps).TodayBoss();
        portcullis.portcullisRestHeight = 2.2f;
        portcullis.heaveSeconds = 6f;

        return new[] { dragonFire, dragonArmour, dragonDive, dragonRage, portcullis };
    }

    private const BindingFlags RowsFlags = BindingFlags.NonPublic | BindingFlags.Public | BindingFlags.Static;

    private static object RowsCall(string method, params object[] args)
    {
        MethodInfo m = typeof(QuestStageRows).GetMethod(method, RowsFlags);
        if (m == null) throw new MissingMethodException("QuestStageRows." + method);
        return m.Invoke(null, args);
    }

    private static QuestStageEntry TodayRow(QuestStage stage, int act, QuestStageKind kind, int station, float successSeconds, float liveSeconds, params QuestStepEntry[] steps) =>
        (QuestStageEntry)RowsCall("Row", stage, act, kind, station, successSeconds, liveSeconds, steps);

    private static QuestStepEntry TodayHit(QuestSpell spell, string targetName, string objective, QuestAttackKind attack, float damage) =>
        (QuestStepEntry)RowsCall("Hit", spell, targetName, objective, attack, damage);

    private static QuestStageEntry TodayNewHelp(this QuestStageEntry row, string helped) => (QuestStageEntry)RowsCall("NewHelp", row, helped);

    private static QuestStageEntry TodayAttack(this QuestStageEntry row, float windUp, float slowWindUp, float flight, float slowFlight, float rest, float nearest) =>
        (QuestStageEntry)RowsCall("Attack", row, windUp, slowWindUp, flight, slowFlight, rest, nearest);

    private static QuestStageEntry TodayBoss(this QuestStageEntry row) => (QuestStageEntry)RowsCall("Boss", row);

    // ---------------------------------------------------------------- the default plan (the demo)

    /// <summary>
    /// The default table's fight is the default plan's (QuestFightPlan.Default: the demo since 25 Nov 2026). Derived from
    /// the plan, not from fixed counts, so an edit of Demo() needs no edit here: the five rows field by field, the health
    /// at each phase's start, the armour's plate texts. And QuestStageRows.HoldsFight (the director's test whether the
    /// asset already holds the run's plan) notices another plan, and an edit the spec does not show (a weight).
    /// </summary>
    private static void FightDemoDefault(QuestSpellTable table)
    {
        QuestFightPlan plan = QuestFightPlan.Default;
        var counts = new List<string>();
        bool rows = true;
        foreach (QuestStageEntry want in QuestStageRows.FightRows(plan))
        {
            QuestStageEntry row = table.Stage(want.stage);
            rows &= row != null && JsonUtility.ToJson(row) == JsonUtility.ToJson(want);
            counts.Add(row != null ? row.StepCount.ToString(CultureInfo.InvariantCulture) : "-");
        }
        Check(rows, "fight: the default table's five fight rows are the default plan's, field for field (" + plan.name + ": " + string.Join("/", counts) +
              " steps, " + plan.Steps() + " casts)");
        QuestStage[] run = table.StagesOf(QuestLength.Medium), played = plan.Played(QuestFightPlan.Stages);
        float[] starts = plan.PhaseStarts();
        bool same = starts.Length == played.Length;
        var h = new List<string>();
        for (int i = 0; i < played.Length && same; i++)
        {
            float x = QuestDragon.HealthBefore(table, run, played[i]);
            same &= Mathf.Abs(x - starts[i]) <= 1e-6f;
            h.Add(x.ToString("0.00", CultureInfo.InvariantCulture));
        }
        Check(same, "fight: the default plan's health at each phase's start: " + string.Join("/", h) + " (normalised over its weights' " +
              plan.TotalWeight().ToString("0.00", CultureInfo.InvariantCulture) + ")");
        QuestStageEntry armour = table.Stage(QuestStage.DragonArmour);
        QuestFightPhase plates = plan.Phase(QuestStage.DragonArmour);
        bool texts = armour != null && plates != null;
        for (int i = 0, plate = 0; texts && plates.on && i < armour.StepCount && i < plates.Count; i++)
        {
            if (plates.Move(i) != QuestFightMove.Plate) continue;
            plate++;
            texts &= armour.steps[i].objective == (plates.Plates >= 2 && plate == plates.Plates ? "Shatter its last plates" : "Shatter its armour");
        }
        Check(texts, "fight: the default plan's plates: 'Shatter its armour', the last of two or more 'Shatter its last plates' (" +
              (plates != null ? plates.moves : "-") + ")");
        Check(table.fightPlan == "" || table.fightPlan == plan.ToSpec(), "fight: a fresh table's plan is unknown or the default's (" + table.fightPlan + ")");

        QuestSpellTable held = ScriptableObject.CreateInstance<QuestSpellTable>();
        try
        {
            QuestStageRows.ApplyTo(held);
            QuestFightPlan edited = plan.Copy();
            edited.Phase(QuestStage.DragonFire).weights.breath += 0.01f;
            QuestFightPlan other = QuestFightPlan.Preset(plan.name == "classic" ? "demo" : "classic");
            bool holds = QuestStageRows.HoldsFight(held, plan), seesEdit = edited.ToSpec() == plan.ToSpec() && !QuestStageRows.HoldsFight(held, edited),
                 seesOther = !QuestStageRows.HoldsFight(held, other);
            QuestStageRows.ApplyFight(held, other);
            bool afterApply = QuestStageRows.HoldsFight(held, other) && !QuestStageRows.HoldsFight(held, plan);
            Check(holds && seesEdit && seesOther && afterApply,
                  "fight: QuestStageRows.HoldsFight: a scene-built table holds the default plan; a weight edited in code (same spec) or another plan is noticed, " +
                  "so the director rebuilds the fight on the run's copy; after ApplyFight the table holds that plan" +
                  string.Format(" (holds {0}, sees the edit {1}, sees the other {2}, after ApplyFight {3})", holds, seesEdit, seesOther, afterApply));
        }
        finally
        {
            Object.DestroyImmediate(held);
        }
    }
}
