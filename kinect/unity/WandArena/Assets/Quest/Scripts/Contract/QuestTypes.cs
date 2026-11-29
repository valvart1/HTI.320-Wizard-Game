using System;
using System.Globalization;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The stages of the quest: one obstacle or fight each, with one pip on the HUD. The numbers are fixed (logs,
    /// the stage table, Inspector values use them); the order a run plays them in is the length's list in the
    /// stage table (QuestSpellTable.shortStages, mediumStages, fullStages), not the numbers. A stage is not a
    /// camera station: its row in the stage table names its station (QuestStageEntry.station).
    /// Phase 3 (the long fight) added DragonRage as 14 and moved Victory to 15, so Victory stays last and every
    /// "below Victory" range still holds; only the rebuilt QuestSpells.asset stores stage numbers.
    /// </summary>
    public enum QuestStage
    {
        Lantern = 0,            // Act I, the dark hall: light the lantern
        Chasm = 1,              // Act I, the gap: levitate the plank into the bridge slot
        Barrier = 2,            // Act I, the corridor: disintegrate the magical barrier
        Crystal = 3,            // Act I, the sanctum: wake the first crystal with light
        CodeDoor = 4,           // Act I (medium, full): type the lantern's code on the box's keypad
        CorridorDragon = 5,     // Act I (medium, full): turn the young dragon's two fireballs back
        GateShades = 6,         // Act II (full): burn two Shades at the gate
        GateKey = 7,            // Act II: lift the key off its hook and carry it to the lock
        DragonFire = 8,         // Act III: turn the dragon's breath back (its breaths: the fight plan's, QuestFightPlan)
        DragonArmour = 9,       // Act III: shatter the plates on its chest, one by one, between its fire slashes (its plates)
        DragonDive = 10,        // Act III: blind it as it dives (its dives)
        DragonPortcullis = 11,  // Act III: break the chain: the portcullis falls on it
        CaveShades = 12,        // Act III (full): burn two Shades in the cave
        FinalCrystal = 13,      // Act III: wake the final crystal; the dawn follows
        DragonRage = 14,        // Act III (phase 3, the long fight): the wounded dragon mixes breath, slash and dive, faster each time
        Victory = 15,           // the run is won (after the crystal in short, after the dawn otherwise); always last
    }

    /// <summary>
    /// The story spells, one gesture each (decision 48, 23 Nov 2026): Ignite the thrust, Levitation the swipe up,
    /// Disintegration the zigzag, Shield the circle (QuestStageRows.Spells; the QuestSpellTable asset).
    /// Stored as numbers in QuestSpells.asset: never renumber.
    /// </summary>
    public enum QuestSpell { None = 0, Ignite = 1, Levitation = 2, Disintegration = 3, Restoration = 4 /* retired 23 Nov: no entry, no step */, Shield = 5 }

    /// <summary>What kind of stage a row is: it decides what follows a success (QuestDirector).</summary>
    public enum QuestStageKind
    {
        Single,     // one cast on one target (the lantern, the barrier, the crystals, the portcullis)
        Carry,      // a cast, then the target follows the wand into its slot (the plank, the key)
        Code,       // no cast: a code typed on the box's keypad (the code door)
        Attack,     // casts that answer attacks in a window (the young dragon, the boss's phases; a step with no attack, the armour's plate, is open while the dragon stands)
        Steps,      // several targets one after the other (the Shades)
    }

    /// <summary>
    /// What the dragon sends at the player (QuestDragon). Swipe (phase 3, the long fight): the boss raises a wing and
    /// slashes, hurling a crescent of fire at the ward; the Shield throws it back.
    /// </summary>
    public enum QuestAttackKind { None, Fireball, Breath, Dive, Swipe }

    /// <summary>The minions of the full length (QuestEnemy).</summary>
    public enum QuestEnemyKind { None, Shade }

    /// <summary>The active dragon's state (QuestEvents.DragonStateChanged; QuestDragon raises it, FX plays on it).</summary>
    public enum QuestDragonState
    {
        Hidden, Arriving, Idle, WindUp, Attacking, Hit, Stunned, Raging, TakingOff, Circling, Diving, PullingUp,
        Crashing, Pinned, Dying, Dead, Fleeing,
    }

    /// <summary>The three lengths of a run (-quest-length): lists of stages in the stage table.</summary>
    public enum QuestLength { Short, Medium, Full }

    /// <summary>The footsteps on a camera path (QuestPath.footsteps; QuestTravelFx plays them).</summary>
    public enum QuestFootsteps
    {
        Stone,      // one step per stride of travel
        Stairs,     // one step per riser climbed
        None,       // silent: a push-in, the wizard stands and looks
    }

    /// <summary>Why a cast did nothing.</summary>
    public enum QuestFizzle
    {
        NotRecognized,  // the bridge did not recognize the movement (WandInput.CastFailed)
        WrongSpell,     // a real spell, but not the one this obstacle needs
        OffTarget,      // the right spell, but the wand was not pointing at the target
        Busy,           // cast while nothing can be cast (camera moving, a spell still playing out)
    }

    /// <summary>One cast as the game understood it. Travels with QuestEvents.SpellSucceeded and SpellFizzled.</summary>
    public struct QuestCast
    {
        public QuestSpellEntry spell;    // the story spell: the step's spell for a success; for a fizzle the first spell of the gesture (null if none)
        public string gesture;           // thrust, circle, zigzag, swipe_up, or "" for a failed cast
        public float confidence;         // 0..1 from the bridge
        public QuestTarget target;       // the current step's target (also when the cast missed it); null between obstacles
        public Vector3 aimPoint;         // world point the wand pointed at (on the target for a success)
        public Vector2 viewportPoint;    // the wand pointer on screen, 0..1
        public string reason;            // NotRecognized only: the bridge's reason (unrecognized, too_short, too_long, lost_tracking)
        public int step;                 // the step of the stage it was cast in (0 = the first)
        public bool kept;                // recognized a moment too early (a walk's end, a beat, before a window) and judged later
    }

    /// <summary>The ambient light and fog of one lighting state (see QuestLevel.ApplyLighting).</summary>
    [Serializable]
    public struct QuestAmbient
    {
        public Color sky, equator, ground;   // trilight ambient
        public Color fog;
        public float fogDensity;             // exponential squared

        public static QuestAmbient Lerp(QuestAmbient a, QuestAmbient b, float t)
        {
            return new QuestAmbient
            {
                sky = Color.Lerp(a.sky, b.sky, t), equator = Color.Lerp(a.equator, b.equator, t),
                ground = Color.Lerp(a.ground, b.ground, t), fog = Color.Lerp(a.fog, b.fog, t),
                fogDensity = Mathf.Lerp(a.fogDensity, b.fogDensity, t),
            };
        }
    }

    /// <summary>
    /// The moon's settings for one part of the quest (QuestLevel.moonActI, moonYard): LEVEL sets the values, FX's
    /// QuestLighting applies the yard's at RoomsSwapped(2) (8.3: its Act I cookie off, the yard's intensity and
    /// colour, real shadows). The arena's MoonBeams sets the light's intensity every frame, so QuestLighting
    /// writes the intensity and colour into MoonBeams.moonIntensity and moonColor, the rest into the Light.
    /// </summary>
    [Serializable]
    public struct QuestMoonState
    {
        public Color color;
        public float intensity;
        [Tooltip("The light's rotation in the world (a directional light: only its direction counts).")]
        public Quaternion rotation;
        [Tooltip("The light's cookie (Act I's pools of moonlight); null = none (the yard).")]
        public Texture cookie;
        public LightShadows shadows;
        [Range(0f, 1f)] public float shadowStrength;

        /// <summary>True once LEVEL (or the grey box) has filled it.</summary>
        public bool IsSet => intensity > 0f;
    }

    /// <summary>The three lighting states of one act (QuestLevel.actLights): before its light, lit, restored.</summary>
    [Serializable]
    public struct QuestActLight
    {
        public QuestAmbient dark, lit, restored;
    }

    /// <summary>
    /// One carried object (QuestLevel.carries): the plank at the chasm and the key at the gate. PlankController
    /// moves it, the HUD draws its drop zone, the effects follow it (QuestEvents.CarryStarted, CarryPlaced).
    /// </summary>
    [Serializable]
    public struct QuestCarry
    {
        [Tooltip("The carried target (the plank, the key).")]
        public QuestTarget target;
        [Tooltip("Its pose once placed (the bridge slot, the lock).")]
        public Transform slot;
        [Tooltip("The plane it moves in: position = a point of the plane, +z = its normal, +x and +y = the axes of the bounds.")]
        public Transform plane;
        [Tooltip("How far it may go in the plane, in the plane's local x and y (metres).")]
        public Vector2 planeMin, planeMax;
        [Tooltip("Lift: metres above (negative: below) its resting place where it floats after the cast.")]
        public float hover;
        [Tooltip("The point it has to be brought to is this far above the slot (the plank 0.5, the key 0).")]
        public float snapHeight;
        [Tooltip("Help: the drop zone grows from widenFrom to widenTo seconds after the grab...")]
        public float widenFrom, widenTo;
        [Tooltip("Not used (THE PLAYER DOES IT, 21 Nov 2026: a carry is never pulled toward its slot); Never (-1) in the rows.")]
        public float pullFrom, pullTo;
        [Tooltip("Not used (THE PLAYER DOES IT: a carry never places itself; the operator's Enter snaps it); Never (-1) in the rows.")]
        public float autoPlaceSeconds;
        [Tooltip("Its size, for the effects: x = width, y = thickness, z = length (metres).")]
        public Vector3 size;

        /// <summary>True when a target and its slot are set.</summary>
        public bool IsSet => target != null && slot != null;
    }

    /// <summary>The numbers of one finished run (QuestEvents.RunFinished; the end screen and the "[Quest] result" line).</summary>
    [Serializable]
    public struct QuestRunResult
    {
        public QuestLength length;
        public float time;              // from the first cast of the run to the last success, seconds
        public int steps;               // every step of the length
        public int asked;               // the end screen's denominator: the steps the player was asked to cast
        public int firstTry, helped, autoSolved, skipped;
        public int wardHits;            // as shown: at most QuestSpellTable.wardHitsShownPerStage per stage
        public int wardStrikes;         // every ward hit, uncapped (the log keeps them all)
        public int notRecognized, wrongSpell, offTarget;
        public string code;             // right, itself, no-keypad, skip, none (in the log line every space becomes '-')
        public int wrongCodes;
        public string keypad;           // box, sim, none
        public string shield;           // the Shield's gesture this run
        public string budget;           // ok, or over-from-<stage>
        public string arduino;          // connected, none

        /// <summary>The "[Quest] result ..." line (QUEST-SPEC-ACTS-2-3.md 7.1), invariant culture.</summary>
        public string LogLine()
        {
            return string.Format(CultureInfo.InvariantCulture,
                "[Quest] result length={0} time={1:0.0} steps={2} asked={3} firstTry={4} helped={5} autoSolved={6} skipped={7} " +
                "wardHits={8} wardStrikes={9} notRecognized={10} wrongSpell={11} offTarget={12} code={13} wrongCodes={14} " +
                "keypad={15} shield={16} budget={17} arduino={18}",
                length.ToString().ToLowerInvariant(), time, steps, asked, firstTry, helped, autoSolved, skipped, wardHits, wardStrikes,
                notRecognized, wrongSpell, offTarget, Word(code), wrongCodes, Word(keypad), Word(shield), Word(budget), Word(arduino));
        }

        /// <summary>One value of the key=value line: "none" when empty, spaces as '-' ("no keypad" -> no-keypad), so the line splits on spaces.</summary>
        public static string Word(string text) => string.IsNullOrEmpty(text) ? "none" : text.Trim().Replace(' ', '-');
    }
}
