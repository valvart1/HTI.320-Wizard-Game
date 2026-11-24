using System;
using System.Collections;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The effects reel: a stand-in for the gameplay, for looking at (and tuning) the effects without playing.
    /// With the player switch
    ///   -quest-fx-demo [stage]        (stage 0..3 = start at the lantern, the chasm, the barrier or the crystal;
    ///                                  4 = the code door, 5 = the young dragon: QuestFxDemo.Story.cs;
    ///                                  8-11 = the dragon fight from that phase: QuestFxDemo.Dragon.cs)
    /// it plays the quest's events on a timer: at the first stage one fizzle of each kind, then for every
    /// obstacle the aim highlight, the cast, the success, the plank's flight and the camera move, up to the
    /// victory. Without the switch it does nothing at all.
    /// The reel does what only the gameplay may do (raise QuestEvents, move the camera rig and the plank).
    /// So that the two never act at once, it switches the gameplay's objects (Systems/Gameplay) off before
    /// they start; the wand, the HUD and the effects run as usual.
    /// </summary>
    [DefaultExecutionOrder(-60)]    // wakes before the gameplay scripts, so they can be switched off in time
    public partial class QuestFxDemo : MonoBehaviour
    {
        public QuestLevel level;
        public Transform cameraRig;
        [Tooltip("Systems/Gameplay: switched off while the reel runs. Empty in a project without the gameplay part.")]
        public GameObject gameplay;

        private QuestEvents events;
        private int first = -1;

        private void Awake()
        {
            first = FirstStage();
            if (first >= 0 && gameplay != null) gameplay.SetActive(false);
        }

        private IEnumerator Start()
        {
            events = QuestEvents.Instance;
            if (first < 0 || events == null || events.spells == null) yield break;

            if (first >= (int)QuestStage.CodeDoor)
            {
                // The dragon storyline's Act I (QuestFxDemo.Story.cs): the code door or the young dragon.
                yield return Story(first);
                yield break;
            }
            Debug.Log("[QuestFx] demo: the events play on a timer, from stage " + first);
            level.ShowRoomsUpTo(3);         // Act I's rooms (the demo plays Act I's four stages)
            cameraRig.SetPositionAndRotation(level.stations[first].position, level.stations[first].rotation);
            yield return new WaitForSeconds(2.5f);          // the start fade

            // Earlier obstacles: only their results, at once, so the later ones look as they would in a full run.
            for (int done = 0; done < first; done++)
            {
                var stage = (QuestStage)done;
                if (stage == QuestStage.Chasm)
                {
                    level.plank.transform.SetPositionAndRotation(level.plankSlot.position, level.plankSlot.rotation);
                    events.RaisePlankPlaced();
                    events.RaiseCarryPlaced(level.plank);
                }
                else events.RaiseSpellSucceeded(Cast(events.spells.ForStage(stage), level.TargetFor(stage)));
            }

            for (int index = first; index <= (int)QuestStage.Crystal; index++)
            {
                var stage = (QuestStage)index;
                QuestTarget target = level.TargetFor(stage);
                QuestSpellEntry spell = events.spells.ForStage(stage);
                events.RaiseStageChanged(stage);
                yield return new WaitForSeconds(1f);
                yield return Highlight(target, 1f);
                yield return new WaitForSeconds(1f);

                if (index == first)
                {
                    // One fizzle of each kind. The wrong spell is the first other stage's spell that differs from this
                    // one (decision 48: the lantern and the crystal are both Ignite).
                    QuestSpellEntry other = null;
                    for (int k = 1; k < 4 && (other == null || other == spell); k++)
                        other = events.spells.ForStage((QuestStage)((index + k) % 4));
                    yield return Fizzle(QuestFizzle.WrongSpell, Cast(other, target));
                    yield return Fizzle(QuestFizzle.OffTarget, Cast(spell, target));
                    QuestCast failed = Cast(null, target);
                    failed.reason = "too_long";
                    yield return Fizzle(QuestFizzle.NotRecognized, failed);
                }

                events.RaiseCastBegan();
                yield return new WaitForSeconds(0.7f);
                events.RaiseSpellSucceeded(Cast(spell, target));
                StartCoroutine(Highlight(target, 0f));

                float successSeconds = events.spells.Stage(stage).successSeconds;
                if (stage == QuestStage.Chasm) yield return CarryPlank(successSeconds);
                else yield return new WaitForSeconds(successSeconds);
                if (stage == QuestStage.Crystal)
                {
                    events.RaiseActEnded(1, false);
                    events.RaiseVictory();
                }
                yield return Move(index);
            }
            Debug.Log("[QuestFx] demo done");
        }

        // -1 without the switch; otherwise the stage to start at.
        private static int FirstStage()
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (!string.Equals(args[i], "-quest-fx-demo", StringComparison.OrdinalIgnoreCase)) continue;
                return i + 1 < args.Length && int.TryParse(args[i + 1], out int stage) ? Mathf.Clamp(stage, 0, (int)QuestStage.Victory) : 0;   // 6 and up: the storyline's later reels (QuestFxDemo.*.cs)
            }
            return -1;
        }

        private QuestCast Cast(QuestSpellEntry spell, QuestTarget target)
        {
            // The barrier is struck a little off its middle, so the cracks visibly start somewhere.
            Vector3 aim = target.AimPoint + (target.stage == QuestStage.Barrier ? new Vector3(0.7f, 0.5f, 0f) : Vector3.zero);
            return new QuestCast
            {
                spell = spell, gesture = spell != null ? spell.gesture : "", confidence = 0.9f, target = target,
                aimPoint = aim, viewportPoint = new Vector2(0.5f, 0.5f), reason = "",
            };
        }

        private IEnumerator Fizzle(QuestFizzle why, QuestCast cast)
        {
            events.RaiseCastBegan();
            yield return new WaitForSeconds(0.7f);
            events.RaiseSpellFizzled(why, cast);
            yield return new WaitForSeconds(1.8f);
        }

        private static IEnumerator Highlight(QuestTarget target, float to)
        {
            float from = target.Highlight;
            for (float t = 0f; t < 0.15f; t += Time.deltaTime)
            {
                target.Highlight = Mathf.Lerp(from, to, t / 0.15f);
                yield return null;
            }
            target.Highlight = to;
        }

        // The plank trembles, rises, travels to the slot and drops in, as the gameplay's PlankController would move it.
        private IEnumerator CarryPlank(float riseSeconds)
        {
            Transform plank = level.plank.transform, slot = level.plankSlot;
            Vector3 home = plank.position;
            Quaternion homeRotation = plank.rotation;
            for (float t = 0f; t < riseSeconds; t += Time.deltaTime)
            {
                plank.position = home + Vector3.up * (level.plankHover * Mathf.SmoothStep(0f, 1f, (t - 0.35f) / (riseSeconds - 0.35f)));
                yield return null;
            }
            events.RaisePlankGrabbed();
            events.RaiseCarryStarted(level.plank);

            Vector3 lifted = home + Vector3.up * level.plankHover, over = slot.position + Vector3.up * 0.5f;
            for (float t = 0f; t < 4f; t += Time.deltaTime)
            {
                float k = Mathf.SmoothStep(0f, 1f, t / 4f);
                plank.SetPositionAndRotation(Vector3.Lerp(lifted, over, k) + Vector3.up * (Mathf.Sin(Time.time * 2f) * 0.04f),
                                             Quaternion.Slerp(homeRotation, slot.rotation, k));
                yield return null;
            }
            for (float t = 0f; t < 0.7f; t += Time.deltaTime)
            {
                plank.position = Vector3.Lerp(over, slot.position, t / 0.7f);
                yield return null;
            }
            plank.SetPositionAndRotation(slot.position, slot.rotation);
            events.RaisePlankPlaced();
            events.RaiseCarryPlaced(level.plank);
            yield return new WaitForSeconds(1.2f);
        }

        // The camera rig goes from station 'from' to the next one through the path's waypoints.
        private IEnumerator Move(int from)
        {
            QuestPath path = level.paths[level.PathIndex(from, from + 1)];      // Act I's paths: from station n to n + 1
            var poses = new Transform[path.waypoints.Length + 2];
            poses[0] = level.stations[from];
            path.waypoints.CopyTo(poses, 1);
            poses[poses.Length - 1] = level.stations[from + 1];

            events.RaiseCameraMoveStarted(from, from + 1, path.seconds, from + 1 <= (int)QuestStage.Crystal ? (QuestStage)(from + 1) : QuestStage.Victory);
            for (float t = 0f; t < path.seconds; t += Time.deltaTime)
            {
                float along = Mathf.SmoothStep(0f, 1f, t / path.seconds) * (poses.Length - 1);
                int leg = Mathf.Min((int)along, poses.Length - 2);
                cameraRig.SetPositionAndRotation(Vector3.Lerp(poses[leg].position, poses[leg + 1].position, along - leg),
                                                 Quaternion.Slerp(poses[leg].rotation, poses[leg + 1].rotation, along - leg));
                yield return null;
            }
            cameraRig.SetPositionAndRotation(poses[poses.Length - 1].position, poses[poses.Length - 1].rotation);
            events.RaiseCameraArrived(from + 1);
        }
    }
}
