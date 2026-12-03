using System;
using System.Collections;
using System.Globalization;
using System.IO;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The effects reel's dragon storyline (Build 1): with
    ///   -quest-fx-demo 4      the code door: the lantern's light, the numerals, keys, a wrong code, the right code,
    ///                         the door opening while the camera walks through
    ///   -quest-fx-demo 5      the young dragon: its drop through the breach, a fireball turned back by the Shield, one
    ///                         that reaches the ward, one answered before the launch (kept), and its flight up the shaft
    ///   -quest-fx-demo-shots <dir>   a PNG of every beat into that folder, and the player quits at the end
    ///   -quest-dragon placeholder    the grey-box dragon instead of the real one
    /// It stands in for GAMEPLAY's QuestDragon and the code stage: it raises their events and moves the dragon's
    /// wrapper, the fireball's root and the camera rig, only in this reel (the gameplay is switched off).
    /// </summary>
    public partial class QuestFxDemo
    {
        private string shotsDir;
        private int shotCount;

        private static string Arg(string name)
        {
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i + 1 < args.Length; i++)
                if (string.Equals(args[i], name, StringComparison.OrdinalIgnoreCase)) return args[i + 1];
            return null;
        }

        private static bool Flag(string name, string value)
        {
            string v = Arg(name);
            return v != null && string.Equals(v, value, StringComparison.OrdinalIgnoreCase);
        }

        private IEnumerator Story(int stage)
        {
            yield return new WaitForSeconds(2.5f);          // the start fade, and every effect has subscribed
            shotsDir = Arg("-quest-fx-demo-shots");
            if (!string.IsNullOrEmpty(shotsDir)) Directory.CreateDirectory(shotsDir);
            level.ShowRoomsUpTo(3);
            level.ShowLengthParts(events.spells.StagesOf(QuestLength.Medium));
            Debug.Log("[QuestFx] demo: the dragon storyline from stage " + (QuestStage)stage + " (medium's parts shown)");
            if (stage == (int)QuestStage.CodeDoor) yield return CodeDoorReel();
            else if (IsBossReel(stage)) yield return BossReel(stage);      // the dragon fight (QuestFxDemo.Dragon.cs)
            else yield return YoungDragonReel();
            Debug.Log("[QuestFx] demo done");
            if (!string.IsNullOrEmpty(shotsDir))
            {
                yield return new WaitForSeconds(1f);
                Application.Quit();
            }
        }

        private void DemoShot(string name)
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
                Debug.Log("[QuestFx] demo shot " + path);
            }
            finally
            {
                Destroy(picture);
            }
        }

        private void StandAt(int station)
        {
            cameraRig.SetPositionAndRotation(level.stations[station].position, level.stations[station].rotation);
        }

        // ---------------------------------------------------------------- the code door

        private IEnumerator CodeDoorReel()
        {
            StandAt(0);
            // The lantern burns (its own effect lights the hall), and its light finds the code.
            events.RaiseStageChanged(QuestStage.Lantern);
            events.RaiseSpellSucceeded(Cast(events.spells.ForStage(QuestStage.Lantern), level.TargetFor(QuestStage.Lantern)));
            yield return new WaitForSeconds(1.2f);
            string code = Arg("-quest-code") ?? "4721";
            events.RaiseCodeShown(code);
            yield return new WaitForSeconds(1.8f);
            QuestPath path4 = level.paths[level.PathIndex(0, 5)];
            yield return Walk(0, 5, path4.seconds);
            events.RaiseStageChanged(QuestStage.CodeDoor);
            DemoShot("code-shown");
            yield return new WaitForSeconds(1f);
            // A wrong code first, then the right one.
            string wrong = "4712";
            for (int i = 0; i < 4; i++)
            {
                events.RaiseCodeKey(wrong[i], wrong.Substring(0, i + 1).PadRight(4, '_'));
                if (i == 1) DemoShot("code-key");
                yield return new WaitForSeconds(0.45f);
            }
            events.RaiseCodeChecked(false, 1);
            yield return null;
            yield return null;
            DemoShot("code-wrong");
            yield return new WaitForSeconds(1.6f);
            for (int i = 0; i < 4; i++)
            {
                events.RaiseCodeKey(code[i], code.Substring(0, i + 1).PadRight(4, '_'));
                yield return new WaitForSeconds(0.45f);
            }
            events.RaiseCodeChecked(true, 1);
            events.RaiseCodeDoorOpened("keypad");
            yield return new WaitForSeconds(0.1f);
            DemoShot("code-right");
            yield return new WaitForSeconds(1.0f);
            DemoShot("door-opening");
            yield return new WaitForSeconds(1.0f);
            DemoShot("door-open");
            QuestPath path5 = level.paths[level.PathIndex(5, 1)];
            StartCoroutine(Walk(5, 1, path5.seconds));
            yield return new WaitForSeconds(path5.seconds * 0.45f);
            DemoShot("door-walk");
            yield return new WaitForSeconds(path5.seconds * 0.55f + 1f);
            DemoShot("chasm");
        }

        // The camera rig along a path's waypoints (from station 'from' to 'to').
        private IEnumerator Walk(int from, int to, float seconds)
        {
            QuestPath path = level.paths[level.PathIndex(from, to)];
            var poses = new Transform[path.waypoints.Length + 2];
            poses[0] = level.stations[from];
            path.waypoints.CopyTo(poses, 1);
            poses[poses.Length - 1] = level.stations[to];
            events.RaiseCameraMoveStarted(from, to, seconds);
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float along = Mathf.SmoothStep(0f, 1f, t / seconds) * (poses.Length - 1);
                int leg = Mathf.Min((int)along, poses.Length - 2);
                cameraRig.SetPositionAndRotation(Vector3.Lerp(poses[leg].position, poses[leg + 1].position, along - leg),
                                                 Quaternion.Slerp(poses[leg].rotation, poses[leg + 1].rotation, along - leg));
                yield return null;
            }
            cameraRig.SetPositionAndRotation(poses[poses.Length - 1].position, poses[poses.Length - 1].rotation);
            events.RaiseCameraArrived(to);
        }

        // ---------------------------------------------------------------- the young dragon

        private QuestDragonModel young;
        private Transform wrapper, fireball;
        private QuestStageEntry row;
        private float speed = 1f;

        private IEnumerator YoungDragonReel()
        {
            row = events.spells.Stage(QuestStage.CorridorDragon);
            QuestTarget fireballTarget = level.TargetFor(QuestStage.CorridorDragon, 0);
            fireball = fireballTarget != null ? fireballTarget.transform : null;
            wrapper = level.smallDragon;
            StandAt(row.station);
            // The temple as a run leaves it: the lantern burns, the barrier is gone.
            events.RaiseSpellSucceeded(Cast(events.spells.ForStage(QuestStage.Lantern), level.TargetFor(QuestStage.Lantern)));
            events.RaiseSpellSucceeded(Cast(events.spells.ForStage(QuestStage.Barrier), level.TargetFor(QuestStage.Barrier)));
            yield return new WaitForSeconds(4f);
            DemoShot("corridor");

            wrapper.gameObject.SetActive(true);
            young = QuestDragonModel.Use(wrapper, Flag("-quest-dragon", "placeholder"));
            speed = row.dragon.animatorSpeed;
            if (young != null && young.animator != null)
            {
                young.animator.speed = speed;
                young.animator.updateMode = AnimatorUpdateMode.UnscaledTime;
            }
            Transform drop = level.Anchor(QuestNames.SmallDragonDrop), land = level.Anchor(QuestNames.SmallDragonLand);
            events.RaiseStageChanged(QuestStage.CorridorDragon);
            events.RaiseDragonStateChanged(QuestDragonState.Arriving);
            Play("Land");
            float touchdown = row.dragon.landTouchdownAt / speed;
            for (float t = 0f; t < touchdown; t += Time.deltaTime)
            {
                float u = t / touchdown;
                wrapper.SetPositionAndRotation(Vector3.Lerp(drop.position, land.position, 1f - (1f - u) * (1f - u)), land.rotation);
                if (Mathf.Abs(t - touchdown * 0.5f) < Time.deltaTime) DemoShot("dragon-drops");
                yield return null;
            }
            wrapper.position = land.position;
            yield return new WaitForSeconds((2f - row.dragon.landTouchdownAt) / speed);
            Play("Roar");
            yield return new WaitForSeconds(1.0f / speed);
            DemoShot("dragon-roars");
            yield return new WaitForSeconds(2.0f / speed);
            Play("Idle");
            events.RaiseDragonStateChanged(QuestDragonState.Idle);
            yield return new WaitForSeconds(1.5f);

            // 1: turned back in flight.
            yield return Fireball("one", 2.4f, false);
            // 2: unanswered: a ward hit.
            yield return Fireball("two", -1f, false);
            // 3: answered in the wind-up (kept): turned back keptDelay after the launch.
            yield return Fireball("three", 0f, true);

            // It flees up the shaft.
            events.RaiseDragonStateChanged(QuestDragonState.Fleeing);
            Play("TakeOff");
            Transform flee = level.Anchor(QuestNames.SmallDragonFlee);
            float airborne = row.dragon.takeOffAirborneAt / speed, total = 2.5f;
            for (float t = 0f; t < total; t += Time.deltaTime)
            {
                if (t >= 2f / speed && t - Time.deltaTime < 2f / speed) Play("Hover");
                float u = Mathf.Clamp01((t - airborne) / (total - airborne));
                wrapper.position = Vector3.Lerp(land.position, flee.position, u * u * (3f - 2f * u));
                if (Mathf.Abs(t - (airborne + 0.6f)) < Time.deltaTime) DemoShot("dragon-flees");
                yield return null;
            }
            wrapper.gameObject.SetActive(false);
            events.RaiseDragonStateChanged(QuestDragonState.Hidden);
            yield return new WaitForSeconds(1.2f);
            DemoShot("dragon-gone");
            yield return new WaitForSeconds(2f);
        }

        /// <summary>
        /// One fireball: wind-up, launch, flight to the ward. answerAt = seconds into the flight when the Shield's
        /// result arrives (below 0: never), or with 'kept' the result comes in the wind-up.
        /// </summary>
        private IEnumerator Fireball(string name, float answerAt, bool kept)
        {
            Vector3 ward = level.WardPoint(row.station, row.wardMetres);
            QuestTarget target = level.TargetFor(QuestStage.CorridorDragon, 0);
            QuestSpellEntry shield = events.spells.For(QuestSpell.Shield);
            events.RaiseDragonStateChanged(QuestDragonState.WindUp);
            yield return new WaitForSeconds(0.5f);
            DemoShot(name + "-windup");
            if (kept)
            {
                events.RaiseCastBegan();
                events.RaiseSpellSucceeded(Cast(shield, target));
                yield return null;
                DemoShot(name + "-kept-disc");
            }
            Play("FireballShot");
            yield return new WaitForSeconds(row.dragon.fireballLaunchAt / speed);
            Vector3 from = young != null && young.mouth != null ? young.mouth.position : wrapper.position + Vector3.up;
            if (fireball != null)
            {
                fireball.position = from;
                fireball.gameObject.SetActive(true);
            }
            events.RaiseDragonStateChanged(QuestDragonState.Attacking);
            events.RaiseAttackStarted(QuestAttackKind.Fireball, row.flight);
            bool answered = false;
            float turnAt = kept ? row.keptDelay : answerAt;
            for (float t = 0f; t < row.flight; t += Time.deltaTime)
            {
                if (fireball != null) fireball.position = Vector3.Lerp(from, ward, t / row.flight);
                if (!kept && answerAt >= 0f && t >= answerAt - 0.8f && t - Time.deltaTime < answerAt - 0.8f) events.RaiseCastBegan();
                if (Mathf.Abs(t - 1.0f) < Time.deltaTime * 0.5f) DemoShot(name + "-flight");
                if (turnAt >= 0f && t >= turnAt)
                {
                    if (!kept) events.RaiseSpellSucceeded(Cast(shield, target));
                    events.RaiseAttackEnded(QuestAttackKind.Fireball, true);
                    answered = true;
                    yield return null;
                    DemoShot(name + "-struck-back");
                    break;
                }
                yield return null;
            }
            if (answered)
            {
                Vector3 back = fireball != null ? fireball.position : ward;
                for (float t = 0f; t < row.reboundSeconds; t += Time.deltaTime)
                {
                    Vector3 chest = young != null && young.chest != null ? young.chest.position : wrapper.position + Vector3.up;
                    if (fireball != null) fireball.position = Vector3.Lerp(back, chest, Mathf.SmoothStep(0f, 1f, t / row.reboundSeconds));
                    yield return null;
                }
                if (fireball != null) fireball.gameObject.SetActive(false);
                events.RaiseDragonStateChanged(QuestDragonState.Hit);
                Play("GetHit");
                yield return null;
                yield return null;
                DemoShot(name + "-chest-burst");
                yield return new WaitForSeconds(1f / speed);
            }
            else
            {
                if (fireball != null) fireball.gameObject.SetActive(false);
                events.RaiseWardHit(QuestAttackKind.Fireball.ToString());
                events.RaiseAttackEnded(QuestAttackKind.Fireball, false);
                yield return null;
                yield return null;
                DemoShot(name + "-ward-hit");
            }
            Play("Idle");
            events.RaiseDragonStateChanged(QuestDragonState.Idle);
            yield return new WaitForSeconds(row.rest);
        }

        private void Play(string clip)
        {
            if (young != null && young.animator != null) young.animator.CrossFadeInFixedTime(clip, 0.15f, 0, 0f);
        }
    }
}
