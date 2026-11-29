using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using UnityEngine;

namespace WandQuest
{
    /// <summary>What one step of a fight phase asks, a letter in a spec: b breath, s fire slash, p plate, d dive, c the chain.</summary>
    public enum QuestFightMove { Breath, Slash, Plate, Dive, Chain }

    /// <summary>
    /// How a fight phase ends, from the NEXT phase the run plays (QuestDragon.Exit.cs): down on the ground (before the
    /// armour or the rage), up in the air (before the dive), into the gatehouse (before the portcullis).
    /// </summary>
    public enum QuestFightExit { Ground, Air, Gatehouse }

    /// <summary>The health weight of each move in one phase (normalised over the phases a run plays: QuestFightPlan.Share).</summary>
    [Serializable]
    public struct QuestFightWeights
    {
        public float breath, slash, plate, dive, chain;

        public float Of(QuestFightMove move)
        {
            switch (move)
            {
                case QuestFightMove.Breath: return breath;
                case QuestFightMove.Slash: return slash;
                case QuestFightMove.Plate: return plate;
                case QuestFightMove.Dive: return dive;
                default: return chain;
            }
        }
    }

    /// <summary>One phase of the fight: its attacks in order, on or off, and its knobs.</summary>
    [Serializable]
    public class QuestFightPhase
    {
        public QuestStage stage;                 // DragonFire .. DragonPortcullis
        public bool on = true;
        [Tooltip("One letter per step, in order (\"psp\"); the rage's: its pool, shuffled once per run when 'shuffle', the last kept last.")]
        public string moves = "";
        [Tooltip("The rage only: its steps shuffled once per run (QuestDragon.ShuffleRage).")]
        public bool shuffle;
        [Tooltip("Seconds between its attacks (the row's rest).")]
        public float rest;
        [Tooltip("The rage only: each attack this much faster than the one before (times its row's timing), never faster than paceMin; 1 = none.")]
        public float pacePerStep = 1f, paceMin = 1f;
        [Tooltip("Its planned live time, for the run's time budget (the row's liveSeconds; the budget only logs).")]
        public float liveSeconds;
        public QuestFightWeights weights;

        /// <summary>Its steps.</summary>
        public int Count => moves != null ? moves.Length : 0;

        /// <summary>Its plate steps ('p').</summary>
        public int Plates
        {
            get
            {
                int n = 0;
                if (moves != null) foreach (char c in moves) if (c == 'p') n++;
                return n;
            }
        }

        /// <summary>The move of step i (clamped into range; Breath for a phase with no steps).</summary>
        public QuestFightMove Move(int i)
        {
            if (Count == 0) return QuestFightMove.Breath;
            QuestFightPlan.TryMove(moves[Mathf.Clamp(i, 0, Count - 1)], out QuestFightMove m);
            return m;
        }

        public QuestFightPhase Clone() => (QuestFightPhase)MemberwiseClone();
    }

    /// <summary>
    /// The dragon fight's plan: THE ONE PLACE TO CHANGE THE FIGHT (QUEST-README.md, "Changing the fight"; 25 Nov 2026,
    /// "make the fight logic modular so adjustments can be made easily later"). For each of the five phases its attacks
    /// in order as letters, on or off, its rest, the rage's pace and shuffle, its planned time and a health weight per
    /// attack kind; the reaction between yard phases; the dives' variants. QuestStageRows.FightRows builds the five fight
    /// rows from it (the attacks' own timing and the texts stay there), and the dragon's health shares are normalised so
    /// that they sum to 1 over the phases the run plays.
    ///
    /// Two presets: Demo() (the default since 25 Nov 2026: 7 spells since 29 Nov, 10 before) and Classic() (the long
    /// fight of 22-24 Nov: 16 spells, row for row). A run picks one, or a custom spec, with -quest-fight demo | classic | &lt;spec&gt; (Parse: one
    /// warning and the default on a bad spec, never a crash); the director logs the plan in force at boot (LogLine).
    ///
    /// The spec: items separated by commas (or '+', the same: PowerShell splits an unquoted a,b into two arguments), no
    /// spaces; a preset first (its knobs, and the phases it does not name),
    /// then phase=letters[.shuffle|.fixed] or phase=off, fire.rest=s, armour.rest=s, rage.pace=perStep[:min], react=s,
    /// variants=letters[/letters]. Letters: b breath (Shield), s fire slash (Shield), p plate (Disintegration on the
    /// chest), d dive (Ignite), c the chain (Disintegration). Examples: "classic", "demo,rage=off",
    /// "fire=b,armour=off,dive=d,rage=off", "demo,dive=off,rage=bs.fixed". The rules and their reasons are in Problems().
    ///
    /// Fire and the portcullis are never off: the arrival (its Landed raises the fight's first step, the Keeper's
    /// recorded "Raise your shield" holds it, the music's Land and the room switch belong to it) is Fire's, and the
    /// portcullis is the kill (Death, the walks to the cave, the Finale, the box's OFF). Armour, Dive and Rage can be off
    /// in any combination: each phase's end move follows the next phase played (ExitBefore; QuestDragon.Exit.cs).
    /// </summary>
    public sealed class QuestFightPlan
    {
        /// <summary>The plan of a run without -quest-fight (and of the scene build).</summary>
        public const string DefaultPreset = "demo";
        /// <summary>At most this many steps in a phase (the HUD's text cache allows 16); at most this many plate steps (the model has 4-8 plates).</summary>
        public const int MaxSteps = 8, MaxPlates = 4;
        /// <summary>The fastest rage pace the self test's 7 m rule samples (QuestStageRows.RageMinPace).</summary>
        public const float FastestPace = 0.65f;
        public const float MinReact = 2f, MaxReact = 10f, MinRest = 0.5f, MaxRest = 10f;
        /// <summary>The five fight phases, in story order.</summary>
        public static readonly QuestStage[] Stages =
        {
            QuestStage.DragonFire, QuestStage.DragonArmour, QuestStage.DragonDive, QuestStage.DragonRage, QuestStage.DragonPortcullis,
        };

        /// <summary>"demo", "classic" or "custom": by content (SameAs a preset), not by how it was written.</summary>
        public string name = DefaultPreset;
        /// <summary>The preset a spec started from (its knobs, and the phases it does not name); the canonical spec's first item.</summary>
        public string basePreset = DefaultPreset;
        /// <summary>The five phases, in Stages' order.</summary>
        public QuestFightPhase[] phases = new QuestFightPhase[0];
        /// <summary>The dragon's reaction between two yard phases (the next phase's card shows), seconds.</summary>
        public float reactSeconds = 3.5f;
        /// <summary>The dives' variants (QuestDragonFlight.DiveVariants' names, lower case): one list ("abdc": both dive phases, one
        /// run-long counter) or two ("ab/cda": the dive phase's, then the rage's, each counting from its phase's start).</summary>
        public string diveVariants = "abdc";

        // ---------------------------------------------------------------- the presets (what the team edits)

        /// <summary>
        /// The class demo's fight (the default since 25 Nov 2026): 7 spells since 29 Nov 2026 (the team asked for "like 6-7
        /// spells"; 10 before: the armour psp, the rage bsd). Two breaths; one plate (every plate shatters at once, it
        /// shrieks and takes to the air); one dive (it crash-lands in the yard); the rage's fire slash, then its leaping
        /// dive (the dive last: it veers into the gatehouse); the chain. The dive phase flies A (B on a retry); the rage's
        /// leap is C, the wings-spread sweep the long fight's gatehouse crash comes from. Same weights per kind as before,
        /// normalised over the 7 steps. The planned times (the logged budget only) follow the steps: the armour 8 s for its
        /// one plate, the rage 15 s for two attacks.
        /// </summary>
        public static QuestFightPlan Demo() => Plan("demo", 3.5f, "ab/cda",
            Phase(QuestStage.DragonFire, "bb", 2.5f, 19f, W(breath: 0.06f, slash: 0.06f)),
            Phase(QuestStage.DragonArmour, "p", 2.0f, 8f, W(plate: 0.07f)),
            Phase(QuestStage.DragonDive, "d", 4.0f, 13f, W(dive: 0.09f)),
            Phase(QuestStage.DragonRage, "sd", 1.8f, 15f, W(breath: 0.06f, slash: 0.06f, dive: 0.06f), true, QuestStageRows.RagePace, QuestStageRows.RageMinPace),
            Phase(QuestStage.DragonPortcullis, "c", 0f, 27f, W(chain: 0.13f)));

        /// <summary>
        /// The long fight (22-24 Nov 2026): 16 spells, about 110 s for the autopilot. Three breaths; three plates between
        /// two fire slashes; two dives; five rage attacks; the chain. Its weights sum to 1, so its health shares are
        /// today's exact values. -quest-fight classic.
        /// </summary>
        public static QuestFightPlan Classic() => Plan("classic", 3.5f, "abdc",
            Phase(QuestStage.DragonFire, "bbb", 2.5f, 28f, W(breath: 0.06f, slash: 0.06f)),
            Phase(QuestStage.DragonArmour, "pspsp", 2.0f, 30f, W(plate: 0.07f)),
            Phase(QuestStage.DragonDive, "dd", 4.0f, 26f, W(dive: 0.09f)),
            Phase(QuestStage.DragonRage, "bsdbd", 1.8f, 36f, W(breath: 0.06f, slash: 0.06f, dive: 0.06f), true, QuestStageRows.RagePace, QuestStageRows.RageMinPace),
            Phase(QuestStage.DragonPortcullis, "c", 0f, 27f, W(chain: 0.13f)));

        /// <summary>The preset of this name (any case; null if unknown).</summary>
        public static QuestFightPlan Preset(string presetName)
        {
            switch ((presetName ?? "").Trim().ToLowerInvariant())
            {
                case "demo": return Demo();
                case "classic": return Classic();
                default: return null;
            }
        }

        /// <summary>The default plan (DefaultPreset), a new copy each time.</summary>
        public static QuestFightPlan Default => Preset(DefaultPreset);

        /// <summary>The preset names, in order (the self test parses every one).</summary>
        public static readonly string[] PresetNames = { "demo", "classic" };

        private static QuestFightPlan Plan(string presetName, float react, string variants, params QuestFightPhase[] phases)
        {
            return new QuestFightPlan { name = presetName, basePreset = presetName, reactSeconds = react, diveVariants = variants, phases = phases };
        }

        private static QuestFightPhase Phase(QuestStage stage, string moves, float rest, float live, QuestFightWeights w,
                                             bool shuffle = false, float pace = 1f, float paceMin = 1f)
        {
            return new QuestFightPhase { stage = stage, on = true, moves = moves, rest = rest, liveSeconds = live, weights = w, shuffle = shuffle, pacePerStep = pace, paceMin = paceMin };
        }

        private static QuestFightWeights W(float breath = 0f, float slash = 0f, float plate = 0f, float dive = 0f, float chain = 0f)
        {
            return new QuestFightWeights { breath = breath, slash = slash, plate = plate, dive = dive, chain = chain };
        }

        // ---------------------------------------------------------------- letters, phases, kinds

        /// <summary>The move of a spec letter (b, s, p, d, c); false for any other.</summary>
        public static bool TryMove(char letter, out QuestFightMove move)
        {
            switch (letter)
            {
                case 'b': move = QuestFightMove.Breath; return true;
                case 's': move = QuestFightMove.Slash; return true;
                case 'p': move = QuestFightMove.Plate; return true;
                case 'd': move = QuestFightMove.Dive; return true;
                case 'c': move = QuestFightMove.Chain; return true;
                default: move = QuestFightMove.Breath; return false;
            }
        }

        /// <summary>A move's letter.</summary>
        public static char Letter(QuestFightMove move) => "bspdc"[(int)move];

        /// <summary>What the dragon sends for a move (a plate and the chain: none).</summary>
        public static QuestAttackKind AttackOf(QuestFightMove move)
        {
            switch (move)
            {
                case QuestFightMove.Breath: return QuestAttackKind.Breath;
                case QuestFightMove.Slash: return QuestAttackKind.Swipe;
                case QuestFightMove.Dive: return QuestAttackKind.Dive;
                default: return QuestAttackKind.None;
            }
        }

        /// <summary>The spell that answers a move (one gesture, one spell).</summary>
        public static QuestSpell SpellOf(QuestFightMove move)
        {
            switch (move)
            {
                case QuestFightMove.Breath:
                case QuestFightMove.Slash: return QuestSpell.Shield;
                case QuestFightMove.Dive: return QuestSpell.Ignite;
                default: return QuestSpell.Disintegration;
            }
        }

        /// <summary>A phase's key in a spec: fire, armour, dive, rage, portcullis ("" for a stage that is not a fight phase).</summary>
        public static string KeyOf(QuestStage stage)
        {
            switch (stage)
            {
                case QuestStage.DragonFire: return "fire";
                case QuestStage.DragonArmour: return "armour";
                case QuestStage.DragonDive: return "dive";
                case QuestStage.DragonRage: return "rage";
                case QuestStage.DragonPortcullis: return "portcullis";
                default: return "";
            }
        }

        /// <summary>The letters a phase may use (the targets the yard has for it: QuestLevelBuilder.Act3).</summary>
        public static string LettersOf(QuestStage stage)
        {
            switch (stage)
            {
                case QuestStage.DragonFire: return "bs";
                case QuestStage.DragonArmour: return "psb";
                case QuestStage.DragonDive: return "d";
                case QuestStage.DragonRage: return "bsd";
                case QuestStage.DragonPortcullis: return "c";
                default: return "";
            }
        }

        /// <summary>A fight phase (one of Stages).</summary>
        public static bool IsFightStage(QuestStage stage) => Array.IndexOf(Stages, stage) >= 0;

        /// <summary>The phase of a stage (null for one that is not a fight phase).</summary>
        public QuestFightPhase Phase(QuestStage stage)
        {
            if (phases == null) return null;
            foreach (QuestFightPhase p in phases) if (p != null && p.stage == stage) return p;
            return null;
        }

        /// <summary>The run plays this fight phase (false for a phase that is off, or a stage that is not one).</summary>
        public bool Plays(QuestStage stage)
        {
            QuestFightPhase p = Phase(stage);
            return p != null && p.on;
        }

        /// <summary>The list without the fight phases that are off (every other stage kept, in order).</summary>
        public QuestStage[] Played(IList<QuestStage> list)
        {
            var result = new List<QuestStage>();
            if (list != null)
                foreach (QuestStage s in list)
                    if (!IsFightStage(s) || Plays(s)) result.Add(s);
            return result.ToArray();
        }

        /// <summary>The next fight phase on after 's' in story order (Victory = none).</summary>
        public QuestStage NextPlayed(QuestStage s)
        {
            int at = Array.IndexOf(Stages, s);
            if (at < 0) return QuestStage.Victory;
            for (int i = at + 1; i < Stages.Length; i++) if (Plays(Stages[i])) return Stages[i];
            return QuestStage.Victory;
        }

        /// <summary>The steps of the phases it plays.</summary>
        public int Steps()
        {
            int n = 0;
            foreach (QuestStage s in Stages) if (Plays(s)) n += Phase(s).Count;
            return n;
        }

        /// <summary>The sum of the weights of every step of the phases it plays.</summary>
        public float TotalWeight()
        {
            float total = 0f;
            foreach (QuestStage s in Stages)
            {
                if (!Plays(s)) continue;
                QuestFightPhase p = Phase(s);
                for (int i = 0; i < p.Count; i++) total += Mathf.Max(0f, p.weights.Of(p.Move(i)));
            }
            return total;
        }

        /// <summary>
        /// A step's share of the dragon's health (its row's damage): its weight over the played phases' total, so the run's
        /// steps sum to 1. A total within 1e-4 of 1 is used as is (classic keeps its exact values). A phase that is off
        /// gets shares on the same total (its row exists, but the run never counts it).
        /// </summary>
        public float Share(QuestStage stage, int step)
        {
            QuestFightPhase p = Phase(stage);
            if (p == null || step < 0 || step >= p.Count) return 0f;
            float w = Mathf.Max(0f, p.weights.Of(p.Move(step)));
            float total = TotalWeight();
            if (total <= 1e-6f || Mathf.Abs(total - 1f) <= 1e-4f) return w;
            return w / total;
        }

        /// <summary>
        /// The dragon's health at each played phase's start, in order: QuestDragon.HealthBefore over this plan's own rows
        /// (QuestStageRows.FightRows), so the boot line's numbers are the game's own arithmetic (BossPhaseBegins).
        /// </summary>
        public float[] PhaseStarts()
        {
            QuestStageEntry[] rows = QuestStageRows.FightRows(this);
            QuestStageEntry RowOf(QuestStage s) => Array.Find(rows, r => r != null && r.stage == s);
            QuestStage[] run = Played(Stages);
            var health = new float[run.Length];
            for (int i = 0; i < run.Length; i++) health[i] = QuestDragon.HealthBefore(RowOf, run, run[i]);
            return health;
        }

        /// <summary>The table's diveOrder: "A,B,D,C" (one list) or "A,B|C,D,A" (the dive phase's | the rage's).</summary>
        public string DiveOrder
        {
            get
            {
                string[] lists = (diveVariants ?? "").Split('/');
                var parts = new List<string>();
                foreach (string list in lists)
                {
                    var names = new List<string>();
                    foreach (char c in list) names.Add(VariantName(c));
                    parts.Add(string.Join(",", names));
                }
                return string.Join("|", parts);
            }
        }

        /// <summary>The DiveVariants name of a variants letter ("A" for 'a'; the letter upper-cased if none has it).</summary>
        private static string VariantName(char letter)
        {
            foreach (QuestDragonFlight.DiveVariant v in QuestDragonFlight.DiveVariants)
                if (!string.IsNullOrEmpty(v.name) && char.ToLowerInvariant(v.name[0]) == letter && v.name.Length == 1) return v.name;
            return char.ToUpperInvariant(letter).ToString();
        }

        // ---------------------------------------------------------------- the exits (QuestDragon, the self test and Tools/b2-check.py share these rules)

        /// <summary>A phase's end move from the next phase played: before the portcullis into the gatehouse, before the dive into the air, else on the ground.</summary>
        public static QuestFightExit ExitBefore(QuestStage next)
        {
            if (next == QuestStage.DragonPortcullis) return QuestFightExit.Gatehouse;
            if (next == QuestStage.DragonDive) return QuestFightExit.Air;
            return QuestFightExit.Ground;
        }

        /// <summary>The logged word of an exit, by where the dragon is: Ground stun | crash-land; Air take-off | circle; Gatehouse take-off-veer | veer.</summary>
        public static string ExitMove(QuestFightExit exit, bool airborne)
        {
            switch (exit)
            {
                case QuestFightExit.Air: return airborne ? "circle" : "take-off";
                case QuestFightExit.Gatehouse: return airborne ? "veer" : "take-off-veer";
                default: return airborne ? "crash-land" : "stun";
            }
        }

        /// <summary>The next boss stage (usesDragon, Act III) after 'ending' in 'run' (Victory = none).</summary>
        public static QuestStage NextFightStage(QuestSpellTable table, IList<QuestStage> run, QuestStage ending)
        {
            if (table == null || run == null) return QuestStage.Victory;
            int at = -1;
            for (int i = 0; i < run.Count; i++) if (run[i] == ending) { at = i; break; }
            if (at < 0) return QuestStage.Victory;
            for (int i = at + 1; i < run.Count; i++)
            {
                QuestStageEntry r = table.Stage(run[i]);
                if (r != null && r.usesDragon && r.act >= 3) return run[i];
            }
            return QuestStage.Victory;
        }

        /// <summary>The length's list has a boss stage (the fight plays in this run: the plan line is logged).</summary>
        public static bool PlaysFight(QuestSpellTable table, QuestLength length)
        {
            if (table == null) return false;
            foreach (QuestStage s in table.StagesOf(length))
            {
                QuestStageEntry r = table.Stage(s);
                if (r != null && r.usesDragon && r.act >= 3) return true;
            }
            return false;
        }

        /// <summary>A rage of these letters has at least one order that keeps its rules (QuestDragon.RageOrderOk), its last kept last.</summary>
        public static bool HasValidRageOrder(string moves)
        {
            if (string.IsNullOrEmpty(moves)) return false;
            var head = new List<QuestAttackKind>();
            for (int i = 0; i < moves.Length - 1; i++)
            {
                TryMove(moves[i], out QuestFightMove m);
                head.Add(AttackOf(m));
            }
            TryMove(moves[moves.Length - 1], out QuestFightMove last);
            return QuestDragon.ValidRageHeads(head, AttackOf(last)).Count > 0;
        }

        // ---------------------------------------------------------------- copies, equality, the canonical spec

        /// <summary>A deep copy.</summary>
        public QuestFightPlan Copy()
        {
            var copy = (QuestFightPlan)MemberwiseClone();
            copy.phases = new QuestFightPhase[phases != null ? phases.Length : 0];
            for (int i = 0; i < copy.phases.Length; i++) copy.phases[i] = phases[i] != null ? phases[i].Clone() : null;
            return copy;
        }

        /// <summary>Equal content (every phase and knob; not the name nor the base preset).</summary>
        public bool SameAs(QuestFightPlan other)
        {
            if (other == null) return false;
            if (!Near(reactSeconds, other.reactSeconds) || (diveVariants ?? "") != (other.diveVariants ?? "")) return false;
            foreach (QuestStage s in Stages)
            {
                QuestFightPhase a = Phase(s), b = other.Phase(s);
                if (a == null || b == null) { if (a != b) return false; continue; }
                if (a.on != b.on || (a.moves ?? "") != (b.moves ?? "") || a.shuffle != b.shuffle) return false;
                if (!Near(a.rest, b.rest) || !Near(a.pacePerStep, b.pacePerStep) || !Near(a.paceMin, b.paceMin) || !Near(a.liveSeconds, b.liveSeconds)) return false;
                if (!Near(a.weights.breath, b.weights.breath) || !Near(a.weights.slash, b.weights.slash) || !Near(a.weights.plate, b.weights.plate) ||
                    !Near(a.weights.dive, b.weights.dive) || !Near(a.weights.chain, b.weights.chain)) return false;
            }
            return true;
        }

        private static bool Near(float a, float b) => Mathf.Abs(a - b) <= 1e-4f;

        /// <summary>The name by content: "demo" or "classic" when equal to that preset, else "custom".</summary>
        public string NameByContent()
        {
            foreach (string p in PresetNames) if (SameAs(Preset(p))) return p;
            return "custom";
        }

        /// <summary>
        /// The canonical spec (also the logged form): the base preset, every phase (off or its letters, the mode only
        /// when it is not the phase's default: the rage shuffles, every other phase is fixed), the variants, then every
        /// knob that differs from the base's. Parse(ToSpec()) gives an equal plan.
        /// </summary>
        public string ToSpec()
        {
            string basis = Preset(basePreset) != null ? basePreset.Trim().ToLowerInvariant() : Preset(name) != null ? name : DefaultPreset;
            QuestFightPlan b = Preset(basis);
            var sb = new StringBuilder(basis);
            foreach (QuestStage s in Stages)
            {
                QuestFightPhase p = Phase(s);
                sb.Append(',').Append(KeyOf(s)).Append('=');
                if (p == null || !p.on) { sb.Append("off"); continue; }
                sb.Append(p.moves);
                bool byDefault = s == QuestStage.DragonRage;
                if (p.shuffle != byDefault) sb.Append(p.shuffle ? ".shuffle" : ".fixed");
            }
            sb.Append(",variants=").Append(diveVariants);
            QuestFightPhase fire = Phase(QuestStage.DragonFire), armour = Phase(QuestStage.DragonArmour), rage = Phase(QuestStage.DragonRage);
            if (fire != null && !Near(fire.rest, b.Phase(QuestStage.DragonFire).rest)) sb.Append(",fire.rest=").Append(Number(fire.rest));
            if (armour != null && !Near(armour.rest, b.Phase(QuestStage.DragonArmour).rest)) sb.Append(",armour.rest=").Append(Number(armour.rest));
            QuestFightPhase br = b.Phase(QuestStage.DragonRage);
            if (rage != null && (!Near(rage.pacePerStep, br.pacePerStep) || !Near(rage.paceMin, br.paceMin)))
            {
                sb.Append(",rage.pace=").Append(Number(rage.pacePerStep));
                if (!Near(rage.pacePerStep, rage.paceMin)) sb.Append(':').Append(Number(rage.paceMin));
            }
            if (!Near(reactSeconds, b.reactSeconds)) sb.Append(",react=").Append(Number(reactSeconds));
            return sb.ToString();
        }

        private static string Number(float x) => x.ToString("0.###", CultureInfo.InvariantCulture);

        /// <summary>
        /// The boot line (the contract of Tools/b2-check.py): "[Quest] fight plan: demo (demo,fire=bb,...) steps 7 health
        /// 1.00/0.77/0.64/0.47/0.25", the health at each played phase's start.
        /// </summary>
        public string LogLine()
        {
            var health = new List<string>();
            foreach (float h in PhaseStarts()) health.Add(h.ToString("0.00", CultureInfo.InvariantCulture));
            return "[Quest] fight plan: " + name + " (" + ToSpec() + ") steps " + Steps() + " health " + string.Join("/", health);
        }

        // ---------------------------------------------------------------- the rules

        /// <summary>
        /// The plan's problems (empty = valid). Each rule has its reason:
        ///  - fire: on, 1..MaxSteps of b and s (the yard has only the noAim mouth target for it, so both are Shield, and
        ///    the Keeper's recorded "Raise your shield" always fits; the arrival is Fire's);
        ///  - armour: off, or 1..MaxSteps of p, s and b, the first and the last a plate, at most MaxPlates plates (the FX's
        ///    plate groups are the plate steps, 4-8 plates per model; the last plays "its last plates shatter"; a slash
        ///    first would get the first card's aim hint wrong);
        ///  - dive: off, or 1..MaxSteps of d (the stage has only the head target; a non-dive step while it circles would
        ///    never land);
        ///  - rage: off, or 1..MaxSteps of b, s and d; with a dive, the last is a dive; shuffled with 3 or more steps, at
        ///    least one order keeps the rage's rules (no repeat, no dive first; QuestDragon.ValidRageHeads);
        ///  - portcullis: on, exactly c (the kill);
        ///  - only the rage shuffles, only the rage has a pace;
        ///  - variants: one list or two (dive/rage), each 1..MaxSteps known names, each with an 'a' (a dive that starts
        ///    from the circle always skips to the list's on-circle variant, and A is the only one);
        ///  - react 2-10 s; the yard phases' rest 0.5-10 s; FastestPace &lt;= paceMin &lt;= pacePerStep &lt;= 1 (a faster pace
        ///    flies paths the self test's 7 m rule never sampled).
        /// </summary>
        public List<string> Problems()
        {
            var problems = new List<string>();
            if (phases == null || phases.Length != Stages.Length)
            {
                problems.Add("the plan needs its five phases");
                if (phases == null) return problems;
            }
            foreach (QuestStage s in Stages)
            {
                QuestFightPhase p = Phase(s);
                string key = KeyOf(s);
                if (p == null) { problems.Add(key + ": missing"); continue; }
                if (!p.on)
                {
                    if (s == QuestStage.DragonFire || s == QuestStage.DragonPortcullis) problems.Add(key + ": cannot be off");
                    continue;
                }
                string m = p.moves ?? "";
                if (m.Length == 0) { problems.Add(key + ": no steps (off is " + key + "=off)"); continue; }
                if (m.Length > MaxSteps) problems.Add(key + ": " + m.Length + " steps (at most " + MaxSteps + ")");
                string allowed = LettersOf(s);
                foreach (char c in m)
                    if (allowed.IndexOf(c) < 0) { problems.Add(key + ": '" + c + "' is not a move of the " + key + " (" + string.Join(", ", allowed.ToCharArray()) + ")"); break; }
                if (p.shuffle && s != QuestStage.DragonRage) problems.Add(key + ": only the rage shuffles");
                if (s != QuestStage.DragonRage && (!Near(p.pacePerStep, 1f) || !Near(p.paceMin, 1f))) problems.Add(key + ": only the rage has a pace");
                if (s != QuestStage.DragonPortcullis && (p.rest < MinRest || p.rest > MaxRest))
                    problems.Add(key + ": rest " + Number(p.rest) + " s (" + Number(MinRest) + "-" + Number(MaxRest) + ")");
                if (p.liveSeconds < 0f) problems.Add(key + ": a negative live time");
                if (p.weights.breath < 0f || p.weights.slash < 0f || p.weights.plate < 0f || p.weights.dive < 0f || p.weights.chain < 0f)
                    problems.Add(key + ": a negative health weight");
                switch (s)
                {
                    case QuestStage.DragonArmour:
                        if (m[0] != 'p' || m[m.Length - 1] != 'p') problems.Add("armour: the first and the last step must be plates (p)");
                        if (p.Plates > MaxPlates) problems.Add("armour: " + p.Plates + " plates (at most " + MaxPlates + ")");
                        break;
                    case QuestStage.DragonRage:
                        if (m.IndexOf('d') >= 0 && m[m.Length - 1] != 'd') problems.Add("rage: with a dive, the last attack must be a dive (it veers into the gatehouse)");
                        else if (p.shuffle && m.Length >= 3 && LettersOk(m, allowed) && !HasValidRageOrder(m))
                            problems.Add("rage: no order of '" + m + "' keeps the rules (no attack twice in a row, no dive first; use .fixed for an order as written)");
                        if (p.paceMin < FastestPace - 1e-4f || p.paceMin > p.pacePerStep + 1e-4f || p.pacePerStep > 1f + 1e-4f)
                            problems.Add("rage: pace " + Number(p.pacePerStep) + ":" + Number(p.paceMin) + " (" + Number(FastestPace) + " <= min <= per step <= 1)");
                        break;
                    case QuestStage.DragonPortcullis:
                        if (m != "c") problems.Add("portcullis: exactly one chain (c)");
                        break;
                }
            }
            if (reactSeconds < MinReact || reactSeconds > MaxReact) problems.Add("react " + Number(reactSeconds) + " s (" + Number(MinReact) + "-" + Number(MaxReact) + ")");
            string[] lists = (diveVariants ?? "").Split('/');
            if (lists.Length > 2) problems.Add("variants: one list, or two (dive/rage)");
            foreach (string list in lists)
            {
                if (list.Length == 0 || list.Length > MaxSteps) { problems.Add("variants: each list has 1-" + MaxSteps + " letters"); continue; }
                bool known = true;
                foreach (char c in list) known &= KnownVariant(c);
                if (!known) problems.Add("variants: '" + list + "' has a letter that is not a dive (" + VariantLetters() + ")");
                else if (list.IndexOf('a') < 0) problems.Add("variants: '" + list + "' has no a (a dive from the circle always takes A)");
            }
            return problems;
        }

        private static bool LettersOk(string moves, string allowed)
        {
            foreach (char c in moves) if (allowed.IndexOf(c) < 0) return false;
            return true;
        }

        private static bool KnownVariant(char letter)
        {
            foreach (QuestDragonFlight.DiveVariant v in QuestDragonFlight.DiveVariants)
                if (!string.IsNullOrEmpty(v.name) && v.name.Length == 1 && char.ToLowerInvariant(v.name[0]) == letter) return true;
            return false;
        }

        private static string VariantLetters()
        {
            var letters = new List<string>();
            foreach (QuestDragonFlight.DiveVariant v in QuestDragonFlight.DiveVariants) letters.Add(v.name.ToLowerInvariant());
            return string.Join(", ", letters);
        }

        // ---------------------------------------------------------------- the spec

        /// <summary>
        /// Reads a spec (the -quest-fight value; see the class's summary). Never null, never throws: "" gives the default
        /// with no problem; any problem gives the default plan (never a partial one) and the list of problems.
        /// </summary>
        public static QuestFightPlan Parse(string spec, out List<string> problems)
        {
            problems = new List<string>();
            try
            {
                QuestFightPlan plan = Read(spec, problems);
                if (plan != null && problems.Count == 0)
                {
                    problems.AddRange(plan.Problems());
                    if (problems.Count == 0)
                    {
                        plan.name = plan.NameByContent();
                        return plan;
                    }
                }
            }
            catch (Exception e)
            {
                problems.Add("the spec could not be read (" + e.GetType().Name + ": " + e.Message + ")");
            }
            if (problems.Count == 0) problems.Add("the spec could not be read");
            return Default;
        }

        private const string AllowedCharacters = "abcdefghijklmnopqrstuvwxyz0123456789,.:=_+/-";

        private static QuestFightPlan Read(string spec, List<string> problems)
        {
            string text = (spec ?? "").Trim().ToLowerInvariant();
            if (text.Length == 0) return Default;
            var bad = new List<string>();
            foreach (char c in text)
                if (AllowedCharacters.IndexOf(c) < 0 && !bad.Contains(c == ' ' ? "space" : "'" + c + "'")) bad.Add(c == ' ' ? "space" : "'" + c + "'");
            if (bad.Count > 0)
            {
                problems.Add(string.Join(" ", bad) + " not allowed (letters, digits and , . : = _ + / - only, no spaces)");
                return null;
            }
            // Items are separated by commas, or by '+' (PowerShell reads an unquoted a,b as two arguments: demo+rage=off).
            string[] items = text.Split(',', '+');
            string basis = DefaultPreset;
            int first = 0;
            if (Preset(items[0]) != null)
            {
                basis = items[0];
                first = 1;
            }
            QuestFightPlan b = Preset(basis);
            QuestFightPlan plan = b.Copy();
            plan.basePreset = basis;
            var seen = new HashSet<string>();
            for (int i = first; i < items.Length; i++)
            {
                string item = items[i];
                if (item.Length == 0) { problems.Add("an empty item (two separators in a row, or one at an end)"); continue; }
                if (Preset(item) != null) { problems.Add("the preset '" + item + "' must come first"); continue; }
                int eq = item.IndexOf('=');
                if (eq <= 0) { problems.Add("'" + item + "' is neither a preset nor key=value"); continue; }
                string key = item.Substring(0, eq).Replace("armor", "armour"), value = item.Substring(eq + 1);
                if (!seen.Add(key)) { problems.Add("'" + key + "' is given twice"); continue; }
                QuestStage stage = StageOfKey(key);
                if (stage != QuestStage.Victory)
                {
                    ReadPhase(plan, b, stage, value, problems);
                    continue;
                }
                switch (key)
                {
                    case "fire.rest":
                    case "armour.rest":
                        if (ReadNumber(key, value, problems, out float rest)) plan.Phase(StageOfKey(key.Substring(0, key.IndexOf('.')))).rest = rest;
                        break;
                    case "rage.pace":
                    {
                        string[] parts = value.Split(':');
                        if (parts.Length > 2) { problems.Add("rage.pace: perStep[:min]"); break; }
                        if (!ReadNumber(key, parts[0], problems, out float perStep)) break;
                        float min = perStep;
                        if (parts.Length == 2 && !ReadNumber(key, parts[1], problems, out min)) break;
                        QuestFightPhase rage = plan.Phase(QuestStage.DragonRage);
                        rage.pacePerStep = perStep;
                        rage.paceMin = min;
                        break;
                    }
                    case "react":
                        if (ReadNumber(key, value, problems, out float react)) plan.reactSeconds = react;
                        break;
                    case "variants":
                        if (value.Length == 0) problems.Add("variants: no letters");
                        else plan.diveVariants = value;
                        break;
                    default:
                    {
                        int dot = key.IndexOf('.');
                        if (dot > 0 && StageOfKey(key.Substring(0, dot)) != QuestStage.Victory)
                            problems.Add("'" + key + "': only fire.rest, armour.rest and rage.pace can be set (the self test samples no other)");
                        else
                            problems.Add("unknown key '" + key + "'");
                        break;
                    }
                }
            }
            return plan;
        }

        /// <summary>The fight phase of a spec key (armor too); Victory for any other key.</summary>
        private static QuestStage StageOfKey(string key)
        {
            switch (key)
            {
                case "fire": return QuestStage.DragonFire;
                case "armour":
                case "armor": return QuestStage.DragonArmour;
                case "dive": return QuestStage.DragonDive;
                case "rage": return QuestStage.DragonRage;
                case "portcullis": return QuestStage.DragonPortcullis;
                default: return QuestStage.Victory;
            }
        }

        private static void ReadPhase(QuestFightPlan plan, QuestFightPlan basis, QuestStage stage, string value, List<string> problems)
        {
            string key = KeyOf(stage);
            QuestFightPhase p = plan.Phase(stage), b = basis.Phase(stage);
            if (value == "off")
            {
                p.on = false;
                return;
            }
            string letters = value, mode = null;
            int dot = value.IndexOf('.');
            if (dot >= 0)
            {
                letters = value.Substring(0, dot);
                mode = value.Substring(dot + 1);
            }
            if (mode != null && mode != "shuffle" && mode != "fixed") { problems.Add(key + ": unknown mode '" + mode + "' (shuffle or fixed)"); return; }
            if (letters.Length == 0) { problems.Add(key + ": no letters"); return; }
            string allowed = LettersOf(stage);
            foreach (char c in letters)
                if (allowed.IndexOf(c) < 0)
                {
                    problems.Add(key + ": '" + c + "' is not a move of the " + key + " (" + string.Join(", ", allowed.ToCharArray()) + ")");
                    return;
                }
            p.on = true;
            p.moves = letters;
            p.shuffle = mode == null ? stage == QuestStage.DragonRage : mode == "shuffle";
            // Its planned time follows its steps (the base's per step); only logged (the run budget).
            p.liveSeconds = b.Count > 0 ? b.liveSeconds * letters.Length / b.Count : b.liveSeconds;
        }

        private static bool ReadNumber(string key, string text, List<string> problems, out float value)
        {
            if (float.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value) && !float.IsNaN(value) && !float.IsInfinity(value)) return true;
            problems.Add(key + ": '" + text + "' is not a number");
            return false;
        }
    }
}
