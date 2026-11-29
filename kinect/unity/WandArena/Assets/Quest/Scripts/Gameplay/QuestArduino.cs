using System;
using System.Collections.Generic;
using System.Globalization;
using KinectWand;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The team's Arduino box (LEDs, buzzer; with wizard_box.ino also an RGB LED, an 8x8 matrix and the keypad)
    /// shows the quest's successes (QUEST-SPEC-ACTS-2-3.md 2.8, 8.6). The game decides: the scene's ArduinoLink has
    /// Follow Wand Input off, and a fizzle never sends anything. One gesture, one spell (decision 48, 23 Nov 2026):
    /// thrust Ignite FIRE, circle Shield SHIELD, zigzag Disintegration LIGHT, swipe up Levitation (SHIELD on the basic
    /// box, HEAL on the wizard box: SuccessCommand). Which sketch the board runs is -quest-box:
    ///   basic (today's sketch, the default): FIRE, SHIELD, LIGHT and OFF only
    ///     success      the spell's command, OFF after offAfterSeconds (the sketch keeps an LED on until the next command)
    ///     pulses &gt; 1   the command once a second over the success time, OFF shortly after each (the two
    ///                  crystals: Ignite's FIRE six times)
    ///     the key      SHIELD again when it turns in the lock (4.2: Levitation's command), OFF after offAfterSeconds
    ///     the death    OFF (5.4)
    ///     the dawn     FIRE, SHIELD, LIGHT twice round, dawnStepSeconds apart, then OFF (5.5)
    ///     victory      after Act I's crystal (short) the last command once more, OFF after offAfterSeconds
    ///   On the basic box Levitation and Shield share the blue LED (it has no other colour).
    ///   wizard (wizard_box.ino): also HEAL, WIN, HIT and SHOW
    ///     a stage goes live   SHOW of its spell (SHOW FIRE, SHOW SHIELD, SHOW LIGHT; Levitation SHOW HEAL, the arrow):
    ///                         the matrix's resting symbol; the dive's SHOW FIRE already as the dragon takes off
    ///                         (5.3); the same SHOW is not sent twice in a row
    ///     success             its command (SuccessCommand: Levitation is HEAL, the green rising arrow, so the box's
    ///                         circle rune stays the Shield's), OFF after wizardOffAfterSeconds; in the dragon fight
    ///                         with -quest-box-health also SHOW BAR n right after that OFF, n read when it goes out:
    ///                         every hit shows its rune 1 s, then the bar as it is then (OnBossHealth holds its own SHOW
    ///                         BAR for that second; the box's SHOW BAR ends the rune's matrix effect, its LED glow goes on)
    ///     the code door       SHOW CODE ____ when the code shows (with a keypad), HIT for a wrong code, OPEN for the
    ///                         right one (typed on the box or the keyboard; OFF openSeconds (3 s) later, so the box's
    ///                         own 3 s gold OPEN plays out), SHOW CODE dddd as the help helpAfterSeconds (0.5 s) after
    ///                         the wrong code's HIT (its red double flash, 0.45 s, plays first); when it opens SHOW NONE,
    ///                         not before the OPEN's 3 s (and OFF when no code was typed: the operator's skip)
    ///     a ward hit          HIT
    ///     the young dragon flees   SHOW NONE
    ///     the key turns       HEAL (Levitation's), OFF, SHOW NONE (4.2)
    ///     the dragon dies     OFF, SHOW NONE (5.4)
    ///     the dawn            WIN (5.5)
    ///   restart, quit, leaving the scene: OFF (wizard: and SHOW NONE)
    ///   the title screen (QuestDirector.Title.cs; the circle starts the quest, so the box shows the circle rune; it is
    ///   not a spell):
    ///     shown          wizard: SHOW SHIELD (QuestStageRows.TitleShowCommand: the circle rune); basic: nothing
    ///     player ready   SHIELD (QuestStageRows.TitlePulseCommand), OFF titlePulseSeconds later: one pulse per arrival
    ///     started        wizard: WIN (6 s on the team's sketch, then it clears the matrix itself); basic: LIGHT, OFF
    ///                    a second later
    ///     ended          OFF: the quest starts dark (the lantern's SHOW FIRE follows with its stage); wizard: and SHOW
    ///                    NONE, because a WIN cut short by that OFF (the operator's Enter right after the circle) never
    ///                    clears the matrix itself, and the title's circle rune would come back
    /// No OFF NOW is ever sent: older sketches answer "Unknown command: OFF NOW" and leave the spell lit.
    /// Every command is logged as "[Quest] arduino &lt;command&gt;" when it goes out, connected or not, so a log proves
    /// Unity's side; never more than maxPerSecond go out in a second (the link holds at most 8 waiting).
    /// ArduinoLink.Instance may be missing or not connected; Send then does nothing.
    ///
    /// The ambient light (wizard only; on unless -quest-box-ambient off): the box's RGB LED rests in the screen's colour,
    /// like a TV backlight. QuestBoxAmbient measures the colour of the finished frame every 0.25 s; it goes out as
    /// "BG r g b" (0-255, gamma), the LOWEST priority (QuestBoxOutbox): only the latest BG waits, it goes only when no
    /// other command waits, at most one per 0.25 s, and it never counts against the commands' own 8 a second, so it
    /// never delays or displaces one. A BG goes when the smoothed colour changed by at least BgThreshold (10) on some
    /// channel since the last BG sent, and the last colour is repeated after BgRepeatSeconds (2 s) without one, because
    /// the box forgets its background 5 s after the last BG (it then rests dark, as without a game that sends BG).
    /// The box answers "Spell cast: BG r g b"; an older sketch answers "Unknown command: BG ...", and then no BG goes
    /// out for the rest of the session ("[Quest] box ambient off: the sketch does not know BG", once). BG lines are not
    /// logged one by one: the first, then one line every 10 s ("[Quest] box ambient: BG r g b, n sent"); with
    /// -quest-box-ambient log every one. Without a board the colour is still measured, sent (to nobody) and logged.
    /// </summary>
    public class QuestArduino : MonoBehaviour
    {
        private const string Off = "OFF";
        /// <summary>A schedule step that becomes the fight's SHOW BAR n when it goes out (n of that moment: BarNow).</summary>
        private const string BarMarker = "\u0001BAR";

        [Header("Scene references")]
        public QuestEvents events;
        public QuestKeypad keypad;

        [Header("Timing (seconds)")]
        public float offAfterSeconds = 3f;
        [Tooltip("With -quest-box wizard a success's command is followed by OFF this soon (8.6).")]
        public float wizardOffAfterSeconds = 1f;
        public float pulseInterval = 1f;
        [Tooltip("A pulse's LED stays on this long.")]
        public float pulseOnSeconds = 0.45f;
        [Tooltip("The code door's OFF and SHOW NONE come this long after it opens (after a right code not before the OPEN's openSeconds).")]
        public float doorOffSeconds = 1f;
        [Tooltip("The right code's OPEN plays this long before its OFF and the door's SHOW NONE (the team's sketch: a 3 s gold OPEN; the oldest one's 1.2 s ends by itself).")]
        public float openSeconds = 3f;
        [Tooltip("The code door's help (SHOW CODE dddd) comes this long after the wrong code's HIT, so the box's red double flash (0.45 s) plays first.")]
        public float helpAfterSeconds = 0.5f;
        [Tooltip("At most this many commands go out in any second (ArduinoLink holds at most 8 waiting).")]
        public int maxPerSecond = 8;
        [Tooltip("The dawn on the basic box: FIRE, SHIELD, LIGHT twice round, this far apart, then OFF (5.5).")]
        public float dawnStepSeconds = 0.2f;
        [Tooltip("The title: a ready player's SHIELD pulse lasts this long before its OFF.")]
        public float titlePulseSeconds = 0.6f;

        private struct Step
        {
            public float at;           // unscaled time
            public string command;
        }

        private readonly List<Step> schedule = new List<Step>(16);
        private readonly QuestBoxOutbox outbox = new QuestBoxOutbox();
        private string lastCommand = "";
        private string lastShow = "";                           // the matrix's resting display last sent (wizard)
        private QuestStage lastStage = QuestStage.Lantern;     // the stage of the last success
        private bool deathSent;
        private float healOffAt = -100f;                       // when the right code's OFF goes out (wizard)

        /// <summary>The self test's stand-ins for -quest-box wizard and -quest-box-health (null: the command line's).</summary>
        public static bool? WizardForTest, BoxHealthForTest;

        private static bool Wizard => WizardForTest ?? QuestCommandLine.Box == QuestBox.Wizard;

        private QuestDragon fightDragon;      // found when first needed (the dive's SHOW)

        /// <summary>The dive phase's end move plays: no dive of it is coming (QuestDragon.DivePhaseEnding, as the HUD's dive card).</summary>
        private bool DivePhaseEnding
        {
            get
            {
                if (fightDragon == null) fightDragon = FindFirstObjectByType<QuestDragon>();
                return fightDragon != null && fightDragon.DivePhaseEnding;
            }
        }

        private void Start()
        {
            StartAmbient();
            if (events == null) events = QuestEvents.Instance;
            if (events == null) return;
            events.SpellSucceeded += OnSpellSucceeded;
            events.Victory += OnVictory;
            events.Restarting += OnRestarting;
            events.StepChanged += OnStepChanged;
            events.CodeShown += OnCodeShown;
            events.CodeChecked += OnCodeChecked;
            events.CodeDoorOpened += OnCodeDoorOpened;
            events.WardHit += OnWardHit;
            events.DragonStateChanged += OnDragonState;
            events.CarryPlaced += OnCarryPlaced;
            events.ActEnded += OnActEnded;
            events.TitleShown += OnTitleShown;
            events.TitlePlayerReady += OnTitlePlayerReady;
            events.TitleStarted += OnTitleStarted;
            events.TitleEnded += OnTitleEnded;
            events.BossHealthChanged += OnBossHealth;
            if (keypad != null) keypad.HelpGiven += OnCodeHelp;
        }

        private void OnDestroy()
        {
            if (events != null)
            {
                events.SpellSucceeded -= OnSpellSucceeded;
                events.Victory -= OnVictory;
                events.Restarting -= OnRestarting;
                events.StepChanged -= OnStepChanged;
                events.CodeShown -= OnCodeShown;
                events.CodeChecked -= OnCodeChecked;
                events.CodeDoorOpened -= OnCodeDoorOpened;
                events.WardHit -= OnWardHit;
                events.DragonStateChanged -= OnDragonState;
                events.CarryPlaced -= OnCarryPlaced;
                events.ActEnded -= OnActEnded;
                events.TitleShown -= OnTitleShown;
                events.TitlePlayerReady -= OnTitlePlayerReady;
                events.TitleStarted -= OnTitleStarted;
                events.TitleEnded -= OnTitleEnded;
                events.BossHealthChanged -= OnBossHealth;
            }
            if (keypad != null) keypad.HelpGiven -= OnCodeHelp;
            SendNow(Off);       // leaving the scene (F2, quit): never leave an LED burning
        }

        private void OnApplicationQuit()
        {
            SendNow(Off);
        }

        // ---------------------------------------------------------------- the moments (8.6)

        private void OnSpellSucceeded(QuestCast cast)
        {
            if (cast.spell == null || string.IsNullOrEmpty(cast.spell.arduinoCommand)) return;
            QuestStageEntry row = events.spells != null ? events.spells.Stage(events.Stage) : null;
            lastStage = events.Stage;
            schedule.Clear();
            lastCommand = SuccessCommand(events.spells, cast.spell, Wizard);
            if (Wizard)
            {
                // wizard_box.ino: one command, OFF a second later (Levitation: HEAL, the rising arrow).
                Add(0f, lastCommand);
                Add(wizardOffAfterSeconds, Off);
                // The dragon fight with -quest-box-health: the rune shows 1 s, then the bar as it is then (sent even when
                // unchanged: the box's SHOW BAR ends the rune; without it the rune hid the bar for the 7 s hold). A
                // quick second success clears the schedule and adds its own.
                if (BoxHealth && BossFight(events.Stage) && !deathSent) Add(wizardOffAfterSeconds, BarMarker);
                return;
            }
            // The pulses and the time they spread over are the stage row's (the crystals: FIRE six times in 7 s).
            int pulses = Mathf.Max(1, row != null ? row.arduinoPulses : 1);
            if (pulses == 1)
            {
                Add(0f, lastCommand);
                Add(offAfterSeconds, Off);
                return;
            }
            // Spread the pulses over the success time, at most one a second.
            float interval = Mathf.Min(pulseInterval, Mathf.Max(0.5f, row != null ? row.successSeconds : 2.5f) / pulses);
            float on = Mathf.Min(pulseOnSeconds, interval * 0.7f);
            for (int i = 0; i < pulses; i++)
            {
                Add(i * interval, lastCommand);
                Add(i * interval + on, Off);
            }
        }

        private void OnVictory()
        {
            // A run that ends with Act I's crystal (short; medium and full until Build 2) repeats its last command, as
            // before; after the dawn (medium, full) the box gets WIN instead (Build 2).
            if (lastStage != QuestStage.Crystal) return;
            schedule.Clear();
            if (lastCommand.Length == 0) return;
            Add(0f, lastCommand);
            Add(Wizard ? wizardOffAfterSeconds : offAfterSeconds, Off);
        }

        private void OnRestarting()
        {
            schedule.Clear();
            outbox.Clear();
            SendNow(Off);
            if (Wizard) SendNow(ShowNone);
        }

        /// <summary>
        /// A step goes live: the matrix shows the spell it needs (wizard only). Every step, since the long fight's phases
        /// change spells from step to step (the armour: zigzag, circle, ...; the rage: circle or thrust); a SHOW already on
        /// the matrix is not sent again. With -quest-box-health the boss's phases show its health instead (OnBossHealth).
        /// </summary>
        private void OnStepChanged(QuestStage stage, int step, int steps)
        {
            if (!Wizard || events.spells == null) return;
            if (BoxHealth && BossFight(stage)) return;
            QuestSpellEntry spell = events.spells.ForStep(stage, step);
            if (spell != null && !string.IsNullOrEmpty(spell.showCommand)) Show(spell.showCommand);
        }

        /// <summary>
        /// The command a spell's success sends (a plain function; the self test's Box() checks it). One gesture, one spell
        /// (decision 48): the spell's own command, except Levitation on the wizard box, which is HEAL (the table's
        /// healCommand: green, the arrow rises), because wizard_box.ino draws SHIELD as the circle rune, which is the
        /// Shield's. On the basic box Levitation keeps its SHIELD (the blue LED). "" for no spell.
        /// </summary>
        public static string SuccessCommand(QuestSpellTable t, QuestSpellEntry s, bool wizard)
        {
            if (s == null) return "";
            if (wizard && s.spell == QuestSpell.Levitation)
                return t != null && !string.IsNullOrEmpty(t.healCommand) ? t.healCommand : QuestStageRows.HealCommand;
            return s.arduinoCommand ?? "";
        }

        // ---------------------------------------------------------------- the boss's health on the matrix (phase 3)

        /// <summary>
        /// -quest-box-health (the laptop's launchers pass it): during the long fight the matrix's resting display is the
        /// dragon's health, SHOW BAR n (n = 0..8 columns lit). Off without the switch. The team's sketch (WizardBox2/3,
        /// today's wizard_box.ino) knows SHOW BAR; an older sketch answers "Unknown command" (harmless).
        /// </summary>
        public static bool BoxHealth => BoxHealthForTest ?? System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-quest-box-health") >= 0;

        /// <summary>The bar's command for a health: "SHOW BAR n" (a plain function).</summary>
        public static string BarCommand(float health) => "SHOW BAR " + HealthColumns(health).ToString(CultureInfo.InvariantCulture);

        /// <summary>The matrix's columns for a health (1 -> 8, a sliver of health -> 1, dead -> 0): a plain function.</summary>
        public static int HealthColumns(float health) => health <= 0f ? 0 : Mathf.Clamp(Mathf.CeilToInt(health * 8f - 0.001f), 1, 8);

        private bool BossFight(QuestStage stage)
        {
            QuestStageEntry row = events.spells != null ? events.spells.Stage(stage) : null;
            return row != null && row.usesDragon && row.act >= 3;
        }

        private void OnBossHealth(float health)
        {
            if (!Wizard || !BoxHealth || events == null || !BossFight(events.Stage) || deathSent) return;
            // A success's rune is showing (its bar step waits, at most wizardOffAfterSeconds): that step sends the health
            // of its moment (this hit's, or the slash's rebound 0.5 s after the cast).
            if (BarStepWaiting()) return;
            Show(BarCommand(health));
        }

        private bool BarStepWaiting()
        {
            foreach (Step step in schedule)
                if (step.command == BarMarker) return true;
            return false;
        }

        /// <summary>
        /// The bar after a fight's rune (BarMarker, wizard, -quest-box-health): the health of this moment, sent even when
        /// the matrix showed it before the rune; null (nothing) after the death or outside the fight.
        /// </summary>
        private string BarNow()
        {
            if (deathSent || events == null || !BossFight(events.Stage)) return null;
            return BarCommand(events.BossHealth);
        }

        /// <summary>The matrix's resting display (wizard): not sent again when it already shows it.</summary>
        private void Show(string command)
        {
            if (command == lastShow) return;
            lastShow = command;
            Add(0f, command);
        }

        /// <summary>The code shows: four blinking slots, "type now" (wizard, with a keypad).</summary>
        private void OnCodeShown(string code)
        {
            if (!Wizard || keypad == null || keypad.Mode == "none" || events.spells == null) return;
            lastShow = "";
            Add(0f, string.Format(events.spells.codeShowCommand, "____"));
        }

        private void OnCodeChecked(bool right, int wrongCodes)
        {
            if (!Wizard || events.spells == null) return;
            Add(0f, right ? events.spells.codeRightCommand : events.spells.codeWrongCommand);
            if (!right) return;
            // The right code's OPEN (24 Nov: its own effect, no longer Levitation's HEAL; the team's sketch plays 2 s of
            // gold and a 1 s fade) is put out openSeconds (3 s) later (12.3.6: OFF within 3 s), even when the door opens
            // only on the player's arrival; the door's opening then clears the matrix (SHOW NONE), not before that.
            Add(openSeconds, Off);
            healOffAt = Time.unscaledTime + openSeconds;
        }

        /// <summary>The help at the code door: the matrix cycles the digits (wizard).</summary>
        private void OnCodeHelp()
        {
            if (!Wizard || events.spells == null || events.Code.Length == 0) return;
            lastShow = "";
            // After the wrong code's HIT (same frame): the box's SHOW CODE would cut its red double flash to a blip.
            Add(helpAfterSeconds, string.Format(events.spells.codeShowCommand, events.Code));
        }

        private void OnCodeDoorOpened(string how)
        {
            if (!Wizard) return;
            // After a right code the OFF is already on its way (openSeconds after the OPEN); otherwise (the operator's
            // skip) send it here. The SHOW NONE waits for the OPEN's end too: the box's SHOW also ends the OPEN.
            float now = Time.unscaledTime;
            if (now > healOffAt + 3f) Add(doorOffSeconds, Off);
            Add(DoorShowNoneDelay(now, healOffAt, doorOffSeconds), ShowNone);
            lastShow = ShowNone;
        }

        /// <summary>When the open door's SHOW NONE goes (a plain function): doorOffSeconds after it opens, not before the right code's OFF.</summary>
        public static float DoorShowNoneDelay(float now, float healOffAt, float doorOffSeconds)
        {
            return Mathf.Max(doorOffSeconds, healOffAt - now);
        }

        /// <summary>
        /// The key turns in the lock (4.2): Levitation's success command again (SuccessCommand: HEAL on the wizard box,
        /// SHIELD on the basic box), OFF; then the matrix clears (wizard). The plank's placing sends nothing (as today).
        /// </summary>
        private void OnCarryPlaced(QuestTarget target)
        {
            if (events.Stage != QuestStage.GateKey) return;
            QuestSpellEntry spell = events.spells != null ? events.spells.ForStep(QuestStage.GateKey, 0) : null;
            string command = SuccessCommand(events.spells, spell, Wizard);
            if (command.Length == 0) command = Wizard ? QuestStageRows.HealCommand : "SHIELD";
            Add(0f, command);
            Add(Wizard ? wizardOffAfterSeconds : offAfterSeconds, Off);
            if (Wizard)
            {
                Add(wizardOffAfterSeconds, ShowNone);
                lastShow = ShowNone;
            }
        }

        /// <summary>The dawn (5.5, ActEnded(3) with the quest over): WIN (wizard); on the basic box FIRE, SHIELD, LIGHT twice round, then OFF.</summary>
        private void OnActEnded(int act, bool questGoesOn)
        {
            if (act != 3 || questGoesOn) return;
            schedule.Clear();
            if (Wizard)
            {
                Add(0f, events.spells != null ? events.spells.winCommand : QuestStageRows.WinCommand);
                lastShow = "";       // WIN clears the resting display when it ends
                return;
            }
            string[] chase = { "FIRE", "SHIELD", "LIGHT", "FIRE", "SHIELD", "LIGHT" };
            for (int i = 0; i < chase.Length; i++) Add(i * dawnStepSeconds, chase[i]);
            Add(chase.Length * dawnStepSeconds, Off);
        }

        /// <summary>Fire or a blow on the ward: HIT (wizard; FIRE would read as an Ignite on the basic box).</summary>
        private void OnWardHit(string by, int count, bool shown)
        {
            if (Wizard && events.spells != null) Add(0f, events.spells.hitCommand);
        }

        private void OnDragonState(QuestDragonState state)
        {
            if (state == QuestDragonState.Fleeing && Wizard)
            {
                Add(0f, ShowNone);
                lastShow = ShowNone;
            }
            // The dive's SHOW FIRE comes as the dragon takes off (5.3), before its target goes live. Not with
            // -quest-box-health: the boss's phases show its health bar instead (another SHOW would clear it). Not when the
            // dive phase is already over (the fight plan: a skip there with the rage off takes off into the gatehouse veer).
            if (state == QuestDragonState.TakingOff && Wizard && !BoxHealth && events.Stage == QuestStage.DragonDive && events.spells != null && !DivePhaseEnding)
            {
                QuestSpellEntry spell = events.spells.ForStep(QuestStage.DragonDive, 0);
                if (spell != null && !string.IsNullOrEmpty(spell.showCommand)) Show(spell.showCommand);
            }
            // The dragon dies under the portcullis (5.4): OFF (wizard: and SHOW NONE).
            if ((state == QuestDragonState.Dying || state == QuestDragonState.Dead) && !deathSent && events.Stage != QuestStage.CorridorDragon)
            {
                deathSent = true;
                Add(0f, Off);
                if (Wizard)
                {
                    Add(0f, ShowNone);
                    lastShow = ShowNone;
                }
            }
        }

        // ---------------------------------------------------------------- the title screen

        // The title's rune circle (QuestStageRows.TitleShowCommand / TitlePulseCommand: the box's circle rune) stands
        // for "draw the circle"; it is not a spell's (decision 48: Levitation is the swipe up, its rune the arrow).

        private void OnTitleShown()
        {
            if (!Wizard) return;
            Show(QuestStageRows.TitleShowCommand);
        }

        private void OnTitlePlayerReady(bool ready)
        {
            if (!ready) return;
            Add(0f, QuestStageRows.TitlePulseCommand);
            Add(titlePulseSeconds, Off);     // back to the resting circle (wizard: OFF keeps the SHOW)
        }

        private void OnTitleStarted()
        {
            schedule.Clear();                // the pulse's OFF is not needed: the next command ends it
            if (Wizard)
            {
                Add(0f, events.spells != null ? events.spells.winCommand : QuestStageRows.WinCommand);
                lastShow = "";               // WIN clears the resting display when it ends
                return;
            }
            Add(0f, "LIGHT");
            Add(1f, Off);
        }

        private void OnTitleEnded()
        {
            Add(0f, Off);
            if (Wizard)
            {
                // A WIN cut short by this OFF (the operator's Enter right after the circle) never clears the matrix
                // itself: the title's circle rune would come back until the lantern's SHOW FIRE.
                Add(0f, ShowNone);
                lastShow = ShowNone;
            }
        }

        private string ShowNone => events != null && events.spells != null ? events.spells.showNoneCommand : QuestStageRows.ShowNoneCommand;

        // ---------------------------------------------------------------- sending

        private void Add(float delay, string command)
        {
            var step = new Step { at = Time.unscaledTime + delay, command = command };
            // Keep the schedule in time order (most adds come in order; a later one may come before an earlier OFF).
            int i = schedule.Count;
            while (i > 0 && schedule[i - 1].at > step.at) i--;
            schedule.Insert(i, step);
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            WatchLink(now);
            Due(now);
            UpdateAmbient(now);
            outbox.maxPerSecond = maxPerSecond;
            outbox.Pump(now, SendCommand, sendBg ?? (sendBg = SendBg));
        }

        /// <summary>The steps due at 'now' go to the outbox in order; the fight's bar step becomes the bar of this moment.</summary>
        private void Due(float now)
        {
            while (schedule.Count > 0 && schedule[0].at <= now)
            {
                string command = schedule[0].command;
                schedule.RemoveAt(0);
                if (command == BarMarker)
                {
                    command = BarNow();
                    if (command == null) continue;
                    lastShow = command;
                }
                outbox.Enqueue(command);
            }
        }

        /// <summary>
        /// The schedule from 'now' as "+0.50 SHOW CODE 4721 | +1.00 OFF" (a step already due "+0.00"; the fight's bar
        /// step "(bar)"): the self test's view.
        /// </summary>
        public string ScheduleText(float now)
        {
            var parts = new List<string>(schedule.Count);
            foreach (Step step in schedule)
                parts.Add(string.Format(CultureInfo.InvariantCulture, "+{0:0.00} {1}", Mathf.Max(0f, step.at - now), step.command == BarMarker ? "(bar)" : step.command));
            return string.Join(" | ", parts);
        }

        /// <summary>The commands waiting in the outbox, in order ("OFF | SHOW BAR 5"): the self test's view.</summary>
        public string OutboxText => string.Join(" | ", outbox.WaitingCommands());

        private bool linkWasUp;

        /// <summary>
        /// The box plugged back in (ArduinoLink reconnects by itself, 12.4): the matrix lost its resting display, so it
        /// is sent again (wizard): at the code door SHOW CODE ____ (or the digits once the help came) while a keypad is
        /// used, otherwise the last SHOW. (Polish, 22 Nov: the matrix stayed blank until the next stage's SHOW.)
        /// </summary>
        private void WatchLink(float now)
        {
            ArduinoLink link = ArduinoLink.Instance;
            bool up = link != null && link.IsConnected;
            bool back = up && !linkWasUp;
            linkWasUp = up;
            if (back) lastBg = NoBg;          // a fresh board rests dark: the next sample sends its colour again
            if (!back || !Wizard || events == null || events.spells == null) return;
            if (keypad != null && keypad.Active && QuestCommandLine.Keypad == QuestKeypadMode.On && events.Code.Length > 0)
            {
                string show = string.Format(events.spells.codeShowCommand, keypad.HelpShown ? events.Code : "____");
                Debug.Log("[Quest] arduino: the box is connected, " + show + " again");
                lastShow = "";
                Add(0.3f, show);
                return;
            }
            if (string.IsNullOrEmpty(lastShow)) return;
            Debug.Log("[Quest] arduino: the box is connected, " + lastShow + " again");
            Add(0.3f, lastShow);
        }

        private static readonly Action<string> SendCommand = SendNow;
        private Action<string> sendBg;

        private static void SendNow(string command)
        {
            Debug.Log("[Quest] arduino " + command);
            ArduinoLink link = ArduinoLink.Instance;
            if (link != null) link.Send(command);
        }

        /// <summary>The rate rule as a plain function: how many of 'waiting' commands may go out now, with 'sentInLastSecond' already sent.</summary>
        public static int MaySend(int waiting, int sentInLastSecond, int maxPerSecond)
        {
            return Mathf.Max(0, Mathf.Min(waiting, Mathf.Max(1, maxPerSecond) - sentInLastSecond));
        }

        // ---------------------------------------------------------------- the ambient light (BG)

        /// <summary>A BG goes when some channel changed by at least this much since the last BG sent.</summary>
        public const int BgThreshold = 10;
        /// <summary>Without a change the last colour is repeated this often (the box forgets its background after 5 s).</summary>
        public const float BgRepeatSeconds = 2f;
        /// <summary>The summary line "[Quest] box ambient: BG r g b, n sent" comes at most this often.</summary>
        public const float BgLogSeconds = 10f;

        private static readonly Vector3Int NoBg = new Vector3Int(-1, -1, -1);

        // The session's (statics: the scene reloads on every restart, the box and the log go on).
        private static bool bgRefused;                 // the sketch answered "Unknown command: BG"
        private static Vector3Int lastBg = NoBg;       // the last BG sent
        private static float lastBgAt = -100f;
        private static int bgSent;
        private static float bgLogAt;
        private static bool ambientAnnounced;

        private QuestBoxAmbient ambient;
        private int ambientSample;                     // the sampler's last colour already looked at
        private Vector3Int pendingBg = NoBg;           // the colour of the BG waiting in the outbox

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        private static void ResetStatics()
        {
            ResetAmbientSession();
            WizardForTest = null;
            BoxHealthForTest = null;
        }

        /// <summary>Forgets the session's BG state: the refusal, the last BG, the count (the self test; a new player run).</summary>
        public static void ResetAmbientSession()
        {
            bgRefused = false;
            lastBg = NoBg;
            lastBgAt = -100f;
            bgSent = 0;
            bgLogAt = 0f;
            ambientAnnounced = false;
        }

        /// <summary>True once the sketch answered "Unknown command: BG ...": no BG for the rest of the session.</summary>
        public static bool AmbientRefused => bgRefused;

        /// <summary>Whether BG goes out this run: the wizard box, -quest-box-ambient not off, and the sketch has not refused it.</summary>
        public static bool AmbientOn => QuestCommandLine.BoxAmbientOn && !bgRefused;

        /// <summary>The board's answer to a BG from a sketch that does not know it: "Unknown command: BG ..." (a plain function).</summary>
        public static bool RefusesBg(string reply)
        {
            return reply != null && reply.StartsWith("Unknown command: BG", StringComparison.OrdinalIgnoreCase);
        }

        /// <summary>
        /// Whether a sampled colour should go out as a BG (a plain function): the first one, a change of at least
        /// BgThreshold on some channel since the last BG sent, or the same colour again BgRepeatSeconds after the last BG.
        /// </summary>
        public static bool WantBg(Vector3Int colour, Vector3Int last, float sinceLast)
        {
            return QuestBoxAmbient.Changed(colour, last, BgThreshold) || sinceLast >= BgRepeatSeconds;
        }

        /// <summary>
        /// Looks at the board's last answer (ArduinoLink.LastReply): "Unknown command: BG ..." stops the ambient light for
        /// the session (logged once). Returns true when it did so now.
        /// </summary>
        public bool NoteReply(string reply)
        {
            if (bgRefused || !RefusesBg(reply)) return false;
            bgRefused = true;
            outbox.DropBg();
            pendingBg = NoBg;
            Debug.Log("[Quest] box ambient off: the sketch does not know BG");
            if (ambient != null)
            {
                Destroy(ambient);
                ambient = null;
            }
            return true;
        }

        /// <summary>The BG waiting in the outbox (null when none): the self test's view.</summary>
        public string PendingBg => outbox.PendingBg;

        private void StartAmbient()
        {
            bool logEvery = QuestCommandLine.BoxAmbient == QuestBoxAmbientMode.Log;
            if (!Wizard) return;
            if (!QuestCommandLine.BoxAmbientOn)
            {
                if (!ambientAnnounced) Debug.Log("[Quest] box ambient off (-quest-box-ambient off)");
                ambientAnnounced = true;
                return;
            }
            if (bgRefused) return;
            if (!ambientAnnounced)
                Debug.Log("[Quest] box ambient on: the box's RGB LED follows the screen's colour (BG r g b; -quest-box-ambient off turns it off" +
                          (logEvery ? "; every BG logged)" : ")"));
            ambientAnnounced = true;
            ambient = gameObject.AddComponent<QuestBoxAmbient>();
        }

        private void UpdateAmbient(float now)
        {
            if (!Wizard || bgRefused) return;
            ArduinoLink link = ArduinoLink.Instance;
            if (link != null && NoteReply(link.LastReply)) return;
            if (ambient == null || !ambient.HasColour || ambient.Samples == ambientSample) return;
            ambientSample = ambient.Samples;
            Vector3Int colour = ambient.Colour;
            if (!WantBg(colour, lastBg, now - lastBgAt))
            {
                // The latest sample says the box already shows it: an older waiting BG is no longer wanted.
                outbox.DropBg();
                pendingBg = NoBg;
                return;
            }
            if (colour == pendingBg && outbox.PendingBg != null) return;
            pendingBg = colour;
            outbox.OfferBg(QuestBoxAmbient.Command(colour));
        }

        /// <summary>The outbox lets a BG go: to the link (connected or not), counted, and logged as the rule says.</summary>
        private void SendBg(string command)
        {
            float now = Time.unscaledTime;
            lastBg = pendingBg.x >= 0 ? pendingBg : lastBg;
            pendingBg = NoBg;
            lastBgAt = now;
            bgSent++;
            ArduinoLink link = ArduinoLink.Instance;
            bool up = link != null && link.IsConnected;
            if (link != null) link.Send(command);
            // The first BG and then one line every BgLogSeconds (with the sampler's cost); with "log" every BG.
            bool summary = bgSent == 1 || now >= bgLogAt;
            if (!summary && QuestCommandLine.BoxAmbient != QuestBoxAmbientMode.Log) return;
            string line = string.Format(CultureInfo.InvariantCulture, "[Quest] box ambient: {0}, {1} sent{2}", command, bgSent, up ? "" : " (no board)");
            if (summary)
            {
                bgLogAt = now + BgLogSeconds;
                if (ambient != null && ambient.Samples > 1)
                    line += string.Format(CultureInfo.InvariantCulture, "; a sample costs {0:0.000} ms of the main thread (max {1:0.000}; the first {2:0.0} with the textures), {3} samples",
                                          ambient.AverageMs, ambient.MaxMs, ambient.FirstMs, ambient.Samples);
            }
            Debug.Log(line);
        }
    }

    /// <summary>
    /// The box's outbox (a plain class, so the self test can drive it with its own clock). The game's commands go out
    /// in order, at most maxPerSecond of them in any second (QuestArduino.MaySend), exactly as before BG existed. BG,
    /// the ambient light, is the lowest priority:
    ///   only the latest BG waits (OfferBg replaces the one before);
    ///   it goes only in a Pump where no command waited and none went out;
    ///   at most one per bgInterval (0.25 s: at most 4 a second);
    ///   only while fewer than maxPerSecond commands of any kind (BG included) went out in the last second.
    /// BG never counts against the commands' own maxPerSecond, so a BG can never delay or displace a command.
    /// </summary>
    public sealed class QuestBoxOutbox
    {
        public int maxPerSecond = 8;
        public float bgInterval = QuestBoxAmbient.SampleSeconds;

        private readonly Queue<string> ready = new Queue<string>();
        private readonly Queue<float> sentAt = new Queue<float>();     // the commands of the last second
        private readonly Queue<float> bgSentAt = new Queue<float>();   // the BGs of the last second
        private float lastBgAt = float.NegativeInfinity;

        /// <summary>The BG waiting to go (null when none).</summary>
        public string PendingBg { get; private set; }

        /// <summary>The commands waiting (BG not counted).</summary>
        public int Waiting => ready.Count;

        public void Enqueue(string command) => ready.Enqueue(command);

        /// <summary>The waiting commands in order (BG not included; a copy: the self test's view).</summary>
        public string[] WaitingCommands() => ready.ToArray();

        /// <summary>The latest BG: replaces one that is still waiting.</summary>
        public void OfferBg(string command) => PendingBg = command;

        public void DropBg() => PendingBg = null;

        /// <summary>The waiting commands and BG are dropped (a restart); the last second's sends still count.</summary>
        public void Clear()
        {
            ready.Clear();
            PendingBg = null;
        }

        /// <summary>BG's rule as a plain function.</summary>
        public static bool MaySendBg(int waiting, int sentNow, int sentInLastSecond, int maxPerSecond, float sinceLastBg, float interval)
        {
            return waiting == 0 && sentNow == 0 && sentInLastSecond < Mathf.Max(1, maxPerSecond) && sinceLastBg >= interval;
        }

        /// <summary>Sends what may go out at 'now': the waiting commands first (send), then perhaps the latest BG (sendBg).</summary>
        public void Pump(float now, Action<string> send, Action<string> sendBg)
        {
            while (sentAt.Count > 0 && now - sentAt.Peek() >= 1f) sentAt.Dequeue();
            while (bgSentAt.Count > 0 && now - bgSentAt.Peek() >= 1f) bgSentAt.Dequeue();
            int may = QuestArduino.MaySend(ready.Count, sentAt.Count, maxPerSecond);
            for (int i = 0; i < may; i++)
            {
                send(ready.Dequeue());
                sentAt.Enqueue(now);
            }
            if (PendingBg == null || !MaySendBg(ready.Count, may, sentAt.Count + bgSentAt.Count, maxPerSecond, now - lastBgAt, bgInterval)) return;
            string bg = PendingBg;
            PendingBg = null;
            lastBgAt = now;
            bgSentAt.Enqueue(now);
            sendBg(bg);
        }
    }
}
