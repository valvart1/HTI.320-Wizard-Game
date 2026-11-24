using System.Collections.Generic;
using System.Globalization;
using UnityEngine;
using UnityEngine.Rendering;
using WandArena;
using WandQuest;
using L = QuestLevelLayout;

// The castle seen from outside, for the title screen: QuestLevel.castleExterior (built inactive: only the title shows it,
// through QuestCastleExterior on the level's root), titlePose and titleDive (under Stations), and the level tour's title
// views. Called at the end of QuestLevelBuilder.Build, after the rooms' checks, so nothing of the quest counts or sees it.
// Positions in QuestLevelLayout.Castle.cs, meshes in QuestLevelMeshes.Castle.cs, materials in QuestLevelMaterials.Castle.cs.
public static partial class QuestLevelBuilder
{
    /// <summary>The exterior's object name under the level's root.</summary>
    public const string CastleExteriorName = "CastleExterior";

    private static void Castle(QuestBuildContext q)
    {
        QuestLevelMaterials.CastleMaterials();
        QuestLevelMeshes.CastleMeshes();
        QuestLevel level = q.level;

        GameObject exterior = ArenaSceneBuilder.Child(CastleExteriorName, q.levelRoot);
        Transform root = exterior.transform;
        // Stone and rock throw the moon's shadow (when the title's shadow distance reaches them); far things do not.
        Part("Crag", root, "QCastleCrag", ArenaLayers.Architecture, true, Own("M_QCastleRock"), Own("M_QVistaRock"));
        Part("Walls", root, "QCastleWalls", ArenaLayers.Architecture, true, Own("M_QCastleStone"), Own("M_QFlag"), Own("M_QPlank"), Arena("M_Iron"), Own("M_QVistaRock"))
            .shadowCastingMode = ShadowCastingMode.TwoSided;
        Part("Roofs", root, "QCastleRoofs", ArenaLayers.Architecture, true, Own("M_QCastleRoof")).shadowCastingMode = ShadowCastingMode.TwoSided;
        MeshRenderer lights = Part("Glass", root, "QCastleGlass", ArenaLayers.Architecture, false, Own("M_QCastleWindow"), Own("M_QCastleWindowGlow"));
        lights.receiveShadows = false;
        MeshRenderer goldWindows = Part("WindowsGold", root, "QCastleWindowsGold", ArenaLayers.Architecture, false, Own("M_QCastleWindow"), Own("M_QCastleWindowGlow"));
        goldWindows.receiveShadows = false;
        goldWindows.enabled = false;
        var windows = new Renderer[QuestLevelMeshes.CastleWindowGroups];
        for (int i = 0; i < windows.Length; i++)
        {
            windows[i] = Part("Windows" + (i + 1), root, "QCastleWindows" + (i + 1), ArenaLayers.Architecture, false, Own("M_QCastleWindow"), Own("M_QCastleWindowGlow"));
            windows[i].receiveShadows = false;
        }
        Part("Banners", root, "QCastleBanners", ArenaLayers.Architecture, false, Own("M_QCastleBanner"));
        Part("Cliff", root, "QCastleCliff", ArenaLayers.Architecture, true, Own("M_QCastleRock"), Own("M_QVistaRock"));
        Part("Mountain", root, "QCastleMountain", ArenaLayers.Architecture, true, Own("M_QCastleRock"), Own("M_QVistaRock"));
        Part("Range", root, "QCastleRange", ArenaLayers.Architecture, false, Own("M_QVistaRock")).receiveShadows = false;

        // The title's own sky on the camera (as the yard's): the stars and the night's gradient, the moon's disc and a faint
        // halo where the title's picture has them (TITLE FX adds its own halo and glow round it).
        MeshRenderer sky = Part("Sky", root, "QCastleSky", ArenaLayers.FXNoReflect, false, Own("M_QSky"));
        sky.receiveShadows = false;
        sky.transform.position = L.TitlePosition;
        sky.gameObject.AddComponent<QuestSkyDome>().viewCamera = q.arena.mainCamera;
        Vector3 moon = L.TitleMoonDir;
        float discAt = L.VistaSkyRadius - 1.5f, discSize = 2f * discAt * Mathf.Tan(L.TitleMoonSize * 0.5f * Mathf.Deg2Rad) / 0.84f;
        MeshRenderer halo = ArenaSceneBuilder.Card("MoonHalo", sky.transform, Vector3.zero, Quaternion.identity, Vector2.one * discSize * 5.5f,
                                                   QuestLevelMaterials.Load("M_QMoonHalo"), ArenaLayers.FXNoReflect);
        halo.transform.localPosition = moon * (L.VistaSkyRadius - 1f);
        halo.transform.localRotation = Quaternion.LookRotation(moon);
        MeshRenderer disc = ArenaSceneBuilder.Card("MoonDisc", sky.transform, Vector3.zero, Quaternion.identity, Vector2.one * discSize,
                                                   QuestLevelMaterials.Load("M_QCastleMoon"), ArenaLayers.FXNoReflect);
        disc.transform.localPosition = moon * discAt;
        disc.transform.localRotation = Quaternion.LookRotation(moon);

        // Warm light where the dive ends: halos round the temple gate's lanterns; the dragon's glow deep in the cave's mouth.
        var lanternHalos = new List<Renderer>();
        foreach (float s in new[] { -1f, 1f })
            lanternHalos.Add(ArenaSceneBuilder.Card("LanternHalo", root, new Vector3(s * 2.75f, L.TerraceY + 3.0f, L.TempleGateFrontZ - 0.75f), Quaternion.identity,
                                   new Vector2(2.2f, 2.2f), QuestLevelLightAssets.Load("M_QLightHalo"), ArenaLayers.FXNoReflect));
        ArenaSceneBuilder.Card("LairGlow", root, L.CaveMouth + new Vector3(0f, 1.8f, 3.2f), Quaternion.identity, new Vector2(6.5f, 5f),
                               QuestLevelLightAssets.Load("M_QLightLairGlow"), ArenaLayers.FXNoReflect);
        // The prologue's golden light (QuestCastleExterior drives them; off outside the prologue): a great soft glow over the keep,
        // drawn toward the title's camera so it lies over the castle, and a pillar of light over the sanctum's crystal.
        Vector3 toCamera = (L.TitlePosition - new Vector3(0f, 40f, 66f)).normalized;
        MeshRenderer keepGlow = ArenaSceneBuilder.Card("KeepGlow", root, new Vector3(0f, 40f, 66f) + toCamera * 30f, Quaternion.LookRotation(-toCamera),
                                                       new Vector2(110f, 80f), QuestLevelMaterials.Load("M_QCastleGoldGlow"), ArenaLayers.FXNoReflect);
        keepGlow.enabled = false;
        Vector3 flat = new Vector3(toCamera.x, 0f, toCamera.z).normalized;
        MeshRenderer lightPillar = ArenaSceneBuilder.Card("LightPillar", root, new Vector3(0f, 52f, 46f) + flat * 12f, Quaternion.LookRotation(-flat),
                                                          new Vector2(16f, 96f), QuestLevelMaterials.Load("M_QCastleGoldGlow"), ArenaLayers.FXNoReflect);
        lightPillar.enabled = false;
        exterior.SetActive(false);
        level.castleExterior = exterior;

        // The title's pose and the dive, beside the stations.
        Transform stations = level.stations.Length > 0 && level.stations[0] != null ? level.stations[0].parent : q.levelRoot;
        Transform Pose(string name, Vector3 at, float pitch, float yaw)
        {
            Transform t = ArenaSceneBuilder.Child(name, stations, at).transform;
            t.position = at;
            t.rotation = Quaternion.Euler(pitch, yaw, 0f);
            return t;
        }
        level.titlePose = Pose("TitlePose", L.TitlePosition, L.TitlePitch, L.TitleYaw);
        var dive = new Transform[L.TitleDive.Length];
        for (int i = 0; i < dive.Length; i++) dive[i] = Pose("TitleDive" + (i + 1), L.TitleDive[i].at, L.TitleDive[i].pitch, L.TitleDive[i].yaw);
        level.titleDive = dive;

        // The switch: the exterior and the title's light from TitleShown to TitleEnded.
        var castle = q.levelRoot.gameObject.AddComponent<QuestCastleExterior>();
        castle.level = level;
        castle.exterior = exterior;
        castle.viewCamera = q.arena.mainCamera;
        castle.farClip = L.TitleFarClip;
        castle.ambient = QuestGreybox.Ambient(0x2A3A58, 0x1B2537, 0x0D1017, 0x66728A, 0.0009f);
        castle.moonColor = ArenaEditorUtil.Hex(L.TitleLightColor);
        castle.moonIntensity = L.TitleLightIntensity;
        castle.moonForward = L.TitleLightForward;
        // The prologue: the windows in groups (the order they go out), the torches, the golden glows, the gold and the dark light.
        castle.windowGroups = windows;
        castle.lights = lights;
        castle.goldWindows = goldWindows;
        castle.lightGlows = lanternHalos.ToArray();
        castle.keepGlow = keepGlow;
        castle.lightPillar = lightPillar;
        castle.goldMoonColor = ArenaEditorUtil.Hex(0xF2DCB8);
        castle.goldMoonIntensity = 3.5f;
        castle.goldAmbient = QuestGreybox.Ambient(0x4E4236, 0x3A3027, 0x1A1612, 0x66728A, 0.0009f);
        castle.darkMoonColor = ArenaEditorUtil.Hex(0x6A7FB0);
        castle.darkMoonIntensity = 1.0f;
        castle.darkAmbient = QuestGreybox.Ambient(0x141B2A, 0x0E131D, 0x07090D, 0x66728A, 0.0009f);

        TitleShots(q, castle);
        CastleChecks(q);
    }

    /// <summary>The level tour's title views (QuestLevelTour.Title.cs): the title's pose and every waypoint of the dive.</summary>
    private static void TitleShots(QuestBuildContext q, QuestCastleExterior castle)
    {
        var tour = q.levelRoot.GetComponent<QuestLevelTour>();
        if (tour == null) return;
        tour.castle = castle;
        QuestTourShot Shot(string name, Vector3 at, float pitch, float yaw) => new QuestTourShot
        {
            name = name, position = at, pitch = pitch, yaw = yaw, lit = false, lastRoom = 3, title = true,
        };
        var shots = new List<QuestTourShot>(tour.shots) { Shot("title", L.TitlePosition, L.TitlePitch, L.TitleYaw) };
        for (int i = 0; i < L.TitleDive.Length; i++) shots.Add(Shot("title-dive-" + (i + 1), L.TitleDive[i].at, L.TitleDive[i].pitch, L.TitleDive[i].yaw));
        // Two looks at the exterior from elsewhere, for its builders: from high above (its plan), and from the east.
        // The prologue's light at the title's pose: each beat a few seconds in, beat 3 twice (draining, then dark).
        foreach ((string name, int beat, float seconds) in new[] { ("title-prologue-1", 1, 3f), ("title-prologue-2", 2, 3f), ("title-prologue-3a", 3, 2.6f),
                                                                    ("title-prologue-3b", 3, 5.4f), ("title-prologue-4", 4, 2f), ("title-prologue-5", 5, 3.5f) })
        {
            QuestTourShot p = Shot(name, L.TitlePosition, L.TitlePitch, L.TitleYaw);
            p.prologueBeat = beat;
            p.prologueSeconds = seconds;
            shots.Add(p);
        }
        shots.Add(Shot("title-plan", new Vector3(-20f, 520f, 140f), 90f, 0f));
        shots.Add(Shot("title-east", new Vector3(150f, 70f, 10f), 12f, -60f));
        tour.shots = shots.ToArray();
    }

    /// <summary>The exterior's budget and the title fields' rules (QuestCastleExterior.Problems), logged; a broken rule is an error.</summary>
    private static void CastleChecks(QuestBuildContext q)
    {
        QuestLevel level = q.level;
        int renderers = 0, materials = 0;
        var distinct = new HashSet<Material>();
        foreach (Renderer r in level.castleExterior.GetComponentsInChildren<Renderer>(true))
        {
            renderers++;
            foreach (Material m in r.sharedMaterials) if (m != null && distinct.Add(m)) materials++;
        }
        int lights = level.castleExterior.GetComponentsInChildren<Light>(true).Length;
        List<string> problems = QuestCastleExterior.Problems(level);
        if (QuestLevelMeshes.CastleTriangles > 60000) problems.Add("over the budget of 60000 triangles");
        if (lights > 0) problems.Add("the exterior has its own lights");
        string report = string.Format(CultureInfo.InvariantCulture,
            "[QuestLevel] The castle's exterior (the title): {0} triangles ({1}), {2} renderers, {3} materials, {4} lights; built inactive; " +
            "the title's pose at ({5:0.0}, {6:0.0}, {7:0.0}) pitch {8:0.0} yaw {9:0.0}, {10} dive waypoints; the cloud deck's top at y {11:0}; " +
            "the title's moon at azimuth {12:0}, {13:0} deg up.",
            QuestLevelMeshes.CastleTriangles, QuestLevelMeshes.CastleStats, renderers, materials, lights,
            L.TitlePosition.x, L.TitlePosition.y, L.TitlePosition.z, L.TitlePitch, L.TitleYaw, level.titleDive.Length, L.CloudDeck,
            L.TitleMoonAz, L.TitleMoonElevation);
        if (problems.Count > 0) Debug.LogError(report + " PROBLEMS: " + string.Join("; ", problems));
        else Debug.Log(report);
    }
}
