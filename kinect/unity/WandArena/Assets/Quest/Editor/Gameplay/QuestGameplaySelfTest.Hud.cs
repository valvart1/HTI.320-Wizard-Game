using System;
using System.Globalization;
using System.Reflection;
using UnityEngine;
using WandArena;
using WandQuest;
using Object = UnityEngine.Object;

/// <summary>
/// The self test's checks of the HUD, the box's commands and the autopilot for Build 2 (QuestHud, QuestHudAtlas,
/// QuestArduino, QuestAutopilot): the end screen's small line with the operator's skips, no HUD text that promises
/// a step solving itself (THE PLAYER DOES IT), the storyline's words (3.5, 4.2, 5.0-5.6), the keyboard's atlas
/// cell, the box's rate rule, the stale spell table's guard (one gesture, one spell) and the autopilot's waits of rule 7.
/// Called from RunChecks (Hud();), or alone: -executeMethod QuestGameplaySelfTest.RunHud.
/// </summary>
public static partial class QuestGameplaySelfTest
{
    /// <summary>The HUD's checks alone (batch: -executeMethod QuestGameplaySelfTest.RunHud).</summary>
    public static void RunHud()
    {
        ArenaBuild.Steps(() =>
        {
            passed = 0;
            Failures.Clear();
            Hud();
            string summary = string.Format(CultureInfo.InvariantCulture, "[QuestSelfTest] hud: {0} check(s) passed, {1} failed", passed, Failures.Count);
            if (Failures.Count > 0) throw new InvalidOperationException(summary + ":\n  " + string.Join("\n  ", Failures));
            Debug.Log(summary);
        });
    }

    private static void Hud()
    {
        // ---- the end screen's small line (7.1): ward hits (not in short), the operator's skips when there are any, the time
        var r = new QuestRunResult { length = QuestLength.Medium, time = 294f, wardHits = 1, skipped = 0 };
        Check(QuestHud.SmallLine(r, "Ward hits {0}", "Time {0}", "Skipped {0}") == "Ward hits 1 · Time 4:54",
              "end screen: \"Ward hits 1 · Time 4:54\" (no Skipped when nothing was skipped)");
        r.skipped = 2;
        Check(QuestHud.SmallLine(r, "Ward hits {0}", "Time {0}", "Skipped {0}") == "Ward hits 1 · Skipped 2 · Time 4:54",
              "end screen: the operator's skips before the time (\"Ward hits 1 · Skipped 2 · Time 4:54\")");
        r.length = QuestLength.Short;
        r.skipped = 0;
        r.time = 72f;
        Check(QuestHud.SmallLine(r, "Ward hits {0}", "Time {0}", "Skipped {0}") == "Time 1:12", "end screen, short: only the time (no attacks)");

        // ---- the status chip: out of the class's picture while all is well, up by itself when something is wrong
        bool soft;
        Check(QuestHud.ChipAlarm(true, false, "replay", 30f, true, true, true, 24f, out soft) == "" &&
              QuestHud.ChipAlarm(true, false, "ok", 30f, true, true, true, 24f, out soft) == "",
              "status chip: hidden while all is well (a live Kinect or a replay, the player present and tracked)");
        Check(QuestHud.ChipAlarm(false, false, "disconnected", 0f, true, false, true, 24f, out soft).Length > 0 && !soft &&
              QuestHud.ChipAlarm(true, false, "unavailable", 0f, false, false, true, 24f, out soft).Length > 0 && !soft &&
              QuestHud.ChipAlarm(true, false, "ok", 30f, false, false, true, 24f, out soft).Length > 0 && !soft &&
              QuestHud.ChipAlarm(true, true, "ok", 30f, true, true, true, 24f, out soft).Length > 0 && !soft,
              "status chip: up when there is no bridge (fake mode too), the sensor is lost, nobody stands in front of the Kinect, another protocol");
        Check(QuestHud.ChipAlarm(true, false, "ok", 30f, false, false, false, 24f, out soft) == "",
              "status chip: nobody in front of the Kinect is fine while no player is expected (at the box, the end screen)");
        Check(QuestHud.ChipAlarm(true, false, "ok", 30f, true, false, true, 24f, out soft).Length > 0 && soft &&
              QuestHud.ChipAlarm(true, false, "ok", 15f, true, true, true, 24f, out soft).Length > 0 && soft &&
              QuestHud.ChipAlarm(true, false, "replay", 15f, true, true, true, 24f, out soft) == "",
              "status chip: soft alarms for the wand hand not tracked and a slow live Kinect (not a replay's rate)");

        // ---- the HUD's words: nothing promises a step solving itself; the storyline's lines are the spec's
        var go = new GameObject("SelfTestHud");
        try
        {
            QuestHud hud = go.AddComponent<QuestHud>();
            string[] banned = { "itself", "any spell", "will help you", "yields", "reads the light", "on its own" };
            string offending = "";
            foreach (FieldInfo f in typeof(QuestHud).GetFields(BindingFlags.Public | BindingFlags.Instance))
            {
                var texts = new System.Collections.Generic.List<string>();
                if (f.FieldType == typeof(string)) texts.Add((string)f.GetValue(hud));
                else if (f.FieldType == typeof(string[])) texts.AddRange((string[])f.GetValue(hud) ?? new string[0]);
                foreach (string t in texts)
                    foreach (string b in banned)
                        if (!string.IsNullOrEmpty(t) && t.IndexOf(b, StringComparison.OrdinalIgnoreCase) >= 0) offending += f.Name + " (\"" + t + "\") ";
            }
            Check(offending.Length == 0, "no HUD text promises that something solves itself (THE PLAYER DOES IT)" + (offending.Length > 0 ? ": " + offending : ""));
            Check(hud.codeLineKeyboard == "Type the code on the keyboard" && hud.codeAwayTitleKeyboard == "Type the code on the keyboard",
                  "the code door without a keypad: \"Type the code on the keyboard\" (card and presence card)");
            Check(hud.codeClearsKeyboard.Contains("Backspace"), "the code door without a keypad: Backspace clears");
            Check(hud.diveTakeOffHint == "When it dives, thrust light into its eyes" && hud.diveBusyHint == "Wait for it to dive ..." &&
                  hud.diveCue == "Now: point and thrust" && hud.diveShieldHint == "A shield cannot stop it. Thrust light into its eyes!",
                  "the dive's lines (5.3): from the take-off, while it circles, at the dive, a Shield's gesture in it");
            Check(hud.heaveHint == "Break the chain before it rises" && hud.reactBusyHint == "Wait for the dragon ...",
                  "the portcullis' heave line (\"Break the chain before it rises\": Disintegration breaks the chain) and the reaction's busy line (5.4, 2.6)");
            Check(hud.captionCrystalWakes == "The crystal wakes." && hud.captionVision == "Its heart lies above, in the dragon's cave.",
                  "the sanctum's new ending's captions (3.5)");
            Check(hud.actCaptions.Length >= 3 && hud.actCaptions[1] == "The Ascent" && hud.actCaptions[2] == "The Dragon",
                  "the acts' captions: \"The Ascent\", \"The Dragon\"");
            Check(hud.captionDead == "It is over." && hud.captionDawn == "The light is free." && hud.endTitleDawn == "The light is free",
                  "the dragon's death and the dawn: \"It is over.\", \"The light is free.\"; the end title \"The light is free\"");
            Check(hud.keySteeringTitle == "Carry the key to the lock" && hud.keySteeringLine == "Move the wand: bring the key into the ring",
                  "the key's carry texts (4.2)");
            Check(hud.aimAnywhereHintFormat.Contains("{0}") && string.Format(CultureInfo.InvariantCulture, hud.aimAnywhereHintFormat, "draw a circle").Contains("draw a circle"),
                  "the highest help's hint names the gesture (the player still casts)");
        }
        finally
        {
            Object.DestroyImmediate(go);
        }

        // ---- the atlas: the keyboard's cell (the code door without a keypad)
        Check(QuestHudAtlas.Keyboard >= 12 && QuestHudAtlas.Keyboard < QuestHudAtlas.Columns * QuestHudAtlas.Rows, "the keyboard has a cell of its own in the atlas");
        Rect kb = QuestHudAtlas.Uv(QuestHudAtlas.Keyboard);
        Check(Mathf.Approximately(kb.y, 0f) && Mathf.Approximately(kb.x, 0f), "the keyboard is the first cell of the atlas' fourth row");
        Check(QuestHudAtlas.Keyboard != QuestHudAtlas.Box && QuestHudAtlas.Keyboard != QuestHudAtlas.Keypad && QuestHudAtlas.Keyboard != QuestHudAtlas.Arrow,
              "the keyboard's cell is not the box's, the keypad's or the arrow's");

        // ---- the box: never more than 8 commands a second (8.6)
        Check(QuestArduino.MaySend(12, 0, 8) == 8 && QuestArduino.MaySend(3, 6, 8) == 2 && QuestArduino.MaySend(5, 8, 8) == 0,
              "the box gets at most 8 commands in any second");
        var arduinoGo = new GameObject("SelfTestArduino");
        try
        {
            QuestArduino arduino = arduinoGo.AddComponent<QuestArduino>();
            Check(arduino.maxPerSecond <= 8 && arduino.dawnStepSeconds * 6 <= 1.5f, "the basic box's dawn chase (6 commands, then OFF) stays under the rate");
        }
        finally
        {
            Object.DestroyImmediate(arduinoGo);
        }

        // ---- fake mode (8.7): the mouse and the keys 1-4 can cast every stage's spell (the autopilot's -quest-autopilot-fake plays them)
        Check(QuestAutopilot.FakeDigit("thrust") == 1 && QuestAutopilot.FakeDigit("circle") == 2 && QuestAutopilot.FakeDigit("zigzag") == 3 &&
              QuestAutopilot.FakeDigit("swipe_up") == 4 && QuestAutopilot.FakeDigit("") == 0,
              "fake mode's keys: 1 thrust, 2 circle, 3 zigzag, 4 swipe up, 0 a failed cast (WandInput)");
        QuestSpellTable rows = ScriptableObject.CreateInstance<QuestSpellTable>();
        try
        {
            QuestStageRows.ApplyTo(rows);
            string noKey = "";
            foreach (QuestStage stage in QuestStageRows.FullStages())
            {
                QuestStageEntry row = rows.Stage(stage);
                if (row == null || row.kind == QuestStageKind.Code) continue;
                for (int step = 0; step < Mathf.Max(1, row.StepCount); step++)
                {
                    QuestSpellEntry spell = rows.ForStep(stage, step);
                    if (spell != null && QuestAutopilot.FakeDigit(spell.gesture) <= 0) noKey += stage + " " + (step + 1) + " (" + spell.gesture + ") ";
                }
            }
            Check(noKey.Length == 0, "fake mode can cast every step of every stage (each spell's gesture has a key 1-4)" + (noKey.Length > 0 ? ": none for " + noKey : ""));
        }
        finally
        {
            Object.DestroyImmediate(rows);
        }

        // ---- one gesture, one spell (decision 48): the director's start-of-run guard against a stale QuestSpells.asset
        Check(QuestDirector.SharedGesture(QuestStageRows.Spells()) == "" && QuestDirector.SharedGesture(null) == "",
              "today's spells: no two share a gesture (no \"[Quest] spell table: two spells share the gesture\" at the start)");
        QuestSpellEntry[] stale = QuestStageRows.Spells();
        stale[1].gesture = "CIRCLE";          // the table before 23 Nov: Levitation on the circle beside the Shield
        Check(QuestDirector.SharedGesture(stale) == "CIRCLE", "a stale table (Levitation and Shield on the circle) is caught: the guard names the gesture");

        // ---- the autopilot (rule 7): no keypad, the door shut 30 s before the keyboard
        var pilotGo = new GameObject("SelfTestAutopilot");
        try
        {
            QuestAutopilot pilot = pilotGo.AddComponent<QuestAutopilot>();
            Check(Mathf.Approximately(pilot.noKeypadWaitSeconds, 30f), "the autopilot leaves the door shut 30 s without a keypad before it types on the keyboard");
            Check(pilot.boxWaitSeconds > pilot.noKeypadWaitSeconds, "with the box's keypad it waits longer for the box before the keyboard");
            Check(Mathf.Approximately(pilot.steerSeconds, 3f), "the key glides to the lock over 3 s (4.2)");
        }
        finally
        {
            Object.DestroyImmediate(pilotGo);
        }
    }
}
