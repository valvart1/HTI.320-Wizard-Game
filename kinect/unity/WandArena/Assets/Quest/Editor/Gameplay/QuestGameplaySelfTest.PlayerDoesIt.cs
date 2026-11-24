using System.Reflection;
using UnityEngine;
using WandQuest;
using Object = UnityEngine.Object;

/// <summary>
/// THE PLAYER DOES IT (a team decision of 21 Nov 2026), checked without Play mode: nothing completes an action for the
/// player. The help ladders end at AimAnywhere whatever a row says (an old row's AnyCast and solve times are not
/// read); a live step with no input stays live far past every old self-solve time (Act I's 105 s, the new stages'
/// 52 s); a carry left alone never places itself and is not pulled toward its slot, while one the player brings in
/// still snaps; the code door without a keypad stays shut long after the code showed and opens on the code typed on
/// the computer's keyboard; Enter (and N) is the operator's skip, which opens the door with "skip". The director,
/// the keypad and the plank are real components driven through their own (private) frame methods.
/// </summary>
public static partial class QuestGameplaySelfTest
{
    private const BindingFlags Private = BindingFlags.NonPublic | BindingFlags.Instance;

    private static void PlayerDoesIt()
    {
        LadderEndsAtAimAnywhere();
        StepsStayLive();
        CarryNeverPlacesItself();
        CodeDoorWaitsForTheCode();
        OperatorKeys();
    }

    private static void Call(object target, string method, params object[] args)
    {
        MethodInfo m = target.GetType().GetMethod(method, Private | BindingFlags.Public);
        if (m == null) { Check(false, target.GetType().Name + "." + method + " exists (the self test drives it)"); return; }
        m.Invoke(target, args);
    }

    private static void SetProperty(object target, string property, object value)
    {
        PropertyInfo p = target.GetType().GetProperty(property, Private | BindingFlags.Public);
        MethodInfo set = p != null ? p.GetSetMethod(true) : null;
        if (set == null) { Check(false, target.GetType().Name + "." + property + " can be set by the self test"); return; }
        set.Invoke(target, new[] { value });
    }

    private static void SetField(object target, string field, object value)
    {
        FieldInfo f = target.GetType().GetField(field, Private | BindingFlags.Public);
        if (f == null) { Check(false, target.GetType().Name + "." + field + " exists (the self test sets it)"); return; }
        f.SetValue(target, value);
    }

    // ---------------------------------------------------------------- the ladders

    private static void LadderEndsAtAimAnywhere()
    {
        QuestSpellTable table = ScriptableObject.CreateInstance<QuestSpellTable>();
        try
        {
            bool top = true, never = true;
            string worst = "";
            foreach (QuestStageEntry row in table.stages)
                foreach (QuestLength length in new[] { QuestLength.Short, QuestLength.Medium, QuestLength.Full })
                {
                    QuestHelpSet help = row.Help(length);
                    QuestHelp at = QuestDirector.HelpAt(100000f, help, 1000, 1000, QuestHelp.None, 1f);
                    if (at > QuestHelp.AimAnywhere) { top = false; worst = row.stage + " " + length; }
                    never &= help.anyCastSeconds < 0f && help.solveSeconds < 0f &&
                             (help.missThresholds == null || help.missThresholds.Length < 3 || help.missThresholds[2] < 0);
                }
            Check(top, "no row reaches a level above aim anywhere, after 100000 s and 1000 misses" + (worst.Length > 0 ? " (" + worst + ")" : ""));
            Check(never, "every row's any-gesture and solve times are Never and its third miss threshold -1 (QuestStageRows)");
            // An old row (Build 1's numbers: any gesture at 75 s or after 3 misses, solved at 105 s): the ladder ignores those fields.
            var old = new QuestHelpSet { hintSeconds = 20f, aimAnywhereSeconds = 45f, anyCastSeconds = 75f, solveSeconds = 105f, missThresholds = new[] { 1, 2, 3 } };
            Check(QuestDirector.HelpAt(1000f, old, 99) == QuestHelp.AimAnywhere && QuestDirector.HelpByTime(80f, old) == QuestHelp.AimAnywhere &&
                  QuestDirector.HelpByMisses(old, 3) == QuestHelp.AimAnywhere,
                  "a row with Build 1's any-gesture and solve times still tops out at aim anywhere (those fields are not read)");
            Check(QuestDirector.LadderTop(table.Stage(QuestStage.Lantern).Help(QuestLength.Short)) == QuestHelp.AimAnywhere &&
                  QuestDirector.LadderTop(table.Stage(QuestStage.GateKey).Help(QuestLength.Medium)) == QuestHelp.AimAnywhere &&
                  QuestDirector.LadderTop(table.Stage(QuestStage.FinalCrystal).Help(QuestLength.Medium)) == QuestHelp.AimAnywhere &&
                  QuestDirector.LadderTop(table.Stage(QuestStage.CodeDoor).Help(QuestLength.Medium)) == QuestHelp.None &&
                  QuestDirector.LadderTop(new QuestHelpSet { hintSeconds = 8f, aimAnywhereSeconds = -1f, missThresholds = new[] { 1, -1, 1 } }) == QuestHelp.Hint,
                  "the ladder's top (rule 7's highest help): aim anywhere where time or misses bring it, else Hint, the code door none");
            var skipAfter = new GameObject("SelfTestSkipAfter").AddComponent<QuestDirector>();
            skipAfter.helpTimeScale = 0.2f;
            Check(Near(QuestStageRows.StuckEnterSeconds, 15f) && Near(skipAfter.stuckSkipSeconds, 15f) && Near(skipAfter.StuckSkipSeconds, 3f) && !skipAfter.StuckSkipDue,
                  "the stuck test presses Enter 15 s after the highest help (QuestStageRows.StuckEnterSeconds; 3 s at the stuck run's fifth)");
            Object.DestroyImmediate(skipAfter.gameObject);
        }
        finally
        {
            Object.DestroyImmediate(table);
        }
    }

    // ---------------------------------------------------------------- a live step with no input stays live

    private static void StepsStayLive()
    {
        QuestSpellTable table = ScriptableObject.CreateInstance<QuestSpellTable>();
        var root = new GameObject("SelfTestStepsStayLive");
        try
        {
            // Build 1's self-solving numbers put back into the rows: the director must ignore them.
            foreach (QuestStageEntry row in table.stages)
            {
                if (row.kind == QuestStageKind.Code) continue;
                row.anyCastSeconds = row.act == 1 && row.stage != QuestStage.CorridorDragon ? 75f : 37f;
                row.solveSeconds = row.act == 1 && row.stage != QuestStage.CorridorDragon ? 105f : 52f;
                row.missThresholds = row.missThresholds != null && row.missThresholds.Length >= 2 ? new[] { row.missThresholds[0], row.missThresholds[1], 3 } : row.missThresholds;
            }
            var events = root.AddComponent<QuestEvents>();
            events.spells = table;
            var director = root.AddComponent<QuestDirector>();
            director.events = events;

            events.RaiseStageChanged(QuestStage.Lantern);
            SetProperty(director, "Phase", QuestPhase.Aiming);
            SetProperty(director, "StuckSeconds", 1000f);
            for (int i = 0; i < 3; i++) Call(director, "UpdateHelp");
            Call(director, "UpdateTopHelp");
            Check(director.Phase == QuestPhase.Aiming && director.Help == QuestHelp.AimAnywhere && director.AtTopHelp && director.SecondsAtTopHelp >= 0f,
                  "the lantern with no input after 1000 s (old self-solve: 105 s): still live, at aim anywhere, its highest help (" + director.Phase + ", " + director.Help + ")");

            events.RaiseStageChanged(QuestStage.CorridorDragon);
            SetProperty(director, "Phase", QuestPhase.Window);
            SetProperty(director, "StuckSeconds", 1000f);
            SetProperty(director, "StepMisses", 9);
            for (int i = 0; i < 3; i++) Call(director, "UpdateAttackHelp");
            Check(director.Phase == QuestPhase.Window && director.StepIndex == 0 && director.Help == QuestHelp.AimAnywhere,
                  "the young dragon with no answer after 1000 s and 9 misses (old: driven off at 52 s): still attacking, at aim anywhere");

            events.RaiseStageChanged(QuestStage.DragonFire);
            SetProperty(director, "Phase", QuestPhase.Window);
            for (int i = 0; i < 3; i++) Call(director, "UpdateAttackHelp");
            Check(director.Phase == QuestPhase.Window, "the dragon's fire with no answer after 1000 s: still live (no ward throws the fire back by itself)");

            events.RaiseStageChanged(QuestStage.FinalCrystal);
            SetProperty(director, "Phase", QuestPhase.Aiming);
            SetProperty(director, "StepMisses", 0);
            SetProperty(director, "StuckSeconds", 300f);
            for (int i = 0; i < 3; i++) Call(director, "UpdateHelp");
            Check(director.Phase == QuestPhase.Aiming && director.Help == QuestHelp.AimAnywhere,
                  "the final crystal with no input after 300 s (old: solved at 30 s): still live, at aim anywhere");
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(table);
        }
    }

    // ---------------------------------------------------------------- the carry

    private static void CarryNeverPlacesItself()
    {
        var root = new GameObject("SelfTestCarryAlone");
        try
        {
            var level = root.AddComponent<QuestLevel>();
            var plankObject = new GameObject("Plank");
            plankObject.transform.SetParent(root.transform, false);
            plankObject.transform.position = new Vector3(-2f, 0.07f, 16.6f);
            level.plank = plankObject.AddComponent<QuestTarget>();
            var slot = new GameObject("Slot").transform;
            slot.SetParent(root.transform, false);
            slot.position = new Vector3(4f, 0.07f, 19.5f);     // 6 m away: never in the zone where it floats
            level.plankSlot = slot;
            level.plankHover = 1f;

            var controller = root.AddComponent<PlankController>();
            controller.level = level;
            Call(controller, "Start");
            controller.BeginFollow();
            Vector3 lifted = plankObject.transform.position;
            for (float t = 0f; t <= 1000f; t += 0.5f) Call(controller, "Follow", t, 0.5f);
            Check(controller.State == PlankState.Following && !controller.IsPlaced && Vector3.Distance(plankObject.transform.position, lifted) < 0.2f,
                  "a plank left alone for 1000 s of steering (old: pulled from 12 s, placed at 28 s) stays where the wand left it and never places itself (" +
                  controller.State + ", moved " + Vector3.Distance(plankObject.transform.position, lifted).ToString("0.00") + " m)");
            SetField(controller, "stateStartedAt", Time.unscaledTime - 100f);
            Check(controller.AtWidestZone && controller.SteerSeconds > controller.widenTo, "after widenTo the drop zone is at its widest (the carry's highest help)");
            controller.SnapNow();
            Call(controller, "Snap", 5f);
            Check(controller.IsPlaced && Vector3.Distance(plankObject.transform.position, slot.position) < 1e-3f, "the operator's skip (SnapNow) puts it into the slot");

            // The player brings it in: a plank floating within the zone snaps after the short hold, as today.
            var near = new GameObject("SelfTestCarryBrought");
            try
            {
                var level2 = near.AddComponent<QuestLevel>();
                var plank2 = new GameObject("Plank2");
                plank2.transform.SetParent(near.transform, false);
                plank2.transform.position = new Vector3(0f, 0.07f, 19f);
                level2.plank = plank2.AddComponent<QuestTarget>();
                var slot2 = new GameObject("Slot2").transform;
                slot2.SetParent(near.transform, false);
                slot2.position = new Vector3(0.5f, 0.07f, 19f);
                level2.plankSlot = slot2;
                level2.plankHover = 1f;
                var brought = near.AddComponent<PlankController>();
                brought.level = level2;
                Call(brought, "Start");
                brought.BeginFollow();
                for (int i = 0; i < 10 && brought.State == PlankState.Following; i++) Call(brought, "Follow", i * 0.1f, 0.1f);
                Check(brought.State == PlankState.Snapping && brought.InSnapZone, "a plank the player holds in the zone snaps after the short hold (" + brought.State + ")");
            }
            finally
            {
                Object.DestroyImmediate(near);
            }
        }
        finally
        {
            Object.DestroyImmediate(root);
        }
    }

    // ---------------------------------------------------------------- the code door

    private static void CodeDoorWaitsForTheCode()
    {
        Check(QuestKeypad.KeyboardChar('4') == '4' && QuestKeypad.KeyboardChar('0') == '0' && QuestKeypad.KeyboardChar('\b') == '*' && QuestKeypad.KeyboardChar('*') == '*' &&
              QuestKeypad.KeyboardChar('#') == '\0' && QuestKeypad.KeyboardChar('A') == '\0', "the keyboard types 0-9, Backspace clears like the box's *, nothing else counts");
        Check(QuestKeypad.KeyboardLine('4', "4___") == "[Quest] keyboard 4 (4___)" && QuestKeypad.KeyboardLine('*', "____") == "[Quest] keyboard Backspace (____)",
              "the keyboard's log lines: \"[Quest] keyboard 4 (4___)\", \"[Quest] keyboard Backspace (____)\"");

        QuestSpellTable table = ScriptableObject.CreateInstance<QuestSpellTable>();
        var root = new GameObject("SelfTestCodeDoor");
        try
        {
            QuestStageEntry row = table.Stage(QuestStage.CodeDoor);
            row.codeSelfOpenSeconds = 90f;      // Build 1's numbers put back: the keypad must not read them
            row.noKeypadSeconds = 8f;
            var events = root.AddComponent<QuestEvents>();
            events.spells = table;
            var director = root.AddComponent<QuestDirector>();
            director.events = events;
            var keypad = root.AddComponent<QuestKeypad>();
            keypad.events = events;
            keypad.director = director;
            director.keypad = keypad;
            Call(keypad, "Start");
            events.RaiseStageChanged(QuestStage.CodeDoor);
            SetProperty(director, "Phase", QuestPhase.Code);
            events.RaiseCodeShown("4721");
            bool noBoard = keypad.Mode == "none";
            Check(keypad.Active && (!noBoard || keypad.KeyboardOnly), "the code shows: the keys count (keypad " + keypad.Mode + (noBoard ? ": type the code on the keyboard" : "") + ")");
            SetField(keypad, "shownAt", Time.unscaledTime - 10000f);
            for (int i = 0; i < 3; i++) Call(keypad, "Update");
            Call(director, "UpdateTopHelp");
            Check(director.Phase == QuestPhase.Code && director.CodeDoorHow == "" && keypad.Active && keypad.HelpShown && director.AtTopHelp,
                  "10000 s after the code showed, without a keypad (old: open after 8 s, or by itself at 90 s): the door is shut, the box's help is on (its highest help)");

            foreach (char c in "4729") keypad.Keyboard(c);
            Check(keypad.WrongCodes == 1 && keypad.Shown == "____" && director.Phase == QuestPhase.Code, "a wrong code typed on the keyboard counts like the box's");
            keypad.Keyboard('4');
            keypad.Keyboard('7');
            Check(keypad.Shown == "47__", "keyboard digits fill the slots (47__)");
            keypad.Keyboard('\b');
            Check(keypad.Shown == "____", "Backspace clears the slots");
            foreach (char c in "4721") keypad.Keyboard(c);
            Check(director.CodeDoorHow == "keyboard" && director.Phase == QuestPhase.Succeeding && !keypad.Active && director.Stats.code == "keyboard",
                  "the right code on the keyboard opens the door: \"code door opens (keyboard)\" (" + director.CodeDoorHow + ")");
            Check(!keypad.Keyboard('5'), "after the door opened the keyboard's digits are not the code's (fake mode's again)");
        }
        finally
        {
            Object.DestroyImmediate(root);
            Object.DestroyImmediate(table);
        }

        // Enter at the code door: the operator's skip opens it ("skip").
        QuestSpellTable table2 = ScriptableObject.CreateInstance<QuestSpellTable>();
        var root2 = new GameObject("SelfTestCodeDoorSkip");
        try
        {
            var events = root2.AddComponent<QuestEvents>();
            events.spells = table2;
            var director = root2.AddComponent<QuestDirector>();
            director.events = events;
            events.RaiseStageChanged(QuestStage.CodeDoor);
            SetProperty(director, "Phase", QuestPhase.Code);
            director.Skip();
            Check(director.CodeDoorHow == "skip" && director.Phase == QuestPhase.Succeeding && director.Stats.code == "skip",
                  "Enter (QuestDirector.Skip) at the code door opens it: \"code door opens (skip)\"");
            SetProperty(director, "Phase", QuestPhase.Travelling);
            director.OperatorSkip();
            Check(director.Phase == QuestPhase.Travelling, "Enter during a camera walk skips nothing (\"nothing to skip while Travelling\")");
        }
        finally
        {
            Object.DestroyImmediate(root2);
            Object.DestroyImmediate(table2);
        }
    }

    // ---------------------------------------------------------------- the operator's keys

    private static void OperatorKeys()
    {
        Check(QuestKeys.IsSkipKey(KeyCode.Return) && QuestKeys.IsSkipKey(KeyCode.KeypadEnter) && QuestKeys.IsSkipKey(KeyCode.N) &&
              !QuestKeys.IsSkipKey(KeyCode.R) && !QuestKeys.IsSkipKey(KeyCode.Space), "Enter (Return, the numpad's Enter) skips, N is its alias; R and Space do not");
        Check(QuestKeys.CodeChar(KeyCode.Alpha7) == '7' && QuestKeys.CodeChar(KeyCode.Keypad0) == '0' && QuestKeys.CodeChar(KeyCode.Keypad9) == '9' &&
              QuestKeys.CodeChar(KeyCode.Backspace) == '\b' && QuestKeys.CodeChar(KeyCode.N) == '\0', "at the code door 0-9 (top row and numpad) and Backspace type the code");
        Check(QuestDirector.SkipLine(QuestStage.Lantern, QuestPhase.Aiming) == "[Quest] skip Lantern Aiming (operator)" &&
              QuestDirector.SkipLine(QuestStage.CodeDoor, QuestPhase.Code) == "[Quest] skip CodeDoor Code (operator)",
              "the operator's skip is logged \"[Quest] skip <stage> <phase> (operator)\"");
        var stats = new QuestRunStats { steps = 3 };
        stats.StepSolved(1f, true, false);
        stats.StepSkipped(2f);
        stats.StepSolved(3f, true, false);
        QuestRunResult r = stats.Result(2, false);
        Check(r.skipped == 1 && r.asked == 3 && r.firstTry == 2 && r.helped == 0 && r.autoSolved == 0,
              "a skipped step counts as skipped on the end screen (not solved, not helped; it stays in asked)");
    }
}
