using UnityEngine;
using WandQuest;
using L = QuestLevelLayout;

// The air of the dragon storyline's parts of Act I (QUEST-SPEC-ACTS-2-3.md 8.3). No new lights: Act I already has
// its 28, and the corridor's two far torches stand on the breach's near rib, so their fire reaches up into the
// hole, onto the broken edge and the heap. The code door needs none either: the lantern and the hall's torches
// light it, and its numerals glow by themselves (FX).
public static partial class QuestLevelLighting
{
    /// <summary>
    /// The breach (medium, full): grit trickling off the broken edge onto the heap, dust motes in the torchlight
    /// under the hole (both under DragonShaft/Below), and a faint cold haze and glimmer deep in the chamber, so
    /// its darkness has depth and reads as a way up (under DragonShaft/Above, hidden by the patch in short like
    /// the rest of Above).
    /// </summary>
    private static void Story(Transform corridor)
    {
        Transform shaft = corridor.Find(QuestNames.DragonShaft);
        if (shaft == null) return;
        Transform above = shaft.Find("Above"), below = shaft.Find("Below");
        // Off the far edge over the heap, where the crown fell, and off the left side near the springing.
        Trickle("BreachGrit", below, new Vector3(0.2f, 4.55f, L.BreachCrownFarZ - 0.12f), 1.2f, 10);
        Trickle("BreachGrit", below, new Vector3(-1.75f, 3.1f, 35.45f), 0.9f, 8, 90f);
        Dust("BreachDust", below, new Vector3(0f, 2.9f, 35.45f), Quaternion.identity, new Vector3(3.6f, 2.6f, 2.6f), 36, new Color(0.55f, 0.43f, 0.33f));
        Sheet("ChamberGloom", above, new Vector3(0.3f, 7.6f, L.ChamberFarZ - 0.7f), Quaternion.identity, new Vector2(4.6f, 6.2f), "M_QLightCoolHaze");
        // Night far up the shaft: a faint cold glimmer falling down the chamber behind where the young dragon drops.
        Sheet("ShaftGlimmer", above, new Vector3(0.45f, 8.4f, L.ChamberFarZ - 0.45f), Quaternion.Euler(0f, 0f, 4f), new Vector2(1.6f, 8.6f), "M_QLightShaftGlimmer");
    }
}
