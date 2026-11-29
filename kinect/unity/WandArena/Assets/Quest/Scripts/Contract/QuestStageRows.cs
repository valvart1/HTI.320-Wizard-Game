using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The code defaults of the stage table (QUEST-SPEC-ACTS-2-3.md 8.1): the four story spells (one gesture each,
    /// decision 48), every stage row, the enemy rows, the lengths' stage lists, the table-level values, the two
    /// carries' timing and the Shield's gesture. The dragon fight's five rows are built from the fight plan
    /// (QuestFightPlan.cs: the one place to change the fight; FightRows). The scene build writes all of it into
    /// Assets/Quest/Settings/QuestSpells.asset on every build, and the self test fails when the asset differs from it. After step 0 this is the one contract file the INTEGRATOR may change:
    /// tuning after a live test is an edit here and a rebuild, with no logic change.
    ///
    /// Numbers are the spec's (sections 0, 2-7; the defaults of the night of 20 Nov), seconds unless named
    /// otherwise. Act I's four stages keep today's numbers (gate step 6: the short length is today's game).
    ///
    /// THE PLAYER DOES IT (team decision of 21 Nov 2026, in every length): nothing completes an action for the
    /// player. No step solves itself and there is no AnyCast (both times are Never, the miss ladder's third entry
    /// -1), so the highest help level is AimAnywhere; the code door never opens by itself; the carries are never
    /// pulled and never place themselves; the run budget only logs for the operator. The help that stays is
    /// guidance: the hints, the slower attacks, AimAnywhere, the growing drop zone, the code door's digits on the
    /// box. The operator's Enter (or N) skips a stuck step.
    /// </summary>
    public static class QuestStageRows
    {
        // ------------------------------------------------------------------ the Shield's gesture (2.3, 9)

        /// <summary>
        /// The gesture that casts Shield: "circle", and the circle is Shield only (decision 48, 23 Nov 2026: one
        /// gesture, one spell). "swipe_side" stays a dormant test switch (-quest-shield swipe_side): with it the Shield
        /// is the sideways swipe and the circle casts nothing in the quest. Every Shield text and icon is built from the
        /// Shield entry.
        /// </summary>
        public const string ShieldGesture = "circle";

        /// <summary>
        /// The title's rune circle (QuestDirector.Title, the autopilot's title, the box at the title). It is not a
        /// spell: before decision 48 the title read the Levitation entry's gesture, which is now the swipe up.
        /// </summary>
        public const string TitleGesture = "circle";                                        // the title's rune circle, not a spell
        public const string TitleShowCommand = "SHOW SHIELD", TitlePulseCommand = "SHIELD"; // the box's circle rune at the title

        // ------------------------------------------------------------------ table-level values

        /// <summary>
        /// The run budget (2.9) only logs for the operator ("[Quest] budget behind ..."): once a run is this far
        /// behind its plan or has this many misses. It changes nothing in the game (THE PLAYER DOES IT), so the help
        /// factor is 1.
        /// </summary>
        public const float BudgetBehindSeconds = 60f;
        public const int BudgetMisses = 8;
        public const float BudgetHelpFactor = 1f;
        public const string HealCommand = "HEAL", WinCommand = "WIN", HitCommand = "HIT", ShowNoneCommand = "SHOW NONE";
        public const string CodeShowCommand = "SHOW CODE {0}", CodeWrongCommand = "HIT", CodeRightCommand = "OPEN";
        public const int WardHitsShownPerStage = 2;
        /// <summary>
        /// The boss fight's ward (phase 3; code constants, read by QuestDragon): an attack that lands costs this much of
        /// the player's ward (1 = whole); at 0 the ward breaks, the player is knocked back and, KnockbackSeconds later, the
        /// current phase starts again with the dragon's health of the phase's start (never game over). The ward is whole
        /// again at each phase's start.
        /// </summary>
        public const float WardPerHit = 0.25f, KnockbackSeconds = 2.0f;

        /// <summary>The rage (phase 3): each attack comes this much faster than the one before (times its phase row's timing), never faster than RageMinPace (the presets' rage pace: QuestFightPlan).</summary>
        public const float RagePace = 0.88f, RageMinPace = 0.65f;

        /// <summary>The keypad's ## (restart): the second key within 2 s (decision 12). The keypad no longer skips (** removed: players touch the box).</summary>
        public const float KeypadDoubleSeconds = 2f;
        /// <summary>"Lower your wand" only in rests of 4 s or more (decision 31, 2.7).</summary>
        public const float LowerWandRestSeconds = 4f;
        /// <summary>A help time that never comes (QuestHelpSet: below 0 = never by time; a carry's pull and auto-place, the code door's self-opening: never).</summary>
        public const float Never = -1f;

        /// <summary>
        /// The autopilot's stuck run (THE PLAYER DOES IT, rule 7: a player who cannot do the gestures): it waits this
        /// long after the stage's highest help level by time (TopHelpSeconds), then presses Enter as an operator
        /// would. Times the run's help scale, like the help times (x 0.2 in the stuck run: 3 s).
        /// </summary>
        public const float StuckEnterSeconds = 15f;

        /// <summary>
        /// The time of a help set's highest level by time: the largest of its times that comes (not below 0; anyCast
        /// and solve never come under THE PLAYER DOES IT, but are counted if a row sets one). -1 if no level comes by
        /// time. A plain function (the stuck autopilot and Tools/b2-check.py use the same rule).
        /// </summary>
        public static float TopHelpSeconds(QuestHelpSet help)
        {
            if (help == null) return Never;
            float top = Never;
            foreach (float t in new[] { help.hintSeconds, help.aimAnywhereSeconds, help.anyCastSeconds, help.solveSeconds })
                if (t >= 0f && t > top) top = t;
            return top;
        }

        // ------------------------------------------------------------------ the carries (QuestLevel.carries)

        /// <summary>
        /// The plank's carry help (today's PlankController values): snap 0.5 m above the slot, the drop zone grows 4-16 s.
        /// THE PLAYER DOES IT: it is never pulled toward its slot and never places itself (today's 12-24 s pull and 28 s
        /// auto-place are Never); the operator's Enter snaps it.
        /// </summary>
        public const float PlankSnapHeight = 0.5f, PlankWidenFrom = 4f, PlankWidenTo = 16f, PlankPullFrom = Never, PlankPullTo = Never, PlankAutoPlace = Never;

        /// <summary>The key's (4.2): lifted off its hook, it floats down 1.5 m, glides straight into the lock, the drop zone grows 3-8 s; never pulled, never placing itself (Never).</summary>
        public const float KeyHover = -1.5f, KeySnapHeight = 0f, KeyWidenFrom = 3f, KeyWidenTo = 8f, KeyPullFrom = Never, KeyPullTo = Never, KeyAutoPlace = Never;

        /// <summary>After the placing (the rows' placedSeconds): the plank settles 1.2 s (today's); the key turns (0.6 s) and the gate opens (2.5 s).</summary>
        public const float PlankPlacedSeconds = 1.2f, KeyPlacedSeconds = 0.6f + 2.5f;

        // ------------------------------------------------------------------ the dragon's clip contract (6.2)

        /// <summary>The twelve contract clips (exact take names), then Downed (the brief's extra prone loop), then the polish
        /// extras (23 Nov): Fly (forward flight, 1 s a beat), Glide, and GetHitB / FireBreathB, the mirrored variants on
        /// GetHit's and FireBreath's own timing.</summary>
        public static readonly string[] ClipNames =
        {
            "Idle", "Hover", "TakeOff", "Land", "FireBreath", "FireballShot", "Roar", "GetHit", "Stunned", "Dive", "Crash", "Death", "Downed",
            "Fly", "Glide", "GetHitB", "FireBreathB",
        };

        /// <summary>The contract's lengths, in ClipNames' order (the grey-box dragon's empty clips have these).</summary>
        public static readonly float[] ClipLengths = { 4.0f, 1.2f, 2.0f, 2.0f, 4.0f, 1.4f, 3.0f, 1.0f, 3.0f, 1.0f, 2.4f, 3.6f, 3.0f, 1.0f, 2.5f, 1.0f, 4.0f };

        /// <summary>Which clips loop, in ClipNames' order.</summary>
        public static readonly bool[] ClipLoops = { true, true, false, false, false, false, false, false, true, true, false, false, true, true, true, false, false };

        /// <summary>The number of contract clips (Downed is not one: a model may lack it).</summary>
        public const int ContractClips = 12;

        public const float ClipFps = 30f;

        // ------------------------------------------------------------------ the spells

        /// <summary>
        /// The four story spells, one gesture each (decision 48, 23 Nov 2026), in their order: Ignite (thrust),
        /// Levitation (swipe up), Disintegration (zigzag), Shield (ShieldGesture). Restoration is retired (no entry).
        /// Levitation sends SHIELD on the basic box; on the wizard box its rune is the rising arrow (SHOW HEAL).
        /// The names the player sees and hears are the displayName (29 Nov 2026, "The Spell of the Crystals"): Ignira,
        /// Elevoza, Dissolvo, Fendoz. The QuestSpell values, the log lines ("[Quest] spell Ignite on ...", QuestEvents)
        /// and the box's commands keep the old names.
        /// </summary>
        public static QuestSpellEntry[] Spells()
        {
            return new[]
            {
                new QuestSpellEntry
                {
                    spell = QuestSpell.Ignite, gesture = "thrust", displayName = "Ignira", gestureLabel = "thrust the wand forward",
                    arduinoCommand = "FIRE", showCommand = "SHOW FIRE", tint = new Tint(0xFF, 0x8A, 0x2A, 5f),
                },
                new QuestSpellEntry
                {
                    spell = QuestSpell.Levitation, gesture = "swipe_up", displayName = "Elevoza", gestureLabel = "sweep the wand upward",
                    arduinoCommand = "SHIELD", showCommand = "SHOW HEAL", tint = new Tint(0x4F, 0xB8, 0xFF, 3.5f),
                },
                new QuestSpellEntry
                {
                    spell = QuestSpell.Disintegration, gesture = "zigzag", displayName = "Dissolvo", gestureLabel = "draw a zigzag downward",
                    arduinoCommand = "LIGHT", showCommand = "SHOW LIGHT", tint = new Tint(0xB9, 0x8C, 0xFF, 5f),
                },
                new QuestSpellEntry
                {
                    // Silver-white: apart from Levitation's blue and the ward's gold.
                    spell = QuestSpell.Shield, gesture = ShieldGesture, displayName = "Fendoz",
                    gestureLabel = ShieldGesture == "swipe_side" ? "sweep the wand sideways" : "draw a circle",
                    arduinoCommand = "SHIELD", showCommand = "SHOW SHIELD", tint = new Tint(0xEE, 0xF0, 0xF4, 3f),
                },
            };
        }

        // ------------------------------------------------------------------ the lengths (7.2)

        public static QuestStage[] ShortStages()
        {
            return new[] { QuestStage.Lantern, QuestStage.Chasm, QuestStage.Barrier, QuestStage.Crystal };
        }

        /// <summary>Medium's stages: the story's, without the fight phases the default plan switches off (QuestFightPlan.Played).</summary>
        public static QuestStage[] MediumStages() => QuestFightPlan.Default.Played(StoryMedium());

        /// <summary>Full's stages: the story's, without the fight phases the default plan switches off.</summary>
        public static QuestStage[] FullStages() => QuestFightPlan.Default.Played(StoryFull());

        /// <summary>Medium's whole story (every fight phase); a fight plan takes out the phases it switches off.</summary>
        private static QuestStage[] StoryMedium()
        {
            return new[]
            {
                QuestStage.Lantern, QuestStage.CodeDoor, QuestStage.Chasm, QuestStage.Barrier, QuestStage.CorridorDragon, QuestStage.Crystal,
                QuestStage.GateKey, QuestStage.DragonFire, QuestStage.DragonArmour, QuestStage.DragonDive, QuestStage.DragonRage,
                QuestStage.DragonPortcullis, QuestStage.FinalCrystal,
            };
        }

        /// <summary>Full's whole story (every fight phase).</summary>
        private static QuestStage[] StoryFull()
        {
            return new[]
            {
                QuestStage.Lantern, QuestStage.CodeDoor, QuestStage.Chasm, QuestStage.Barrier, QuestStage.CorridorDragon, QuestStage.Crystal,
                QuestStage.GateShades, QuestStage.GateKey, QuestStage.DragonFire, QuestStage.DragonArmour, QuestStage.DragonDive,
                QuestStage.DragonRage, QuestStage.DragonPortcullis, QuestStage.CaveShades, QuestStage.FinalCrystal,
            };
        }

        // ------------------------------------------------------------------ the stage rows

        // Help by time (2.2): Act I's four (today's Hint and AimAnywhere) and the new stages'. THE PLAYER DOES IT: no
        // AnyCast and no solving by itself (today's 75 / 105 s and the new stages' 37 / 52 s are gone).
        private const float OldHint = 20f, OldAnywhere = 45f, OldAnyCast = Never, OldSolve = Never;
        private const float NewHint = 10f, NewAnywhere = 22f, NewAnyCast = Never, NewSolve = Never;
        private const string TempleHelps = "The temple lends you its magic";
        private const string LightHelps = "The crystal's light lends you its magic";

        private static QuestStepEntry Step(QuestSpell spell, string targetName, string objective,
                                           QuestAttackKind attack = QuestAttackKind.None, QuestEnemyKind enemy = QuestEnemyKind.None, float secondsToHalt = 0f)
        {
            return new QuestStepEntry { spell = spell, targetName = targetName, objective = objective, attack = attack, enemy = enemy, secondsToHalt = secondsToHalt };
        }

        /// <summary>A step of the boss fight (phase 3): its share of the dragon's health ('damage'; the fight's steps sum to 1).</summary>
        private static QuestStepEntry Hit(QuestSpell spell, string targetName, string objective, QuestAttackKind attack, float damage)
        {
            QuestStepEntry step = Step(spell, targetName, objective, attack);
            step.damage = damage;
            return step;
        }

        private static QuestStageEntry Row(QuestStage stage, int act, QuestStageKind kind, int station, float successSeconds, float liveSeconds, params QuestStepEntry[] steps)
        {
            return new QuestStageEntry
            {
                stage = stage, act = act, kind = kind, station = station, successSeconds = successSeconds, liveSeconds = liveSeconds,
                steps = steps, missThresholds = new int[0], shortHelp = new QuestHelpSet(), dragon = new QuestDragonTimes(), helpedText = "",
            };
        }

        private static QuestStageEntry OldHelp(this QuestStageEntry row)
        {
            row.hintSeconds = OldHint; row.aimAnywhereSeconds = OldAnywhere; row.anyCastSeconds = OldAnyCast; row.solveSeconds = OldSolve;
            row.missThresholds = new int[0];
            row.helpedText = TempleHelps;
            return row;
        }

        private static QuestStageEntry NewHelp(this QuestStageEntry row, string helped)
        {
            row.hintSeconds = NewHint; row.aimAnywhereSeconds = NewAnywhere; row.anyCastSeconds = NewAnyCast; row.solveSeconds = NewSolve;
            row.missThresholds = new[] { 1, 2, -1 };      // Hint after 1 miss, AimAnywhere after 2; no AnyCast
            row.helpedText = helped;
            return row;
        }

        private static QuestStageEntry Attack(this QuestStageEntry row, float windUp, float slowWindUp, float flight, float slowFlight, float rest, float nearest)
        {
            row.windUp = windUp; row.slowWindUp = slowWindUp; row.flight = flight; row.slowFlight = slowFlight; row.rest = rest;
            row.holdMax = 2.5f; row.keepBefore = 1.5f; row.keptDelay = 0.5f; row.firstAtHintSpeed = true; row.nearestMetres = nearest;
            return row;
        }

        /// <summary>
        /// A stage that plays the dragon. Its key times are QuestDragonTimes' defaults, which are Dragon.clips.json's
        /// (checked 21 Nov against the file; QuestDragonCheck fails the build on a difference of more than one frame):
        /// TakeOff airborneAt 0.85 (of 2.0 s), Land touchdownAt 1.0 (2.0), FireBreath inhale to 1.0, fire 1.2-3.2 (4.0),
        /// FireballShot launchAt 0.55 (1.4), Roar 0.6-2.3 (3.0), GetHit 0 / 0.13 (1.0), Crash impactAt 0.5, restAt 1.9
        /// (2.4), Death stillFrom 3.1 (3.6). The rows' own times follow from them: the breath's wind-up 1.2 s = fireFrom,
        /// its fire 2.0 s = fireTo - fireFrom; the portcullis' success 5.3 s = the chain breaks 1.2 + the fall 0.5 + Death 3.6.
        /// </summary>
        private static QuestStageEntry Boss(this QuestStageEntry row)
        {
            row.usesDragon = true;
            row.dragon = new QuestDragonTimes();
            return row;
        }

        /// <summary>Every stage's row (the stages' own numbers; their order here does not matter).</summary>
        public static QuestStageEntry[] Stages()
        {
            // ---- Act I, The Temple: today's four, unchanged in short
            QuestStageEntry lantern = Row(QuestStage.Lantern, 1, QuestStageKind.Single, 0, 3.0f, 23f,
                Step(QuestSpell.Ignite, "lantern", "Light the lantern")).OldHelp();

            QuestStageEntry chasm = Row(QuestStage.Chasm, 1, QuestStageKind.Carry, 1, 1.6f, 32f,
                Step(QuestSpell.Levitation, "plank", "Bridge the gap with the plank")).OldHelp();
            chasm.placedSeconds = PlankPlacedSeconds;
            // After the code door the player may still be at the box (2.5). It applies only when the run's stage
            // before it is awayOk (QuestDirector.WaitsForPlayer): short has no code door, so its chasm is today's.
            chasm.waitForPlayer = true;

            QuestStageEntry barrier = Row(QuestStage.Barrier, 1, QuestStageKind.Single, 2, 2.8f, 20f,
                Step(QuestSpell.Disintegration, "barrier", "Break the magical barrier")).OldHelp();

            // The sanctum crystal, woken with light (Ignite; decision 48): in medium and full the new stages' times and
            // help by misses one step sooner (Hint and AimAnywhere after 1 miss); short keeps today's Hint and
            // AimAnywhere times (shortHelp). With -quest-box basic: Ignite's FIRE six times (arduinoPulses).
            QuestStageEntry crystal = Row(QuestStage.Crystal, 1, QuestStageKind.Single, 3, 7.0f, 26f,
                Step(QuestSpell.Ignite, "crystal", "Wake the crystal with light")).NewHelp(TempleHelps);
            crystal.missThresholds = new[] { 1, 1, -1 };
            crystal.arduinoPulses = 6;
            crystal.victoryStation = 4;
            crystal.endingVisionAt = 4f;        // medium and full (3.5): the vision 4 s into the light, ActEnded(1) at 7 s, the walk at 9 s
            crystal.endingWalkAt = 9f;
            crystal.hasShortHelp = true;
            crystal.shortHelp = new QuestHelpSet
            {
                hintSeconds = OldHint, aimAnywhereSeconds = OldAnywhere, anyCastSeconds = OldAnyCast, solveSeconds = OldSolve, missThresholds = new int[0],
            };

            // ---- Act I's new stages (medium, full)
            // The walk to the chasm (path 5) starts at once on the right code: the door's grind (2.5 s) plays during it.
            QuestStageEntry codeDoor = Row(QuestStage.CodeDoor, 1, QuestStageKind.Code, 5, 0.1f, 21f,
                Step(QuestSpell.None, "door", "Type the code on the box"));
            codeDoor.arduinoPulses = 0;
            codeDoor.awayOk = true;
            codeDoor.hintSeconds = codeDoor.aimAnywhereSeconds = codeDoor.anyCastSeconds = codeDoor.solveSeconds = Never;   // its own ladder below
            codeDoor.codeDigits = 4;
            codeDoor.codeHelpSeconds = 40f;
            codeDoor.codeHelpWrong = 2;
            // THE PLAYER DOES IT: the door never opens by itself (not at 90 s, not 8 s without a keypad, not when the
            // box is unplugged); without a usable keypad the code is typed on the computer's keyboard, and the
            // operator's Enter opens it ("skip"). The help (the digits on the box) stays.
            codeDoor.codeSelfOpenSeconds = Never;
            codeDoor.noKeypadSeconds = Never;

            // Two fireballs turned back: wind-up 1.0 s (1.5 s with the longer mouth glow), flight 3.0 s (4.5 s). It is
            // never driven off by itself: the player turns both back (or the operator's Enter answers the live attack).
            // The success: the rebound 0.6 s, GetHit 1.0 s, the roar and the flight up the breach (2.5 s).
            QuestStageEntry corridorDragon = Row(QuestStage.CorridorDragon, 1, QuestStageKind.Attack, 6, 5.0f, 29f,
                Step(QuestSpell.Shield, "fireball", "Turn its fire back", QuestAttackKind.Fireball),
                Step(QuestSpell.Shield, "fireball", "Turn its fire back", QuestAttackKind.Fireball))
                .NewHelp(TempleHelps).Attack(1.0f, 1.5f, 3.0f, 4.5f, 2.5f, 6f).Boss();
            corridorDragon.dragon.scale = 0.35f;
            corridorDragon.dragon.fallbackScale = 0.31f;
            corridorDragon.dragon.animatorSpeed = 1.15f;
            corridorDragon.reboundSeconds = 0.6f;

            // ---- Act II, The Ascent
            QuestStageEntry gateShades = Row(QuestStage.GateShades, 2, QuestStageKind.Steps, 7, 1.2f, 30f,
                Step(QuestSpell.Ignite, "Shade", "Burn the Shades", QuestAttackKind.None, QuestEnemyKind.Shade, 18f),
                Step(QuestSpell.Ignite, "Shade", "Burn the Shades", QuestAttackKind.None, QuestEnemyKind.Shade, 15f)).NewHelp(LightHelps);

            // The sweep lifts the key off its hook, it floats down (1.2 s), then the carry (the key's QuestCarry).
            QuestStageEntry gateKey = Row(QuestStage.GateKey, 2, QuestStageKind.Carry, 7, 1.2f, 44f,
                Step(QuestSpell.Levitation, "key", "Lift the key off its hook and unlock the gate")).NewHelp(LightHelps);
            gateKey.placedSeconds = KeyPlacedSeconds;   // then ActStarted(3) and the walk into the yard

            // ---- Act III, The Dragon: the fight's five rows come from the fight plan (QuestFightPlan: the one place to
            // change the fight; FightRows below builds them, the attacks' timing and the texts are there).
            QuestStageEntry[] fight = FightRows(QuestFightPlan.Default);

            QuestStageEntry caveShades = Row(QuestStage.CaveShades, 3, QuestStageKind.Steps, 10, 1.2f, 30f,
                Step(QuestSpell.Ignite, "Shade", "Burn the Shades", QuestAttackKind.None, QuestEnemyKind.Shade, 18f),
                Step(QuestSpell.Ignite, "Shade", "Burn the Shades", QuestAttackKind.None, QuestEnemyKind.Shade, 15f)).NewHelp(LightHelps);

            // The ending is forgiving, but the player wakes it (THE PLAYER DOES IT): the aim counts anywhere and a
            // near miss counts from its first cast (the flags: AimAnywhere's effects from the start); by time Hint 8 s
            // and the AimAnywhere level 20 s, by misses both after 1; no AnyCast, it never solves itself (it needs a
            // recognized or near-miss thrust (Ignite, decision 48), or the operator's Enter). The effect: 3 s, then
            // ActEnded(3) and the dawn (6 s to Victory); the dawn's push-in goes to station 11.
            // With -quest-box basic: FIRE six times, as Act I's crystal (5.5, 8.6).
            QuestStageEntry finalCrystal = Row(QuestStage.FinalCrystal, 3, QuestStageKind.Single, 10, 3.0f, 21f,
                Step(QuestSpell.Ignite, "crystal", "Wake the final crystal"));
            finalCrystal.hintSeconds = 8f;
            finalCrystal.aimAnywhereSeconds = 20f;      // the level; its effects are on from the start anyway (flags)
            finalCrystal.anyCastSeconds = Never;
            finalCrystal.solveSeconds = Never;
            finalCrystal.missThresholds = new[] { 1, 1, -1 };
            finalCrystal.nearMissFromStart = true;
            finalCrystal.aimAnywhereFromStart = true;
            finalCrystal.helpedText = "The crystal answers your light";
            finalCrystal.arduinoPulses = 6;
            finalCrystal.outroSeconds = 6f;
            finalCrystal.victoryStation = 11;

            return new[]
            {
                lantern, chasm, barrier, crystal, codeDoor, corridorDragon, gateShades, gateKey,
                fight[0], fight[1], fight[2], fight[3], fight[4], caveShades, finalCrystal,
            };
        }

        // ------------------------------------------------------------------ the fight's rows (from QuestFightPlan)

        /// <summary>
        /// The fight's five rows from a plan (always five, also for a phase that is off: the rage borrows the breath's,
        /// the slash's and the dive's timing from the Fire, Armour and Dive rows (QuestDragon.AttackRow), FX caches the
        /// rows by stage, and the level checks the dive's anchors). Each step is one of the plan's letters, its damage
        /// the plan's share (the played phases' steps sum to 1). Every hit is a step; an attack that lands costs the
        /// player's ward WardPerHit, at 0 the ward breaks and the phase restarts (never game over). Nothing ends a phase
        /// but the player's spells or the operator's Enter (it skips the whole phase). The phases' end moves follow the
        /// next phase played (QuestFightPlan.ExitBefore; QuestDragon.Exit.cs).
        /// </summary>
        public static QuestStageEntry[] FightRows(QuestFightPlan plan)
        {
            if (plan == null) plan = QuestFightPlan.Default;
            var rows = new QuestStageEntry[QuestFightPlan.Stages.Length];
            for (int i = 0; i < rows.Length; i++) rows[i] = FightRow(plan, QuestFightPlan.Stages[i]);
            return rows;
        }

        private static QuestStageEntry FightRow(QuestFightPlan plan, QuestStage stage)
        {
            QuestFightPhase phase = plan.Phase(stage) ?? new QuestFightPhase { stage = stage, on = false };
            var steps = new QuestStepEntry[phase.Count];
            int plates = phase.Plates, plate = 0;
            for (int i = 0; i < steps.Length; i++)
            {
                float damage = plan.Share(stage, i);
                switch (phase.Move(i))
                {
                    case QuestFightMove.Breath:
                        steps[i] = Hit(QuestSpell.Shield, "fire", "Turn its fire back", QuestAttackKind.Breath, damage);
                        break;
                    case QuestFightMove.Slash:
                        // A wing raised, then a crescent of fire flies at the ward; the Shield throws it back (on the
                        // armour it splashes off: its weight there is 0).
                        steps[i] = Hit(QuestSpell.Shield, "fire", "Throw its fire slash back", QuestAttackKind.Swipe, damage);
                        break;
                    case QuestFightMove.Plate:
                        // Disintegration on its chest shatters the next group of the model's plates (FX: groups = plate steps).
                        plate++;
                        steps[i] = Hit(QuestSpell.Disintegration, "armour", plates >= 2 && plate == plates ? "Shatter its last plates" : "Shatter its armour",
                                       QuestAttackKind.None, damage);
                        break;
                    case QuestFightMove.Dive:
                        steps[i] = Hit(QuestSpell.Ignite, "dragon", stage == QuestStage.DragonRage ? "Blind it as it leaps" : "Blind it as it dives",
                                       QuestAttackKind.Dive, damage);
                        break;
                    default:
                        steps[i] = Hit(QuestSpell.Disintegration, "chain", "Break the chain that holds the portcullis", QuestAttackKind.None, damage);
                        break;
                }
            }
            QuestStageEntry row;
            switch (stage)
            {
                case QuestStage.DragonFire:
                    // The breaths. Each turned back chokes it (the recoil, GetHit), then it breathes again rest (2.5 s)
                    // later. Unanswered, it breathes again rest after the fire stops; its flames reach the ward 0.6 s
                    // before the fire stops.
                    row = Row(stage, 3, QuestStageKind.Attack, 8, 1.0f, phase.liveSeconds, steps)
                        .NewHelp(LightHelps).Attack(1.2f, 2.4f, 2.0f, 2.0f, phase.rest, 7f).Boss();
                    row.landsBeforeFireEnds = 0.6f;
                    break;
                case QuestStage.DragonArmour:
                    // The plates (each Disintegration on its chest shatters a group of the model's plates), and between
                    // them its fire slashes (Swipe): the swipe's wind-up 1.0 s (1.8 s at the Hint speed), its flight
                    // 1.2 s (2.0 s), thrown back to its chest in reboundSeconds. Its last plates shatter and it shrieks.
                    row = Row(stage, 3, QuestStageKind.Attack, 8, 2.0f, phase.liveSeconds, steps)
                        .NewHelp(LightHelps).Attack(1.0f, 1.8f, 1.2f, 2.0f, phase.rest, 7f).Boss();
                    row.reboundSeconds = 0.5f; // a slash thrown back reaches its chest in this time
                    break;
                case QuestStage.DragonDive:
                    // The dives. It circles 4 s (a cast in its first 2.5 s is Busy), banks (the wind-up, 1.0 s), dives
                    // 3.0 s (4.5 s); unanswered, it rakes the ward as it pulls up (a ward hit) and dives again rest (4 s)
                    // after. A flare that does not end the phase blinds it: it veers off and climbs back to dive again.
                    row = Row(stage, 3, QuestStageKind.Attack, 8, 1.0f, phase.liveSeconds, steps)
                        .NewHelp(LightHelps).Attack(1.0f, 1.0f, 3.0f, 4.5f, phase.rest, 7f).Boss();
                    row.circleSeconds = 4f;
                    row.busyCircleSeconds = 2.5f;
                    break;
                case QuestStage.DragonRage:
                    // The rage: the breath, the fire slash and the dive (a leap from the ground) in the plan's order,
                    // shuffled once per run when the plan says so (QuestDragon.Fight.cs; -quest-rage-order picks one).
                    // Each takes its timing from its own phase's row, faster each time (the plan's pace: perStep per
                    // step, at least paceMin; after a miss at the Hint speed). This row's own rest is the rage's rest
                    // between attacks (also faster each time). A leap: from the top of its climb to the bank 1.5 s.
                    row = Row(stage, 3, QuestStageKind.Attack, 8, 1.0f, phase.liveSeconds, steps)
                        .NewHelp(LightHelps).Attack(1.2f, 2.4f, 2.0f, 2.0f, phase.rest, 7f).Boss();
                    row.reboundSeconds = 0.5f;
                    row.circleSeconds = 1.5f;
                    row.busyCircleSeconds = 0f;
                    break;
                default:
                    // Disintegration (decision 48): the chain breaks (1.2 s), the portcullis falls (0.5 s), the dragon dies
                    // (Death, 3.6 s): the last of its health. The ring goes on the chain itself ("Put the ring on the
                    // chain"): LEVEL's one holding chain beside the arch, which carries the Portcullis target's aim point.
                    row = Row(QuestStage.DragonPortcullis, 3, QuestStageKind.Single, 9, 5.3f, phase.liveSeconds, steps).NewHelp(LightHelps).Boss();
                    row.portcullisRestHeight = 2.2f;
                    row.heaveSeconds = 6f;
                    break;
            }
            if (stage != QuestStage.DragonPortcullis)
            {
                // Between two yard phases the dragon reacts (stunned, shrieking, taking off, crash-landing: the next
                // phase's card shows). Before the portcullis there is no reaction: the walk to the gatehouse (path 10,
                // 5 s) starts with its crash (5.0), so the success is 0.1 s.
                if (plan.NextPlayed(stage) == QuestStage.DragonPortcullis)
                {
                    row.successSeconds = 0.1f;
                    row.reactSeconds = 0f;
                }
                else row.reactSeconds = plan.reactSeconds;
            }
            row.pacePerStep = phase.pacePerStep;
            row.paceMin = phase.paceMin;
            row.shuffle = phase.shuffle;
            return row;
        }

        /// <summary>
        /// Puts a plan's fight into a table (the director, on the run's own copy, for -quest-fight or an asset built from
        /// another plan): its five rows replace the table's by stage, medium's and full's lists lose the phases it switches
        /// off (short is untouched), and the table's fightPlan and diveOrder say which plan it is.
        /// </summary>
        public static void ApplyFight(QuestSpellTable table, QuestFightPlan plan)
        {
            if (table == null || plan == null) return;
            var list = new System.Collections.Generic.List<QuestStageEntry>(table.stages ?? new QuestStageEntry[0]);
            foreach (QuestStageEntry row in FightRows(plan))
            {
                int at = list.FindIndex(r => r != null && r.stage == row.stage);
                if (at >= 0) list[at] = row;
                else list.Add(row);
            }
            table.stages = list.ToArray();
            table.mediumStages = plan.Played(StoryMedium());
            table.fullStages = plan.Played(StoryFull());
            table.diveOrder = plan.DiveOrder;
            table.fightPlan = plan.ToSpec();
        }

        /// <summary>
        /// The table already holds the plan's fight (the director skips ApplyFight then): its spec and dive order, medium's
        /// and full's lists, and its five rows field by field (JsonUtility, as the self test compares the asset with the
        /// code). So a preset edit the spec does not show (a weight, a rest, a planned time, a text) is caught at boot too,
        /// and a player built from an older asset still plays the plan in force.
        /// </summary>
        public static bool HoldsFight(QuestSpellTable table, QuestFightPlan plan)
        {
            if (table == null || plan == null) return false;
            if (table.fightPlan != plan.ToSpec() || table.diveOrder != plan.DiveOrder) return false;
            if (!SameStages(table.mediumStages, plan.Played(StoryMedium())) || !SameStages(table.fullStages, plan.Played(StoryFull()))) return false;
            foreach (QuestStageEntry row in FightRows(plan))
            {
                QuestStageEntry held = table.Stage(row.stage);
                if (held == null || UnityEngine.JsonUtility.ToJson(held) != UnityEngine.JsonUtility.ToJson(row)) return false;
            }
            return true;
        }

        private static bool SameStages(QuestStage[] a, QuestStage[] b)
        {
            if (a == null || b == null || a.Length != b.Length) return false;
            for (int i = 0; i < a.Length; i++) if (a[i] != b[i]) return false;
            return true;
        }

        // ------------------------------------------------------------------ the enemies (5.7)

        public static QuestEnemyEntry[] Enemies()
        {
            return new[]
            {
                new QuestEnemyEntry
                {
                    kind = QuestEnemyKind.Shade, haltMetres = 4f, wardMetres = 1.5f, slowPerMiss = 0.5f, flinchMetres = 1.5f, recoilMetres = 2f,
                    strikeStillSeconds = 4f, maxStrikes = 2, firstHoldSeconds = 5f, burnSeconds = 1.2f, beatSeconds = 2.5f, aimRadius = 0.9f,
                    rimPower = 2.5f, rimStrength = 1f,
                },
            };
        }

        /// <summary>
        /// Writes the spells, the stage rows, the enemy rows, the lists and the table-level values into a table (the
        /// scene build, every time), the fight from the default plan (QuestFightPlan.Default; its spec and dive order
        /// too, so the director knows the asset's plan). The spells are code-owned since 23 Nov (decision 48): an asset
        /// with the old spells (Levitation on the circle, Restoration) is rewritten, never kept.
        /// </summary>
        public static void ApplyTo(QuestSpellTable table)
        {
            table.spells = Spells();
            table.stages = Stages();
            table.enemies = Enemies();
            table.shortStages = ShortStages();
            table.mediumStages = MediumStages();
            table.fullStages = FullStages();
            QuestFightPlan plan = QuestFightPlan.Default;
            table.fightPlan = plan.ToSpec();
            table.diveOrder = plan.DiveOrder;
            table.budgetBehindSeconds = BudgetBehindSeconds;
            table.budgetMisses = BudgetMisses;
            table.budgetHelpFactor = BudgetHelpFactor;
            table.healCommand = HealCommand;
            table.winCommand = WinCommand;
            table.hitCommand = HitCommand;
            table.showNoneCommand = ShowNoneCommand;
            table.codeShowCommand = CodeShowCommand;
            table.codeWrongCommand = CodeWrongCommand;
            table.codeRightCommand = CodeRightCommand;
            table.wardHitsShownPerStage = WardHitsShownPerStage;
            table.keypadDoubleSeconds = KeypadDoubleSeconds;
            table.lowerWandRestSeconds = LowerWandRestSeconds;
        }
    }
}
