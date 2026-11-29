using System;
using System.Collections.Generic;
using System.Globalization;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The long fight's bookkeeping (phase 3, 22 Nov 2026: "a real fight with the dragon, more than 2 hits, like 2-3
    /// minutes of real gameplay"). QuestDragon.Boss.cs plays the moves; this part keeps the numbers:
    ///  - its HEALTH, 1 to 0 (QuestEvents.RaiseBossHealth): each step's success takes the step's damage
    ///    (QuestStepEntry.damage; the fight's steps sum to 1), so the bar falls with every hit; at the start of each
    ///    phase it is 1 less the damage of every boss step before that phase in the run's length.
    ///  - the player's WARD, 1 to 0 (QuestEvents.RaiseWard): an attack that lands (a breath on the ward, a fire slash,
    ///    a dive's rake) costs QuestStageRows.WardPerHit. At 0 the ward breaks: the player is knocked back (FX), no attack
    ///    begins for KnockbackSeconds, then the CURRENT PHASE starts again (QuestDirector.RestartBossPhase: step 0, the
    ///    phase's stats as they were) with the dragon's health of the phase's start and the ward whole. Never game over;
    ///    the attack after it comes at the Hint speed. The ward is whole again at each phase's start.
    ///  - the RAGE's order: its attacks (the fight plan's: breath, slash, dive; QuestFightPlan) are shuffled once per run
    ///    in Awake (before anything reads the row) when its row says so, the last always kept last (a dive when it has
    ///    one) and no attack twice in a row; -quest-rage-order b,s,d,b,d picks one (testing). Its pace: from its row
    ///    (pacePerStep, at least paceMin: the plan's), its timing borrowed from its own phase's row (AttackRow), at the
    ///    Hint speed after a miss.
    ///  - which TARGET a step aims at: a stage has one target per kind (the noAim DragonBreath for a breath or a slash,
    ///    DragonChest for a plate, DragonHead for a dive); at each StageChanged and StepChanged the dragon sets their
    ///    QuestTarget.step so that level.TargetFor(stage, step) gives the live step's kind, and points the aim at it.
    /// </summary>
    public partial class QuestDragon
    {
        /// <summary>The dragon's health now (1 whole, 0 dead); the same as QuestEvents.BossHealth during the fight.</summary>
        public float Health => health;

        /// <summary>The player's ward now (1 whole, 0 broken).</summary>
        public float WardStrength => wardLevel;

        /// <summary>True while the player is knocked back (the ward broke): no attack begins, the phase starts again after it.</summary>
        public bool KnockedBack => knockback;

        /// <summary>True once the boss stage's last step is answered (or skipped): the dragon plays the phase's end.</summary>
        public bool PhaseOver => phaseDone;

        /// <summary>The boss stage whose moves are under way: it changes only when the next phase begins (BeginBoss),
        /// after the reaction, while QuestEvents.Stage changes as the reaction starts.</summary>
        public QuestStage FightStage => bossStage;

        /// <summary>The live step of the boss's stage (0 = the first).</summary>
        public int FightStep => fightStep;

        /// <summary>What the live step of the boss's stage answers (None for a plate or the portcullis).</summary>
        public QuestAttackKind StepAttack
        {
            get
            {
                QuestStepEntry e = row != null ? row.Step(fightStep) : null;
                return e != null ? e.attack : QuestAttackKind.None;
            }
        }

        private float health = 1f, wardLevel = 1f, phaseHealth = 1f;
        private int fightStep;
        private bool knockback, fightStarted;
        private float knockbackAt;

        private QuestSpellTable Table => events != null ? events.spells : null;

        // ---------------------------------------------------------------- plain functions (the self test checks them)

        /// <summary>The share of the dragon's health a stage's steps take, from its first step through 'step' (inclusive).</summary>
        public static float DamageThrough(QuestStageEntry stageRow, int step)
        {
            if (stageRow == null || stageRow.steps == null) return 0f;
            float sum = 0f;
            for (int i = 0; i <= step && i < stageRow.steps.Length; i++)
                if (stageRow.steps[i] != null) sum += Mathf.Max(0f, stageRow.steps[i].damage);
            return sum;
        }

        /// <summary>The dragon's health when 'stage' begins: 1 less every step's damage of the boss stages before it in 'run'.</summary>
        public static float HealthBefore(QuestSpellTable table, IList<QuestStage> run, QuestStage stage)
        {
            if (table == null || run == null) return 1f;
            return HealthBefore(table.Stage, run, stage);
        }

        /// <summary>The same with the rows from 'rowOf' (QuestFightPlan.PhaseStarts: the boot line's numbers are this arithmetic).</summary>
        public static float HealthBefore(Func<QuestStage, QuestStageEntry> rowOf, IList<QuestStage> run, QuestStage stage)
        {
            if (rowOf == null || run == null) return 1f;
            float spent = 0f;
            foreach (QuestStage s in run)
            {
                if (s == stage) break;
                QuestStageEntry r = rowOf(s);
                if (r == null || !r.usesDragon || r.act < 3) continue;
                spent += DamageThrough(r, r.steps.Length - 1);
            }
            return Mathf.Clamp01(1f - spent);
        }

        /// <summary>The rage's pace at a step (0-based): 'perStep' to the power of the step, never below 'min' (1 = its phase row's timing).</summary>
        public static float RagePaceAt(int step, float perStep, float min)
        {
            return Mathf.Max(Mathf.Clamp(min, 0.1f, 1f), Mathf.Pow(Mathf.Clamp(perStep, 0.1f, 1f), Mathf.Max(0, step)));
        }

        /// <summary>
        /// The rage's order (a plain function): the attacks of 'pool' with the last one (a dive) kept last and the rest
        /// shuffled by 'random' so that no attack comes twice in a row (and the one before the last is not a dive). The
        /// first attack is never a dive either (it has just landed). After 64 random tries that all break a rule (a pool
        /// with few valid orders), one of the valid orders (ValidRageHeads) at random; the last try if there is none.
        /// </summary>
        public static QuestAttackKind[] RageOrder(IList<QuestAttackKind> pool, System.Random random)
        {
            int n = pool != null ? pool.Count : 0;
            var result = new QuestAttackKind[n];
            if (n == 0) return result;
            for (int i = 0; i < n; i++) result[i] = pool[i];
            if (n < 3) return result;
            // The last stays; shuffle the first n-1 until the rules hold (a few tries at most for five).
            var head = new List<QuestAttackKind>();
            for (int i = 0; i < n - 1; i++) head.Add(pool[i]);
            bool ok = false;
            for (int attempt = 0; attempt < 64 && !ok; attempt++)
            {
                for (int i = head.Count - 1; i > 0; i--)
                {
                    int j = random.Next(i + 1);
                    (head[i], head[j]) = (head[j], head[i]);
                }
                ok = RageOrderOk(head, pool[n - 1]);
            }
            if (!ok)
            {
                List<QuestAttackKind[]> valid = ValidRageHeads(head, pool[n - 1]);
                if (valid.Count > 0)
                {
                    QuestAttackKind[] pick = valid[random.Next(valid.Count)];
                    for (int i = 0; i < head.Count; i++) head[i] = pick[i];
                }
            }
            for (int i = 0; i < head.Count; i++) result[i] = head[i];
            return result;
        }

        /// <summary>
        /// Every distinct order of the head's attacks (its multiset) that keeps the rage's rules against 'last'
        /// (RageOrderOk), in a fixed order (breath, slash, dive first). The fight plan refuses a shuffled rage with none
        /// (QuestFightPlan.HasValidRageOrder); RageOrder falls back on it. At most 7 attacks (QuestFightPlan.MaxSteps - 1).
        /// </summary>
        public static List<QuestAttackKind[]> ValidRageHeads(IList<QuestAttackKind> head, QuestAttackKind last)
        {
            var result = new List<QuestAttackKind[]>();
            if (head == null) return result;
            var kinds = new List<QuestAttackKind> { QuestAttackKind.Breath, QuestAttackKind.Swipe, QuestAttackKind.Dive };
            foreach (QuestAttackKind k in head) if (!kinds.Contains(k)) kinds.Add(k);
            var counts = new int[kinds.Count];
            foreach (QuestAttackKind k in head) counts[kinds.IndexOf(k)]++;
            var current = new QuestAttackKind[head.Count];
            void Fill(int at)
            {
                if (at == current.Length)
                {
                    if (RageOrderOk(current, last)) result.Add((QuestAttackKind[])current.Clone());
                    return;
                }
                for (int k = 0; k < kinds.Count; k++)
                {
                    if (counts[k] == 0) continue;
                    QuestAttackKind kind = kinds[k];
                    if (at == 0 && kind == QuestAttackKind.Dive) continue;              // never a dive first
                    if (at > 0 && current[at - 1] == kind) continue;                    // never twice in a row
                    counts[k]--;
                    current[at] = kind;
                    Fill(at + 1);
                    counts[k]++;
                }
            }
            Fill(0);
            return result;
        }

        /// <summary>The rules of a rage order (without its last): no repeat in a row, no dive first, none before the last when the last is a dive.</summary>
        public static bool RageOrderOk(IList<QuestAttackKind> head, QuestAttackKind last)
        {
            if (head == null || head.Count == 0) return true;
            if (head[0] == QuestAttackKind.Dive) return false;
            for (int i = 1; i < head.Count; i++) if (head[i] == head[i - 1]) return false;
            return head[head.Count - 1] != last;
        }

        /// <summary>The target a step of a boss stage aims at by its kind: the head for a dive, the chest for a plate, else the noAim mouth (a breath, a slash).</summary>
        public static string TargetIdFor(QuestAttackKind kind)
        {
            switch (kind)
            {
                case QuestAttackKind.Dive: return QuestNames.DragonHead;
                case QuestAttackKind.None: return QuestNames.DragonChest;
                default: return QuestNames.DragonBreath;
            }
        }

        /// <summary>
        /// Sets the steps of a stage's targets so that level.TargetFor(stage, step) gives the one for 'kind' (a plain
        /// function on the targets: the chosen one gets 'step', the others -1). False when the stage has none of that id.
        /// </summary>
        public static bool RouteTargets(IList<QuestTarget> targets, int step, QuestAttackKind kind)
        {
            if (targets == null || targets.Count == 0) return false;
            string id = TargetIdFor(kind);
            QuestTarget pick = null;
            foreach (QuestTarget t in targets) if (t != null && t.id == id) { pick = t; break; }
            if (pick == null) return false;
            foreach (QuestTarget t in targets) if (t != null) t.step = t == pick ? step : -1;
            return true;
        }

        // ---------------------------------------------------------------- the rage's order (once per run)

        private void Awake()
        {
            ShuffleRage();
        }

        /// <summary>
        /// The rage's steps in this run's order (Awake: before the HUD, the autopilot or the Arduino read the row; after
        /// the director applied the fight plan, -20): shuffled when its row says so (QuestFightPlan), any count. Only when
        /// this run plays the rage (a short run, or a plan with the rage off: no order, no line).
        /// </summary>
        private void ShuffleRage()
        {
            QuestSpellTable table = events != null ? events.spells : (QuestEvents.Instance != null ? QuestEvents.Instance.spells : null);
            QuestStageEntry rage = table != null ? table.Stage(QuestStage.DragonRage) : null;
            if (rage == null || rage.steps == null || rage.steps.Length == 0) return;
#if UNITY_EDITOR
            // Never in the editor's asset: the editor keeps the row's order (a player's table is its own copy in memory).
            if (UnityEditor.AssetDatabase.Contains(table)) { Debug.Log("[Quest] rage order (editor): " + OrderLine(rage)); return; }
#endif
            // Logged only when this run plays the rage: a short run has no dragon, and its gate allows no extra [Quest] lines.
            if (Array.IndexOf(table.StagesOf(QuestRun.Next), QuestStage.DragonRage) < 0) return;
            var pool = new List<QuestAttackKind>();
            foreach (QuestStepEntry e in rage.steps) if (e != null) pool.Add(e.attack);
            QuestAttackKind[] order = ForcedRageOrder(pool) ?? (rage.shuffle ? RageOrder(pool, new System.Random(Environment.TickCount)) : pool.ToArray());
            // Whole entries are permuted (each keeps its texts and its damage): for each kind in the order, the next unused
            // entry of that kind, else the first of that kind, else the entry at that place.
            var used = new bool[rage.steps.Length];
            var steps = new List<QuestStepEntry>();
            for (int i = 0; i < order.Length; i++)
            {
                QuestStepEntry src = null;
                for (int j = 0; j < rage.steps.Length && src == null; j++)
                    if (!used[j] && rage.steps[j] != null && rage.steps[j].attack == order[i]) { used[j] = true; src = rage.steps[j]; }
                for (int j = 0; j < rage.steps.Length && src == null; j++)
                    if (rage.steps[j] != null && rage.steps[j].attack == order[i]) src = rage.steps[j];
                if (src == null && i < rage.steps.Length) src = rage.steps[i];
                if (src == null) continue;
                steps.Add(new QuestStepEntry
                {
                    spell = src.spell, targetName = src.targetName, objective = src.objective, enemy = src.enemy, attack = src.attack,
                    secondsToHalt = src.secondsToHalt, damage = src.damage,
                });
            }
            rage.steps = steps.ToArray();
            Debug.Log("[Quest] rage order: " + OrderLine(rage));
        }

        /// <summary>
        /// -quest-rage-order b,s,d,b,d (breath, swipe/slash, dive; testing): this order for the rage, if it has as many
        /// attacks as the plan's rage (-quest-fight demo,rage=sbd.fixed is the general way to fix an order).
        /// </summary>
        private static QuestAttackKind[] ForcedRageOrder(IList<QuestAttackKind> pool)
        {
            int count = pool != null ? pool.Count : 0;
            string[] args = Environment.GetCommandLineArgs();
            int at = Array.IndexOf(args, "-quest-rage-order");
            if (at < 0 || at + 1 >= args.Length) return null;
            string[] parts = args[at + 1].Split(',');
            if (parts.Length != count) { Debug.LogWarning("[Quest] -quest-rage-order needs " + count + " attacks: ignored"); return null; }
            var order = new QuestAttackKind[count];
            for (int i = 0; i < count; i++)
            {
                switch (parts[i].Trim().ToLowerInvariant())
                {
                    case "b": case "breath": order[i] = QuestAttackKind.Breath; break;
                    case "s": case "swipe": case "slash": order[i] = QuestAttackKind.Swipe; break;
                    case "d": case "dive": order[i] = QuestAttackKind.Dive; break;
                    default: Debug.LogWarning("[Quest] -quest-rage-order: unknown attack '" + parts[i] + "': ignored"); return null;
                }
            }
            if (order[count - 1] != QuestAttackKind.Dive && pool.Contains(QuestAttackKind.Dive))
                Debug.LogWarning("[Quest] -quest-rage-order: the last attack is not a dive (it will still crash into the gatehouse)");
            return order;
        }

        private static string OrderLine(QuestStageEntry rage)
        {
            var names = new List<string>();
            foreach (QuestStepEntry e in rage.steps) names.Add(e != null ? e.attack.ToString() : "?");
            return string.Join(", ", names);
        }

        // ---------------------------------------------------------------- the phases and the steps

        /// <summary>
        /// A boss phase's stage begins (its breather starts): the ward whole again, its first target; the health only at
        /// the fight's first stage. The old phase's last answer can still be pending here (a kept or early answer is
        /// turned back after the stage changes): its PhaseEnd takes the old phase's health and row, so phaseHealth is
        /// set when the new phase's moves begin (BossPhaseBegins), not here.
        /// </summary>
        private void OnBossStageChanged(QuestStage s)
        {
            QuestSpellTable table = Table;
            QuestStageEntry r = table != null ? table.Stage(s) : null;
            if (r == null || !r.usesDragon || r.act < 3) return;
            if (!fightStarted)
            {
                phaseHealth = HealthBefore(table, table.StagesOf(QuestRun.Length), s);
                health = phaseHealth;
                events.RaiseBossHealth(health);
            }
            fightStarted = true;
            if (r.kind == QuestStageKind.Attack)
            {
                wardLevel = 1f;
                events.RaiseWard(wardLevel);
                RouteFor(s, r, 0);
            }
        }

        /// <summary>BeginBoss: the phase's own start (its moves begin): the director keeps the phase's stats for a restart.</summary>
        private void BossPhaseBegins(QuestStage s, QuestStageEntry r)
        {
            phaseHealth = HealthBefore(Table, Table != null ? Table.StagesOf(QuestRun.Length) : null, s);
            // Normally the old phase's PhaseEnd has already left the health here (no change, no line). If the operator's
            // Enter in the reaction cancelled a still pending last answer, its PhaseEnd never comes: the bar catches up now.
            SetHealth(phaseHealth);
            if (r.kind != QuestStageKind.Attack) return;
            RouteFor(s, r, 0);
            if (director != null) director.SnapshotBossPhase();
        }

        /// <summary>A step of the boss's attack stage went live: what it answers, and the target it aims at.</summary>
        private void FightStepLive(int step)
        {
            fightStep = step;
            Kind = StepAttack;
            // The attack before it is over (its hit or its landing raised Rested): nothing is answered yet.
            if (!AnswerPending) { Answered = false; answerLast = false; }
            RouteFor(bossStage, row, step);
            QuestAim aim = director != null ? director.aim : null;
            if (aim != null && director.Phase == QuestPhase.Window) aim.SetTarget(level.TargetFor(bossStage, step));
        }

        private void RouteFor(QuestStage s, QuestStageEntry r, int step)
        {
            if (level == null || r == null) return;
            QuestStepEntry e = r.Step(step);
            RouteTargets(level.TargetsFor(s), step, e != null ? e.attack : QuestAttackKind.None);
        }

        /// <summary>The row whose timing an attack takes (the rage borrows its phases'): the breath the fire's, the slash the armour's, the dive the dive's.</summary>
        private QuestStageEntry AttackRow(QuestAttackKind kind)
        {
            QuestSpellTable table = Table;
            QuestStageEntry r = null;
            if (table != null)
            {
                switch (kind)
                {
                    case QuestAttackKind.Breath: r = table.Stage(QuestStage.DragonFire); break;
                    case QuestAttackKind.Swipe: r = table.Stage(QuestStage.DragonArmour); break;
                    case QuestAttackKind.Dive: r = table.Stage(QuestStage.DragonDive); break;
                }
            }
            return r ?? row;
        }

        /// <summary>The pace at the live step, from its row (the fight plan's: the rage's pacePerStep and paceMin; 1 in the other phases).</summary>
        private float Pace => row != null && row.pacePerStep > 0f ? RagePaceAt(fightStep, row.pacePerStep, row.paceMin) : 1f;

        /// <summary>What the step after the live one answers (None after the last): after a dive's flare it drops back to
        /// the ground for a ground attack, else it veers off and climbs to dive again.</summary>
        private QuestAttackKind NextStepAttack => row != null && fightStep + 1 < row.StepCount && row.steps[fightStep + 1] != null
            ? row.steps[fightStep + 1].attack : QuestAttackKind.None;

        /// <summary>An attack's wind-up: at the Hint speed the row's slow one, else the row's times the pace.</summary>
        private float AttackWindUp(QuestStageEntry t, bool slow) => slow ? QuestAttackTiming.WindUpSeconds(t, true) : QuestAttackTiming.WindUpSeconds(t, false) * Pace;

        /// <summary>An attack's flight (the fire, the slash, the dive): at the Hint speed the row's slow one, else the row's times the pace.</summary>
        private float AttackFlight(QuestStageEntry t, bool slow) => slow ? QuestAttackTiming.FlightSeconds(t, true) : QuestAttackTiming.FlightSeconds(t, false) * Pace;

        /// <summary>The rest before the next attack: the stage row's, times the pace.</summary>
        private float RestSeconds => (row != null ? row.rest : 2.5f) * Pace;

        /// <summary>The rage's leap to the back of its circle, times the pace (at least 1.4 s).</summary>
        private float LeapSeconds => Mathf.Max(1.4f, leapSeconds * Pace);

        // ---------------------------------------------------------------- health

        /// <summary>The live step's hit: the health falls to the phase's start less its steps' damage through this one.</summary>
        private void TakeHit() => TakeHitThrough(fightStep);

        private void TakeHitThrough(int step)
        {
            SetHealth(phaseHealth - DamageThrough(row, step));
        }

        private void SetHealth(float value)
        {
            value = Mathf.Clamp01(value);
            if (Mathf.Abs(value - health) < 0.0005f) return;
            health = value;
            if (events != null) events.RaiseBossHealth(health);
        }

        // ---------------------------------------------------------------- the ward and the knockback

        /// <summary>An attack landed on the player's ward: it weakens; at 0 it breaks (the knockback, then the phase again).</summary>
        private void WardStruck(float now)
        {
            if (knockback || phaseDone || !bossActive) return;
            wardLevel = Mathf.Max(0f, wardLevel - QuestStageRows.WardPerHit);
            events.RaiseWard(wardLevel);
            if (wardLevel > 0.001f) return;
            knockback = true;
            knockbackAt = now;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] dragon: the ward breaks: the player is knocked back, {0} starts again in {1:0.0} s",
                                    bossStage, QuestStageRows.KnockbackSeconds));
            // On the ground it roars over the fallen wizard.
            if (move == Move.Grounded) Play("Roar", 1f, 0.25f, true, 0f);
        }

        /// <summary>Every frame (UpdateBoss): the knockback's end, a timed Rested.</summary>
        private void UpdateFight(float now)
        {
            if (now >= restedAt)
            {
                restedAt = float.PositiveInfinity;
                restedPending = true;
                RaiseRested();
            }
            if (knockback && now - knockbackAt >= QuestStageRows.KnockbackSeconds) RestartPhase(now);
        }

        /// <summary>The knockback is over: the current phase starts again (step 0, the phase's health, the ward whole).</summary>
        private void RestartPhase(float now)
        {
            knockback = false;
            Debug.Log("[Quest] dragon: " + bossStage + " starts again (the ward is whole again)");
            afterMiss = true;            // its first attack after the knockback comes at the Hint speed
            wardLevel = 1f;
            restedPending = false;
            restedAt = float.PositiveInfinity;
            if (director != null) director.RestartBossPhase();     // StepChanged(stage, 0): FightStepLive(0)
            else fightStep = 0;
            SetHealth(phaseHealth);
            events.RaiseWard(wardLevel);
            // From where it is: resting on the ground or circling, its phase's first attack; otherwise the move under way
            // (a pull-up, a recoil, a landing) plans it when it ends.
            if (move == Move.Grounded || move == Move.Sway || (move == Move.Circle && waitingForPlayer) || move == Move.Circle)
                NextAttack(now, 1.0f);
        }

        /// <summary>The next step goes live now if one waits for the end of a recoil or a landing (QuestDirector raises its StepChanged).</summary>
        private void RaiseRested()
        {
            if (!restedPending) return;
            restedPending = false;
            Rested?.Invoke();
        }
    }
}
