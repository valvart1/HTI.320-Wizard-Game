using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading;
using KinectWand;
using UnityEditor;
using UnityEngine;
using WandArena;
using WandQuest;
using Object = UnityEngine.Object;

/// <summary>
/// A quick self test of the gameplay's rules and maths, without entering Play mode: the cast judge (one gesture, one
/// spell: thrust Ignite, circle Shield, zigzag Disintegration, swipe up Levitation), the help ladder (by time, by
/// misses, the sanctum crystal's two sets; THE PLAYER DOES IT: AimAnywhere is the top, nothing solves itself:
/// QuestGameplaySelfTest.PlayerDoesIt.cs), the aim
/// measure, the camera curve, the plank's plane, snap zone and help timers, the HUD's gesture tracer, the command
/// line, the autopilot's datagrams (under a culture that writes a decimal comma, like the laptop's), the spell and
/// stage table (and that Settings/QuestSpells.asset equals the code defaults of QuestStageRows), the lengths, the
/// carries, light layers on in the pipeline asset, and the grey-box dragon (QuestDragonCheck through
/// QuestSceneBuilder.DragonProblems; Dragon.fbx, if it exists, is reported), and Build 1's rules: the keypad and the
/// code (QuestKeypad), the away rule, the attack's windows, kept and held results, the hold, the Hint speed and the
/// 6 m rule (QuestAttackTiming), help carried forward, the budget, the end screen's numbers (QuestRunStats), the
/// Shield's words and icon after a switch to swipe_side, the box's rate. The project has no test
/// framework package, so this is a plain editor method:
///   menu Wizard Quest/Gameplay Self Test, or -executeMethod QuestGameplaySelfTest.Run
///   (Tools/quest-check.sh gameplay --method QuestGameplaySelfTest.Run)
/// It logs one line per check and throws at the end if any failed (batch mode then exits with code 1).
/// The whole game in play is tested by the autopilot: Tools/quest-smoke.sh gameplay 80 -quest-autopilot.
/// </summary>
public static partial class QuestGameplaySelfTest
{
    private static int passed;
    private static readonly List<string> Failures = new List<string>();

    [MenuItem("Wizard Quest/Gameplay Self Test")]
    public static void Run()
    {
        ArenaBuild.Steps(RunChecks);
    }

    private static void RunChecks()
    {
        passed = 0;
        Failures.Clear();
        Judge();
        Help();
        StageTable();
        Carries();
        Rendering();
        Dragon();
        Aim();
        CameraCurve();
        Plank();
        CommandLine();
        Datagrams();
        SpellTable();
        Tracer();
        Ease();
        Keypad();
        Away();
        Attacks();
        CarriedHelp();
        RunStats();
        ShieldWords();
        Box();
        PlayerDoesIt();          // QuestGameplaySelfTest.PlayerDoesIt.cs: nothing solves itself, Enter, the keyboard
        Flow();                  // QuestGameplaySelfTest.Flow.cs (GAMEPLAY / FLOW)
        Hud();                   // QuestGameplaySelfTest.Hud.cs (GAMEPLAY / HUD-AUTOPILOT)
        DragonBoss();            // QuestGameplaySelfTest.Dragon.cs (GAMEPLAY / DRAGON)
        Title();                 // QuestGameplaySelfTest.Title.cs (the title screen: its flow, the director's wiring, the sounds)
        Attune();                // QuestGameplaySelfTest.Attune.cs (the wand attunement: the link, the title's option, the flow)
        Ambient();               // QuestGameplaySelfTest.Ambient.cs (the wizard box's ambient light: BG, its colour and its place in the outbox)

        string summary = string.Format(CultureInfo.InvariantCulture, "[QuestSelfTest] {0} check(s) passed, {1} failed", passed, Failures.Count);
        if (Failures.Count > 0) throw new InvalidOperationException(summary + ":\n  " + string.Join("\n  ", Failures));
        Debug.Log(summary);
    }

    private static void Check(bool ok, string what)
    {
        if (ok) passed++;
        else
        {
            Failures.Add(what);
            Debug.LogError("[QuestSelfTest] FAILED: " + what);
        }
    }

    private static bool Near(float a, float b, float tolerance = 1e-3f) => Mathf.Abs(a - b) <= tolerance;
    private static bool Near(Vector3 a, Vector3 b, float tolerance = 1e-3f) => Vector3.Distance(a, b) <= tolerance;

    // ---------------------------------------------------------------- the rules

    private static void Judge()
    {
        QuestSpellTable table = ScriptableObject.CreateInstance<QuestSpellTable>();
        QuestSpellEntry ignite = table.ForStage(QuestStage.Lantern), levitation = table.ForStage(QuestStage.Chasm);
        QuestSpellEntry shield = table.For(QuestSpell.Shield);

        Check(QuestDirector.Judge(true, ignite, "thrust", true, out _), "the right spell on the target succeeds");
        Check(!QuestDirector.Judge(true, ignite, "circle", true, out QuestFizzle why) && why == QuestFizzle.WrongSpell, "another spell is WrongSpell");
        Check(!QuestDirector.Judge(true, ignite, "", true, out why) && why == QuestFizzle.WrongSpell, "a gesture not in the table is WrongSpell");
        Check(!QuestDirector.Judge(true, ignite, "thrust", false, out why) && why == QuestFizzle.OffTarget, "the right spell beside the target is OffTarget");
        Check(!QuestDirector.Judge(false, ignite, "thrust", true, out why) && why == QuestFizzle.Busy, "a cast outside Aiming is Busy");
        Check(!QuestDirector.Judge(true, null, "thrust", true, out why) && why == QuestFizzle.Busy, "a cast in the victory is Busy");
        // One gesture, one spell (decision 48, 23 Nov 2026): the swipe up is Levitation, the circle is Shield only.
        QuestSpellEntry disintegration = table.For(QuestSpell.Disintegration);
        Check(shield != null && QuestDirector.Judge(true, shield, "circle", true, out _), "a circle is Shield where a Shield step is live");
        Check(levitation != null && levitation.spell == QuestSpell.Levitation && QuestDirector.Judge(true, levitation, "SWIPE_UP", true, out _),
              "a swipe up is Levitation at the chasm (any case)");
        Check(!QuestDirector.Judge(true, levitation, "circle", true, out why) && why == QuestFizzle.WrongSpell, "a circle at the chasm is a wrong spell (the circle is Shield only)");
        Check(shield != null && !QuestDirector.Judge(true, shield, "swipe_up", true, out why) && why == QuestFizzle.WrongSpell, "a swipe up at a Shield step is a wrong spell");
        Check(table.ForGesture("thrust") == ignite && table.ForGesture("circle") == shield && table.ForGesture("zigzag") == disintegration &&
              table.ForGesture("swipe_up") == levitation && ignite != null && ignite.spell == QuestSpell.Ignite && disintegration != null,
              "the spell of a gesture: thrust Ignite, circle Shield, zigzag Disintegration, swipe up Levitation");
        Check(table.ForStep(QuestStage.GateKey, 0) == levitation && table.ForStep(QuestStage.DragonPortcullis, 0) == disintegration &&
              table.ForStep(QuestStage.Crystal, 0) == ignite && table.ForStep(QuestStage.FinalCrystal, 0) == ignite &&
              table.ForStep(QuestStage.CorridorDragon, 1) == shield && table.ForStep(QuestStage.DragonFire, 0) == shield,
              "the key needs Levitation, the portcullis' chain Disintegration, both crystals Ignite, the young dragon and the breath Shield");
        Check(table.For(QuestSpell.Restoration) == null, "Restoration is retired: no entry in the table");
        // After the switch to the sideways swipe (QuestStageRows.ShieldGesture = swipe_side) the circle casts nothing in the quest.
        var swiped = new QuestSpellEntry { spell = QuestSpell.Shield, gesture = "swipe_side", displayName = "Fendoz", gestureLabel = "sweep the wand sideways" };
        Check(!QuestDirector.Judge(true, swiped, "circle", true, out why) && why == QuestFizzle.WrongSpell && QuestDirector.Judge(true, swiped, "swipe_side", true, out _),
              "with the Shield on swipe_side a circle at a Shield step is a wrong spell and a sideways swipe answers");
        QuestSpellTable sideways = ScriptableObject.CreateInstance<QuestSpellTable>();
        QuestSpellEntry sidewaysShield = sideways.For(QuestSpell.Shield);
        if (sidewaysShield != null) sidewaysShield.gesture = "swipe_side";
        Check(sidewaysShield != null && sideways.ForGesture("circle") == null && sideways.ForGesture("swipe_side") == sidewaysShield,
              "with the Shield on swipe_side the circle is no spell at all");
        Object.DestroyImmediate(sideways);
        Check(table.ForStep(QuestStage.CodeDoor, 0) == null, "the code door needs no spell");
        Object.DestroyImmediate(table);
    }

    private static void Help()
    {
        var director = new GameObject("SelfTestDirector").AddComponent<QuestDirector>();
        QuestSpellTable table = ScriptableObject.CreateInstance<QuestSpellTable>();
        try
        {
            // THE PLAYER DOES IT (21 Nov 2026): the ladders end at AimAnywhere; no AnyCast, no solving (times Never = -1).
            QuestHelpSet old = table.Stage(QuestStage.Lantern).Help(QuestLength.Short);
            float hint = old.hintSeconds, anywhere = old.aimAnywhereSeconds;
            Check(Near(hint, 20f) && Near(anywhere, 45f) && old.anyCastSeconds < 0f && old.solveSeconds < 0f && old.missThresholds.Length == 0,
                  "Act I's help: Hint 20 s, aim anywhere 45 s, by time only; no any-gesture level and no solving (Never)");
            Check(QuestDirector.HelpAt(0f, hint, anywhere) == QuestHelp.None && QuestDirector.HelpAt(hint, hint, anywhere) == QuestHelp.Hint &&
                  QuestDirector.HelpAt(anywhere + 1f, hint, anywhere) == QuestHelp.AimAnywhere && QuestDirector.HelpAt(100000f, hint, anywhere) == QuestHelp.AimAnywhere,
                  "the help steps: none, hint, aim anywhere, and aim anywhere stays the top however long it takes");
            Check(QuestDirector.HelpAt(9f, old, 5) == QuestHelp.None && QuestDirector.HelpAt(9.5f, old, 0, 0.2f) == QuestHelp.AimAnywhere,
                  "Act I's stages count no misses; the stuck autopilot's fifth of the times (9 s: aim anywhere)");
            Check(director.helpTimeScale == 1f && director.fizzleHoldMax <= 2f && director.earlyCastSeconds > 0f,
                  "the help times as the rows say; an unrecognized piece waits at most 2 s; a cast just before arriving is kept");

            // The new stages (2.2): 10 / 22 s and 1 / 2 misses, whichever helps more.
            QuestHelpSet key = table.Stage(QuestStage.GateKey).Help(QuestLength.Medium);
            Check(Near(key.hintSeconds, 10f) && Near(key.aimAnywhereSeconds, 22f) && key.anyCastSeconds < 0f && key.solveSeconds < 0f,
                  "the new stages' help times: Hint 10 s, aim anywhere 22 s, no any-gesture level, no solving");
            Check(QuestDirector.HelpAt(0f, key, 1) == QuestHelp.Hint && QuestDirector.HelpAt(0f, key, 2) == QuestHelp.AimAnywhere &&
                  QuestDirector.HelpAt(0f, key, 3) == QuestHelp.AimAnywhere && QuestDirector.HelpAt(0f, key, 50) == QuestHelp.AimAnywhere &&
                  QuestDirector.HelpAt(23f, key, 1) == QuestHelp.AimAnywhere,
                  "help by misses: Hint after 1, aim anywhere after 2 (and no more after 3 or 50); time and misses, whichever gives more");
            // The sanctum crystal: its own ladder in medium and full, today's in short (gate step 6).
            QuestStageEntry crystal = table.Stage(QuestStage.Crystal);
            QuestHelpSet medium = crystal.Help(QuestLength.Medium), shortHelp = crystal.Help(QuestLength.Short);
            Check(Near(medium.hintSeconds, 10f) && QuestDirector.HelpAt(0f, medium, 1) == QuestHelp.AimAnywhere && QuestDirector.HelpAt(0f, medium, 2) == QuestHelp.AimAnywhere,
                  "the sanctum crystal in medium: the new times, Hint and aim anywhere after 1 miss, nothing more after 2");
            Check(Near(shortHelp.hintSeconds, 20f) && shortHelp.solveSeconds < 0f && QuestDirector.HelpAt(0f, shortHelp, 9) == QuestHelp.None,
                  "the sanctum crystal in short keeps today's help by time only (and no longer solves itself)");
            QuestHelpSet final = table.Stage(QuestStage.FinalCrystal).Help(QuestLength.Medium);
            Check(QuestDirector.HelpAt(0f, final, 0) == QuestHelp.None && QuestDirector.HelpAt(8f, final, 0) == QuestHelp.Hint &&
                  QuestDirector.HelpAt(19f, final, 0) == QuestHelp.Hint && QuestDirector.HelpAt(20f, final, 0) == QuestHelp.AimAnywhere &&
                  QuestDirector.HelpAt(0f, final, 1) == QuestHelp.AimAnywhere && final.aimAnywhereFromStart && final.nearMissFromStart && final.solveSeconds < 0f,
                  "the final crystal: aim anywhere and near misses from the start (flags), Hint 8 s, the aim-anywhere level at 20 s or after 1 miss, never solves itself");
            // A time below 0 never comes (the code door has its own ladder).
            QuestHelpSet door = table.Stage(QuestStage.CodeDoor).Help(QuestLength.Medium);
            Check(QuestDirector.HelpAt(1000f, door, 0) == QuestHelp.None && QuestDirector.HelpAt(0f, -1f, -1f) == QuestHelp.None &&
                  QuestDirector.HelpByTime(1000f, door, 0.2f) == QuestHelp.None && door.solveSeconds < 0f,
                  "a help time below 0 never comes: the code door gets no help by the time ladder"); 
        }
        finally
        {
            Object.DestroyImmediate(director.gameObject);
            Object.DestroyImmediate(table);
        }
    }

    // ---------------------------------------------------------------- the stage table and the lengths

    private static void StageTable()
    {
        QuestSpellTable table = ScriptableObject.CreateInstance<QuestSpellTable>();
        try
        {
            Check((int)QuestStage.Victory == 15 && (int)QuestStage.DragonRage == 14 && (int)QuestStage.FinalCrystal == 13 && (int)QuestStage.CodeDoor == 4,
                  "QuestStage: the new stages 4-14 (phase 3's DragonRage 14), Victory 15 and last");
            // One gesture, one spell (decision 48, 23 Nov 2026). Restoration (4) is retired; the numbers are stored in the asset.
            Check((int)QuestSpell.None == 0 && (int)QuestSpell.Ignite == 1 && (int)QuestSpell.Levitation == 2 && (int)QuestSpell.Disintegration == 3 &&
                  (int)QuestSpell.Restoration == 4 && (int)QuestSpell.Shield == 5, "QuestSpell keeps its stored numbers (Restoration 4 retired, Shield 5)");
            Check(table.spells.Length == 4 &&
                  table.spells[0].spell == QuestSpell.Ignite && table.spells[0].gesture == "thrust" &&
                  table.spells[1].spell == QuestSpell.Levitation && table.spells[1].gesture == "swipe_up" &&
                  table.spells[2].spell == QuestSpell.Disintegration && table.spells[2].gesture == "zigzag" &&
                  table.spells[3].spell == QuestSpell.Shield && table.spells[3].gesture == QuestStageRows.ShieldGesture,
                  "four spells in order: Ignite thrust, Levitation swipe up, Disintegration zigzag, Shield on QuestStageRows.ShieldGesture");
            Check(table.spells.Length == 4 && table.spells[0].displayName == "Ignira" && table.spells[1].displayName == "Elevoza" &&
                  table.spells[2].displayName == "Dissolvo" && table.spells[3].displayName == "Fendoz",
                  "the names the player sees (29 Nov 2026): Ignira, Elevoza, Dissolvo, Fendoz (the QuestSpell values and the log lines keep the old ones)");
            var gestures = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool oneEach = true;
            foreach (QuestSpellEntry spell in table.spells) oneEach &= spell != null && gestures.Add(spell.gesture ?? "");
            bool allUsed = true;
            foreach (string g in new[] { "thrust", "swipe_up", "zigzag", QuestStageRows.ShieldGesture }) allUsed &= gestures.Contains(g);
            Check(oneEach && allUsed && gestures.Count == 4 && (QuestStageRows.ShieldGesture != "circle" || gestures.SetEquals(new[] { "thrust", "circle", "zigzag", "swipe_up" })),
                  "no two spells share a gesture, and the bridge's four gestures are all used (" + string.Join(", ", gestures) + ")");
            QuestSpellEntry levitationEntry = table.For(QuestSpell.Levitation);
            Check(QuestStageRows.TitleGesture == "circle" && levitationEntry != null && !string.Equals(levitationEntry.gesture, QuestStageRows.TitleGesture, StringComparison.OrdinalIgnoreCase) &&
                  QuestStageRows.TitleShowCommand == "SHOW SHIELD" && QuestStageRows.TitlePulseCommand == "SHIELD",
                  "the title's rune circle is its own constant (circle, the box's SHOW SHIELD / SHIELD), not the Levitation entry's gesture");
            Check(levitationEntry != null && levitationEntry.gestureLabel == "sweep the wand upward" && levitationEntry.arduinoCommand == "SHIELD" &&
                  levitationEntry.showCommand == "SHOW HEAL" && levitationEntry.tint.color.b > 0.9f && levitationEntry.tint.color.r < 0.4f,
                  "Levitation: sweep the wand upward, SHIELD (basic box), SHOW HEAL (the wizard box's rising arrow), its blue");
            QuestSpellEntry shield = table.For(QuestSpell.Shield);
            Check(shield.arduinoCommand == "SHIELD" && shield.showCommand == "SHOW SHIELD" && shield.tint.color.r > 0.9f && shield.tint.color.b > 0.9f,
                  "the Shield: SHIELD, SHOW SHIELD, silver-white");
            foreach (QuestSpellEntry spell in table.spells)
                Check(!string.IsNullOrEmpty(spell.showCommand) && spell.showCommand.StartsWith("SHOW ") && !string.IsNullOrEmpty(spell.arduinoCommand) &&
                      QuestHudAtlas.GestureCell(spell.gesture) >= 0, spell.displayName + ": its commands, and the HUD has an icon and the autopilot a movement for " + spell.gesture);

            Check(Same(table.shortStages, new[] { QuestStage.Lantern, QuestStage.Chasm, QuestStage.Barrier, QuestStage.Crystal }), "short is today's Act I: Lantern, Chasm, Barrier, Crystal");
            // The fight's phases in the lists are the default plan's (QuestFightPlan; FightRules checks that it plays all five).
            QuestFightPlan plan = QuestFightPlan.Default;
            QuestStage[] fightPlayed = plan.Played(QuestFightPlan.Stages);
            QuestStage lastYard = fightPlayed.Length >= 2 ? fightPlayed[fightPlayed.Length - 2] : QuestStage.DragonFire;
            int fightOff = QuestFightPlan.Stages.Length - fightPlayed.Length;
            int portAt = Array.IndexOf(table.mediumStages, QuestStage.DragonPortcullis);
            Check(table.mediumStages.Length == 13 - fightOff && table.fullStages.Length == 15 - fightOff && table.mediumStages[1] == QuestStage.CodeDoor &&
                  table.mediumStages[table.mediumStages.Length - 1] == QuestStage.FinalCrystal && table.fullStages[6] == QuestStage.GateShades &&
                  table.fullStages[table.fullStages.Length - 2] == QuestStage.CaveShades && portAt > 0 && table.mediumStages[portAt - 1] == lastYard,
                  "medium has " + table.mediumStages.Length + " stages (the code door second, the default plan's " + fightPlayed.Length + " fight phases, " + lastYard +
                  " before the portcullis, the final crystal last), full " + table.fullStages.Length + " (the Shades before the key and the crystal)");
            foreach (QuestLength length in new[] { QuestLength.Short, QuestLength.Medium, QuestLength.Full })
            {
                var casts = new Dictionary<string, int>();
                int steps = 0;
                foreach (QuestStage stage in table.StagesOf(length))
                {
                    QuestStageEntry row = table.Stage(stage);
                    Check(row != null, length + ": a row for " + stage);
                    if (row == null) continue;
                    for (int i = 0; i < row.StepCount; i++)
                    {
                        QuestSpellEntry spell = table.ForStep(stage, i);
                        Check(spell != null, stage + " step " + (i + 1) + ": its spell is in the table");
                        if (spell == null) continue;
                        steps++;
                        casts[spell.gesture] = (casts.TryGetValue(spell.gesture, out int n) ? n : 0) + 1;
                    }
                }
                int C(string g) => casts.TryGetValue(g, out int n) ? n : 0;
                // Outside the fight (one gesture, one spell, decision 48): the crystals are thrusts, the young dragon's two
                // fireballs circles, the barrier a zigzag, the chasm and the key swipes up (full adds the Shades' thrusts).
                // The fight's casts follow the default plan's letters (QuestFightPlan: a breath or a slash Shield, a plate
                // or the chain Disintegration, a dive Ignite): the demo's 7 (29 Nov 2026) make medium 15 (5/5/3/2) and full 19 (9/5/3/2).
                var want = new Dictionary<string, int>();
                void Add(QuestSpell spell, int n)
                {
                    QuestSpellEntry entry = table.For(spell);
                    string g = entry != null ? entry.gesture : "?";
                    want[g] = (want.TryGetValue(g, out int had) ? had : 0) + n;
                }
                if (length == QuestLength.Short) { Add(QuestSpell.Ignite, 2); Add(QuestSpell.Disintegration, 1); Add(QuestSpell.Levitation, 1); }
                else
                {
                    Add(QuestSpell.Ignite, length == QuestLength.Medium ? 3 : 7);
                    Add(QuestSpell.Shield, 2);
                    Add(QuestSpell.Disintegration, 1);
                    Add(QuestSpell.Levitation, 2);
                    foreach (QuestStage fightStage in fightPlayed)
                    {
                        QuestFightPhase phase = plan.Phase(fightStage);
                        for (int i = 0; i < phase.Count; i++) Add(QuestFightPlan.SpellOf(phase.Move(i)), 1);
                    }
                }
                int W(string g) => want.TryGetValue(g, out int n) ? n : 0;
                int wanted = 0;
                foreach (int n in want.Values) wanted += n;
                Check(C("thrust") == W("thrust") && C("circle") == W("circle") && C("zigzag") == W("zigzag") && C("swipe_up") == W("swipe_up") && steps == wanted,
                      length + ": " + steps + " casts (thrust " + C("thrust") + ", circle " + C("circle") + ", zigzag " + C("zigzag") + ", swipe up " + C("swipe_up") +
                      "; the fight plan " + plan.name + " wants " + wanted + ": " + W("thrust") + "/" + W("circle") + "/" + W("zigzag") + "/" + W("swipe_up") + ")");
                QuestStage[] run = QuestDirector.RunOf(table, length);
                QuestStage[] built = length == QuestLength.Short ? table.shortStages : table.mediumStages;
                Check(Same(run, built), length + ": the director plays " + (length == QuestLength.Short ? "today's four stages" : "the whole storyline (full as medium: the Shades are Build 3's)") +
                      " (" + string.Join(", ", run) + ")");
            }
            foreach (QuestStageEntry row in table.stages)
            {
                Check(row.station >= 0 && row.station < QuestNames.StationNames.Length && row.successSeconds > 0f && row.liveSeconds > 0f && row.act >= 1 && row.act <= 3,
                      row.stage + ": a station, an act, success and live time");
                if (row.kind == QuestStageKind.Code) continue;
                int most = row.usesDragon && row.act >= 3 ? QuestFightPlan.MaxSteps : 2;      // a fight phase: up to the plan's MaxSteps hits
                Check(row.steps.Length >= 1 && row.steps.Length <= most && !string.IsNullOrEmpty(row.helpedText), row.stage + ": 1-" + most + " steps and its helped text");
                foreach (QuestStepEntry step in row.steps)
                    Check(!string.IsNullOrEmpty(step.objective) && !string.IsNullOrEmpty(step.targetName), row.stage + ": each step has an objective and a target name");
                if (row.kind == QuestStageKind.Attack)
                    Check(row.windUp > 0f && row.flight > 0f && Near(row.rest, row.stage == QuestStage.CorridorDragon ? 2.5f : row.rest) && Near(row.holdMax, 2.5f) &&
                          Near(row.keepBefore, 1.5f) && Near(row.keptDelay, 0.5f) && row.firstAtHintSpeed && row.usesDragon,
                          row.stage + ": an attack's wind-up, flight, rest, hold 2.5 s, kept 1.5 s before, turned back 0.5 s after launch");
            }
            QuestStageEntry young = table.Stage(QuestStage.CorridorDragon), code = table.Stage(QuestStage.CodeDoor);
            Check(young.steps.Length == 2 && Near(young.nearestMetres, 6f) && Near(young.dragon.scale, 0.35f) && Near(young.dragon.fallbackScale, 0.31f) &&
                  Near(young.dragon.animatorSpeed, 1.15f) && Near(young.flight, 3f) && Near(young.slowFlight, 4.5f), "the young dragon: 2 fireballs, 6 m, 0.35 (0.31), speed 1.15, 3.0 s (4.5 s) flight");
            Check(code.awayOk && code.codeDigits == 4 && Near(code.codeHelpSeconds, 40f) && code.codeHelpWrong == 2 && code.StepCount == 0,
                  "the code door: away is ok, 4 digits, the box shows the code after 2 wrong or 40 s (it never opens by itself: QuestKeypad reads no self-open time)");
            Check(table.Stage(QuestStage.Chasm).waitForPlayer && table.Stage(QuestStage.Crystal).victoryStation == 4 && table.Stage(QuestStage.FinalCrystal).victoryStation == 11,
                  "the chasm waits for the player; the push-ins go to stations 4 (short) and 11 (the dawn)");
            // waitForPlayer only after a stage the player may leave (the code door): short's chasm is today's.
            QuestStage[] shortList = table.StagesOf(QuestLength.Short), mediumList = table.StagesOf(QuestLength.Medium);
            bool shortWaits = false;
            for (int i = 0; i < shortList.Length; i++) shortWaits |= QuestDirector.WaitsForPlayer(table, shortList, i);
            int chasmAt = Array.IndexOf(mediumList, QuestStage.Chasm);
            Check(!shortWaits && chasmAt > 0 && QuestDirector.WaitsForPlayer(table, mediumList, chasmAt) && !QuestDirector.WaitsForPlayer(table, mediumList, 0),
                  "no stage of short waits for the player; in medium the chasm does (after the code door)");
            // Both crystals with -quest-box basic: Ignite's FIRE six times (3.5, 5.5, 8.6).
            Check(table.Stage(QuestStage.Crystal).arduinoPulses == 6 && table.Stage(QuestStage.FinalCrystal).arduinoPulses == 6,
                  "both crystals send their command six times (" + table.Stage(QuestStage.Crystal).arduinoPulses + ", " + table.Stage(QuestStage.FinalCrystal).arduinoPulses + ")");
            // The numbers of the new stages' timing (sections 0, 2-5): all in the rows.
            QuestStageEntry crystalRow = table.Stage(QuestStage.Crystal), finalRow = table.Stage(QuestStage.FinalCrystal), dive = table.Stage(QuestStage.DragonDive);
            Check(Near(crystalRow.endingVisionAt, 4f) && Near(crystalRow.successSeconds, 7f) && Near(crystalRow.endingWalkAt, 9f) && Near(finalRow.outroSeconds, 6f),
                  "the endings: the vision at 4 s, ActEnded(1) at 7 s, the walk at 9 s; Victory 6 s after ActEnded(3)");
            var settle = new GameObject("SelfTestSettle").AddComponent<QuestDirector>();
            Check(Near(table.Stage(QuestStage.Chasm).placedSeconds, 1.2f) && Near(table.Stage(QuestStage.GateKey).placedSeconds, 3.1f) &&
                  Near(settle.plankSettleSeconds, table.Stage(QuestStage.Chasm).placedSeconds),
                  "after the placing: the plank 1.2 s (today's), the key's turn and the gate 3.1 s");
            Object.DestroyImmediate(settle.gameObject);
            Check(Near(young.reboundSeconds, 0.6f) && Near(table.Stage(QuestStage.DragonFire).landsBeforeFireEnds, 0.6f),
                  "the fireball's rebound 0.6 s; the breath lands 0.6 s before its fire stops");
            QuestStageEntry lastYardRow = table.Stage(lastYard), firstYardRow = table.Stage(QuestStage.DragonFire);
            Check(lastYardRow != null && lastYardRow.successSeconds <= 0.1f && Near(lastYardRow.reactSeconds, 0f) && code.successSeconds <= 0.1f &&
                  (lastYard == QuestStage.DragonFire || firstYardRow.reactSeconds > 0f),
                  "the last yard phase (" + lastYard + ") and the code door: the walk starts with the success (the crash, the door's grind play during it); " +
                  "an earlier yard phase reacts (the next follows at its station)");
            Check(Near(table.keypadDoubleSeconds, 2f) && Near(table.lowerWandRestSeconds, 4f), "## within 2 s; \"lower your wand\" only in rests of 4 s or more");
            foreach (QuestStageEntry row in table.stages)
                if (row.kind == QuestStageKind.Attack || row.kind == QuestStageKind.Steps)
                    Check(Near(row.wardMetres, table.enemies[0].wardMetres), row.stage + ": the ward stands " + row.wardMetres + " m before the camera, as the Shade's row says");
            Check(Near(table.Stage(QuestStage.DragonPortcullis).portcullisRestHeight, 2.2f) && table.wardHitsShownPerStage == 2 && Near(table.budgetBehindSeconds, 60f) &&
                  table.budgetMisses == 8 && table.codeShowCommand == "SHOW CODE {0}" && table.Stage(QuestStage.Victory) == null,
                  "the portcullis rests at 2.2 m; 2 ward hits shown per stage; the budget 60 s or 8 misses; SHOW CODE; no row for Victory");
            Check(table.enemies.Length == 1 && table.enemies[0].kind == QuestEnemyKind.Shade && Near(table.enemies[0].haltMetres, 4f) && table.enemies[0].maxStrikes == 2,
                  "the Shade's row: halt line 4 m, at most 2 strikes");
            var result = new QuestRunResult { length = QuestLength.Medium, time = 294f, steps = 12, asked = 12, firstTry = 10, code = "right", keypad = "sim", shield = "circle", budget = "ok", arduino = "none" };
            Check(result.LogLine().StartsWith("[Quest] result length=medium time=294.0 steps=12 asked=12 firstTry=10 ") && result.LogLine().EndsWith("arduino=none"), "the result line");
            result.code = "keyboard";
            result.budget = "behind from GateKey";
            string line = result.LogLine();
            bool pairs = true;
            foreach (string word in line.Substring("[Quest] result ".Length).Split(' ')) pairs &= word.Split('=').Length == 2;
            Check(pairs && line.Contains(" code=keyboard ") && line.Contains(" budget=behind-from-GateKey "), "the result line stays key=value with spaces in a value (" + line + ")");

            // The asset equals the code defaults (8.1): the scene build writes them, and nobody edits them by hand.
            QuestSpellTable asset = AssetDatabase.LoadAssetAtPath<QuestSpellTable>(QuestPaths.SpellTable);
            Check(asset != null, QuestPaths.SpellTable + " exists (QuestBuild.SceneOnly creates it)");
            if (asset != null)
            {
                // The fight plan (25 Nov 2026): the scene build writes the default plan's spec and dive order; an asset built
                // before it (or from another plan) fails here, since the player would then rebuild the fight on its copy.
                Check(asset.fightPlan == plan.ToSpec() && asset.diveOrder == plan.DiveOrder,
                      "the asset holds the default fight plan (fightPlan '" + asset.fightPlan + "', diveOrder '" + asset.diveOrder + "'; want '" + plan.ToSpec() + "', '" +
                      plan.DiveOrder + "': rebuild the scene, QuestBuild.SceneOnly)");
                Check(QuestStageRows.HoldsFight(asset, plan),
                      "the asset holds the default plan's fight field by field (QuestStageRows.HoldsFight), so a player copies no rows at boot");
                QuestSpellTable codeTable = ScriptableObject.CreateInstance<QuestSpellTable>();
                QuestStageRows.ApplyTo(codeTable);
                Check(Rows(asset) == Rows(codeTable), "the asset's stage rows, enemy rows, lengths, fight plan and table-level values equal the code defaults (QuestStageRows.cs, QuestFightPlan.cs)");
                Object.DestroyImmediate(codeTable);
                foreach (QuestSpellEntry spell in asset.spells)
                    Check(!string.IsNullOrEmpty(spell.showCommand), "the asset's " + spell.displayName + " has a showCommand");
                QuestSpellEntry assetShield = asset.For(QuestSpell.Shield);
                Check(assetShield != null && assetShield.gesture == QuestStageRows.ShieldGesture, "the asset's Shield is on QuestStageRows.ShieldGesture");
                // The spells are code-owned since 23 Nov (decision 48): the scene build writes them, so a stale asset fails here.
                QuestSpellEntry[] codeSpells = QuestStageRows.Spells();
                bool same = asset.spells != null && asset.spells.Length == codeSpells.Length;
                for (int i = 0; same && i < codeSpells.Length; i++) same &= JsonUtility.ToJson(asset.spells[i]) == JsonUtility.ToJson(codeSpells[i]);
                Check(asset.spells != null && asset.spells.Length == 4 && same,
                      "the asset has the four spells, each equal to QuestStageRows.Spells() (" + (asset.spells != null ? asset.spells.Length : 0) + " in the asset)");
            }
        }
        finally
        {
            Object.DestroyImmediate(table);
        }
    }

    [Serializable]
    private class RowsView
    {
        public QuestStageEntry[] stages;
        public QuestEnemyEntry[] enemies;
        public QuestStage[] shortStages, mediumStages, fullStages;
        public float budgetBehindSeconds, budgetHelpFactor, keypadDoubleSeconds, lowerWandRestSeconds;
        public int budgetMisses, wardHitsShownPerStage;
        public string healCommand, winCommand, hitCommand, showNoneCommand, codeShowCommand, codeWrongCommand, codeRightCommand;
        public string fightPlan, diveOrder;
    }

    /// <summary>Everything of a table but its spells, as JSON (to compare an asset with the code defaults).</summary>
    private static string Rows(QuestSpellTable t)
    {
        return JsonUtility.ToJson(new RowsView
        {
            stages = t.stages, enemies = t.enemies, shortStages = t.shortStages, mediumStages = t.mediumStages, fullStages = t.fullStages,
            budgetBehindSeconds = t.budgetBehindSeconds, budgetHelpFactor = t.budgetHelpFactor, budgetMisses = t.budgetMisses,
            wardHitsShownPerStage = t.wardHitsShownPerStage, healCommand = t.healCommand, winCommand = t.winCommand, hitCommand = t.hitCommand,
            showNoneCommand = t.showNoneCommand, codeShowCommand = t.codeShowCommand, codeWrongCommand = t.codeWrongCommand, codeRightCommand = t.codeRightCommand,
            keypadDoubleSeconds = t.keypadDoubleSeconds, lowerWandRestSeconds = t.lowerWandRestSeconds, fightPlan = t.fightPlan, diveOrder = t.diveOrder,
        });
    }

    private static bool Same(QuestStage[] a, QuestStage[] b)
    {
        if (a == null || b == null || a.Length != b.Length) return false;
        for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
        return true;
    }

    // ---------------------------------------------------------------- the carries, rendering, the dragon

    private static void Carries()
    {
        var plank = new GameObject("SelfTestCarry").AddComponent<PlankController>();
        try
        {
            Check(Near(QuestStageRows.PlankSnapHeight, plank.snapHeight) && Near(QuestStageRows.PlankWidenFrom, plank.widenFrom) && Near(QuestStageRows.PlankWidenTo, plank.widenTo),
                  "the plank's carry values are today's PlankController values (0.5 m, the zone grows 4-16 s)");
        }
        finally
        {
            Object.DestroyImmediate(plank.gameObject);
        }
        Check(Near(QuestStageRows.KeyHover, -1.5f) && Near(QuestStageRows.KeySnapHeight, 0f) && Near(QuestStageRows.KeyWidenFrom, 3f) && Near(QuestStageRows.KeyWidenTo, 8f),
              "the key's carry: it floats 1.5 m down, glides straight in, its zone grows 3-8 s (it never places itself: PlankController reads no pull or auto-place time)");
    }

    private static void Rendering()
    {
        // Light layers on in the pipeline asset (8.3: QuestLevelRenderer sets it at build time, after ArenaProjectSetup).
        var pipeline = AssetDatabase.LoadAssetAtPath<UnityEngine.Rendering.Universal.UniversalRenderPipelineAsset>(ArenaProjectSetup.UrpAssetPath);
        SerializedProperty layers = pipeline != null ? new SerializedObject(pipeline).FindProperty("m_SupportsLightLayers") : null;
        Check(layers != null && layers.boolValue, "light layers are on in " + ArenaProjectSetup.UrpAssetPath + " (m_SupportsLightLayers)");
        // The lit quest shaders (in a builder's own check the other builders' folders are left out: skipped then).
        foreach (string path in new[] { "Assets/Quest/Shaders/Level/QuestSurface.shader", "Assets/Quest/Shaders/Fx/QuestCrystal.shader" })
            if (System.IO.File.Exists(path)) Check(System.IO.File.ReadAllText(path).Contains("_LIGHT_LAYERS"), path + " compiles the _LIGHT_LAYERS variant");
    }

    private static void Dragon()
    {
        // QuestDragonModel.Pick: the real model, or the grey box when it is asked for or there is no real one.
        var wrapper = new GameObject("SelfTestDragonWrapper");
        try
        {
            QuestDragonModel stand = new GameObject("Stand").AddComponent<QuestDragonModel>();
            stand.placeholder = true;
            stand.transform.SetParent(wrapper.transform, false);
            Check(QuestDragonModel.Pick(wrapper.transform, false) == stand && QuestDragonModel.Pick(wrapper.transform, true) == stand,
                  "with only the grey box, both picks give the grey box");
            QuestDragonModel real = new GameObject("Real").AddComponent<QuestDragonModel>();
            real.transform.SetParent(wrapper.transform, false);
            Check(QuestDragonModel.Pick(wrapper.transform, false) == real && QuestDragonModel.Pick(wrapper.transform, true) == stand,
                  "with the real model beside it: the real one, and the grey box with -quest-dragon placeholder");
            QuestDragonModel.Use(wrapper.transform, true);
            Check(stand.gameObject.activeSelf && !real.gameObject.activeSelf, "QuestDragonModel.Use switches on the picked model only");
        }
        finally
        {
            Object.DestroyImmediate(wrapper);
        }
        // The ward (one rule for every stage): wardMetres before the station, level with the camera.
        var levelObject = new GameObject("SelfTestWard");
        try
        {
            var level = levelObject.AddComponent<QuestLevel>();
            var station = new GameObject("Station").transform;
            station.SetParent(levelObject.transform, false);
            station.SetPositionAndRotation(new Vector3(0f, 1.62f, 27f), Quaternion.Euler(-3f, 0f, 0f));
            level.stations = new[] { station };
            Check(Near(level.WardPoint(0, 1.5f), new Vector3(0f, 1.62f, 28.5f)), "the ward stands 1.5 m before the station, level with the camera (pitch ignored)");
        }
        finally
        {
            Object.DestroyImmediate(levelObject);
        }

        var notes = new List<string>();
        List<string> problems = QuestSceneBuilder.DragonProblems(notes);
        foreach (string note in notes) Debug.Log("[QuestSelfTest] dragon: " + note);
        foreach (string problem in problems) Check(false, "dragon: " + problem);
        Check(problems.Count == 0, "the grey-box dragon meets the dragon contract (QuestDragonCheck" + (notes.Count == 0 ? ": no FX part in this check" : "") + ")");
    }

    // ---------------------------------------------------------------- aiming

    private static void Aim()
    {
        // A 1 m sphere 10 m away with a 60 degree field of view: the screen is 11.55 m high there.
        Check(Near(QuestAim.ApparentRadius(1f, 10f, 60f), 1f / (20f * Mathf.Tan(30f * Mathf.Deg2Rad))), "apparent radius");
        Check(Near(QuestAim.ApparentRadius(1f, 5f, 60f), 2f * QuestAim.ApparentRadius(1f, 10f, 60f)), "twice as close looks twice as big");
        Check(Near(QuestAim.ScreenDistance(new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.8f), 16f / 9f), 0.3f), "vertical distance in screen heights");
        Check(Near(QuestAim.ScreenDistance(new Vector2(0.4f, 0.5f), new Vector2(0.5f, 0.5f), 16f / 9f), 0.1f * 16f / 9f), "horizontal distance counts by the aspect ratio");

        // The lantern from the entrance (QUEST-SPEC.md 2.3): its aim circle with the starting assist.
        float lantern = QuestAim.ApparentRadius(0.75f, 4.5f, 58f) + 0.12f;
        Check(lantern > 0.2f && lantern < 0.4f, "the lantern's aim circle is generous but not the whole screen (" + lantern.ToString("0.00", CultureInfo.InvariantCulture) + ")");
    }

    // ---------------------------------------------------------------- the camera's curve

    private static void CameraCurve()
    {
        // paths[1] of the spec: the chasm station, onto and off the bridge, the barrier station.
        var points = new List<Vector3> { new Vector3(0f, 1.62f, 12.8f), new Vector3(0f, 1.76f, 17.5f), new Vector3(0f, 1.76f, 21.5f), new Vector3(0f, 1.62f, 26.5f) };
        var turns = new List<Quaternion> { Quaternion.Euler(8f, 0f, 0f), Quaternion.Euler(6f, 0f, 0f), Quaternion.Euler(3f, 0f, 0f), Quaternion.Euler(1f, 0f, 0f) };

        QuestCameraMover.Evaluate(points, turns, 0f, out Vector3 p, out Quaternion r);
        Check(Near(p, points[0]) && Quaternion.Angle(r, turns[0]) < 0.1f, "the curve starts at the first station");
        QuestCameraMover.Evaluate(points, turns, 1f, out p, out r);
        Check(Near(p, points[3]) && Quaternion.Angle(r, turns[3]) < 0.1f, "the curve ends at the next station");

        float lastZ = float.NegativeInfinity, maxStep = 0f, maxTurn = 0f, minY = float.PositiveInfinity, maxY = float.NegativeInfinity;
        Quaternion lastR = turns[0];
        Vector3 lastP = points[0];
        bool forward = true, level = true;
        for (int i = 1; i <= 200; i++)
        {
            QuestCameraMover.Evaluate(points, turns, i / 200f, out p, out r);
            forward &= p.z > lastZ - 1e-4f;
            level &= Mathf.Abs(p.x) < 1e-4f;
            maxStep = Mathf.Max(maxStep, Vector3.Distance(p, lastP));
            maxTurn = Mathf.Max(maxTurn, Quaternion.Angle(r, lastR));
            minY = Mathf.Min(minY, p.y);
            maxY = Mathf.Max(maxY, p.y);
            lastZ = p.z;
            lastP = p;
            lastR = r;
        }
        Check(forward, "the camera never moves backward");
        Check(level, "the camera stays in the middle of the way (no sideways drift)");
        Check(maxStep < 0.15f, "no jump along the curve (largest step " + maxStep.ToString("0.000", CultureInfo.InvariantCulture) + " m of 13.7 m in 200 steps)");
        Check(maxTurn < 0.5f, "the rotation turns smoothly");
        Check(minY > 1.55f && maxY < 1.85f, "the eye height stays near the waypoints (no big overshoot)");

        // A single segment (no waypoints) is a straight line.
        var two = new List<Vector3> { Vector3.zero, new Vector3(0f, 0f, 10f) };
        var twoTurns = new List<Quaternion> { Quaternion.identity, Quaternion.identity };
        QuestCameraMover.Evaluate(two, twoTurns, 0.5f, out p, out _);
        Check(Near(p, new Vector3(0f, 0f, 5f)), "without waypoints the path is straight");
    }

    // ---------------------------------------------------------------- the plank

    private static void Plank()
    {
        // The spec's plank plane: through the plank's start (-2, 16.6) and the slot (0, 19.5), +x toward the slot.
        var start = new Vector3(-2f, 0.07f, 16.6f);
        var slot = new Vector3(0f, 0.07f, 19.5f);
        Vector3 along = slot - start;
        along.y = 0f;
        var go = new GameObject("SelfTestPlane");
        try
        {
            Transform plane = go.transform;
            plane.SetPositionAndRotation(new Vector3(slot.x, 0f, slot.z), Quaternion.LookRotation(Vector3.Cross(along.normalized, Vector3.up), Vector3.up));
            var min = new Vector2(-along.magnitude - 0.8f, 0.35f);
            var max = new Vector2(1f, 2.4f);
            Check(Near(plane.right, along.normalized), "the plane's +x runs from the plank's start toward the slot");

            // From the chasm station, a ray at the snap point (0.5 m above the slot) hits it exactly.
            var eye = new Vector3(0f, 1.62f, 12.8f);
            Vector3 snap = slot + Vector3.up * 0.5f;
            Check(PlankController.PlaneGoal(new Ray(eye, (snap - eye).normalized), plane, min, max, out Vector3 goal) && Near(goal, snap, 0.01f),
                  "the plank goes where the pointer's ray meets its plane");
            // A ray far down is limited to the lowest height.
            Check(PlankController.PlaneGoal(new Ray(eye, (new Vector3(0f, -3f, 19.5f) - eye).normalized), plane, min, max, out goal) && Near(goal.y, 0.35f, 0.01f),
                  "the plank never goes below plankPlaneMin.y");
            // A ray along the plane or away from it gives no goal (the plank then stays where it is).
            Check(!PlankController.PlaneGoal(new Ray(eye, -plane.forward), plane, min, max, out _) ||
                  !PlankController.PlaneGoal(new Ray(eye, plane.forward), plane, min, max, out _), "a ray away from the plane gives no goal");

            // On screen, from the chasm station: the critic's player held the pointer on the left part of the
            // outline at viewport (0.45, 0.42) and the plank did not snap. Now that is inside the snap zone.
            var camera = new GameObject("SelfTestCamera").AddComponent<Camera>();
            try
            {
                camera.transform.SetPositionAndRotation(eye, Quaternion.Euler(8f, 0f, 0f));
                camera.fieldOfView = 58f;
                camera.aspect = 16f / 9f;
                Check(PlankController.PlaneGoal(camera.ViewportPointToRay(new Vector3(0.45f, 0.42f, 0f)), plane, min, max, out goal), "a goal for the critic's pointer");
                Vector3 a = camera.WorldToViewportPoint(goal), b = camera.WorldToViewportPoint(snap);
                float onScreen = QuestAim.ScreenDistance(a, b, camera.aspect);
                var defaults = new GameObject("SelfTestDefaults").AddComponent<PlankController>();
                Check(onScreen <= defaults.SnapScreenRadiusAt(0f),
                      "a plank that looks on the outline is in the snap zone, though it is far away in depth (" +
                      onScreen.ToString("0.000", CultureInfo.InvariantCulture) + " screen heights, " + Vector3.Distance(goal, snap).ToString("0.00", CultureInfo.InvariantCulture) + " m)");
                Object.DestroyImmediate(defaults.gameObject);
            }
            finally
            {
                Object.DestroyImmediate(camera.gameObject);
            }
        }
        finally
        {
            Object.DestroyImmediate(go);
        }

        var controller = new GameObject("SelfTestPlank").AddComponent<PlankController>();
        try
        {
            Check(Near(controller.SnapDistanceAt(0f), 1.5f) && Near(controller.SnapScreenRadiusAt(controller.widenFrom), 0.12f), "the snap zone starts at 0.12 screen heights or 1.5 m");
            Check(controller.widenFrom <= 5f && Near(controller.SnapScreenRadiusAt(60f), controller.widenedScreenRadius) &&
                  controller.widenedScreenRadius > controller.snapScreenRadius * 2f, "the snap zone soon grows to more than twice its size (the carry's only help)");
        }
        finally
        {
            Object.DestroyImmediate(controller.gameObject);
        }
    }

    // ---------------------------------------------------------------- command line

    private static void CommandLine()
    {
        QuestCommandLine.Settings s = QuestCommandLine.Parse(new[] { "WandArena.exe", "-arena-mute" });
        Check(!s.autopilot && !s.autopilotTrouble && Near(s.autopilotDelay, 3f) && Near(s.victorySeconds, 14f) && s.autopilotShots == "", "the defaults");

        s = QuestCommandLine.Parse(new[] { "x", "-quest-autopilot", "-quest-autopilot-delay", "1.5", "-quest-autopilot-loop", "-QUEST-AUTOPILOT-MISTAKES",
                                           "-quest-autopilot-trouble", "-quest-victory-seconds", "6", "-quest-autopilot-shots", "C:\\shots" });
        Check(s.autopilot && s.autopilotLoop && s.autopilotMistakes && s.autopilotTrouble, "the flags");
        Check(Near(s.autopilotDelay, 1.5f) && Near(s.victorySeconds, 6f), "numbers with a decimal point");
        Check(s.autopilotShots == "C:\\shots", "the screenshot folder");

        s = QuestCommandLine.Parse(new[] { "x", "-quest-autopilot-stuck" });
        Check(s.autopilotStuck && !s.autopilot, "the stuck player switch");

        s = QuestCommandLine.Parse(new[] { "x", "-quest-victory-seconds", "2,5", "-quest-autopilot-delay" });
        Check(Near(s.victorySeconds, 14f) && Near(s.autopilotDelay, 3f), "a decimal comma or a missing number keeps the default");

        // The class demo plays only the complete story (22 Nov 2026): full by default, which plays as medium while the
        // Shades are not built (the director logs it); short and medium stay as test modes.
        Check(QuestCommandLine.Parse(new[] { "x" }).length == QuestCommandLine.DefaultLength && QuestCommandLine.DefaultLength == QuestLength.Full,
              "the length is full unless -quest-length says otherwise (the class demo: the complete story)");
        s = QuestCommandLine.Parse(new[] { "x", "-quest-length", "MEDIUM", "-quest-dragon", "placeholder" });
        Check(s.length == QuestLength.Medium && s.dragonPlaceholder, "-quest-length medium, -quest-dragon placeholder");
        Check(QuestCommandLine.Parse(new[] { "x", "-quest-length", "full" }).length == QuestLength.Full &&
              QuestCommandLine.Parse(new[] { "x", "-quest-length", "long" }).length == QuestCommandLine.DefaultLength &&
              QuestCommandLine.Parse(new[] { "x", "-quest-length", "short" }).length == QuestLength.Short, "full, short; an unknown length keeps the default");
        // The switches of 7.3 (Build 1).
        s = QuestCommandLine.Parse(new[] { "x" });
        Check(s.box == QuestBox.Basic && s.keypad == QuestKeypadMode.Off && s.code == "" && s.shield == "" && s.budget == QuestBudgetMode.On && s.startAct == 0 &&
              QuestCommandLine.KeypadOf(s) == QuestKeypadMode.Off, "the defaults: box basic, keypad off, a random code, the table's Shield, the budget on");
        s = QuestCommandLine.Parse(new[] { "x", "-quest-box", "WIZARD", "-quest-keypad", "on", "-quest-code", "4721", "-quest-shield", "swipe_side",
                                           "-quest-budget", "over", "-quest-start-act", "2" });
        Check(s.box == QuestBox.Wizard && s.keypad == QuestKeypadMode.On && s.code == "4721" && s.shield == "swipe_side" && s.budget == QuestBudgetMode.Over && s.startAct == 2,
              "-quest-box wizard -quest-keypad on -quest-code 4721 -quest-shield swipe_side -quest-budget over -quest-start-act 2");
        Check(QuestCommandLine.Parse(new[] { "x", "-quest-code", "1234" }).code == "" && QuestCommandLine.Parse(new[] { "x", "-quest-code", "4471" }).code == "" &&
              QuestCommandLine.Parse(new[] { "x", "-quest-shield", "zigzag" }).shield == "" && QuestCommandLine.Parse(new[] { "x", "-quest-budget", "off" }).budget == QuestBudgetMode.Off,
              "a code the door could not show, an unknown Shield gesture are ignored; -quest-budget off");
        Check(QuestCommandLine.KeypadOf(QuestCommandLine.Parse(new[] { "x", "-quest-autopilot" })) == QuestKeypadMode.Sim &&
              QuestCommandLine.KeypadOf(QuestCommandLine.Parse(new[] { "x", "-quest-autopilot", "-quest-keypad", "off" })) == QuestKeypadMode.Off &&
              QuestCommandLine.KeypadOf(QuestCommandLine.Parse(new[] { "x", "-quest-autopilot", "-quest-keypad", "on" })) == QuestKeypadMode.On,
              "the autopilot types with injected keys (sim) unless -quest-keypad says off or on (12.2)");
        Check(QuestRun.Cycle(QuestLength.Short) == QuestLength.Medium && QuestRun.Cycle(QuestLength.Medium) == QuestLength.Full && QuestRun.Cycle(QuestLength.Full) == QuestLength.Short,
              "F3 cycles short, medium, full");
        // -quest-fight (25 Nov 2026): the fight plan's spec as given, read by QuestFightPlan.Parse in QuestDirector.Awake.
        Check(QuestCommandLine.Parse(new[] { "x", "-quest-fight", "classic" }).fight == "classic" &&
              QuestCommandLine.Parse(new[] { "x", "-quest-fight", "demo,rage=off,variants=ab/cda", "-quest-autopilot" }).fight == "demo,rage=off,variants=ab/cda" &&
              QuestCommandLine.Parse(new[] { "x" }).fight == "" && QuestCommandLine.Parse(new[] { "x", "-quest-fight" }).fight == "" &&
              QuestCommandLine.Parse(new[] { "x", "-quest-fight", "-quest-autopilot" }).fight == "" &&
              QuestCommandLine.Parse(new[] { "x", "-quest-fight", "-quest-autopilot" }).autopilot,
              "-quest-fight <spec> as given; none, or the next switch in its place, is the default plan (\"\")");
    }

    // ---------------------------------------------------------------- the autopilot's datagrams

    private static void Datagrams()
    {
        CultureInfo before = Thread.CurrentThread.CurrentCulture;
        try
        {
            // Like the laptop's Finnish locale: a decimal comma. (Built by hand, so the test needs no culture data.)
            var comma = (CultureInfo)CultureInfo.InvariantCulture.Clone();
            comma.NumberFormat.NumberDecimalSeparator = ",";
            Thread.CurrentThread.CurrentCulture = comma;

            string json = QuestDatagrams.Wand(12, 3.25, true, new Vector3(0.312f, -0.104f, 0.455f), new Vector3(0f, 0.6f, 0.8f), new Vector2(0.76f, 0.56f), 1.234f);
            Check(1.5f.ToString() == "1,5", "the test culture writes a decimal comma");
            Check(!json.Contains("0,312") && json.Contains("0.312"), "numbers are written with a decimal point under a decimal-comma culture");
            var wand = JsonUtility.FromJson<WandMessage>(json);
            Check(wand.type == WandMessage.TypeWand && wand.seq == 12 && Math.Abs(wand.t - 3.25) < 1e-6 && wand.tracked, "wand: type, seq, t, tracked");
            Check(wand.pos != null && wand.pos.Length == 3 && Near(wand.pos[1], -0.104f) && wand.screen != null && Near(wand.screen[0], 0.76f), "wand: pos and screen");

            var spell = JsonUtility.FromJson<WandMessage>(QuestDatagrams.Spell(13, 4.0, "circle", 0.92f, 0.8f));
            Check(spell.type == WandMessage.TypeSpell && spell.gesture == "circle" && Near(spell.confidence, 0.92f) && string.IsNullOrEmpty(spell.spell),
                  "spell: the gesture, the confidence, no arena spell name");

            var fail = JsonUtility.FromJson<WandMessage>(QuestDatagrams.CastFail(14, 4.5, "unrecognized", "", 0.35f, 0.8f));
            Check(fail.type == WandMessage.TypeCastFail && fail.reason == "unrecognized" && fail.best == "", "cast_fail");

            var status = JsonUtility.FromJson<WandMessage>(QuestDatagrams.Status(15, 5.0, "replay", 30f, true, WandInput.ProtocolVersion));
            Check(status.type == WandMessage.TypeStatus && status.sensor == "replay" && Near(status.fps, 30f) && status.player && status.version == "1", "status");

            var player = JsonUtility.FromJson<WandMessage>(QuestDatagrams.Player(1, 0.0, true, "autopilot"));
            Check(player.type == WandMessage.TypePlayer && player.present && player.id == "autopilot", "player");

            var start = JsonUtility.FromJson<WandMessage>(QuestDatagrams.CastStart(16, 5.5));
            Check(start.type == WandMessage.TypeCastStart && start.seq == 16, "cast_start");

            Check(QuestDatagrams.Player(1, 0.0, true, "a\"b").Contains("a\\\"b"), "quotes in strings are escaped");
        }
        finally
        {
            Thread.CurrentThread.CurrentCulture = before;
        }

        // The autopilot's pose matches the bridge's screen mapping both ways.
        Vector2 point = new Vector2(0.23f, 0.31f);
        Check(Vector2.Distance(QuestAutopilot.ScreenOf(QuestAutopilot.HandPose(point)), point) < 1e-4f, "hand pose and screen point agree");
        Check(Near(QuestAutopilot.GestureOffset(0, 1f).z, 0.25f) && Near(QuestAutopilot.GestureOffset(3, 1f).y, 0.3f) &&
              Near(QuestAutopilot.GestureOffset(2, 1f).y, -0.3f) && Near(QuestAutopilot.GestureOffset(1, 1f), Vector3.zero, 1e-3f),
              "the gestures' shapes: thrust 25 cm forward, swipe 30 cm up, zigzag 30 cm down, the circle closes");
        Check(Near(QuestAutopilot.GestureOffset(2, 0f), Vector3.zero) && Near(QuestAutopilot.GestureOffset(1, 0f), Vector3.zero), "gestures start at the hand");
    }

    // ---------------------------------------------------------------- the spell table

    private static void SpellTable()
    {
        // The atlas layout: the four icons fill the top row, cells never overlap.
        Rect a = QuestHudAtlas.Uv(0), b = QuestHudAtlas.Uv(3), c = QuestHudAtlas.Uv(QuestHudAtlas.PointerRing), d = QuestHudAtlas.Uv(QuestHudAtlas.SwipeSide);
        Check(Near(a.y, 0.75f) && Near(b.x, 0.75f) && Near(c.y, 0.5f) && Near(c.x, 0f) && Near(a.width, 0.25f) && Near(a.height, 0.25f) && Near(d.y, 0.25f),
              "the atlas cells (4 x 4: the gestures on top, the pointer and pips below, the sideways swipe, keypad and box in row 3)");
        Check(QuestHudAtlas.GestureCell("swipe_side") == QuestHudAtlas.SwipeSide && QuestHudAtlas.GestureCell("circle") == 1 && QuestHudAtlas.GestureCell("") < 0,
              "the sideways swipe has its icon (ready for the Shield's switch)");
    }

    // ---------------------------------------------------------------- the HUD's gesture tracer

    private static void Tracer()
    {
        // It follows the strokes QuestGestureIcons paints (cell pixels from the centre).
        Check(Near(QuestHud.TracePoint(2, 0f), new Vector3(-42f, 40f)) && Near(QuestHud.TracePoint(2, 1f), new Vector3(36f, -34f)), "the zigzag tracer runs along the Z");
        Vector2 end = QuestHud.TracePoint(1, 1f);
        Check(Near(end.magnitude, 40f, 0.01f) && Near(Mathf.Atan2(end.y, end.x) * Mathf.Rad2Deg, 50f, 0.1f), "the circle tracer ends at the arrow head (410 degrees)");
        Check(QuestHud.TracePoint(3, 1f).y > QuestHud.TracePoint(3, 0f).y + 80f, "the swipe tracer goes up");
        Check(QuestHud.TracePoint(0, 0.5f) == Vector2.zero, "the thrust tracer stays in the middle (it grows instead)");
        Check(QuestHud.TracePoint(QuestHudAtlas.SwipeSide, 1f).x > QuestHud.TracePoint(QuestHudAtlas.SwipeSide, 0f).x + 80f, "the sideways swipe's tracer sweeps across");
        Check(Near(QuestAutopilot.GestureOffset(QuestHudAtlas.SwipeSide, 1f).x, 0.32f) && Near(QuestAutopilot.GestureOffset(QuestHudAtlas.SwipeSide, 0f), Vector3.zero),
              "the autopilot's sideways swipe: 32 cm across, from the hand");

        // The marker: above a low target, beside a high one (the lantern from the entrance), never on it.
        Vector2 low = QuestHud.MarkerPlace(new Vector2(0.25f, 0.25f), 0.2f, 16f / 9f, 0.09f, 0.62f);
        Check(Near(low.x, 0.25f) && low.y > 0.25f + 0.2f, "the marker floats above a low target");
        Vector2 lantern = QuestHud.MarkerPlace(new Vector2(0.4f, 0.53f), 0.15f, 16f / 9f, 0.09f, 0.62f);
        Check(lantern.x < 0.4f - 0.15f / (16f / 9f) && lantern.y <= 0.62f, "the marker goes beside a high target, on the far side from the middle");
        Vector2 edge = QuestHud.MarkerPlace(new Vector2(0.1f, 0.6f), 0.15f, 16f / 9f, 0.09f, 0.62f);
        Check(edge.x > 0.1f, "with no room on the far side it goes to the other side");
    }

    // ---------------------------------------------------------------- Build 1: the keypad and the code (3.2, 7.3, 8.2)

    private static void Keypad()
    {
        Check(QuestKeypad.TryParse("KEY 4", out char k) && k == '4' && QuestKeypad.TryParse(" key a ", out k) && k == 'A' && QuestKeypad.TryParse("KEY #", out k) && k == '#' &&
              !QuestKeypad.TryParse("Spell cast: OFF", out _) && !QuestKeypad.TryParse("KEY", out _) && !QuestKeypad.TryParse("KEY E", out _),
              "KEY lines: digits, A-D, * and #; any other line is not a key");
        var entry = new QuestKeypad.Entry("4721", 4);
        Check(entry.Press('4') == QuestKeypad.Entry.Result.Digit && entry.Press('7') == QuestKeypad.Entry.Result.Digit && entry.Shown == "47__", "digits fill the slots (47__)");
        Check(entry.Press('*') == QuestKeypad.Entry.Result.Cleared && entry.Shown == "____", "* clears the slots");
        Check(entry.Press('#') == QuestKeypad.Entry.Result.Hash && entry.Shown == "____", "# only hints");
        foreach (char c in "472") entry.Press(c);
        Check(entry.Press('9') == QuestKeypad.Entry.Result.Wrong && entry.Wrong == 1 && entry.Shown == "____" && entry.Checked == "4729",
              "a wrong code is checked on the 4th digit, counted, and the slots clear");
        foreach (char c in "472") Check(entry.Press(c) == QuestKeypad.Entry.Result.Digit, "a new try after a wrong one");
        Check(entry.Press('1') == QuestKeypad.Entry.Result.Right && entry.Right && entry.Press('5') == QuestKeypad.Entry.Result.Ignored,
              "the right code on the 4th digit; keys after it do nothing");
        var table = ScriptableObject.CreateInstance<QuestSpellTable>();
        QuestStageEntry door = table.Stage(QuestStage.CodeDoor);
        var twice = new QuestKeypad.Entry("4721", door.codeDigits);
        foreach (char c in "11111111") twice.Press(c);
        Check(twice.Wrong == 2 && twice.Wrong >= door.codeHelpWrong && Near(door.codeHelpSeconds, 40f),
              "the help after 2 wrong codes (or 40 s)");
        Object.DestroyImmediate(table);
        // Where a key goes: the code from CodeShown until the door opens, the operator's keys elsewhere, nothing while restarting.
        Check(QuestKeypad.Route(true, false, '4') == QuestKeypad.Routed.Code && QuestKeypad.Route(true, false, '#') == QuestKeypad.Routed.Code &&
              QuestKeypad.Route(true, false, '*') == QuestKeypad.Routed.Code && QuestKeypad.Route(true, false, 'A') == QuestKeypad.Routed.Code,
              "at the code door every key is the code's (* clears, # hints): ## does nothing there");
        Check(QuestKeypad.Route(false, false, '4') == QuestKeypad.Routed.Ignored, "keys before the code shows are ignored (they count from CodeShown)");
        Check(QuestKeypad.Route(false, false, '#') == QuestKeypad.Routed.Operator &&
              QuestKeypad.Route(false, false, 'A') == QuestKeypad.Routed.Ignored && QuestKeypad.Route(false, false, 'B') == QuestKeypad.Routed.Ignored &&
              QuestKeypad.Route(false, false, 'C') == QuestKeypad.Routed.Ignored && QuestKeypad.IsLengthKey('C') && !QuestKeypad.IsLengthKey('#') &&
              QuestKeypad.Route(false, false, 'D') == QuestKeypad.Routed.Ignored && QuestKeypad.Route(false, false, '*') == QuestKeypad.Routed.Ignored,
              "elsewhere # is the operator's (##); A / B / C are ignored (full version only), D and * too (the box no longer skips)");
        Check(QuestKeypad.Route(true, true, '4') == QuestKeypad.Routed.Ignored && QuestKeypad.Route(false, true, '#') == QuestKeypad.Routed.Ignored,
              "nothing while the director restarts");
        var doubles = new QuestKeypad.Doubles();
        Check(doubles.Press('#', 10f, 2f) == QuestKeypad.Doubles.Action.None && doubles.Press('#', 11.5f, 2f) == QuestKeypad.Doubles.Action.Restart, "## within 2 s restarts");
        Check(doubles.Press('*', 20f, 2f) == QuestKeypad.Doubles.Action.None && doubles.Press('*', 20.5f, 2f) == QuestKeypad.Doubles.Action.None &&
              doubles.Press('*', 21f, 2f) == QuestKeypad.Doubles.Action.None, "** does nothing (players touch the box; the operator's skip is the computer's Enter)");
        Check(doubles.Press('#', 30f, 2f) == QuestKeypad.Doubles.Action.None && doubles.Press('*', 30.5f, 2f) == QuestKeypad.Doubles.Action.None, "#* is nothing");
        // The codes the door shows.
        Check(QuestKeypad.IsValidCode("4721") && !QuestKeypad.IsValidCode("1234") && !QuestKeypad.IsValidCode("4321") && !QuestKeypad.IsValidCode("4471") &&
              !QuestKeypad.IsValidCode("4701") && !QuestKeypad.IsValidCode("472"), "codes: 4 digits 1-9, no digit twice in a row, never 1234 or 4321");
        var random = new System.Random(7);
        bool allValid = true;
        var seen = new HashSet<string>();
        for (int i = 0; i < 2000; i++)
        {
            string code = QuestKeypad.NewCode(random);
            allValid &= QuestKeypad.IsValidCode(code);
            seen.Add(code);
        }
        Check(allValid && seen.Count > 1000, "2000 random codes are all valid and varied (" + seen.Count + " different)");
    }

    // ---------------------------------------------------------------- Build 1: the away rule (2.5)

    private static void Away()
    {
        Check(!QuestDirector.NobodyThereRestarts(true, true, 60f, 45f), "with nobody there for 60 s at the code door, no restart");
        Check(QuestDirector.NobodyThereRestarts(true, false, 45.5f, 45f) && !QuestDirector.NobodyThereRestarts(true, false, 44f, 45f) &&
              !QuestDirector.NobodyThereRestarts(false, false, 100f, 45f), "elsewhere 45 s with nobody there restarts, once there was progress");
        Check(!QuestDirector.ReturnResetsHelp(true, 12f, 10f) && QuestDirector.ReturnResetsHelp(false, 12f, 10f) && !QuestDirector.ReturnResetsHelp(false, 8f, 10f),
              "a return after 10 s away resets the help clock, but not at the code door (its own clock is untouched)");
        var table = ScriptableObject.CreateInstance<QuestSpellTable>();
        Check(table.Stage(QuestStage.CodeDoor).awayOk && !table.Stage(QuestStage.Chasm).awayOk && !table.Stage(QuestStage.CorridorDragon).awayOk,
              "only the code door lets the player leave");
        Object.DestroyImmediate(table);
    }

    // ---------------------------------------------------------------- Build 1: attacks and windows (2.4, 3.4)

    private static void Attacks()
    {
        var table = ScriptableObject.CreateInstance<QuestSpellTable>();
        try
        {
            QuestStageEntry young = table.Stage(QuestStage.CorridorDragon);
            float fast = QuestAttackTiming.WindUpSeconds(young, false), slow = QuestAttackTiming.WindUpSeconds(young, true);
            Check(Near(fast, 1.0f) && Near(slow, 1.5f) && Near(QuestAttackTiming.FlightSeconds(young, false), 3f) && Near(QuestAttackTiming.FlightSeconds(young, true), 4.5f),
                  "the fireball: wind-up 1.0 s (1.5 s at the Hint speed), flight 3.0 s (4.5 s)");
            Check(Near(QuestAttackTiming.GlowSeconds(young, false), 1.0f - 0.55f / 1.15f) && Near(QuestAttackTiming.GlowSeconds(young, true), 1.5f - 0.55f / 1.15f),
                  "the glow before FireballShot: the wind-up less launchAt (0.55 s of clip) at the speed 1.15 (0.52 s; 1.02 s)");
            Check(Near(young.dragon.fireballLaunchAt, 0.55f) && Near(young.dragon.landTouchdownAt, 1f) && Near(young.dragon.takeOffAirborneAt, 0.85f) &&
                  Near(QuestDragon.ClipLength("FireballShot"), 1.4f) && Near(QuestDragon.ClipLength("GetHit"), 1f) && Near(QuestDragon.ClipLength("Land"), 2f),
                  "the dragon's key times come from the rows, the clip lengths from the contract");
            // An attack: the wind-up at 10 s, the launch at 11 s, it lands at 14 s.
            const float windUp = 10f, launch = 11f, land = 14f;
            float hold = QuestAttackTiming.HoldUntil(land, young.holdMax, false);
            Check(QuestAttackTiming.Classify(launch + 0.4f, windUp, launch, hold, young.keepBefore) == QuestWindow.Flight &&
                  Near(QuestAttackTiming.TurnBackAt(QuestWindow.Flight, launch + 0.4f, launch, young.keptDelay), launch + 0.4f),
                  "a circle begun at the wind-up's start with its result 0.4 s after the launch answers it, and it is struck back at once");
            Check(QuestAttackTiming.Classify(windUp + 0.3f, windUp, launch, hold, young.keepBefore) == QuestWindow.WindUp &&
                  Near(QuestAttackTiming.TurnBackAt(QuestWindow.WindUp, windUp + 0.3f, launch, young.keptDelay), launch + 0.5f),
                  "a result in the wind-up answers it: turned back 0.5 s after the launch");
            Check(QuestAttackTiming.Classify(windUp - 1.5f, windUp, launch, hold, young.keepBefore) == QuestWindow.Keep &&
                  QuestAttackTiming.Classify(windUp - 1.6f, windUp, launch, hold, young.keepBefore) == QuestWindow.Closed &&
                  Near(QuestAttackTiming.TurnBackAt(QuestWindow.Keep, windUp - 1.5f, launch, young.keptDelay), launch + 0.5f),
                  "a result 1.5 s before the wind-up is kept and turns the attack back at launch + 0.5 s; 1.6 s before is Busy");
            Check(QuestAttackTiming.Classify(land + 0.1f, windUp, launch, hold, young.keepBefore) == QuestWindow.Closed,
                  "a result after the attack landed, with no gesture under way, does not answer it");
            float held = QuestAttackTiming.HoldUntil(land, young.holdMax, true);
            Check(Near(held, land + 2.5f) && QuestAttackTiming.Classify(land + 1.5f, windUp, launch, held, young.keepBefore) == QuestWindow.Flight &&
                  QuestAttackTiming.Classify(land + 2.6f, windUp, launch, held, young.keepBefore) == QuestWindow.Closed,
                  "a gesture under way holds it at most 2.5 s: a result 1.5 s after it would have landed answers it, one after the hold does not");
            Check(!QuestAttackTiming.CanWindUp(false, false, 5f, 20f, 10f) && !QuestAttackTiming.CanWindUp(true, false, 5f, 20f, 10f) &&
                  !QuestAttackTiming.CanWindUp(true, true, 0.5f, 20f, 10f) && QuestAttackTiming.CanWindUp(true, true, 1f, 20f, 10f) &&
                  !QuestAttackTiming.CanWindUp(true, true, 3f, 9f, 10f), "no attack while away or untracked; it begins once tracked for 1 s, after its rest");
            bool counted = false;
            Check(QuestAttackTiming.CountMiss(ref counted) && !QuestAttackTiming.CountMiss(ref counted) && !QuestAttackTiming.CountMiss(ref counted),
                  "an attack is at most one miss, however many casts failed during it");
            Check(QuestAttackTiming.Slow(true, true, false, QuestHelp.None) && !QuestAttackTiming.Slow(false, true, false, QuestHelp.None) &&
                  QuestAttackTiming.Slow(false, true, true, QuestHelp.None) && QuestAttackTiming.Slow(false, true, false, QuestHelp.Hint) &&
                  !QuestAttackTiming.Slow(true, false, false, QuestHelp.None),
                  "the first attack of each kind in a run, every one after a miss and every one from the Hint level on come at the Hint speed");
            // The time ladder of an attack stage (per stage, from the first wind-up) and its misses (per step).
            QuestHelpSet help = young.Help(QuestLength.Medium);
            Check(QuestDirector.HelpAt(10f, help, 0) == QuestHelp.Hint && QuestDirector.HelpAt(22f, help, 0) == QuestHelp.AimAnywhere &&
                  QuestDirector.HelpAt(37f, help, 0) == QuestHelp.AimAnywhere && QuestDirector.HelpAt(520f, help, 9) == QuestHelp.AimAnywhere && help.solveSeconds < 0f &&
                  QuestDirector.HelpAt(0f, help, 2) == QuestHelp.AimAnywhere,
                  "the young dragon: by time Hint 10 s, aim anywhere 22 s and nothing more (never driven off by itself); 2 misses: a near miss counts");
            // The 6 m rule (2.4): on its heap the young dragon's snout (4.5 m ahead of the boss's root, at its scale) stays beyond 6 m.
            Vector3 station = QuestGreybox.StationCorridor, heap = QuestGreybox.SmallDragonLandAt;
            float nearest = QuestAttackTiming.Nearest(station, heap, 4.5f * young.dragon.scale);
            Check(nearest >= young.nearestMetres, "the young dragon on its heap comes no nearer than " + young.nearestMetres + " m (" + nearest.ToString("0.00", CultureInfo.InvariantCulture) + " m)");
            Check(Vector3.Distance(station, QuestLevelWard(station)) > 0f && Vector3.Distance(heap, station) > 8f, "the heap stands 8.5 m ahead of the corridor's station");
            // The drop keeps the root high: below the vault's springing line (2.4 m) only in the last tenth before touchdown.
            float from = heap.y + 8f;
            int below = 0;
            for (int i = 0; i <= 100; i++) if (QuestAttackTiming.Descent(from, heap.y, i / 100f) < 2.4f) below++;
            Check(Near(QuestAttackTiming.Descent(from, heap.y, 0f), from) && Near(QuestAttackTiming.Descent(from, heap.y, 1f), heap.y) && below <= 10,
                  "the young dragon's drop: from the chamber to the heap, below the springing line only in its last tenth (" + below + "%)");
        }
        finally
        {
            Object.DestroyImmediate(table);
        }
    }

    private static Vector3 QuestLevelWard(Vector3 station) => station + Vector3.forward * 1.5f;

    // ---------------------------------------------------------------- Build 1: help carried forward and the budget (2.2, 2.9)

    private static void CarriedHelp()
    {
        Check(QuestDirector.CarriedHelp(true, QuestHelp.AimAnywhere, false) == QuestHelp.Hint && QuestDirector.CarriedHelp(true, QuestHelp.None, false) == QuestHelp.None &&
              QuestDirector.CarriedHelp(true, QuestHelp.Hint, false) == QuestHelp.None, "a further step starts one level below where the last step ended");
        Check(QuestDirector.CarriedHelp(false, QuestHelp.AimAnywhere, false) == QuestHelp.None && QuestDirector.CarriedHelp(false, QuestHelp.None, true) == QuestHelp.Hint,
              "a new stage starts from nothing, unless its gesture needed aim anywhere earlier in the run: then at Hint");
        var table = ScriptableObject.CreateInstance<QuestSpellTable>();
        QuestHelpSet young = table.Stage(QuestStage.CorridorDragon).Help(QuestLength.Medium);
        Check(QuestDirector.HelpAt(0f, young, 0, 0, QuestHelp.Hint) == QuestHelp.Hint && QuestDirector.HelpAt(0f, young, 1, 1, QuestHelp.None) == QuestHelp.AimAnywhere &&
              QuestDirector.HelpAt(0f, table.Stage(QuestStage.Crystal), QuestLength.Short, 5, 0, QuestHelp.None) == QuestHelp.None &&
              QuestDirector.HelpAt(0f, table.Stage(QuestStage.Crystal), QuestLength.Medium, 2, 0, QuestHelp.None) == QuestHelp.AimAnywhere,
              "HelpAt with the start level, the strikes and the length (the sanctum crystal's short help in short)");
        Object.DestroyImmediate(table);
        Check(QuestDirector.BudgetOver(200f, 130f, 2, 60f, 8) && !QuestDirector.BudgetOver(180f, 130f, 7, 60f, 8) && QuestDirector.BudgetOver(100f, 130f, 8, 60f, 8),
              "the budget (the operator's log line only): more than 60 s behind the plan, or 8 misses");
    }

    // ---------------------------------------------------------------- Build 1: the end screen's numbers (7.1)

    private static void RunStats()
    {
        var stats = new QuestRunStats { length = QuestLength.Medium, steps = 6, code = "right", keypad = "sim", shield = "circle" };
        stats.Cast(5f);
        stats.StepSolved(10f, true, false);                        // a clean first try
        stats.Miss(QuestFizzle.WrongSpell);
        stats.StepSolved(20f, false, false);                       // after a miss
        stats.StepSolved(30f, true, true);                         // a near miss that counted: a first try, helped
        stats.StepSkipped(40f);                                    // the operator's Enter
        stats.StepSolved(45f, false, true);                        // a near miss after misses: helped
        for (int i = 0; i < 3; i++) stats.WardHit(QuestStage.CorridorDragon);
        stats.WardHit(QuestStage.DragonFire);
        stats.Unanswered();
        stats.StepSolved(54.5f, true, false);
        QuestRunResult r = stats.Result(2, false);
        Check(r.steps == 6 && r.asked == 6 && r.firstTry == 3 && r.helped == 2 && r.autoSolved == 0 && r.skipped == 1 && Near(r.time, 49.5f),
              "the result: steps, asked (every step, the skipped one too), first tries (a near miss counts), helped, skipped by the operator, nothing by itself, the time from the first cast to the last success");
        Check(r.wardHits == 3 && r.wardStrikes == 4 && stats.Misses == 2 && r.arduino == "none" && r.code == "right" && r.keypad == "sim",
              "ward hits: at most 2 shown per stage (3 of 4), every one in wardStrikes; misses count unanswered attacks");
        Check(QuestRunStats.Clock(294f) == "4:54" && QuestRunStats.Clock(62.4f) == "1:02", "the end screen's time: 4:54");
        Check(r.LogLine().Contains(" steps=6 asked=6 firstTry=3 helped=2 autoSolved=0 skipped=1 wardHits=3 wardStrikes=4 ") && r.LogLine().Contains(" keypad=sim shield=circle "),
              "the result line (" + r.LogLine() + ")");
    }

    // ---------------------------------------------------------------- Build 1: the Shield's words follow the Shield entry (1, 2.3)

    private static void ShieldWords()
    {
        var table = ScriptableObject.CreateInstance<QuestSpellTable>();
        try
        {
            QuestHud.StepTexts lantern = QuestHud.TextsFor(table, QuestStage.Lantern, 0, false, "Put the ring on the {0}, then {1}", "{0} to raise your shield",
                                                           "Hold the wand still at your chest, then ", "Wait until you reach the {0}", "Fire! {0}");
            Check(lantern.title == "IGNIRA · thrust the wand forward" && lantern.aimHint == "Put the ring on the lantern, then thrust the wand forward" &&
                  lantern.objective == "Light the lantern" && lantern.cell == 0, "Act I's card and hints are today's words");
            QuestHud.StepTexts fire = QuestHud.TextsFor(table, QuestStage.CorridorDragon, 1, true, "Put the ring on the {0}, then {1}", "{0} to raise your shield",
                                                        "Hold the wand still at your chest, then ", "Wait until you reach the {0}", "Fire! {0}");
            Check(fire.title == "FENDOZ · draw a circle" && fire.cue == "Fire! Draw a circle" && fire.aimHint == "Draw a circle to raise your shield" &&
                  fire.objective == "Turn its fire back" && fire.cell == 1, "the young dragon's card: FENDOZ, \"Fire! Draw a circle\", no aiming");
            QuestHud.StepTexts code = QuestHud.TextsFor(table, QuestStage.CodeDoor, 0, false, "{0}{1}", "{0}", "", "{0}", "{0}");
            Check(!code.valid, "the code door has no spell card (its own card: the keypad)");
            // One gesture, one spell (decision 48): the chasm's card is the swipe up, the crystal's the thrust.
            QuestHud.StepTexts chasm = QuestHud.TextsFor(table, QuestStage.Chasm, 0, false, "Put the ring on the {0}, then {1}", "{0} to raise your shield",
                                                         "Hold the wand still at your chest, then ", "Wait until you reach the {0}", "Fire! {0}");
            QuestHud.StepTexts crystal = QuestHud.TextsFor(table, QuestStage.Crystal, 0, false, "Put the ring on the {0}, then {1}", "{0} to raise your shield",
                                                           "Hold the wand still at your chest, then ", "Wait until you reach the {0}", "Fire! {0}");
            Check(chasm.title == "ELEVOZA · sweep the wand upward" && chasm.cell == 3 && crystal.title == "IGNIRA · thrust the wand forward" && crystal.cell == 0 &&
                  crystal.objective == "Wake the crystal with light",
                  "the chasm's card: ELEVOZA, sweep the wand upward (" + chasm.title + "); the crystal's: IGNIRA, thrust (" + crystal.title + ", " + crystal.objective + ")");
            Check(QuestHud.WhatWasCast(table, table.For(QuestSpell.Shield), "circle") == "Fendoz" &&
                  QuestHud.WhatWasCast(table, table.For(QuestSpell.Levitation), "swipe_up") == "Elevoza",
                  "one gesture, one spell: a wrong spell's hint always names the spell (\"That was Fendoz.\", \"That was Elevoza.\")");
            // The switch (2.3): the Shield on swipe_side. No Shield text or icon names the circle.
            QuestSpellEntry shield = table.For(QuestSpell.Shield);
            shield.gesture = "swipe_side";
            shield.gestureLabel = "sweep the wand sideways";
            bool clean = true;
            foreach (QuestStageEntry row in table.stages)
                for (int step = 0; step < row.steps.Length; step++)
                {
                    if (row.steps[step].spell != QuestSpell.Shield) continue;
                    QuestHud.StepTexts t = QuestHud.TextsFor(table, row.stage, step, true, "Put the ring on the {0}, then {1}", "{0} to raise your shield",
                                                             "Hold the wand still at your chest, then ", "Wait until you reach the {0}", "Fire! {0}");
                    string all = t.title + "|" + t.objective + "|" + t.aimHint + "|" + t.holdHint + "|" + t.cue;
                    clean &= !all.ToLowerInvariant().Contains("circle") && t.cell == QuestHudAtlas.SwipeSide;
                }
            string caption = string.Format(CultureInfo.InvariantCulture, "It broke through. Your ward caught it: {0} to turn it back.", shield.gestureLabel);
            Check(clean && !caption.Contains("circle"), "with -quest-shield swipe_side no Shield step's text or icon names the circle");
            Check(QuestHud.WhatWasCast(table, table.For(QuestSpell.Shield), "swipe_side") == "Fendoz" && QuestHud.WhatWasCast(table, table.For(QuestSpell.Ignite), "thrust") == "Ignira",
                  "after the switch the sideways swipe is Fendoz: its wrong-spell hint names the spell");
        }
        finally
        {
            Object.DestroyImmediate(table);
        }
    }

    // ---------------------------------------------------------------- Build 1: the box (8.6)

    private static void Box()
    {
        Check(QuestArduino.MaySend(10, 7, 8) == 1 && QuestArduino.MaySend(3, 0, 8) == 3 && QuestArduino.MaySend(5, 8, 8) == 0, "at most 8 commands a second go to the box");
        var table = ScriptableObject.CreateInstance<QuestSpellTable>();
        Check(string.Format(table.codeShowCommand, "____") == "SHOW CODE ____" && string.Format(table.codeShowCommand, "4721") == "SHOW CODE 4721" &&
              table.codeWrongCommand == "HIT" && table.codeRightCommand == "OPEN" && table.hitCommand == "HIT" && table.showNoneCommand == "SHOW NONE",
              "the code door's commands: SHOW CODE ____ / HIT / OPEN / SHOW CODE 4721; a ward hit HIT; SHOW NONE");

        // A success's command (one gesture, one spell, decision 48): Levitation is HEAL on the wizard box (the rising
        // arrow; SHIELD there is the Shield's circle rune) and SHIELD on the basic box; the others their own.
        QuestStageRows.ApplyTo(table);
        QuestSpellEntry ignite = table.For(QuestSpell.Ignite), levitation = table.For(QuestSpell.Levitation),
                        disintegration = table.For(QuestSpell.Disintegration), shield = table.For(QuestSpell.Shield);
        Check(levitation != null && QuestArduino.SuccessCommand(table, levitation, true) == "HEAL" && QuestArduino.SuccessCommand(table, levitation, false) == "SHIELD",
              "box: Levitation's success is HEAL on the wizard box, SHIELD on the basic box");
        Check(ignite != null && QuestArduino.SuccessCommand(table, ignite, true) == "FIRE" && QuestArduino.SuccessCommand(table, ignite, false) == "FIRE",
              "box: Ignite's success is FIRE on both boxes (the crystals too: six pulses on the basic box)");
        Check(disintegration != null && QuestArduino.SuccessCommand(table, disintegration, true) == "LIGHT" && QuestArduino.SuccessCommand(table, disintegration, false) == "LIGHT",
              "box: Disintegration's success is LIGHT on both boxes (the portcullis' chain too)");
        Check(shield != null && QuestArduino.SuccessCommand(table, shield, true) == "SHIELD" && QuestArduino.SuccessCommand(table, shield, false) == "SHIELD",
              "box: Shield's success is SHIELD on both boxes");
        QuestSpellEntry key = table.ForStep(QuestStage.GateKey, 0), chasm = table.ForStage(QuestStage.Chasm);
        Check(key == levitation && chasm == levitation && QuestArduino.SuccessCommand(table, key, true) == "HEAL" && QuestArduino.SuccessCommand(table, key, false) == "SHIELD" &&
              levitation.showCommand == "SHOW HEAL",
              "box: the chasm and the key's turn are Levitation's: HEAL / SHOW HEAL on the wizard box, SHIELD on the basic box");
        Check(table.ForStage(QuestStage.Crystal) == ignite && table.ForStage(QuestStage.FinalCrystal) == ignite &&
              table.Stage(QuestStage.Crystal).arduinoPulses == 6 && table.Stage(QuestStage.FinalCrystal).arduinoPulses == 6,
              "box: both crystals send Ignite's FIRE, six pulses on the basic box");
        Check(QuestArduino.SuccessCommand(table, null, true) == "" && QuestArduino.SuccessCommand(null, levitation, true) == QuestStageRows.HealCommand,
              "box: no spell sends nothing; without a table Levitation on the wizard box is still HEAL");
        Object.DestroyImmediate(table);
        Check(QuestDirector.Built(QuestStage.GateKey) && !QuestDirector.Built(QuestStage.GateShades) && !QuestDirector.Built(QuestStage.CaveShades), "Build 2 plays every stage but the Shades (Build 3)");
    }

    private static void Ease()
    {
        Check(Near(QuestEase.Smootherstep(0f), 0f) && Near(QuestEase.Smootherstep(1f), 1f) && Near(QuestEase.Smootherstep(0.5f), 0.5f), "smootherstep");
        Check(Near(QuestEase.Remap01(18f, 14f, 26f), 1f / 3f) && Near(QuestEase.Remap01(5f, 14f, 26f), 0f) && Near(QuestEase.Remap01(30f, 14f, 26f), 1f), "remap");
    }
}
