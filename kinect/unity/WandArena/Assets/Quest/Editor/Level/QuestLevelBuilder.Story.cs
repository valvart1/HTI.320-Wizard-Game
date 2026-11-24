using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WandArena;
using WandQuest;
using L = QuestLevelLayout;

// The dragon storyline's parts of Act I (QUEST-SPEC-ACTS-2-3.md 3.1-3.4, 8.3), by length:
//   - Room0_Hall/HallDoor: the code door in the doorway, with its four numeral cards (medium, full);
//   - Room2_Corridor/DragonShaft: the breach in the vault, the dark chamber above it and the heap of rubble under
//     it (medium, full), and Room2_Corridor/VaultPatch: today's vault there (short);
//   - the young dragon's points and the fireball target (every length; nothing of it shows until QuestDragon
//     uses it).
// Short shows none of the first two (QuestLevel.ShowLengthParts): its hall and corridor are today's.
public static partial class QuestLevelBuilder
{
    // What the parts hand to the rest of Build (the level's lists, the tour, the checks).
    private static QuestTarget hallDoor, fireball;
    private static GameObject dragonShaft, vaultPatch, shaftAbove, shaftBelow;
    private static readonly List<Transform> StoryAnchors = new List<Transform>();
    private static readonly List<Transform> StoryDragonAnchors = new List<Transform>();
    private static readonly List<Renderer> CodeCards = new List<Renderer>();
    private static readonly List<Transform> DoorLeaves = new List<Transform>();

    private static void StoryParts(Transform hall, Transform corridor)
    {
        StoryAnchors.Clear();
        StoryDragonAnchors.Clear();
        CodeCards.Clear();
        DoorLeaves.Clear();
        HallDoor(hall);
        Breach(corridor);
        YoungDragon(corridor);
    }

    /// <summary>The level's lists for the new parts (after Act I's have been filled).</summary>
    private static void StoryLists(QuestLevel level)
    {
        level.anchors = StoryAnchors.ToArray();
        level.dragonAnchors = StoryDragonAnchors.ToArray();
        level.lengthParts = new[]
        {
            new QuestLengthPart { part = hallDoor.gameObject, stage = QuestStage.CodeDoor, withStage = true },
            new QuestLengthPart { part = dragonShaft, stage = QuestStage.CorridorDragon, withStage = true },
            new QuestLengthPart { part = vaultPatch, stage = QuestStage.CorridorDragon, withStage = false },
        };
    }

    // ------------------------------------------------------------------ the code door (3.1, 3.2)

    /// <summary>
    /// HallDoor (QuestTarget of CodeDoor: no cast, for the HUD and the glow): its root on the hinge line in the
    /// doorway's reveal; HallDoorLeaves holding LeafL and LeafR, each pivoted on its hinge at the outer jamb (on
    /// the leaf's back face, at the floor), shut at identity, opening about +y away from the player; the lock
    /// boss "Lock" on LeafR; CodeNumerals holding the four cards CodeNumeral1..4 (quads 0.30 x 0.45 m, UV 0..1,
    /// facing the player) in front of the leaves. The cards do not turn with the leaves.
    /// </summary>
    private static void HallDoor(Transform hall)
    {
        GameObject root = ArenaSceneBuilder.Child(QuestNames.HallDoor, hall, new Vector3(0f, 0f, L.HallDoorHingeZ), ArenaLayers.Props);
        Transform leaves = ArenaSceneBuilder.Child(QuestNames.HallDoorLeaves, root.transform).transform;
        StoryAnchors.Add(leaves);
        var visuals = new List<Renderer>();
        var overlays = new List<Renderer>();
        foreach ((string name, float side, string mesh) in new[] { (QuestNames.LeafL, 1f, "QHallDoorLeafL"), (QuestNames.LeafR, -1f, "QHallDoorLeafR") })
        {
            Transform pivot = ArenaSceneBuilder.Child(name, leaves, new Vector3(-side * L.HallDoorHingeX, 0f, 0f)).transform;
            DoorLeaves.Add(pivot);
            // In a moon pool? No: the door stands in the lantern's and the torches' light only.
            visuals.Add(Part("Leaf", pivot, mesh, ArenaLayers.Props, false, Own("M_QPlank"), Arena("M_Iron")));
            MeshRenderer overlay = Part("Overlay", pivot, mesh, ArenaLayers.FX, false, Arena("M_EnergyOverlay"), Arena("M_EnergyOverlay"));
            overlay.receiveShadows = false;
            overlay.enabled = false;
            overlays.Add(overlay);
            if (side > 0f) continue;
            MeshRenderer lockBoss = Part("Lock", pivot, "QHallDoorLock", ArenaLayers.Props, false, Own("M_QBronze"));
            lockBoss.transform.localPosition = new Vector3(-(L.HallDoorLeafWidth - 0.005f), QuestLevelMeshes.DoorLockY, -L.HallDoorThickness - 0.028f);
        }

        Transform numerals = ArenaSceneBuilder.Child(QuestNames.CodeNumerals, root.transform,
                                                     new Vector3(0f, L.CodeNumeralY, L.CodeNumeralZ - L.HallDoorHingeZ)).transform;
        StoryAnchors.Add(numerals);
        for (int i = 0; i < QuestNames.CodeNumeralCount; i++)
        {
            MeshRenderer card = ArenaSceneBuilder.Card(QuestNames.CodeNumeral + (i + 1), numerals, new Vector3(L.CodeNumeralX[i], L.CodeNumeralY, L.CodeNumeralZ),
                                                       Quaternion.identity, new Vector2(L.CodeNumeralWidth, L.CodeNumeralHeight), Own("M_QCodeNumeral"));
            CodeCards.Add(card);
        }

        hallDoor = root.AddComponent<QuestTarget>();
        hallDoor.stage = QuestStage.CodeDoor;
        hallDoor.step = 0;
        hallDoor.id = QuestNames.HallDoor;
        hallDoor.aimPoint = ArenaSceneBuilder.Child(QuestNames.AimPoint, root.transform, new Vector3(0f, L.CodeNumeralY, -L.HallDoorThickness - 0.02f)).transform;
        hallDoor.aimRadius = 1.5f;
        hallDoor.visuals = visuals.ToArray();
        hallDoor.overlays = overlays.ToArray();
        // A soft outline: the door is big and flat, a strong rim would light whole boards.
        hallDoor.rimPower = 3.5f;
        hallDoor.rimStrength = 0.35f;
    }

    // ------------------------------------------------------------------ the breach and its patch (3.4, 6.6, 8.3)

    /// <summary>
    /// VaultPatch (short: today's vault between the ribs) and DragonShaft (medium, full) with two groups:
    /// Above (the broken edge and the dark chamber: everything the patch hides) and Below (the heap and its
    /// shadow; QuestLevelLighting adds the grit and dust there). The level tour's render check switches
    /// DragonShaft on in short with Below off: no pixel may change.
    /// </summary>
    private static void Breach(Transform corridor)
    {
        vaultPatch = Part(QuestNames.VaultPatch, corridor, "QCorridorVaultPatch", ArenaLayers.Architecture, false, Own("M_QBlocks")).gameObject;

        dragonShaft = ArenaSceneBuilder.Child(QuestNames.DragonShaft, corridor);
        shaftAbove = ArenaSceneBuilder.Child("Above", dragonShaft.transform);
        shaftBelow = ArenaSceneBuilder.Child("Below", dragonShaft.transform);
        Part("BrokenVault", shaftAbove.transform, "QCorridorBreach", ArenaLayers.Architecture, false, Own("M_QBlocks"));
        Part("Chamber", shaftAbove.transform, "QBreachChamber", ArenaLayers.Architecture, false, Own("M_QRock"));
        Transform heap = ArenaSceneBuilder.Child("RubbleHeap", shaftBelow.transform).transform;
        Part("Mound", heap, "QRubbleMound", ArenaLayers.Floor, false, Own("M_QBlocks"));
        Part("Stones", heap, "QRubbleStones", ArenaLayers.Props, false, Own("M_QBlocks"));
        // The heap sits on its own soft shadow, and the dust it threw lies round it.
        Blob(heap, L.HeapCentre, 4.6f);
        Blob(heap, L.HeapCentre, 3.2f, 0.016f);
    }

    // ------------------------------------------------------------------ the young dragon (3.4)

    /// <summary>
    /// The young dragon's points (QuestLevel.dragonAnchors), each turned to face the player: SmallDragonDrop in the
    /// dark chamber, SmallDragonLand on the heap's flat top, SmallDragonFlee high in the chamber. And the fireball
    /// target (noAim; QuestDragon moves its root): root, AimPoint, a small glowing Core as its visuals and an
    /// empty Body for FX, built switched off at the young dragon's mouth.
    /// </summary>
    private static void YoungDragon(Transform corridor)
    {
        foreach ((string name, Vector3 at) in new[]
        {
            (QuestNames.SmallDragonDrop, L.SmallDragonDrop), (QuestNames.SmallDragonLand, L.SmallDragonLand), (QuestNames.SmallDragonFlee, L.SmallDragonFlee),
        })
        {
            Transform t = ArenaSceneBuilder.Child(name, corridor, at).transform;
            t.rotation = Quaternion.Euler(0f, 180f, 0f);
            StoryDragonAnchors.Add(t);
        }

        GameObject root = ArenaSceneBuilder.Child(QuestNames.Fireball, corridor, L.FireballRest, ArenaLayers.Props);
        MeshRenderer core = ArenaSceneBuilder.MeshObject("Core", root.transform, QuestLevelMeshes.Load("QFireballCore"), ArenaLayers.FX,
                                                         ShadowCastingMode.Off, Own("M_QFireballCore"));
        core.receiveShadows = false;
        ArenaSceneBuilder.Child(QuestNames.Body, root.transform);
        fireball = root.AddComponent<QuestTarget>();
        fireball.stage = QuestStage.CorridorDragon;
        fireball.step = 0;
        fireball.id = QuestNames.Fireball;
        fireball.noAim = true;
        fireball.aimPoint = ArenaSceneBuilder.Child(QuestNames.AimPoint, root.transform).transform;
        fireball.aimRadius = 0.6f;
        fireball.visuals = new Renderer[] { core };
        fireball.overlays = new Renderer[0];
        root.SetActive(false);
    }

    // ------------------------------------------------------------------ the view rule (8.3)

    /// <summary>
    /// The view rule for the new targets (8.3): a target and its marker below the HUD card, above the lower third,
    /// under viewport y 0.62, measured from its stage's station with the game's camera (58 degrees, 16:9). Also
    /// how tall the code's numerals are at 1280 x 720 (3.1: at least 40 pixels). Logged; a break is a warning.
    /// </summary>
    private static void ViewRule(QuestBuildContext q)
    {
        QuestLevel level = q.level;
        float fov = q.arena.mainCamera.fieldOfView;
        float ViewportY(int station, Vector3 p)
        {
            Transform s = level.stations[station];
            Vector3 v = Quaternion.Inverse(s.rotation) * (p - s.position);
            return 0.5f + 0.5f * v.y / (v.z * Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad));
        }
        var lines = new List<string>();
        bool broken = false;
        void Check(string what, int station, Vector3 p)
        {
            float y = ViewportY(station, p);
            bool ok = y > 1f / 3f && y < 0.62f;
            broken |= !ok;
            lines.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} from {1}: viewport y {2:0.000}{3}",
                                    what, QuestNames.StationNames[station], y, ok ? "" : " (OUTSIDE 0.333-0.620)"));
        }
        const int door = 5, corridor = 6;
        float bottom = ViewportY(door, new Vector3(0f, L.CodeNumeralY - L.CodeNumeralHeight * 0.5f, L.CodeNumeralZ));
        float top = ViewportY(door, new Vector3(0f, L.CodeNumeralY + L.CodeNumeralHeight * 0.5f, L.CodeNumeralZ));
        Check("the code's numerals, bottom", door, new Vector3(0f, L.CodeNumeralY - L.CodeNumeralHeight * 0.5f, L.CodeNumeralZ));
        Check("the code's numerals, top", door, new Vector3(0f, L.CodeNumeralY + L.CodeNumeralHeight * 0.5f, L.CodeNumeralZ));
        Check("HallDoor's aim point", door, hallDoor.AimPoint);
        int pixels = Mathf.RoundToInt((top - bottom) * 720f);
        lines.Add("each numeral " + pixels + " px tall at 1280 x 720 (at least 40)");
        broken |= pixels < 40;
        Check("the fireball at the young dragon's mouth", corridor, L.FireballRest);
        Check("the fireball at the ward", corridor, level.WardPoint(corridor, 1.5f));
        Check("the young dragon's root on the heap", corridor, L.SmallDragonLand);
        string report = "[QuestLevel] View rule (8.3): " + string.Join("; ", lines) + ".";
        if (broken) Debug.LogWarning(report + " THE VIEW RULE IS BROKEN.");
        else Debug.Log(report);
    }
}
