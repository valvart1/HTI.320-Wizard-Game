using System;
using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>One story spell: the gesture that casts it, the obstacle it solves and everything said about it.</summary>
    [Serializable]
    public class QuestSpellEntry
    {
        public QuestSpell spell;
        [Tooltip("The obstacle this spell solves.")]
        public QuestStage stage;
        [Tooltip("WandInput's gesture name: thrust, circle, zigzag or swipe_up (kinect/PROTOCOL.md).")]
        public string gesture;
        public string displayName;       // "Ignite"
        public string gestureLabel;      // "thrust the wand forward"
        public string targetName;        // "lantern"
        [Tooltip("The objective line of the HUD while this obstacle is active.")]
        public string objective;
        [Tooltip("How to do it; also shown after a wrong spell or a miss.")]
        public string hint;
        [Tooltip("Command for the team's Arduino on success: FIRE (red), SHIELD (blue) or LIGHT (yellow).")]
        public string arduinoCommand;
        [Tooltip("How many times the command is sent (the LED and buzzer pulse); 1 = once.")]
        public int arduinoPulses = 1;
        [Tooltip("Colour of the spell's effects, HUD icon and wand ribbon.")]
        public Tint tint;
        [Tooltip("Seconds from the successful cast until the camera moves on (the effect plays out in this time).")]
        public float successSeconds = 2.5f;

        /// <summary>The spell's glyph in the arena's rune atlas (ArenaAssets.RuneCell), -1 if the gesture is unknown.</summary>
        public int GlyphCell => ArenaAssets.SpellGlyph(gesture);
    }

    /// <summary>
    /// The one place that says which gesture is which story spell (Assets/Quest/Settings/QuestSpells.asset).
    /// The recognizer knows four gestures; the quest gives them story names. To swap a gesture (for example
    /// after training a sideways swipe), change it here: nothing else needs to know.
    /// The asset is created once from the defaults below and is then the team's to edit in the Inspector.
    /// </summary>
    [CreateAssetMenu(menuName = "Wizard Quest/Spell Table")]
    public class QuestSpellTable : ScriptableObject
    {
        public QuestSpellEntry[] spells =
        {
            new QuestSpellEntry
            {
                spell = QuestSpell.Ignite, stage = QuestStage.Lantern, gesture = "thrust",
                displayName = "Ignite", gestureLabel = "thrust the wand forward", targetName = "lantern",
                objective = "Light the lantern",
                hint = "Point the wand at the lantern, then thrust it forward",
                arduinoCommand = "FIRE", arduinoPulses = 1, tint = new Tint(0xFF, 0x8A, 0x2A, 5f), successSeconds = 3.0f,
            },
            new QuestSpellEntry
            {
                spell = QuestSpell.Levitation, stage = QuestStage.Chasm, gesture = "circle",
                displayName = "Levitation", gestureLabel = "draw a circle", targetName = "plank",
                objective = "Bridge the gap with the plank",
                hint = "Point the wand at the plank, then draw a circle",
                arduinoCommand = "SHIELD", arduinoPulses = 1, tint = new Tint(0x4F, 0xB8, 0xFF, 3.5f), successSeconds = 1.6f,
            },
            new QuestSpellEntry
            {
                spell = QuestSpell.Disintegration, stage = QuestStage.Barrier, gesture = "zigzag",
                displayName = "Disintegration", gestureLabel = "draw a zigzag downward", targetName = "barrier",
                objective = "Break the magical barrier",
                hint = "Point the wand at the barrier, then draw a zigzag downward",
                arduinoCommand = "LIGHT", arduinoPulses = 1, tint = new Tint(0xB9, 0x8C, 0xFF, 5f), successSeconds = 2.8f,
            },
            new QuestSpellEntry
            {
                spell = QuestSpell.Restoration, stage = QuestStage.Crystal, gesture = "swipe_up",
                displayName = "Restoration", gestureLabel = "sweep the wand upward", targetName = "crystal",
                objective = "Restore the crystal's magic",
                hint = "Point the wand at the crystal, then sweep it upward",
                arduinoCommand = "LIGHT", arduinoPulses = 6, tint = new Tint(0x7F, 0xFF, 0xE0, 4f), successSeconds = 7.0f,
            },
        };

        /// <summary>The spell that solves an obstacle (null for Victory).</summary>
        public QuestSpellEntry ForStage(QuestStage stage)
        {
            foreach (QuestSpellEntry entry in spells)
                if (entry.stage == stage) return entry;
            return null;
        }

        /// <summary>The story spell a recognized gesture casts (null if the gesture is not in the table).</summary>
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
    }
}
