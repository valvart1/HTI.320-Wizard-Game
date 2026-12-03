using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using WandArena;
using WandQuest;
using L = QuestLevelLayout;

// The open yard (a team decision of 21 Nov 2026; QUEST-SPEC-ACTS-2-3.md 5.0, 8.3): the view over the right-hand curtain
// wall (a full wall since idea 2 of 23 Nov) and, once the boss has smashed through it, through the hole. Called from
// QuestLevelBuilder.Act3.cs (partial methods): VistaRooms after the yard and the cave stand, VistaShots with Act III's
// tour views, VistaChecks after Act III's checks.
public static partial class QuestLevelBuilder
{
    private static MeshRenderer vistaRidges, vistaClouds, vistaSky;

    static partial void VistaRooms(QuestBuildContext q, Transform yard)
    {
        // The ridges and the cloud sea: far off, lit by the yard's moon, no shadows either way (they lie past the
        // moon's 45 m anyway).
        vistaRidges = Part("VistaRidges", yard, "QVistaRidges", ArenaLayers.Architecture, false, Own("M_QVistaRock"));
        vistaRidges.receiveShadows = false;
        vistaClouds = Part("VistaClouds", yard, "QVistaClouds", ArenaLayers.Architecture, false, Own("M_QVistaCloud"));
        vistaClouds.receiveShadows = false;
        Part("VistaMist", yard, "QVistaMist", ArenaLayers.FXNoReflect, false, QuestLevelLightAssets.Load("M_QVistaMist"),
             QuestLevelLightAssets.Load("M_QVistaVeil")).receiveShadows = false;

        // The sky's dome (Act III's SkyDome renderer): the starry dome and the painted band, on the camera.
        Transform dome = yard.Find("SkyDome");
        vistaSky = dome != null ? dome.GetComponent<MeshRenderer>() : null;
        if (vistaSky == null) { Debug.LogWarning("[QuestLevel] Vista: Room6_Yard/SkyDome not found"); return; }
        vistaSky.sharedMaterials = new[] { Own("M_QSky"), Own("M_QVistaSky") };
        vistaSky.shadowCastingMode = ShadowCastingMode.Off;
        vistaSky.receiveShadows = false;
        dome.position = L.StationYard;
        var follow = dome.gameObject.AddComponent<QuestSkyDome>();
        follow.viewCamera = q.arena.mainCamera;
        // The seen moon, cheated from station 8's place to station 9's on the walk between them (QuestLevelLayout.Vista's
        // MoonGate*; the disc and the halo come under the dome with the lights, QuestLevelLighting.Vista.cs).
        var moon = dome.gameObject.AddComponent<QuestSkyMoon>();
        moon.viewCamera = q.arena.mainCamera;
        moon.fromStation = L.StationYard;
        moon.toStation = L.Station9Camera;
        moon.fromDirection = L.MoonSkyDir;
        moon.toDirection = L.MoonGateDir;
    }

    /// <summary>The dome's transform, for the moon's disc and halo (QuestLevelLighting.Vista.cs).</summary>
    public static Transform VistaSkyDome => vistaSky != null ? vistaSky.transform : null;

    // ------------------------------------------------------------------ the tour

    static partial void VistaShots(List<QuestTourShot> shots, QuestLevelTour tour)
    {
        QuestTourShot Shot(string name, Vector3 at, float pitch, float yaw)
        {
            return new QuestTourShot
            {
                name = name, position = at, pitch = pitch, yaw = yaw, length = QuestLength.Medium, plankPlaced = true, barrierGone = true,
                firstRoom = 6, lastRoom = 7, act = 3,
            };
        }
        Vector3 station9 = L.StationGatehouse - Quaternion.Euler(0f, L.StationGatehouseYaw, 0f) * Vector3.forward * 1.5f;
        // From station 9, turned to the open side; and from beside the hole, over its stump (nobody stands there in play).
        // The tour shows the right-hand wall broken in these views (QuestLevelTour: after the boss's arrival).
        shots.Add(Shot("yard-vista", station9, -8f, 54f));
        // The boss circling out over the drop, as the view follows it from station 8 (turned right and up).
        QuestTourShot circle = Shot("yard-circle", L.StationYard, L.StationYardPitch - 14f, 28f);
        circle.bossClip = "Hover";
        circle.bossTime = 0.3f;
        circle.bossAt = QuestNames.DragonOrbit + "3";
        shots.Add(circle);
        shots.Add(Shot("yard-edge", new Vector3(12.6f, L.YardFloor + L.Eye, 95.5f), -1f, 72f));
    }

    // ------------------------------------------------------------------ checks

    static partial void VistaChecks(QuestBuildContext q)
    {
        QuestLevel level = q.level;
        if (vistaRidges == null || level.stations.Length < 12) return;
        // Every pose the yard is seen from in play: stations 8 and 9 (and turned a little), paths 9-11.
        var poses = new List<(Vector3 at, Quaternion look)>();
        foreach (int s in new[] { 8, 9 })
        {
            Transform t = level.stations[s];
            poses.Add((t.position, t.rotation));
            poses.Add((t.position, Quaternion.Euler(0f, 8f, 0f) * t.rotation));
            poses.Add((t.position, Quaternion.Euler(0f, -8f, 0f) * t.rotation));
        }
        // Station 8 while the view follows the flying boss (QuestDragon.Look.cs: up to 30 deg right and 18 deg up).
        Transform yardStation = level.stations[8];
        foreach (float yaw in new[] { 10f, 20f, 30f })
            foreach (float up in new[] { 0f, 9f, 18f })
                poses.Add((yardStation.position, Quaternion.Euler(yardStation.eulerAngles.x - up, yardStation.eulerAngles.y + yaw, 0f)));
        foreach (QuestPath p in level.paths)
            if (p.to >= 8 && p.to <= 10)
                foreach (Transform w in p.waypoints) poses.Add((w.position, w.rotation));
        float fov = q.arena.mainCamera.fieldOfView, far = level.farClipOutdoor;
        float tanV = Mathf.Tan(fov * 0.5f * Mathf.Deg2Rad), tanH = tanV * 16f / 9f;
        int Past(MeshRenderer r)
        {
            Mesh m = r.GetComponent<MeshFilter>().sharedMesh;
            int past = 0;
            foreach (Vector3 local in m.vertices)
            {
                Vector3 p = r.transform.TransformPoint(local);
                foreach ((Vector3 at, Quaternion look) in poses)
                {
                    Vector3 v = Quaternion.Inverse(look) * (p - at);
                    if (v.z <= 0f || Mathf.Abs(v.x) > v.z * tanH * 1.02f || Mathf.Abs(v.y) > v.z * tanV * 1.02f) continue;
                    if (v.z > far - 0.5f) { past++; break; }
                }
            }
            return past;
        }
        int ridgesPast = Past(vistaRidges), cloudsPast = Past(vistaClouds);
        int ridgeTris = vistaRidges.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3;
        int cloudTris = vistaClouds.GetComponent<MeshFilter>().sharedMesh.triangles.Length / 3;
        // The hole's stump: what stands of the right-hand wall across the bottom of the hole the boss smashes (QuestLevelLayout
        // .BreachOutline) hides the drop behind it, as the ruin's parapet did (never under 0.8 m above the yard).
        float stump = float.MaxValue;
        for (float z = L.BreachZ0; z <= L.BreachZ1; z += 0.05f) stump = Mathf.Min(stump, L.BreachHeight(z));
        string moon = MoonOverRightWall(q, out bool moonClear);
        string report = string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "[QuestLevel] Vista (the open yard): ridges {0} triangles, cloud sea {1}; {2} + {3} vertices in view past the far clip ({4} m) from {5} yard poses; " +
            "the hole's stump {6:0.00} m above the yard; the moon's light from azimuth {7:0} deg, {8:0} deg up, its disc in the sky at azimuth {12:0.#}, {13:0.#} up (from station 9 on {15:0.#}, {16:0.#}); {14}; " +
            "the sky's dome {9} m on the camera, queue {10}; ridges: {11}.",
            ridgeTris, cloudTris, ridgesPast, cloudsPast, far, poses.Count, stump,
            Mathf.Atan2(L.MoonFrom.x, L.MoonFrom.z) * Mathf.Rad2Deg, L.MoonYardElevation, L.VistaSkyRadius, QuestLevelMaterials.SkyQueue, QuestLevelMeshes.VistaStats,
            L.MoonSkyAz, L.MoonSkyElevation, moon, L.MoonGateAz, L.MoonGateElevation);
        if (ridgesPast + cloudsPast > 0 || stump < 0.8f || !moonClear) Debug.LogWarning(report + " THE VISTA BREAKS A RULE.");
        else Debug.Log(report);
    }

    // ------------------------------------------------------------------ the moon over the right-hand wall

    /// <summary>
    /// The seen moon, where the player looks at it: (1) from station 8 before the hole opens, the camera's arrival there and
    /// the Keeper's k08 line, when the right-hand curtain wall still stands whole ("the moon and the mountain peaks still
    /// show above it"), at L.MoonSkyAz/L.MoonSkyElevation, against the yard's walls with the part that falls still in place
    /// (Walls, WallBreach/WallBreachIntact), the gatehouse and the ridges; the same view is the fight's while the boss is on
    /// the ground, with the HUD's panels along the top of the frame: the disc's top must stay below L.MoonHudTop. (2) From
    /// station 9 at the portcullis, the boss's death and "It is over" (QuestSkyMoon has slid it to L.MoonGateAz/
    /// L.MoonGateElevation on the walk there), against the walls with the hole (Walls, WallBreach/WallBreachBroken and
    /// WallBreachHeap), the gatehouse and the ridges; under the stage card and, where it lies over the disc, the step's hint
    /// (L.MoonHintBottom). Rays toward the bright disc (the MoonDisc card's size on the sky's dome times L.MoonDiscFill)
    /// widened by L.MoonWallClearance degrees of sky must all pass. 'clear' = every rule holds (else the Vista's report
    /// warns). Returns the report's words. (The painted band's peaks are not checked: the disc is drawn over the band.)
    /// </summary>
    private static string MoonOverRightWall(QuestBuildContext q, out bool clear)
    {
        string before = MoonSeen(q, 8, new[] { "Walls", "WallBreach/WallBreachIntact", "Gatehouse", "VistaRidges" }, L.MoonSkyAz, L.MoonSkyElevation, false,
                                 "the moon over the right-hand wall from {0} before the hole opens", out bool clear8);
        string after = MoonSeen(q, 9, new[] { "Walls", "WallBreach/WallBreachBroken", "WallBreach/WallBreachHeap", "Gatehouse", "VistaRidges" },
                                L.MoonGateAz, L.MoonGateElevation, true, "the moon from {0} with the hole (slid there on the walk, QuestSkyMoon)", out bool clear9);
        clear = clear8 && clear9;
        return before + "; " + after;
    }

    /// <summary>
    /// One station's seen moon (MoonOverRightWall): the lowest elevation at which the disc and its rim of sky clear 'parts'
    /// (Room6_Yard's children) at azimuth 'az', and where the disc stands in the station's view (16:9) against the HUD's
    /// panels (the stage card and YOUR WARD; with 'hint' also the step's hint under the card). 'what' names the view ({0}:
    /// the station).
    /// </summary>
    private static string MoonSeen(QuestBuildContext q, int stationIndex, string[] parts, float az, float el, bool hint, string what, out bool clear)
    {
        clear = true;
        QuestLevel level = q.level;
        GameObject yard = level.rooms.Length > 6 ? level.rooms[6] : null;
        string name = stationIndex < QuestNames.StationNames.Length ? QuestNames.StationNames[stationIndex] : "station " + stationIndex;
        what = string.Format(what, name);
        if (yard == null || level.stations.Length <= stationIndex || level.stations[stationIndex] == null) return what + ": not checked (no yard or station)";
        var tris = new List<Vector3>();
        var owner = new List<int>();                                    // each triangle's part
        for (int k = 0; k < parts.Length; k++)
        {
            Transform t = yard.transform.Find(parts[k]);
            MeshFilter f = t != null ? t.GetComponent<MeshFilter>() : null;
            if (f == null || f.sharedMesh == null) continue;
            Vector3[] v = f.sharedMesh.vertices;
            for (int i = 0; i < v.Length; i++) v[i] = t.TransformPoint(v[i]);
            int[] ix = f.sharedMesh.triangles;
            for (int i = 0; i < ix.Length; i += 3) { tris.Add(v[ix[i]]); tris.Add(v[ix[i + 1]]); tris.Add(v[ix[i + 2]]); owner.Add(k); }
        }
        if (tris.Count == 0) return what + ": not checked (no walls)";

        // The disc's angular radius: its card on the dome (QuestLevelLighting.Vista.cs, about 1.8 degrees) times the share
        // of the card the bright disc fills (L.MoonDiscFill, T_QMoon's soft edge): about 1.5 degrees.
        float radius = 1.8f;
        Transform dome = VistaSkyDome, disc = dome != null ? dome.Find("MoonDisc") : null;
        if (disc != null) radius = Mathf.Atan2(0.5f * disc.localScale.x, disc.localPosition.magnitude) * Mathf.Rad2Deg;
        radius *= L.MoonDiscFill;
        float reach = radius + L.MoonWallClearance;
        Transform station = level.stations[stationIndex];
        Vector3 eye = station.position;

        // The triangles that could stand in front of the disc (within 15 degrees of its azimuth, above 3 up).
        var near = new List<Vector3>();
        var nearOwner = new List<int>();
        for (int i = 0; i < tris.Count; i += 3)
        {
            float lo = float.MaxValue, hi = float.MinValue, up = float.MinValue;
            for (int j = 0; j < 3; j++)
            {
                Vector3 d = tris[i + j] - eye;
                float a = Mathf.DeltaAngle(az, Mathf.Atan2(d.x, d.z) * Mathf.Rad2Deg);
                lo = Mathf.Min(lo, a);
                hi = Mathf.Max(hi, a);
                up = Mathf.Max(up, Mathf.Atan2(d.y, new Vector2(d.x, d.z).magnitude) * Mathf.Rad2Deg);
            }
            if (hi < -15f || lo > 15f || hi - lo > 180f || up < 3f) continue;
            near.Add(tris[i]); near.Add(tris[i + 1]); near.Add(tris[i + 2]);
            nearOwner.Add(owner[i / 3]);
        }
        bool Clears(float elevation)
        {
            foreach (Vector3 d in MoonRing(az, elevation, reach))
                if (MoonRayHits(eye, d, near)) return false;
            return true;
        }
        // The lowest elevation at which the disc and its rim of sky clear what stands at this azimuth (bisection, 0 .. 45 deg).
        float needed = 90f;
        if (Clears(45f))
        {
            float low = 0f, high = 45f;
            for (int step = 0; step < 14; step++)
            {
                float mid = (low + high) * 0.5f;
                if (Clears(mid)) high = mid; else low = mid;
            }
            needed = high;
        }
        bool seen = el >= needed && Clears(el);
        // What hides it, if anything: the parts a ray toward the disc meets at its elevation.
        var hiders = new List<string>();
        if (!seen)
            foreach (Vector3 d in MoonRing(az, el, reach))
                for (int i = 0; i < near.Count; i += 3)
                    if (!hiders.Exists(h => h.StartsWith(parts[nearOwner[i / 3]] + " ")) && MoonRayHits(eye, d, near.GetRange(i, 3)))
                    {
                        Vector3 c = (near[i] + near[i + 1] + near[i + 2]) / 3f;
                        hiders.Add(string.Format(System.Globalization.CultureInfo.InvariantCulture, "{0} (at {1:0.0}, {2:0.0}, {3:0.0})", parts[nearOwner[i / 3]], c.x, c.y, c.z));
                    }

        // Where the disc stands in the station's view (16:9): its top and its left and right edges.
        Camera cam = q.arena.mainCamera;
        float tanV = Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad), tanH = tanV * 16f / 9f;
        Vector2 Viewport(float a, float e)
        {
            Vector3 v = Quaternion.Inverse(station.rotation) * (Quaternion.Euler(-e, a, 0f) * Vector3.forward);
            return new Vector2(0.5f + 0.5f * v.x / (v.z * tanH), 0.5f + 0.5f * v.y / (v.z * tanV));
        }
        Vector2 middle = Viewport(az, el);
        float top = Viewport(az, el + radius).y;
        float left = Viewport(az - radius, el).x, right = Viewport(az + radius, el).x;
        float limit = L.MoonHudTop;
        bool underHint = hint && right > L.MoonHintLeft && left < L.MoonHintRight;
        if (underHint) limit = Mathf.Min(limit, L.MoonHintBottom);
        bool belowHud = top <= limit;
        clear = seen && belowHud;

        return string.Format(System.Globalization.CultureInfo.InvariantCulture,
            "{0}: its disc ({1:0.0} deg across) and {2:0.00} deg of sky round it clear what stands from {3:0.00} deg up at azimuth {4:0.##} ({5}: {6:0.##} up); " +
            "in that view its middle at viewport ({7:0.000}, {8:0.000}), x {9:0.000} .. {10:0.000}, its top at y {11:0.000} (the HUD's panels from {12:0.000}{13}{14})",
            what, radius * 2f, L.MoonWallClearance, needed, az, seen ? "clear" : "HIDDEN by " + string.Join(", ", hiders), el,
            middle.x, middle.y, left, right, top, limit, underHint ? ", the step's hint" : "", belowHud ? "" : ": BEHIND THE HUD");
    }

    /// <summary>Directions toward a disc in the sky and its rim: its middle, 12 halfway out, 32 on the rim of 'radius' degrees.</summary>
    private static Vector3[] MoonRing(float azimuth, float elevation, float radius)
    {
        var points = new Vector3[45];
        Quaternion toward = Quaternion.Euler(-elevation, azimuth, 0f);
        points[0] = toward * Vector3.forward;
        for (int i = 0; i < 12; i++)
            points[1 + i] = toward * Quaternion.AngleAxis(i * 30f, Vector3.forward) * Quaternion.Euler(radius * 0.5f, 0f, 0f) * Vector3.forward;
        for (int i = 0; i < 32; i++)
            points[13 + i] = toward * Quaternion.AngleAxis(i * 11.25f, Vector3.forward) * Quaternion.Euler(radius, 0f, 0f) * Vector3.forward;
        return points;
    }

    /// <summary>Whether a ray from 'from' along 'direction' meets any of the triangles (Moller-Trumbore, both faces).</summary>
    private static bool MoonRayHits(Vector3 from, Vector3 direction, List<Vector3> tris)
    {
        for (int i = 0; i < tris.Count; i += 3)
        {
            Vector3 a = tris[i], e1 = tris[i + 1] - a, e2 = tris[i + 2] - a;
            Vector3 p = Vector3.Cross(direction, e2);
            float det = Vector3.Dot(e1, p);
            if (Mathf.Abs(det) < 1e-9f) continue;
            float inv = 1f / det;
            Vector3 s = from - a;
            float u = Vector3.Dot(s, p) * inv;
            if (u < 0f || u > 1f) continue;
            Vector3 qv = Vector3.Cross(s, e1);
            float v = Vector3.Dot(direction, qv) * inv;
            if (v < 0f || u + v > 1f) continue;
            if (Vector3.Dot(e2, qv) * inv > 0.01f) return true;
        }
        return false;
    }
}
