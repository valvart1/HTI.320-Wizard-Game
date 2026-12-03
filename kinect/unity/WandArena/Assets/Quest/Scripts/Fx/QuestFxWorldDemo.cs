using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The world's effects reel (Build 2, FX / WORLD): a stand-in for GAMEPLAY's flow, for looking at the world's
    /// effects against the contract alone. With the player switch
    ///   -quest-fx-world ending      the sanctum's new ending: the crystal, the vision, the stair door and its
    ///                               torches, the climb with the room swap on the landing (the yard's moon)
    ///   -quest-fx-world gate        the key: the chain, the float down on the tether, the carry, the lock, the gate
    ///                               opening on the yard, the walk through
    ///   -quest-fx-world yard        the chain broken and the portcullis down on the pinned dragon, the walk to the
    ///                               cave, the final crystal and the dawn
    ///   -quest-fx-world all         the three one after another
    ///   -quest-fx-world-shots <dir> a PNG of every beat into that folder; the player quits at the end
    /// it raises the contract's events on a timer and moves the camera rig, the key, the dragon's wrapper (only in
    /// this reel: the gameplay is switched off, as QuestFxDemo does). Without the switch it does nothing.
    /// </summary>
    [DefaultExecutionOrder(-60)]
    public class QuestFxWorldDemo : MonoBehaviour
    {
        public QuestLevel level;
        public Transform cameraRig;
        public GameObject gameplay;

        private QuestEvents events;
        private string reel, shotsDir;
        private int shotCount;

        private void Awake()
        {
            reel = Arg("-quest-fx-world");
            if (reel != null && gameplay != null) gameplay.SetActive(false);
        }

        private static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase))
                    return i + 1 < args.Length && !args[i + 1].StartsWith("-") ? args[i + 1].ToLowerInvariant() : "all";
            return null;
        }

        private IEnumerator Start()
        {
            events = QuestEvents.Instance;
            if (reel == null || events == null || events.spells == null) yield break;
            shotsDir = Arg("-quest-fx-world-shots");
            if (shotsDir == "all") shotsDir = null;
            if (!string.IsNullOrEmpty(shotsDir)) Directory.CreateDirectory(shotsDir);
            level.ShowLengthParts(events.spells.StagesOf(QuestLength.Medium));
            Debug.Log("[QuestFx] world reel: " + reel);
            if (reel == "ending" || reel == "all") yield return Ending(reel == "all");
            if (reel == "gate" || reel == "all") yield return Gate(reel == "all");
            if (reel == "yard" || reel == "all") yield return Yard(reel == "all");
            Debug.Log("[QuestFx] world reel done");
            if (!string.IsNullOrEmpty(shotsDir))
            {
                yield return new WaitForSeconds(1f);
                Application.Quit();
            }
        }

        // ---------------------------------------------------------------- reels

        private IEnumerator Ending(bool continuing)
        {
            level.ShowRooms(0, 5);
            StandAt(3);
            yield return new WaitForSeconds(2.5f);
            events.RaiseActStarted(1);
            Shot("sanctum");
            QuestStageEntry row = events.spells.Stage(QuestStage.Crystal);
            events.RaiseStageChanged(QuestStage.Crystal);
            yield return new WaitForSeconds(1f);
            events.RaiseCastBegan();
            yield return new WaitForSeconds(0.6f);
            events.RaiseSpellSucceeded(Cast(QuestSpell.Ignite, level.crystal));         // the thrust wakes it (decision 48)
            yield return Beats(row.endingVisionAt + 0.4f, ("crystal-ignite", 0.05f), ("crystal-waking", 1.2f), ("beam", row.endingVisionAt + 0.3f));
            yield return Beats(row.successSeconds - row.endingVisionAt - 0.4f, ("vision-forming", 1.4f), ("vision-silhouette", 2.4f));
            events.RaiseActEnded(1, true);
            yield return Beats(row.endingWalkAt - row.successSeconds, ("vision-burst", 0.4f), ("vision-clear", 1.5f));
            events.RaiseActStarted(2);
            yield return Beats(2.6f, ("stair-door-opening", 1.0f), ("stair-door-open", 2.5f));
            yield return Move(3, 7, QuestStage.GateKey, ("stairs-flight1", 0.45f), ("stairs-landing", 0.62f), ("stairs-flight2", 0.8f), ("gate", 1.0f));
        }

        private IEnumerator Gate(bool continuing)
        {
            if (!continuing)
            {
                level.ShowRooms(4, 7);
                StandAt(7);
                yield return new WaitForSeconds(2.5f);
                events.RaiseActStarted(2);
                events.RaiseRoomsSwapped(2);
            }
            QuestTarget key = level.TargetFor(QuestStage.GateKey);
            if (key == null || !level.CarryFor(key, out QuestCarry carry)) yield break;
            events.RaiseStageChanged(QuestStage.GateKey);
            Shot("gate-key");
            yield return new WaitForSeconds(1f);
            events.RaiseCastBegan();
            yield return new WaitForSeconds(0.6f);
            events.RaiseSpellSucceeded(Cast(QuestSpell.Levitation, key));
            // Lift: down 1.5 m and out to the carry's plane (1.2 s), as PlankController moves it.
            Transform k = key.transform;
            Vector3 home = k.position;
            Vector3 onPlane = home + Vector3.up * carry.hover;
            if (carry.plane != null) onPlane.z = carry.plane.position.z;
            yield return Glide(k, home, onPlane, k.rotation, k.rotation, 1.2f, ("key-floats-down", 0.6f));
            events.RaiseCarryStarted(key);
            Vector3 before = carry.slot.position - carry.slot.forward * 0.6f + Vector3.up * 0.4f;
            yield return Glide(k, onPlane, before, k.rotation, carry.slot.rotation, 3f, ("key-carried", 0.5f));
            events.RaiseCarryEnteredZone(key);
            yield return new WaitForSeconds(0.25f);
            yield return Glide(k, before, carry.slot.position, carry.slot.rotation, carry.slot.rotation, 0.7f);
            events.RaiseCarryPlaced(key);
            yield return Beats(3.1f, ("key-turns", 0.4f), ("gate-opening", 1.6f), ("gate-open", 3.0f));
            events.RaiseActEnded(2, true);
            events.RaiseActStarted(3);
            yield return Move(7, 8, QuestStage.DragonFire, ("gate-walk", 0.5f), ("yard", 1.0f));
        }

        private IEnumerator Yard(bool continuing)
        {
            level.ShowRooms(6, 7);
            if (!continuing)
            {
                StandAt(9);
                yield return new WaitForSeconds(2.5f);
                events.RaiseActStarted(3);
                events.RaiseRoomsSwapped(2);
            }
            else StandAt(9);
            // The pinned dragon under the arch (QuestDragon's place for it), so the portcullis has its shoulders.
            Transform crash = level.Anchor(QuestNames.DragonCrash);
            Animator animator = null;
            if (level.dragon != null && crash != null)
            {
                level.dragon.gameObject.SetActive(true);
                level.dragon.SetPositionAndRotation(crash.position, crash.rotation);
                QuestDragonModel model = QuestDragonModel.Use(level.dragon, Arg("-quest-dragon") == "placeholder");
                animator = model != null ? model.animator : null;
                if (animator != null) animator.Play(HasState(animator, "Downed") ? "Downed" : "Crash", 0, HasState(animator, "Downed") ? 0f : 1f);
                events.RaiseDragonStateChanged(QuestDragonState.Pinned);
            }
            QuestTarget portcullis = level.TargetFor(QuestStage.DragonPortcullis);
            events.RaiseStageChanged(QuestStage.DragonPortcullis);
            yield return new WaitForSeconds(1.5f);
            Shot("gatehouse");
            events.RaiseCastBegan();
            yield return new WaitForSeconds(0.6f);
            // Disintegration breaks the chain (1.05 s), the grate hangs 0.15 s and falls 0.5 s (QuestPortcullisFx).
            if (portcullis != null) events.RaiseSpellSucceeded(Cast(QuestSpell.Disintegration, portcullis));
            yield return Beats(1.7f, ("portcullis-beam", 0.1f), ("portcullis-crackle", 0.45f), ("portcullis-links-glow", 0.9f),
                               ("portcullis-snap", 1.1f), ("portcullis-slam", 1.45f));
            events.RaiseDragonStateChanged(QuestDragonState.Dying);
            if (animator != null && HasState(animator, "Death")) animator.CrossFadeInFixedTime("Death", 0.1f);
            yield return Beats(3.6f, ("portcullis-landed", 0.15f), ("portcullis-dust", 0.8f), ("portcullis-settled", 3.3f));
            events.RaiseDragonStateChanged(QuestDragonState.Dead);
            yield return Move(9, 10, QuestStage.FinalCrystal, ("cave-walk", 0.6f), ("cave", 1.0f));

            QuestTarget final = level.TargetFor(QuestStage.FinalCrystal);
            events.RaiseStageChanged(QuestStage.FinalCrystal);
            yield return new WaitForSeconds(1.2f);
            events.RaiseCastBegan();
            yield return new WaitForSeconds(0.6f);
            if (final != null) events.RaiseSpellSucceeded(Cast(QuestSpell.Ignite, final));
            yield return Beats(3f, ("crystal-ignite", 0.05f), ("crystal-cracks", 0.6f), ("crystal-pillar", 2.4f));
            events.RaiseActEnded(3, false);
            StartCoroutine(Move(10, 11, QuestStage.Victory));
            yield return Beats(6f, ("dawn-1s", 1f), ("dawn-3s", 3f), ("dawn", 5.5f));
            events.RaiseVictory();
            yield return new WaitForSeconds(1.5f);
        }

        // ---------------------------------------------------------------- helpers

        private static bool HasState(Animator animator, string state)
        {
            return animator != null && animator.HasState(0, Animator.StringToHash(state));
        }

        private QuestCast Cast(QuestSpell spell, QuestTarget target)
        {
            QuestSpellEntry entry = events.spells.For(spell);
            return new QuestCast
            {
                spell = entry, gesture = entry != null ? entry.gesture : "", confidence = 0.9f, target = target,
                aimPoint = target != null ? target.AimPoint : Vector3.zero, viewportPoint = new Vector2(0.5f, 0.5f), reason = "",
            };
        }

        private void StandAt(int station)
        {
            if (station < level.stations.Length) cameraRig.SetPositionAndRotation(level.stations[station].position, level.stations[station].rotation);
        }

        /// <summary>Waits 'seconds', taking the named shots at their times on the way.</summary>
        private IEnumerator Beats(float seconds, params (string name, float at)[] shots)
        {
            float start = Time.time;
            int next = 0;
            while (Time.time - start < seconds)
            {
                while (next < shots.Length && Time.time - start >= shots[next].at) Shot(shots[next++].name);
                yield return null;
            }
            while (next < shots.Length) Shot(shots[next++].name);
        }

        private IEnumerator Glide(Transform t, Vector3 from, Vector3 to, Quaternion fromRotation, Quaternion toRotation, float seconds, params (string name, float at)[] shots)
        {
            int next = 0;
            for (float s = 0f; s < seconds; s += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, s / seconds);
                t.SetPositionAndRotation(Vector3.Lerp(from, to, k), Quaternion.Slerp(fromRotation, toRotation, k));
                while (next < shots.Length && s >= shots[next].at) Shot(shots[next++].name);
                yield return null;
            }
            t.SetPositionAndRotation(to, toRotation);
        }

        /// <summary>The camera walks a path (its waypoints), swapping the rooms on its swap waypoint; shots at parts of the way.</summary>
        private IEnumerator Move(int from, int to, QuestStage next, params (string name, float at)[] shots)
        {
            int index = level.PathIndex(from, to);
            if (index < 0) { StandAt(to); events.RaiseCameraArrived(to); yield break; }
            QuestPath path = level.paths[index];
            var poses = new Transform[path.waypoints.Length + 2];
            poses[0] = level.stations[from];
            path.waypoints.CopyTo(poses, 1);
            poses[poses.Length - 1] = level.stations[to];
            // Arc-length parameter over the poses, so the speed is even.
            var lengths = new float[poses.Length];
            for (int i = 1; i < poses.Length; i++) lengths[i] = lengths[i - 1] + Vector3.Distance(poses[i - 1].position, poses[i].position);
            float total = Mathf.Max(0.01f, lengths[lengths.Length - 1]);
            bool swapped = path.swapAt < 0;
            int shot = 0;
            events.RaiseCameraMoveStarted(from, to, path.seconds, next);
            for (float t = 0f; t < path.seconds; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / path.seconds);
                float d = k * total;
                int leg = 0;
                while (leg < poses.Length - 2 && lengths[leg + 1] < d) leg++;
                float u = Mathf.InverseLerp(lengths[leg], lengths[leg + 1], d);
                cameraRig.SetPositionAndRotation(Vector3.Lerp(poses[leg].position, poses[leg + 1].position, u),
                                                 Quaternion.Slerp(poses[leg].rotation, poses[leg + 1].rotation, u));
                if (!swapped && leg >= path.swapAt + 1)
                {
                    swapped = true;
                    StartCoroutine(Swap());
                }
                while (shot < shots.Length && k >= shots[shot].at) Shot(shots[shot++].name);
                yield return null;
            }
            cameraRig.SetPositionAndRotation(poses[poses.Length - 1].position, poses[poses.Length - 1].rotation);
            while (shot < shots.Length) Shot(shots[shot++].name);
            events.RaiseCameraArrived(to);
        }

        // The rooms swap on the landing, one per frame (8.3): 0-3 off, 6-7 on; then RoomsSwapped(2).
        private IEnumerator Swap()
        {
            for (int i = 0; i < 4 && i < level.rooms.Length; i++) { if (level.rooms[i] != null) level.rooms[i].SetActive(false); yield return null; }
            for (int i = 6; i < 8 && i < level.rooms.Length; i++) { if (level.rooms[i] != null) level.rooms[i].SetActive(true); yield return null; }
            events.RaiseRoomsSwapped(2);
        }

        private void Shot(string name)
        {
            if (string.IsNullOrEmpty(shotsDir)) return;
            StartCoroutine(Capture(Path.Combine(shotsDir, string.Format(CultureInfo.InvariantCulture, "{0:00}-{1}.png", ++shotCount, name))));
        }

        private static IEnumerator Capture(string path)
        {
            yield return new WaitForEndOfFrame();
            var picture = new Texture2D(Screen.width, Screen.height, TextureFormat.RGB24, false);
            try
            {
                picture.ReadPixels(new Rect(0f, 0f, Screen.width, Screen.height), 0, 0, false);
                picture.Apply(false);
                File.WriteAllBytes(path, picture.EncodeToPNG());
                Debug.Log("[QuestFx] world shot " + path);
            }
            finally
            {
                Destroy(picture);
            }
        }
    }
}
