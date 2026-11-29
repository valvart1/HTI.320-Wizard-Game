using System;
using System.Collections.Generic;
using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// One story spell: the gesture that casts it, its name and words, its colour and its Arduino commands.
    /// What a stage asks for (its target, objective, timing) is in the stage rows (QuestStageEntry), so one spell
    /// can serve several stages.
    /// </summary>
    [Serializable]
    public class QuestSpellEntry
    {
        public QuestSpell spell;
        [Tooltip("WandInput's gesture name: thrust, circle, zigzag, swipe_up (kinect/PROTOCOL.md); swipe_side once trained.")]
        public string gesture;
        public string displayName;       // "Ignira": the name the player sees (the HUD card, the hints); logs use the QuestSpell value
        public string gestureLabel;      // "thrust the wand forward"
        [Tooltip("Command for the team's Arduino on success: FIRE (red), SHIELD (blue) or LIGHT (yellow; violet on the RGB LED).")]
        public string arduinoCommand;
        [Tooltip("The matrix's resting symbol while a stage needs this spell (with -quest-box wizard): SHOW FIRE, SHOW SHIELD, ...")]
        public string showCommand;
        [Tooltip("Colour of the spell's effects, HUD icon and wand ribbon.")]
        public Tint tint;

        /// <summary>The spell's glyph in the arena's rune atlas (ArenaAssets.RuneCell), -1 if the gesture is unknown.</summary>
        public int GlyphCell => ArenaAssets.SpellGlyph(gesture);
    }

    /// <summary>One required cast inside a stage: the young dragon's stage has two steps (two fireballs turned back).</summary>
    [Serializable]
    public class QuestStepEntry
    {
        [Tooltip("The story spell this step needs (None: no cast, the code door).")]
        public QuestSpell spell;
        [Tooltip("The target as the HUD names it: \"Put the ring on the {targetName}, then ...\".")]
        public string targetName;
        [Tooltip("The objective line of the HUD's card while this step is live.")]
        public string objective;
        [Tooltip("A Shade step: which enemy (QuestEnemy moves it).")]
        public QuestEnemyKind enemy;
        [Tooltip("An attack step: what the dragon sends (QuestDragon).")]
        public QuestAttackKind attack;
        [Tooltip("A Shade: seconds from its start to its halt line at full speed.")]
        public float secondsToHalt;
        [Tooltip("The boss fight (phase 3): the share of the dragon's health (1 = all of it) this step's success takes. The fight's steps sum to 1 over the phases the run plays (normalised by QuestFightPlan); 0 = no damage (a fire slash thrown back onto its armour).")]
        public float damage;
    }

    /// <summary>
    /// How much help a stuck player gets, and when (QUEST-SPEC-ACTS-2-3.md 2.2): by time at the stage (seconds,
    /// counted while someone is there) and by misses on the current step; the level is whichever gives more.
    /// A time below 0 means that level never comes by time (QuestDirector.HelpAt). The two flags are not levels:
    /// they switch on one effect of a level from the start, and the ladder runs as usual beside them.
    /// </summary>
    [Serializable]
    public class QuestHelpSet
    {
        [Tooltip("Seconds for Hint, AimAnywhere, AnyCast and the step solving itself; below 0 = never by time. THE PLAYER DOES IT (21 Nov 2026): AnyCast and solving are Never in every row.")]
        public float hintSeconds, aimAnywhereSeconds, anyCastSeconds, solveSeconds;
        [Tooltip("Misses on a step for Hint, AimAnywhere and AnyCast (in that order); empty = help by time only; -1 = that level never comes by misses.")]
        public int[] missThresholds = new int[0];
        [Tooltip("A near miss (cast_fail whose best match is the needed gesture) counts from the first cast (the level stays as the ladder says).")]
        public bool nearMissFromStart;
        [Tooltip("The aim counts anywhere on the screen from the start (the level, and with it the Hint's pulse, stays as the ladder says).")]
        public bool aimAnywhereFromStart;
    }

    /// <summary>
    /// The dragon clip key times the game reads (QUEST-SPEC-ACTS-2-3.md 6.2), in seconds on the clip, and the
    /// model's size and speed for the stage. QuestDragon times everything on the clip (normalized time times the
    /// clip's length), so an Animator speed moves nothing out of step. QuestDragonCheck compares these with
    /// Dragon.clips.json (one frame of tolerance).
    /// </summary>
    [Serializable]
    public class QuestDragonTimes
    {
        [Tooltip("The model's scale at this stage (the young dragon 0.35) and the fallback if it does not fit the corridor (0.31). " +
                 "The scene build picks one per model (QuestDragonCheck) and stores it as the model's localScale under QuestLevel.smallDragon: " +
                 "that is the size to show. QuestDragon never scales (QuestDragonModel).")]
        public float scale = 1f, fallbackScale = 1f;
        [Tooltip("The Animator's speed (the young dragon 1.15: a lighter, quicker animal).")]
        public float animatorSpeed = 1f;
        public float takeOffAirborneAt = 0.85f;
        public float landTouchdownAt = 1.0f;
        public float breathInhaleTo = 1.0f, breathFireFrom = 1.2f, breathFireTo = 3.2f;
        public float fireballLaunchAt = 0.55f;
        public float roarFrom = 0.6f, roarTo = 2.3f;
        public float hitImpactAt = 0f, hitRecoilAt = 0.13f;
        public float crashImpactAt = 0.5f, crashRestAt = 1.9f;
        public float deathStillFrom = 3.1f;
    }

    /// <summary>
    /// One stage's row in the stage table: what the stage is, where it is played, its steps and every number its
    /// rules use. The code defaults are in QuestStageRows.cs (the one contract file the INTEGRATOR may change);
    /// the scene build writes them into the asset every time.
    /// </summary>
    [Serializable]
    public class QuestStageEntry
    {
        public QuestStage stage;
        [Tooltip("1 The Temple, 2 The Ascent, 3 The Dragon.")]
        public int act = 1;
        public QuestStageKind kind;
        [Tooltip("The required casts, in order (one for most stages).")]
        public QuestStepEntry[] steps = new QuestStepEntry[0];
        [Tooltip("The camera station (index into QuestLevel.stations) where the stage is played.")]
        public int station;
        [Tooltip("The station of the push-in when the run's victory follows this stage (Act I's crystal 4, the dawn 11); -1 = none.")]
        public int victoryStation = -1;

        [Tooltip("Seconds from the last step's success until the game moves on (the effect plays out in this time).")]
        public float successSeconds = 2.5f;
        [Tooltip("A reaction after the success (between boss phases, at least 5 s); a cast in it is kept.")]
        public float reactSeconds;
        [Tooltip("A carry: from the carried object placed until the game moves on (the plank settles 1.2 s; the key turns 0.6 s and the gate opens 2.5 s).")]
        public float placedSeconds;
        [Tooltip("How many times the spell's command goes to the Arduino on success (the LED and buzzer pulse).")]
        public int arduinoPulses = 1;
        [Tooltip("The stage's planned live time, for the run's time budget (2.9).")]
        public float liveSeconds;

        [Header("Help (2.2); a time below 0 = never by time")]
        public float hintSeconds = 20f;
        public float aimAnywhereSeconds = 45f;
        public float anyCastSeconds = 75f;
        public float solveSeconds = 105f;
        [Tooltip("Misses on a step for Hint, AimAnywhere and AnyCast; empty = help by time only (Act I in short); -1 = never by misses.")]
        public int[] missThresholds = new int[0];
        public bool nearMissFromStart;
        public bool aimAnywhereFromStart;
        [Tooltip("The help the short length uses instead (only the sanctum crystal: today's numbers, so gate step 6 holds).")]
        public bool hasShortHelp;
        public QuestHelpSet shortHelp = new QuestHelpSet();
        [Tooltip("The player may leave the Kinect's view in this stage (the code door): no 45 s restart, no new-player reset.")]
        public bool awayOk;
        [Tooltip("The target goes live only once the player has been present and tracked for 1 s, when the stage before it in the run let the player leave " +
                 "(awayOk: the chasm after the code door). In short the chasm goes live as today (QuestDirector.WaitsForPlayer).")]
        public bool waitForPlayer;
        [Tooltip("Shown after a step solved by the help.")]
        public string helpedText = "";
        [Tooltip("An attack or a Shade stage: the ward stands this far before the station's camera, level with it (QuestLevel.WardPoint): " +
                 "the Shield's disc forms there, fire and blows land on it.")]
        public float wardMetres = 1.5f;

        [Header("Endings (3.5, 5.6)")]
        [Tooltip("Act I's crystal in medium and full: the vision forms this long after the success (its burst and ActEnded(1, true) at successSeconds).")]
        public float endingVisionAt;
        [Tooltip("...and the walk up (path 8) begins this long after the success.")]
        public float endingWalkAt;
        [Tooltip("The final crystal: from ActEnded(3) (at successSeconds) to Victory and RunFinished (the dawn's push-in, director phase Outro).")]
        public float outroSeconds;

        [Header("Attack (2.4)")]
        [Tooltip("The whole wind-up (the clip's lead-in included), and at the Hint speed.")]
        public float windUp, slowWindUp;
        [Tooltip("From launch to landing (a fireball's flight, the breath's fire, the dive), and at the Hint speed.")]
        public float flight, slowFlight;
        public float rest = 2.5f, holdMax = 2.5f, keepBefore = 1.5f, keptDelay = 0.5f;
        public bool firstAtHintSpeed = true;
        [Tooltip("A fireball turned back flies back to the dragon in this time (0.6 s), then GetHit.")]
        public float reboundSeconds;
        [Tooltip("The breath: unanswered, its flames reach the ward this long before the fire stops (0.6 s); until then the stream holds 1 m short of the ward.")]
        public float landsBeforeFireEnds;
        [Tooltip("No point of the dragon's mesh nearer to the camera than this (the young dragon 6 m).")]
        public float nearestMetres = 7f;
        [Tooltip("The dive: seconds it circles before the wind-up, and how much of that a cast is Busy.")]
        public float circleSeconds, busyCircleSeconds;
        [Tooltip("The fight's rage (phase 3): each attack this much faster than the one before (times its row's timing), never faster than paceMin; 1 = none (QuestFightPlan).")]
        public float pacePerStep = 1f, paceMin = 1f;
        [Tooltip("The fight's rage: its steps shuffled once per run, the last kept last (QuestDragon.ShuffleRage).")]
        public bool shuffle;
        [Tooltip("The stage plays the dragon (the young one in Act I, the boss in Act III).")]
        public bool usesDragon;
        public QuestDragonTimes dragon = new QuestDragonTimes();

        [Header("Portcullis (5.4)")]
        [Tooltip("The portcullis' bottom rail at rest on the shoulders, metres above the floor.")]
        public float portcullisRestHeight;
        [Tooltip("One heave of the pinned dragon, seconds.")]
        public float heaveSeconds;

        [Header("Code door (3.2)")]
        public int codeDigits;
        [Tooltip("The help after this many seconds; codeSelfOpenSeconds and noKeypadSeconds are not used (THE PLAYER DOES IT: the door never opens by itself; Never in the row).")]
        public float codeHelpSeconds, codeSelfOpenSeconds, noKeypadSeconds;
        public int codeHelpWrong;

        /// <summary>How many required casts the stage has (0 for the code door).</summary>
        public int StepCount => kind == QuestStageKind.Code ? 0 : steps.Length;

        /// <summary>A step (clamped into range; null if the row has none).</summary>
        public QuestStepEntry Step(int step)
        {
            if (steps == null || steps.Length == 0) return null;
            return steps[Mathf.Clamp(step, 0, steps.Length - 1)];
        }

        /// <summary>The help numbers for a length: the row's, or shortHelp in short when the row has its own.</summary>
        public QuestHelpSet Help(QuestLength length)
        {
            if (length == QuestLength.Short && hasShortHelp && shortHelp != null) return shortHelp;
            return new QuestHelpSet
            {
                hintSeconds = hintSeconds, aimAnywhereSeconds = aimAnywhereSeconds, anyCastSeconds = anyCastSeconds, solveSeconds = solveSeconds,
                missThresholds = missThresholds ?? new int[0], nearMissFromStart = nearMissFromStart, aimAnywhereFromStart = aimAnywhereFromStart,
            };
        }
    }

    /// <summary>One enemy's rules (the Shades of the full length, 5.7).</summary>
    [Serializable]
    public class QuestEnemyEntry
    {
        public QuestEnemyKind kind;
        [Tooltip("It never comes nearer to the camera than this (metres).")]
        public float haltMetres = 4f;
        [Tooltip("The ward stands this far before the camera.")]
        public float wardMetres = 1.5f;
        [Tooltip("Each miss multiplies its speed by this (half, then a quarter).")]
        public float slowPerMiss = 0.5f;
        public float flinchMetres = 1.5f, recoilMetres = 2f;
        [Tooltip("It strikes only after this long without a cast result and with the wand still.")]
        public float strikeStillSeconds = 4f;
        [Tooltip("At most this many strikes before the next cast result.")]
        public int maxStrikes = 2;
        public float firstHoldSeconds = 5f;
        [Tooltip("Ignite burns it to ash in this time; the next comes on after the beat.")]
        public float burnSeconds = 1.2f, beatSeconds = 2.5f;
        public float aimRadius = 0.9f;
        public float rimPower = 2.5f, rimStrength = 1f;
    }

    /// <summary>
    /// The quest's table (Assets/Quest/Settings/QuestSpells.asset): the story spells (which gesture is which
    /// spell: Ignite, Levitation, Disintegration, Shield, one gesture each, decision 48), the stage table, the enemy
    /// rows and the table-level values. The scene build rewrites all of it from the code defaults in
    /// QuestStageRows.cs on every build (the spells too, since 23 Nov: tuning is an edit there and a rebuild, with no
    /// logic change). The switch of the Shield to a sideways swipe is the Shield entry's gesture,
    /// QuestStageRows.ShieldGesture.
    /// </summary>
    [CreateAssetMenu(menuName = "Wizard Quest/Spell Table")]
    public class QuestSpellTable : ScriptableObject
    {
        [Tooltip("The story spells, in this order: Ignite, Levitation, Disintegration, Shield: one gesture each. Written by the scene build from QuestStageRows.Spells() (do not edit here).")]
        public QuestSpellEntry[] spells = QuestStageRows.Spells();

        [Header("Written by the scene build from QuestStageRows.cs (do not edit here)")]
        public QuestStageEntry[] stages = QuestStageRows.Stages();
        public QuestEnemyEntry[] enemies = QuestStageRows.Enemies();
        public QuestStage[] shortStages = QuestStageRows.ShortStages();
        public QuestStage[] mediumStages = QuestStageRows.MediumStages();
        public QuestStage[] fullStages = QuestStageRows.FullStages();
        [Tooltip("The run's time budget (2.9): once a run is this far behind its plan, or has this many misses, the operator gets a log line (THE PLAYER DOES IT: nothing else changes).")]
        public float budgetBehindSeconds = QuestStageRows.BudgetBehindSeconds;
        public int budgetMisses = QuestStageRows.BudgetMisses;
        [Tooltip("Was: the quick rules' factor on the new stages' help times. 1 now (the budget only logs).")]
        public float budgetHelpFactor = QuestStageRows.BudgetHelpFactor;
        public string healCommand = QuestStageRows.HealCommand;
        public string winCommand = QuestStageRows.WinCommand;
        public string hitCommand = QuestStageRows.HitCommand;
        public string showNoneCommand = QuestStageRows.ShowNoneCommand;
        [Tooltip("{0} = four characters: ____ when the code shows, the digits as the help.")]
        public string codeShowCommand = QuestStageRows.CodeShowCommand;
        public string codeWrongCommand = QuestStageRows.CodeWrongCommand;
        public string codeRightCommand = QuestStageRows.CodeRightCommand;
        [Tooltip("The end screen counts at most this many ward hits per stage (the log keeps every one).")]
        public int wardHitsShownPerStage = QuestStageRows.WardHitsShownPerStage;
        [Tooltip("The keypad's operator key: ## restarts when the second key comes within this many seconds (outside the code door). ** no longer skips (players touch the box); Enter on the computer is the operator's skip.")]
        public float keypadDoubleSeconds = QuestStageRows.KeypadDoubleSeconds;
        [Tooltip("The HUD shows \"lower your wand\" only in rests at least this long; in shorter ones (between fireballs) \"Keep your wand ready\".")]
        public float lowerWandRestSeconds = QuestStageRows.LowerWandRestSeconds;
        [Tooltip("The fight plan its fight rows were built from (QuestFightPlan.ToSpec), written by the scene build. Empty = unknown (an asset older than the field): the director then rebuilds the fight rows on the run's copy.")]
        public string fightPlan = "";
        [Tooltip("The dives' variants in turn (QuestDragonFlight.DiveVariants' names): \"A,B,D,C\" (both dive phases, one counter) or \"A,B|C,D,A\" (the dive phase's | the rage's). Empty = DiveVariants' own order.")]
        public string diveOrder = "";

        /// <summary>The stage's row (null for Victory, or a stage the table lacks).</summary>
        public QuestStageEntry Stage(QuestStage stage)
        {
            if (stages == null) return null;
            foreach (QuestStageEntry row in stages)
                if (row != null && row.stage == stage) return row;
            return null;
        }

        /// <summary>The spell the stage's first step needs (null for Victory and the code door).</summary>
        public QuestSpellEntry ForStage(QuestStage stage)
        {
            return ForStep(stage, 0);
        }

        /// <summary>The spell a step of a stage needs (null if none).</summary>
        public QuestSpellEntry ForStep(QuestStage stage, int step)
        {
            QuestStepEntry entry = Stage(stage)?.Step(step);
            return entry != null && entry.spell != QuestSpell.None ? For(entry.spell) : null;
        }

        /// <summary>
        /// The spell of a gesture (one gesture, one spell; null for a gesture no spell has): it names a stray cast.
        /// Whether a cast is right is decided by the step's spell (QuestDirector.Judge), not by this.
        /// </summary>
        public QuestSpellEntry ForGesture(string gesture)
        {
            foreach (QuestSpellEntry entry in spells)
                if (string.Equals(entry.gesture, gesture, StringComparison.OrdinalIgnoreCase)) return entry;
            return null;
        }

        public QuestSpellEntry For(QuestSpell spell)
        {
            foreach (QuestSpellEntry entry in spells)
                if (entry.spell == spell) return entry;
            return null;
        }

        /// <summary>The stages of a length, in the order they are played.</summary>
        public QuestStage[] StagesOf(QuestLength length)
        {
            QuestStage[] list = length == QuestLength.Short ? shortStages : length == QuestLength.Medium ? mediumStages : fullStages;
            return list ?? new QuestStage[0];
        }

        /// <summary>Every stage that some length plays, each once, in the full length's order.</summary>
        public List<QuestStage> AllRunStages()
        {
            var all = new List<QuestStage>();
            foreach (QuestLength length in new[] { QuestLength.Full, QuestLength.Medium, QuestLength.Short })
                foreach (QuestStage stage in StagesOf(length))
                    if (!all.Contains(stage)) all.Add(stage);
            return all;
        }
    }
}
