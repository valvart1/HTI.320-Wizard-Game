using UnityEngine;
using WandArena;
using WandQuest;
using L = QuestLevelLayout;

// The open yard's light (a team decision of 21 Nov 2026; QUEST-SPEC-ACTS-2-3.md 5.0, 8.3). The moon now shines from
// the right, behind the player's right shoulder (azimuth 125, 35 degrees up: QuestLevelLayout.Act3's MoonYard*):
// it still lights the gatehouse's face, the portcullis, the cliff and the dragon's front, it lights the far ridges
// from the side (their moon-side flanks and snowfields bright, the rest in blue shadow), and it lies over the open
// side of the sky. A moon in front of the player would light every face the fight needs from behind, so the LIGHT
// stays behind; its DISC (polish, 22 Nov) stands front right over the range where the player sees it (L.MoonSkyDir),
// with the sky's glow round it. Called from QuestLevelLighting.Act3.cs after the yard's own lights.
public static partial class QuestLevelLighting
{
    static partial void VistaLight(QuestLevel level, Transform room)
    {
        // The moon's disc and halo ride on the sky's dome (which follows the camera): same size in the sky as before.
        // Since the polish of 22 Nov they stand where the player sees them, front right over the range (L.MoonSkyDir),
        // not where the key light comes from (behind the player's right shoulder): a picture with no light of its own.
        Transform dome = QuestLevelBuilder.VistaSkyDome;
        if (dome == null) return;
        Vector3 from = L.MoonSkyDir;
        float scale = (L.VistaSkyRadius - 1.5f) / (L.SkyRadius - 2f);
        foreach ((string name, float back) in new[] { ("MoonHalo", 1.0f), ("MoonDisc", 1.5f) })
        {
            Transform card = room.Find(name);
            if (card == null) continue;
            Vector3 size = card.localScale;
            card.SetParent(dome, false);
            card.localPosition = from * (L.VistaSkyRadius - back);
            card.localRotation = Quaternion.LookRotation(from);
            // The disc a fifth smaller than before (about 3.6 degrees): beside the great range a big moon makes the peaks look small.
            float k = name == "MoonDisc" ? scale * 0.8f : scale;
            card.localScale = new Vector3(size.x * k, size.y * k, 1f);
        }
    }
}
