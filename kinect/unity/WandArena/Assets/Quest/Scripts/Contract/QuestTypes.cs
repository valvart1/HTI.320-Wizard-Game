using System;
using UnityEngine;

namespace WandQuest
{
    /// <summary>The obstacles of the quest, in the order the player meets them. Also the index of the camera station.</summary>
    public enum QuestStage
    {
        Lantern = 0,    // the dark entrance hall: light the lantern
        Chasm = 1,      // the gap: levitate the plank into the bridge slot
        Barrier = 2,    // the corridor: disintegrate the magical barrier
        Crystal = 3,    // the sanctum: restore the crystal
        Victory = 4,    // the crystal shines; the quest restarts by itself
    }

    /// <summary>The story spells. Which gesture casts which one is in the QuestSpellTable asset.</summary>
    public enum QuestSpell { None = 0, Ignite, Levitation, Disintegration, Restoration }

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
        public QuestSpellEntry spell;    // the story spell of the gesture; null if the gesture is not in the table
        public string gesture;           // thrust, circle, zigzag, swipe_up, or "" for a failed cast
        public float confidence;         // 0..1 from the bridge
        public QuestTarget target;       // the current obstacle's target (also when the cast missed it); null between obstacles
        public Vector3 aimPoint;         // world point the wand pointed at (on the target for a success)
        public Vector2 viewportPoint;    // the wand pointer on screen, 0..1
        public string reason;            // NotRecognized only: the bridge's reason (unrecognized, too_short, too_long, lost_tracking)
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
}
