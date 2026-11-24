using System.Collections.Generic;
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
    ///                         circle rune stays the Shield's), OFF after wizardOffAfterSeconds
    ///     the code door       SHOW CODE ____ when the code shows (with a keypad), HIT for a wrong code, HEAL for the
    ///                         right one (typed on the box or the keyboard; OFF a second later), SHOW CODE dddd as the
    ///                         help; when it opens SHOW NONE (and OFF when no code was typed: the operator's skip)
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
    ///     started        wizard: WIN (3 s, then it clears the matrix); basic: LIGHT, OFF a second later
    ///     ended          OFF: the quest starts dark (the lantern's SHOW FIRE follows with its stage)
    /// Every command is logged as "[Quest] arduino &lt;command&gt;" when it goes out, connected or not, so a log proves
    /// Unity's side; never more than maxPerSecond go out in a second (the link holds at most 8 waiting).
    /// ArduinoLink.Instance may be missing or not connected; Send then does nothing.
    /// </summary>
    public class QuestArduino : MonoBehaviour
    {
        private const string Off = "OFF";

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
        [Tooltip("The code door's OFF and SHOW NONE come this long after it opens (the right code's HEAL plays first).")]
        public float doorOffSeconds = 1f;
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
        private readonly Queue<string> ready = new Queue<string>();
        private readonly Queue<float> sentAt = new Queue<float>();
        private string lastCommand = "";
        private string lastShow = "";                           // the matrix's resting display last sent (wizard)
        private QuestStage lastStage = QuestStage.Lantern;     // the stage of the last success
        private bool deathSent;
        private float healOffAt = -100f;                       // when the right code's OFF goes out (wizard)

        private static bool Wizard => QuestCommandLine.Box == QuestBox.Wizard;

        private void Start()
        {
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
            ready.Clear();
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
        /// -quest-box-health: during the long fight the matrix's resting display is the dragon's health, SHOW BAR n
        /// (n = 0..8 columns lit). Off by default: today's wizard_box.ino does not know SHOW BAR (it would answer
        /// "Unknown command"); kinect/arduino/wizard_box/PROPOSED-show-bar.patch adds it for the hardware team.
        /// </summary>
        public static bool BoxHealth => System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-quest-box-health") >= 0;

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
            Show("SHOW BAR " + HealthColumns(health).ToString(System.Globalization.CultureInfo.InvariantCulture));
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
            // The right code's HEAL is put out a second later (12.3.6: OFF within 3 s), even when the door opens only
            // on the player's arrival; the door's opening then clears the matrix (SHOW NONE) only.
            Add(wizardOffAfterSeconds, Off);
            healOffAt = Time.unscaledTime + wizardOffAfterSeconds;
        }

        /// <summary>The help at the code door: the matrix cycles the digits (wizard).</summary>
        private void OnCodeHelp()
        {
            if (!Wizard || events.spells == null || events.Code.Length == 0) return;
            lastShow = "";
            Add(0f, string.Format(events.spells.codeShowCommand, events.Code));
        }

        private void OnCodeDoorOpened(string how)
        {
            if (!Wizard) return;
            // After a right code the OFF is already on its way (1 s after the HEAL); otherwise (the operator's skip) send it here.
            if (Time.unscaledTime > healOffAt + 3f) Add(doorOffSeconds, Off);
            Add(doorOffSeconds, ShowNone);
            lastShow = ShowNone;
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
            // -quest-box-health: the boss's phases show its health bar instead (another SHOW would clear it).
            if (state == QuestDragonState.TakingOff && Wizard && !BoxHealth && events.Stage == QuestStage.DragonDive && events.spells != null)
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
            while (schedule.Count > 0 && schedule[0].at <= now)
            {
                ready.Enqueue(schedule[0].command);
                schedule.RemoveAt(0);
            }
            while (sentAt.Count > 0 && now - sentAt.Peek() >= 1f) sentAt.Dequeue();
            while (ready.Count > 0 && sentAt.Count < Mathf.Max(1, maxPerSecond))
            {
                SendNow(ready.Dequeue());
                sentAt.Enqueue(now);
            }
        }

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
    }
}
