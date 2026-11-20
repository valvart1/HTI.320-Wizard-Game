using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace WandQuest
{
    /// <summary>The camera's way from one station to the next.</summary>
    [Serializable]
    public class QuestPath
    {
        [Tooltip("Points the camera rig passes between the two stations (not the stations themselves). May be empty.")]
        public Transform[] waypoints = new Transform[0];
        [Tooltip("Seconds the move takes.")]
        public float seconds = 5f;
    }

    /// <summary>
    /// The level's directory: everything in the scene that the gameplay and the effects need to find. The level
    /// builder creates the objects and fills these fields (QuestSceneBuilder checks that nothing is missing);
    /// the other scripts read them through QuestLevel.Instance and never search the scene by name.
    /// Distances are metres, the floor of every room is y = 0, the way through the temple runs along +z.
    /// </summary>
    [DefaultExecutionOrder(-70)]
    public class QuestLevel : MonoBehaviour
    {
        public static QuestLevel Instance { get; private set; }

        [Header("Camera: where the CameraRig stands at each obstacle, and the way between")]
        [Tooltip("Poses for the CameraRig (eye height, looking at the obstacle). Order: Entrance, Chasm, Barrier, Sanctum, Victory.")]
        public Transform[] stations = new Transform[0];
        [Tooltip("paths[i] leads from stations[i] to stations[i + 1].")]
        public QuestPath[] paths = new QuestPath[0];

        [Header("Rooms (for switching far rooms off): Hall, Chasm, Corridor, Sanctum")]
        public GameObject[] rooms = new GameObject[0];

        [Header("The four targets")]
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
                 "The effects switch them off at the start and raise them during Restoration.")]
        public Light[] restoredLights = new Light[0];
        [Tooltip("Glowing things that only show once the crystal is restored (runes, veins, wall crystals), with " +
                 "their full colour in the material. The effects scale that colour from 0 to 1.")]
        public Renderer[] restoredGlows = new Renderer[0];

        [Header("Ambient light and fog: before the lantern burns, after, and once the crystal shines")]
        public QuestAmbient ambientDark;
        public QuestAmbient ambientLit;
        public QuestAmbient ambientRestored;

        /// <summary>The target of an obstacle (null for Victory).</summary>
        public QuestTarget TargetFor(QuestStage stage)
        {
            switch (stage)
            {
                case QuestStage.Lantern: return lantern;
                case QuestStage.Chasm: return plank;
                case QuestStage.Barrier: return barrier;
                case QuestStage.Crystal: return crystal;
                default: return null;
            }
        }

        /// <summary>
        /// Sets the ambient light and fog. lit: 0 = the dark hall, 1 = the lantern burns. restored: 0..1 blends
        /// on toward the restored crystal's light. The effects animate both; nothing else touches RenderSettings.
        /// </summary>
        public void ApplyLighting(float lit, float restored)
        {
            QuestAmbient a = QuestAmbient.Lerp(QuestAmbient.Lerp(ambientDark, ambientLit, Mathf.Clamp01(lit)),
                                               ambientRestored, Mathf.Clamp01(restored));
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
            for (int i = 0; i < rooms.Length; i++)
                if (rooms[i] != null && rooms[i].activeSelf != i <= last) rooms[i].SetActive(i <= last);
        }

        /// <summary>What the level builder still has to fill in (empty = the contract is met).</summary>
        public List<string> Problems()
        {
            var problems = new List<string>();
            void Need(bool ok, string what) { if (!ok) problems.Add(what); }

            Need(stations.Length == 5, "stations must hold 5 poses (Entrance, Chasm, Barrier, Sanctum, Victory), has " + stations.Length);
            for (int i = 0; i < stations.Length; i++) Need(stations[i] != null, "stations[" + i + "] is empty");
            Need(paths.Length == Mathf.Max(0, stations.Length - 1), "paths must hold one entry per pair of stations (" + (stations.Length - 1) + "), has " + paths.Length);
            for (int i = 0; i < paths.Length; i++)
            {
                Need(paths[i] != null && paths[i].seconds > 0f, "paths[" + i + "].seconds must be above 0");
                if (paths[i] == null) continue;
                foreach (Transform waypoint in paths[i].waypoints) Need(waypoint != null, "paths[" + i + "] has an empty waypoint");
            }
            Need(rooms.Length == 4, "rooms must hold 4 room objects (Hall, Chasm, Corridor, Sanctum), has " + rooms.Length);
            for (int i = 0; i < rooms.Length; i++) Need(rooms[i] != null, "rooms[" + i + "] is empty");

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
            return problems;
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
