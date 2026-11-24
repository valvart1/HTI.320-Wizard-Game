using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WandQuest
{
    /// <summary>The camera's way from one station to another.</summary>
    [Serializable]
    public class QuestPath
    {
        [Tooltip("Points the camera rig passes between the two stations (not the stations themselves). May be empty.")]
        public Transform[] waypoints = new Transform[0];
        [Tooltip("Seconds the move takes.")]
        public float seconds = 5f;
        [Tooltip("The station it starts from and the one it leads to (indices into QuestLevel.stations): the director looks a path up by them.")]
        public int from, to;
        [Tooltip("The waypoint at which the room groups swap (QuestCameraMover reports it passed); -1 = none.")]
        public int swapAt = -1;
        [Tooltip("The footsteps on the way (QuestTravelFx): Stone, Stairs (one per riser) or None (a push-in).")]
        public QuestFootsteps footsteps = QuestFootsteps.Stone;
    }

    /// <summary>
    /// A part of a room that exists only in some lengths (QuestLevel.lengthParts): it is shown when the run
    /// plays 'stage' (withStage) or when it does not (!withStage). The hall's door and its numerals belong to the
    /// code door; the corridor's breach to the young dragon, and its patch is shown when the young dragon is not
    /// in the run; the sanctum's vision card to the ascent (GateKey).
    /// </summary>
    [Serializable]
    public struct QuestLengthPart
    {
        public GameObject part;
        public QuestStage stage;
        public bool withStage;
    }

    /// <summary>
    /// The level's directory: everything in the scene that the gameplay and the effects need to find. The level
    /// builder creates the objects and fills these fields (QuestSceneBuilder checks that nothing is missing,
    /// QuestLevel.Problems against the stage table); the other scripts read them through QuestLevel.Instance and
    /// never search the scene by name.
    /// Distances are metres and the way through the temple runs along +z. Act I's floors are at y = 0, the gate
    /// chamber and the yard at y 6.0, the cave at y 10.5; the stair joins them.
    /// </summary>
    [DefaultExecutionOrder(-70)]
    public class QuestLevel : MonoBehaviour
    {
        public static QuestLevel Instance { get; private set; }

        [Header("Camera: where the CameraRig stands at each stage, and the ways between")]
        [Tooltip("Poses for the CameraRig (eye height, looking at the stage), in QuestNames.StationNames order: Entrance, Chasm, Barrier, Sanctum, Victory, HallDoor, Corridor, Gate, Yard, Gatehouse, Cave, Dawn.")]
        public Transform[] stations = new Transform[0];
        [Tooltip("The ways between stations; each names its 'from' and 'to'. Paths 0-3 are Act I's (short uses all four).")]
        public QuestPath[] paths = new QuestPath[0];

        [Header("Rooms (for switching far rooms off): Hall, Chasm, Corridor, Sanctum, Stairs, GateChamber, Yard, Cave")]
        public GameObject[] rooms = new GameObject[0];
        [Tooltip("Parts of Act I's rooms that exist only in some lengths (the hall's door, the corridor's breach or its patch, the vision card).")]
        public QuestLengthPart[] lengthParts = new QuestLengthPart[0];

        [Header("Targets: every QuestTarget of the level (the four below among them)")]
        public QuestTarget[] targets = new QuestTarget[0];

        [Header("Act I's four targets")]
        public QuestTarget lantern;
        public QuestTarget plank;
        public QuestTarget barrier;
        public QuestTarget crystal;

        [Header("1 Lantern")]
        [Tooltip("Where the lantern's flame burns (the flame itself is part of the level's flame mesh).")]
        public Transform lanternFlame;

        [Header("2 Plank")]
        [Tooltip("The plank's pose (position and rotation of the Plank object) when it lies in place as the bridge.")]
        public Transform plankSlot;
        [Tooltip("The plane the levitated plank moves in: its position is a point of the plane, +z its normal, " +
                 "+x and +y the directions the bounds below are measured along. The slot and the plank's start, " +
                 "lifted by plankHover, lie in it.")]
        public Transform plankPlane;
        [Tooltip("How far the plank may go in the plane, in the plane's local x and y (metres).")]
        public Vector2 plankPlaneMin = new Vector2(-4f, 0.3f), plankPlaneMax = new Vector2(4f, 2.5f);
        [Tooltip("Height above its resting place at which the plank floats (metres).")]
        public float plankHover = 1.0f;
        [Tooltip("The plank's size: x = width, y = thickness, z = length (metres).")]
        public Vector3 plankSize = new Vector3(1f, 0.14f, 5f);

        [Header("3 Barrier")]
        [Tooltip("Width and height of the barrier wall (metres). It stands at the Barrier target, facing the player (-z).")]
        public Vector2 barrierSize = new Vector2(4.4f, 4.6f);

        [Header("4 Crystal")]
        [Tooltip("The middle of the crystal.")]
        public Transform crystalCore;
        [Tooltip("Lights that only shine once the crystal is restored, saved at their full intensity. " +
                 "The effects switch them off at the start and raise them as the crystal wakes.")]
        public Light[] restoredLights = new Light[0];
        [Tooltip("Glowing things that only show once the crystal is restored (runes, veins, wall crystals), with " +
                 "their full colour in the material. The effects scale that colour from 0 to 1.")]
        public Renderer[] restoredGlows = new Renderer[0];

        [Header("Act I's ambient light and fog: before the lantern burns, after, and once the crystal shines")]
        public QuestAmbient ambientDark;
        public QuestAmbient ambientLit;
        public QuestAmbient ambientRestored;
        [Tooltip("The three lighting states of each act (index 0 = Act I, which mirrors the three fields above).")]
        public QuestActLight[] actLights = new QuestActLight[0];

        [Header("The moon and the far clip (8.3): LEVEL sets the values; FX's QuestLighting applies the yard's at RoomsSwapped(2)")]
        [Tooltip("The one directional light (Lights/Moon, with the arena's MoonBeams).")]
        public Light moon;
        [Tooltip("Its settings in Act I (as built: the cookie of the temple's pools of moonlight).")]
        public QuestMoonState moonActI;
        [Tooltip("Its settings in the yard and the cave: no cookie, the yard's colour and intensity, real shadows (2048, 1-2 cascades, 45 m).")]
        public QuestMoonState moonYard;
        [Tooltip("The camera's far clip indoors (Act I, the stair, the gate chamber) and in the yard and the cave (the sky dome is 55 m away).")]
        public float farClipIndoor = 45f, farClipOutdoor = 80f;

        [Header("Carried objects: the plank's and the key's (PlankController, the HUD's drop zone, the carry's effects)")]
        public QuestCarry[] carries = new QuestCarry[0];

        [Header("The dragon: the wrappers QuestDragon moves and its named points")]
        [Tooltip("The boss's wrapper. Its models are direct children with a QuestDragonModel: the grey box (placeholder) and FX's real one; " +
                 "QuestDragonModel.Use picks one. QuestDragon moves and turns the wrapper, never scales it.")]
        public Transform dragon;
        [Tooltip("The young dragon's wrapper, the same way; each model's localScale under it is its fitted size (QuestDragonTimes.scale or fallbackScale).")]
        public Transform smallDragon;
        [Tooltip("Named points of its flight: SmallDragonDrop, SmallDragonLand, SmallDragonFlee, DragonSky, DragonLand, DragonOrbit1..N (6-8), DragonDiveStart, DragonPullUp, DragonCrash.")]
        public Transform[] dragonAnchors = new Transform[0];
        [Tooltip("Every other named point of the new stages (QuestNames): CodeNumerals, HallDoorLeaves, VisionCard, StairDoorLeaves, StairsLanding, GateKeySlot, ...")]
        public Transform[] anchors = new Transform[0];

        [Header("The cave's restored state (the final crystal)")]
        public Light[] finalLights = new Light[0];
        public Renderer[] finalGlows = new Renderer[0];

        [Header("The title screen (LEVEL builds these; GAMEPLAY moves the camera; FX dresses the sky)")]
        [Tooltip("The camera's pose for the title: high in the night sky, the castle on its crag, the range and the moon behind.")]
        public Transform titlePose;
        [Tooltip("The dive from the title pose into the castle (waypoints, in order); the screen fades to black at its end and the quest starts at the first station.")]
        public Transform[] titleDive = new Transform[0];
        [Tooltip("The castle seen from outside (towers, walls, keep, the crag): active only during the title and its dive, never in the quest.")]
        public GameObject castleExterior;

        // ---------------------------------------------------------------- lookups

        /// <summary>The first target of a stage (null for Victory or a stage the level lacks).</summary>
        public QuestTarget TargetFor(QuestStage stage)
        {
            return TargetFor(stage, 0);
        }

        /// <summary>
        /// The target of a step: the stage's target with that step, or, if it has none of its own, the stage's
        /// target with the highest step below it (one fireball target serves both of the young dragon's steps).
        /// </summary>
        public QuestTarget TargetFor(QuestStage stage, int step)
        {
            switch (stage)
            {
                // Act I's four: the named fields (the level may also list them in targets).
                case QuestStage.Lantern: return lantern;
                case QuestStage.Chasm: return plank;
                case QuestStage.Barrier: return barrier;
                case QuestStage.Crystal: return crystal;
                case QuestStage.Victory: return null;
            }
            QuestTarget best = null;
            foreach (QuestTarget target in targets)
            {
                if (target == null || target.stage != stage || target.step > step) continue;
                if (best == null || target.step > best.step) best = target;
            }
            return best;
        }

        /// <summary>Every target of a stage, by step.</summary>
        public List<QuestTarget> TargetsFor(QuestStage stage)
        {
            var list = new List<QuestTarget>();
            QuestTarget named = stage <= QuestStage.Crystal ? TargetFor(stage) : null;
            if (named != null) list.Add(named);
            foreach (QuestTarget target in targets)
                if (target != null && target.stage == stage && !list.Contains(target)) list.Add(target);
            list.Sort((a, b) => a.step.CompareTo(b.step));
            return list;
        }

        /// <summary>Every target of the level (targets, and Act I's four if the level did not list them).</summary>
        public List<QuestTarget> AllTargets()
        {
            var list = new List<QuestTarget>();
            foreach (QuestTarget target in new[] { lantern, plank, barrier, crystal })
                if (target != null && !list.Contains(target)) list.Add(target);
            foreach (QuestTarget target in targets)
                if (target != null && !list.Contains(target)) list.Add(target);
            return list;
        }

        /// <summary>The index of the path from one station to another (-1 if there is none).</summary>
        public int PathIndex(int from, int to)
        {
            for (int i = 0; i < paths.Length; i++)
                if (paths[i] != null && paths[i].from == from && paths[i].to == to) return i;
            return -1;
        }

        /// <summary>A named point (anchors and dragonAnchors; null if the level has none of that name).</summary>
        public Transform Anchor(string name)
        {
            foreach (Transform t in anchors)
                if (t != null && t.name == name) return t;
            foreach (Transform t in dragonAnchors)
                if (t != null && t.name == name) return t;
            return null;
        }

        /// <summary>
        /// Where the ward stands at a station (2.4): 'metres' (the stage row's wardMetres, 1.5) before the
        /// station's camera along its forward direction made level, at the camera's height. The Shield's disc forms
        /// there; fire and Shades' blows land on it. One rule for every stage, so GAMEPLAY and FX agree.
        /// </summary>
        public Vector3 WardPoint(int station, float metres)
        {
            if (station < 0 || station >= stations.Length || stations[station] == null) return Vector3.zero;
            Transform s = stations[station];
            Vector3 forward = Vector3.ProjectOnPlane(s.forward, Vector3.up);
            if (forward.sqrMagnitude < 1e-6f) forward = Vector3.forward;
            return s.position + forward.normalized * metres;
        }

        /// <summary>The carry of a target (the plank's, the key's); false if it is not carried.</summary>
        public bool CarryFor(QuestTarget target, out QuestCarry carry)
        {
            foreach (QuestCarry c in carries)
            {
                if (target != null && c.target == target)
                {
                    carry = c;
                    return true;
                }
            }
            carry = default;
            return false;
        }

        // ---------------------------------------------------------------- light and rooms

        /// <summary>
        /// Act I's ambient light and fog. lit: 0 = the dark hall, 1 = the lantern burns. restored: 0..1 blends
        /// on toward the restored crystal's light. The effects animate both; nothing else touches RenderSettings.
        /// </summary>
        public void ApplyLighting(float lit, float restored)
        {
            Apply(QuestAmbient.Lerp(QuestAmbient.Lerp(ambientDark, ambientLit, Mathf.Clamp01(lit)), ambientRestored, Mathf.Clamp01(restored)));
        }

        /// <summary>One act's ambient light and fog (act 1 = the three fields above; 2 and 3 from actLights).</summary>
        public void ApplyLighting(int act, float lit, float restored)
        {
            if (act <= 1 || actLights.Length < act)
            {
                ApplyLighting(lit, restored);
                return;
            }
            QuestActLight l = actLights[act - 1];
            Apply(QuestAmbient.Lerp(QuestAmbient.Lerp(l.dark, l.lit, Mathf.Clamp01(lit)), l.restored, Mathf.Clamp01(restored)));
        }

        private static void Apply(QuestAmbient a)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = a.sky;
            RenderSettings.ambientEquatorColor = a.equator;
            RenderSettings.ambientGroundColor = a.ground;
            RenderSettings.fogColor = a.fog;
            RenderSettings.fogDensity = a.fogDensity;
        }

        /// <summary>
        /// Shows the rooms up to and including index 'last' and hides the ones beyond (their lights too). The
        /// rooms lie in a row, so a hidden room is one the player could not see anyway: this only saves time.
        /// </summary>
        public void ShowRoomsUpTo(int last)
        {
            ShowRooms(0, last);
        }

        /// <summary>Shows the rooms first..last and hides every other one.</summary>
        public void ShowRooms(int first, int last)
        {
            for (int i = 0; i < rooms.Length; i++)
            {
                bool show = i >= first && i <= last;
                if (rooms[i] != null && rooms[i].activeSelf != show) rooms[i].SetActive(show);
            }
        }

        /// <summary>Shows the length parts that belong to a run of these stages and hides the others.</summary>
        public void ShowLengthParts(IList<QuestStage> run)
        {
            foreach (QuestLengthPart p in lengthParts)
            {
                if (p.part == null) continue;
                bool show = run != null && run.Contains(p.stage) == p.withStage;
                if (p.part.activeSelf != show) p.part.SetActive(show);
            }
        }

        // ---------------------------------------------------------------- the contract check

        /// <summary>The named points each stage needs (8.3), checked by Problems().</summary>
        public static string[] RequiredAnchors(QuestStage stage)
        {
            switch (stage)
            {
                case QuestStage.CodeDoor: return new[] { QuestNames.CodeNumerals, QuestNames.HallDoorLeaves };
                case QuestStage.CorridorDragon: return new[] { QuestNames.SmallDragonDrop, QuestNames.SmallDragonLand, QuestNames.SmallDragonFlee };
                case QuestStage.Crystal: return new[] { QuestNames.VisionCard, QuestNames.StairDoorLeaves, QuestNames.StairsLanding };
                case QuestStage.GateShades: return new[] { QuestNames.ShadeStart1, QuestNames.ShadeStart2 };
                case QuestStage.GateKey: return new[] { QuestNames.GateKeySlot, QuestNames.GateKeyPlane, QuestNames.GateKeyChain, QuestNames.GateLeaves };
                case QuestStage.DragonFire: return new[] { QuestNames.DragonSky, QuestNames.DragonLand };
                case QuestStage.DragonDive:
                {
                    var names = new List<string>();
                    for (int i = 1; i <= QuestNames.DragonOrbitMin; i++) names.Add(QuestNames.DragonOrbit + i);
                    names.AddRange(new[] { QuestNames.DragonDiveStart, QuestNames.DragonPullUp, QuestNames.DragonCrash });
                    return names.ToArray();
                }
                case QuestStage.DragonPortcullis: return new[] { QuestNames.PortcullisDown };
                case QuestStage.CaveShades: return new[] { QuestNames.ShadeStart3, QuestNames.ShadeStart4 };
                case QuestStage.FinalCrystal: return new[] { QuestNames.FinalCrystalCore, QuestNames.DawnSky, QuestNames.DawnLight };
                default: return new string[0];
            }
        }

        /// <summary>The parts of Act I's rooms that exist only in some lengths (8.3), by object name: shown with (or without) their stage.</summary>
        public static readonly (string name, QuestStage stage, bool withStage)[] RequiredLengthParts =
        {
            (QuestNames.HallDoor, QuestStage.CodeDoor, true),               // the door and its numerals: medium, full
            (QuestNames.DragonShaft, QuestStage.CorridorDragon, true),      // the breach: medium, full
            (QuestNames.VaultPatch, QuestStage.CorridorDragon, false),      // the vault whole: short
            (QuestNames.VisionCard, QuestStage.GateKey, true),              // the vision: medium, full
        };

        /// <summary>The moving targets (8.3): GAMEPLAY moves their roots, FX builds their bodies under the empty child Body.</summary>
        public static bool IsMoving(QuestTarget target)
        {
            if (target == null) return false;
            return target.enemy != QuestEnemyKind.None || target.id == QuestNames.Fireball || target.id == QuestNames.DragonBreath ||
                   target.id == QuestNames.DragonChest || target.id == QuestNames.DragonHead;
        }

        /// <summary>What the level builder still has to fill in, checked against the spell table on the same object.</summary>
        public List<string> Problems()
        {
            var events = GetComponent<QuestEvents>();
            if (events != null && events.spells != null) return Problems(events.spells);
            QuestSpellTable defaults = ScriptableObject.CreateInstance<QuestSpellTable>();
            try { return Problems(defaults); }
            finally
            {
                if (Application.isPlaying) Destroy(defaults);
                else DestroyImmediate(defaults);
            }
        }

        /// <summary>What the level builder still has to fill in for every stage some length of the table plays (empty = the contract is met).</summary>
        public List<string> Problems(QuestSpellTable table)
        {
            var problems = new List<string>();
            void Need(bool ok, string what) { if (!ok) problems.Add(what); }

            // ---- stations, paths, rooms
            int stationCount = QuestNames.StationNames.Length;
            Need(stations.Length == stationCount, "stations must hold " + stationCount + " poses (" + string.Join(", ", QuestNames.StationNames) + "), has " + stations.Length);
            for (int i = 0; i < stations.Length; i++) Need(stations[i] != null, "stations[" + i + "] is empty");
            for (int i = 0; i < paths.Length; i++)
            {
                QuestPath p = paths[i];
                Need(p != null && p.seconds > 0f, "paths[" + i + "].seconds must be above 0");
                if (p == null) continue;
                Need(p.from >= 0 && p.from < stations.Length && p.to >= 0 && p.to < stations.Length && p.from != p.to,
                     "paths[" + i + "] must lead from one station to another (from " + p.from + ", to " + p.to + ")");
                foreach (Transform waypoint in p.waypoints) Need(waypoint != null, "paths[" + i + "] has an empty waypoint");
                Need(p.swapAt >= -1 && p.swapAt < Mathf.Max(0, p.waypoints.Length), "paths[" + i + "].swapAt must be -1 or one of its waypoints");
            }
            for (int i = 0; i < 4; i++)
                Need(i < paths.Length && paths[i] != null && paths[i].from == i && paths[i].to == i + 1, "paths[" + i + "] must lead from station " + i + " to " + (i + 1) + " (Act I)");
            Need(rooms.Length == QuestNames.Rooms.Length, "rooms must hold " + QuestNames.Rooms.Length + " room objects (" + string.Join(", ", QuestNames.Rooms) + "), has " + rooms.Length);
            for (int i = 0; i < rooms.Length; i++) Need(rooms[i] != null, "rooms[" + i + "] is empty");
            foreach (QuestLengthPart p in lengthParts) Need(p.part != null, "lengthParts has an empty entry (" + p.stage + ")");

            // ---- Act I's own fields
            Target(problems, lantern, "lantern", QuestStage.Lantern);
            Target(problems, plank, "plank", QuestStage.Chasm);
            Target(problems, barrier, "barrier", QuestStage.Barrier);
            Target(problems, crystal, "crystal", QuestStage.Crystal);
            Need(lanternFlame != null, "lanternFlame is empty");
            Need(plankSlot != null, "plankSlot is empty");
            Need(plankPlane != null, "plankPlane is empty");
            Need(plankPlaneMax.x > plankPlaneMin.x && plankPlaneMax.y > plankPlaneMin.y, "plankPlaneMin must be below plankPlaneMax");
            if (plankPlane != null && plankSlot != null)
                Need(Mathf.Abs(plankPlane.InverseTransformPoint(plankSlot.position).z) < 0.05f, "plankSlot must lie in the plankPlane (within 5 cm)");
            if (plankPlane != null && plank != null)
                Need(Mathf.Abs(plankPlane.InverseTransformPoint(plank.transform.position + Vector3.up * plankHover).z) < 0.05f,
                     "the plank's start, lifted by plankHover, must lie in the plankPlane (within 5 cm)");
            Need(crystalCore != null, "crystalCore is empty");
            foreach (Light light in restoredLights) Need(light != null, "restoredLights has an empty entry");
            foreach (Renderer glow in restoredGlows) Need(glow != null, "restoredGlows has an empty entry");
            Need(ambientLit.fogDensity > 0f && ambientDark.fogDensity > 0f && ambientRestored.fogDensity > 0f, "the three ambient states need a fog density above 0");
            Need(actLights.Length >= 3, "actLights must hold the lighting of the three acts, has " + actLights.Length);
            for (int i = 1; i < actLights.Length; i++)
                Need(actLights[i].dark.fogDensity > 0f && actLights[i].lit.fogDensity > 0f && actLights[i].restored.fogDensity > 0f,
                     "actLights[" + i + "] needs a fog density above 0 in each state");
            foreach (QuestTarget t in targets) Need(t != null, "targets has an empty entry");
            Need(moon != null && moon.type == LightType.Directional, "moon must be the level's directional light (Lights/Moon)");
            Need(farClipIndoor > 0f && farClipOutdoor >= farClipIndoor, "farClipIndoor and farClipOutdoor must be above 0 (45 m and 80 m)");

            // ---- every stage some length plays, by its row
            if (table == null)
            {
                problems.Add("no stage table to check against");
                return problems;
            }
            var anchorNames = new HashSet<string>();
            bool yardPlayed = false;
            foreach (QuestStage stage in table.AllRunStages())
            {
                QuestStageEntry row = table.Stage(stage);
                if (row == null) { problems.Add("the stage table has no row for " + stage); continue; }
                Need(row.station >= 0 && row.station < stations.Length, stage + ": its station " + row.station + " is not one of the level's");
                if (row.victoryStation >= 0)
                    Need(PathIndex(row.station, row.victoryStation) >= 0, stage + ": no path from station " + row.station + " to its push-in's station " + row.victoryStation);
                int steps = Mathf.Max(1, row.StepCount);
                for (int step = 0; step < steps; step++)
                {
                    QuestTarget t = TargetFor(stage, step);
                    if (t == null) { problems.Add(stage + ": no target for step " + (step + 1)); continue; }
                    if (stage > QuestStage.Crystal) Target(problems, t, t.id, stage);
                }
                if (row.kind == QuestStageKind.Carry)
                    Need(CarryFor(TargetFor(stage), out QuestCarry carry) && carry.slot != null && carry.plane != null &&
                         carry.planeMax.x > carry.planeMin.x && carry.planeMax.y > carry.planeMin.y,
                         stage + ": its target needs a carry (QuestLevel.carries) with a slot, a plane and bounds");
                for (int step = 0; step < steps; step++)
                {
                    QuestTarget t = TargetFor(stage, step);
                    if (IsMoving(t)) Need(t.transform.Find(QuestNames.Body) != null, stage + ": the moving target " + t.id + " needs an empty child " + QuestNames.Body + " (FX builds its body there)");
                }
                yardPlayed |= row.act == 3;
                if (row.usesDragon)
                {
                    Transform wrapper = row.act == 1 ? smallDragon : dragon;
                    string field = row.act == 1 ? "smallDragon" : "dragon";
                    Need(wrapper != null, stage + ": the " + field + " wrapper is empty");
                    if (wrapper != null)
                    {
                        QuestDragonModel stand = QuestDragonModel.Pick(wrapper, true);
                        Need(stand != null && stand.placeholder, stage + ": the " + field + " wrapper needs the grey-box dragon (a QuestDragonModel with placeholder) as a direct child");
                    }
                }
                foreach (string name in RequiredAnchors(stage))
                    if (anchorNames.Add(name)) Need(Anchor(name) != null, stage + ": the anchor " + name + " is missing");
                if (stage == QuestStage.CodeDoor) Parts(problems, Anchor(QuestNames.CodeNumerals), QuestNames.CodeNumerals, true);
                if (stage == QuestStage.CodeDoor) Parts(problems, Anchor(QuestNames.HallDoorLeaves), QuestNames.HallDoorLeaves, false);
                if (stage == QuestStage.Crystal) Parts(problems, Anchor(QuestNames.StairDoorLeaves), QuestNames.StairDoorLeaves, false);
                if (stage == QuestStage.GateKey) Parts(problems, Anchor(QuestNames.GateLeaves), QuestNames.GateLeaves, false);
                if (stage == QuestStage.FinalCrystal)
                {
                    foreach (Light light in finalLights) Need(light != null, "finalLights has an empty entry");
                    foreach (Renderer glow in finalGlows) Need(glow != null, "finalGlows has an empty entry");
                }
            }
            Need(!yardPlayed || moonYard.IsSet, "moonYard (the moon in the yard and the cave) is not set");
            // ---- the parts that exist only in some lengths, by name, with their stage
            var runStages = table.AllRunStages();
            foreach (var (name, stage, withStage) in RequiredLengthParts)
            {
                if (!runStages.Contains(stage)) continue;
                bool found = false;
                foreach (QuestLengthPart p in lengthParts)
                    if (p.part != null && p.part.name == name && p.stage == stage && p.withStage == withStage) found = true;
                Need(found, "lengthParts needs " + name + " (shown " + (withStage ? "with " : "without ") + stage + ")");
            }
            // ---- the climb: the rooms swap on the landing (path from the Crystal's station to the GateKey's)
            QuestStageEntry crystalRow = table.Stage(QuestStage.Crystal), keyRow = table.Stage(QuestStage.GateKey);
            if (crystalRow != null && keyRow != null && runStages.Contains(QuestStage.GateKey))
            {
                int climb = PathIndex(crystalRow.station, keyRow.station);
                if (climb >= 0)
                {
                    QuestPath p = paths[climb];
                    Transform landing = Anchor(QuestNames.StairsLanding);
                    Need(p.swapAt >= 0 && p.swapAt < p.waypoints.Length && landing != null && p.waypoints[p.swapAt] == landing,
                         "paths[" + climb + "] (the climb) must swap the rooms at its waypoint " + QuestNames.StairsLanding + " (swapAt)");
                    Need(p.footsteps == QuestFootsteps.Stairs, "paths[" + climb + "] (the climb) must have footsteps Stairs");
                }
            }
            // ---- a path for every walk of every length (and the push-in after its last stage)
            foreach (QuestLength length in new[] { QuestLength.Short, QuestLength.Medium, QuestLength.Full })
            {
                QuestStage[] list = table.StagesOf(length);
                for (int i = 0; i + 1 < list.Length; i++)
                {
                    QuestStageEntry a = table.Stage(list[i]), b = table.Stage(list[i + 1]);
                    if (a == null || b == null || a.station == b.station) continue;
                    Need(PathIndex(a.station, b.station) >= 0, length + ": no path from station " + a.station + " (" + a.stage + ") to " + b.station + " (" + b.stage + ")");
                }
                QuestStageEntry last = list.Length > 0 ? table.Stage(list[list.Length - 1]) : null;
                if (last != null) Need(last.victoryStation >= 0, length + ": its last stage " + last.stage + " has no victory push-in station");
                int pushIn = last != null && last.victoryStation >= 0 ? PathIndex(last.station, last.victoryStation) : -1;
                if (pushIn >= 0) Need(paths[pushIn].footsteps == QuestFootsteps.None, "paths[" + pushIn + "] (the victory push-in of " + length + ") must have footsteps None");
            }
            return problems;
        }

        /// <summary>The parts under an anchor (QuestNames): CodeNumeral1..4 with a renderer each, or the two leaves LeafL and LeafR.</summary>
        private static void Parts(List<string> problems, Transform anchor, string name, bool numerals)
        {
            if (anchor == null) return;     // reported as a missing anchor
            if (numerals)
            {
                for (int i = 1; i <= QuestNames.CodeNumeralCount; i++)
                {
                    Transform card = anchor.Find(QuestNames.CodeNumeral + i);
                    if (card == null || card.GetComponent<Renderer>() == null) problems.Add(name + " needs " + QuestNames.CodeNumeral + i + ", a card with a renderer");
                }
                return;
            }
            foreach (string leaf in new[] { QuestNames.LeafL, QuestNames.LeafR })
                if (anchor.Find(leaf) == null) problems.Add(name + " needs its leaf " + leaf + " (pivoted at its hinge)");
        }

        private static void Target(List<string> problems, QuestTarget target, string field, QuestStage stage)
        {
            if (target == null) { problems.Add(field + " is empty"); return; }
            if (target.stage != stage) problems.Add(field + ".stage must be " + stage);
            if (target.aimPoint == null) problems.Add(field + ".aimPoint is empty");
            if (target.aimRadius <= 0f) problems.Add(field + ".aimRadius must be above 0");
            if (target.visuals == null || target.visuals.Length == 0) problems.Add(field + ".visuals is empty");
            else foreach (Renderer r in target.visuals) if (r == null) problems.Add(field + ".visuals has an empty entry");
            if (target.overlays != null) foreach (Renderer r in target.overlays) if (r == null) problems.Add(field + ".overlays has an empty entry");
        }

        private void Awake()
        {
            Instance = this;
            ApplyLighting(0f, 0f);      // the quest starts in the dark
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }
    }
}
