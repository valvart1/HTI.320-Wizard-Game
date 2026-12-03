using System.Collections;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace WandQuest
{
    /// <summary>
    /// The effects reel's dragon fight (Build 2, QUEST-SPEC-ACTS-2-3.md 5.0-5.4): with
    ///   -quest-fx-demo 8      the whole fight from the arrival: the flight in through the right-hand wall (the game's
    ///                         path, QuestDragonFlight's arrival through the DragonSky anchor's Pass point: the wall
    ///                         bursts as it comes) and the roar, a breath that reaches the ward,
    ///                         one turned back into its mouth (the choke, the stun), the plates' flare, cracks and
    ///                         shattering, the take-off and the circling, a dive with the useless shield and the
    ///                         pull-up, a dive answered with the flare in its eyes, the crash into the gatehouse while
    ///                         the camera walks there, the pinned dragon's heave and cough, the chain broken by
    ///                         Disintegration and the portcullis down on it, and its death
    ///   -quest-fx-demo 9 | 10 | 11   the same from the armour, the dive or the portcullis
    ///   -quest-fx-demo-shots <dir>   a PNG of every beat, then the player quits; -quest-dragon placeholder: the grey box
    ///   -quest-fx-demo-burst         more PNGs inside the fast beats (the inhale and the fire, the dive, the crash)
    ///   -quest-fx-demo-until fire | armour | dive   end the reel after that phase (to look at one phase quickly)
    /// It stands in for GAMEPLAY's QuestDragon and the director: it raises their events in their order (the one
    /// QuestDragonFx relies on) and moves the boss's wrapper, its targets' roots and the camera rig, only in this reel.
    /// </summary>
    public partial class QuestFxDemo
    {
        private QuestDragonModel boss;
        private Transform bossWrapper;
        private QuestStageEntry fireRow;
        private QuestTarget breathTarget, chestTarget, headTarget, portcullisTarget;
        private bool followSockets;
        private bool burst;

        private static readonly float[] FireBurst = { 0.08f, 0.2f, 0.4f, 0.65f, 1.3f };

        /// <summary>A burst shot when t crosses one of the times (the -quest-fx-demo-burst switch).</summary>
        private void BurstShot(string name, float t, float dt, float[] times)
        {
            if (!burst) return;
            foreach (float at in times)
                if (t >= at && t - dt < at) DemoShot(name + "-" + Mathf.RoundToInt(at * 1000f).ToString("0000", System.Globalization.CultureInfo.InvariantCulture));
        }

        /// <summary>True for the stages this reel plays (the boss's four).</summary>
        private static bool IsBossReel(int stage) => stage >= (int)QuestStage.DragonFire && stage <= (int)QuestStage.DragonPortcullis;

        private IEnumerator BossReel(int stage)
        {
            fireRow = events.spells.Stage(QuestStage.DragonFire);
            burst = System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-quest-fx-demo-burst") >= 0;
            string until = Arg("-quest-fx-demo-until");
            breathTarget = level.TargetFor(QuestStage.DragonFire, 0);
            chestTarget = level.TargetFor(QuestStage.DragonArmour, 0);
            headTarget = level.TargetFor(QuestStage.DragonDive, 0);
            portcullisTarget = level.TargetFor(QuestStage.DragonPortcullis, 0);
            bossWrapper = level.dragon;
            if (level.smallDragon != null) level.smallDragon.gameObject.SetActive(false);

            // Act III as a run reaches it: the yard and the cave, the yard's moon (FX / WORLD's QuestLighting at
            // RoomsSwapped(2); the reel sets it itself if nothing did).
            level.ShowRooms(6, 7);
            events.RaiseActStarted(3);
            events.RaiseRoomsSwapped(2);
            yield return null;
            YardLight();
            StandAt(fireRow.station);

            bossWrapper.gameObject.SetActive(true);
            boss = QuestDragonModel.Use(bossWrapper, Flag("-quest-dragon", "placeholder"));
            if (boss != null && boss.animator != null)
            {
                boss.animator.speed = 1f;
                boss.animator.updateMode = AnimatorUpdateMode.UnscaledTime;
                boss.animator.cullingMode = AnimatorCullingMode.AlwaysAnimate;
            }
            followSockets = true;
            StartCoroutine(FollowSockets());
            Transform land = level.Anchor(QuestNames.DragonLand);
            bossWrapper.SetPositionAndRotation(land.position, land.rotation);
            yield return new WaitForSeconds(1.5f);
            DemoShot("yard");

            if (stage <= (int)QuestStage.DragonFire) yield return Arrival();
            else BossPlay("Idle");
            if (stage <= (int)QuestStage.DragonFire) yield return FirePhase();
            if (Until(until, "fire")) yield break;
            if (stage <= (int)QuestStage.DragonArmour) yield return ArmourPhase(stage < (int)QuestStage.DragonArmour);
            if (Until(until, "armour")) yield break;
            if (stage <= (int)QuestStage.DragonDive) yield return DivePhase();
            if (Until(until, "dive")) yield break;
            else
            {
                Transform crash = level.Anchor(QuestNames.DragonCrash);
                bossWrapper.SetPositionAndRotation(crash.position, crash.rotation);
                StandAt(level.stations.Length > 9 ? 9 : fireRow.station);
            }
            yield return PortcullisPhase();
            followSockets = false;
        }

        private bool Until(string until, string phase)
        {
            if (!string.Equals(until, phase, System.StringComparison.OrdinalIgnoreCase)) return false;
            followSockets = false;
            Debug.Log("[QuestFx] demo: ends after the " + phase + " phase (-quest-fx-demo-until)");
            return true;
        }

        // ---------------------------------------------------------------- 5.0 the arrival

        /// <summary>
        /// The arrival as QuestDragon flies it (StartArrival, UpdateApproach): from DragonSky along QuestDragonFlight's
        /// arrival curve, through the DragonSky anchor's Pass point (the hole it smashes in the yard's right-hand wall;
        /// QuestDragonFx bursts the wall as it comes) on Dive with its wings folded, spreading them on Hover
        /// ArrivalUnfoldPast metres past it, then Land from the approach's end; touchdown at Land's landTouchdownAt.
        /// Without a Pass point, the plain drop out of the dark.
        /// </summary>
        private IEnumerator Arrival()
        {
            Transform sky = level.Anchor(QuestNames.DragonSky), land = level.Anchor(QuestNames.DragonLand);
            Transform pass = sky != null ? sky.Find(QuestDragonFlight.ArrivalPassName) : null;
            QuestDragonTimes times = fireRow.dragon;
            events.RaiseStageChanged(QuestStage.DragonFire);
            Vector3 from = sky != null ? sky.position : land.position + Vector3.up * 14f;
            bossWrapper.SetPositionAndRotation(from, land.rotation);
            events.RaiseDragonStateChanged(QuestDragonState.Arriving);
            // The game's approach (QuestDragon.bossApproachSeconds; the gameplay is switched off here, its value is read).
            QuestDragon gameplayDragon = FindFirstObjectByType<QuestDragon>(FindObjectsInactive.Include);
            float approach = Mathf.Max(0.1f, gameplayDragon != null ? gameplayDragon.bossApproachSeconds : 1.4f);
            float touchdown = times.landTouchdownAt, total = approach + touchdown;
            bool folded = pass != null, landing = false, through = false;
            BossPlay(folded ? "Dive" : "Hover");
            for (float t = 0f; t < total; t += Time.deltaTime)
            {
                if (!landing && t >= approach)
                {
                    landing = true;
                    BossPlay("Land");
                }
                float s = QuestDragonFlight.Ease(t / total);
                Vector3 p, tangent;
                if (pass != null)
                {
                    p = QuestDragonFlight.ArrivalPoint(from, pass.position, pass.forward, land.position, s);
                    tangent = QuestDragonFlight.ArrivalTangent(from, pass.position, pass.forward, land.position, s);
                    float past = Vector3.Dot(p - pass.position, pass.forward);
                    if (!through && past >= 0f)
                    {
                        through = true;
                        DemoShot("boss-through-wall");
                    }
                    if (folded && past >= QuestDragonFlight.ArrivalUnfoldPast)
                    {
                        folded = false;
                        if (!landing) BossPlay("Hover");
                    }
                }
                else
                {
                    p = QuestDragonFlight.ArrivalPoint(from, land.position, s);
                    tangent = QuestDragonFlight.ArrivalTangent(from, land.position, s);
                }
                Quaternion flying = QuestDragonFlight.Facing(tangent, 0f, 35f, land.rotation.eulerAngles.y);
                bossWrapper.SetPositionAndRotation(p, Quaternion.Slerp(flying, land.rotation, s));
                if (Mathf.Abs(t - total * 0.8f) < Time.deltaTime * 0.5f) DemoShot("boss-drops");
                yield return null;
            }
            bossWrapper.SetPositionAndRotation(land.position, land.rotation);
            yield return new WaitForSeconds(0.25f);
            DemoShot("boss-lands");
            yield return new WaitForSeconds(Mathf.Max(0f, 2f - touchdown - 0.25f));
            BossPlay("Roar");
            yield return new WaitForSeconds(1.2f);
            DemoShot("boss-roars");
            yield return new WaitForSeconds(1.8f);
            BossPlay("Idle");
            events.RaiseDragonStateChanged(QuestDragonState.Idle);
            yield return new WaitForSeconds(1.5f);
            DemoShot("boss-idle");
        }

        // ---------------------------------------------------------------- 5.1 fire

        private IEnumerator FirePhase()
        {
            events.RaiseStepChanged(QuestStage.DragonFire, 0, 1);
            yield return BreathOnce("breath-one", -1f);     // unanswered: the flames on the ward
            yield return BreathOnce("breath-two", 0.7f);    // answered in the fire: turned back, the choke, the stun
        }

        /// <summary>One breath: the wind-up (FireBreath's inhale), the fire, and either the Shield's answer at answerAt (s into the fire) or the ward.</summary>
        private IEnumerator BreathOnce(string name, float answerAt)
        {
            QuestDragonTimes times = fireRow.dragon;
            QuestSpellEntry shield = events.spells.For(QuestSpell.Shield);
            events.RaiseDragonStateChanged(QuestDragonState.WindUp);
            BossPlay("FireBreath");
            if (burst)
            {
                yield return new WaitForSeconds(times.breathFireFrom * 0.4f);
                DemoShot(name + "-inhale-early");
                yield return new WaitForSeconds(times.breathFireFrom * 0.35f);
            }
            else yield return new WaitForSeconds(times.breathFireFrom * 0.75f);
            DemoShot(name + "-inhale");
            yield return new WaitForSeconds(times.breathFireFrom * 0.25f);
            events.RaiseDragonStateChanged(QuestDragonState.Attacking);
            float fire = times.breathFireTo - times.breathFireFrom, lands = fire - fireRow.landsBeforeFireEnds;
            events.RaiseAttackStarted(QuestAttackKind.Breath, lands);
            bool answered = false, hit = false;
            for (float t = 0f; t < fire; t += Time.deltaTime)
            {
                if (Mathf.Abs(t - 0.9f) < Time.deltaTime * 0.5f) DemoShot(name + "-holds");
                if (!answered && !hit) BurstShot(name + "-fire", t, Time.deltaTime, FireBurst);
                if (answerAt >= 0f && !answered && t >= answerAt)
                {
                    answered = true;
                    events.RaiseCastBegan();
                    events.RaiseSpellSucceeded(Cast(shield, breathTarget));
                    events.RaiseAttackEnded(QuestAttackKind.Breath, true);
                    yield return new WaitForSeconds(0.12f);
                    DemoShot(name + "-turned-back");
                    yield return new WaitForSeconds(0.4f);
                    DemoShot(name + "-choke");
                    break;
                }
                if (answerAt < 0f && !hit && t >= lands)
                {
                    hit = true;
                    events.RaiseWardHit(QuestAttackKind.Breath.ToString());
                    events.RaiseAttackEnded(QuestAttackKind.Breath, false);
                    yield return null;
                    yield return null;
                    DemoShot(name + "-ward-hit");
                    yield return new WaitForSeconds(0.25f);
                    DemoShot(name + "-ward-flames");
                }
                yield return null;
            }
            if (answered)
            {
                // The reaction: stunned 5 s; the next phase's card comes up as it starts (5.0).
                events.RaiseDragonStateChanged(QuestDragonState.Stunned);
                BossPlay("Stunned");
                events.RaiseStageChanged(QuestStage.DragonArmour);
                yield return new WaitForSeconds(1.2f);
                DemoShot("stunned");
                yield return new WaitForSeconds(fireRow.reactSeconds - 1.2f);
            }
            else
            {
                BossPlay("Idle");
                events.RaiseDragonStateChanged(QuestDragonState.Idle);
                yield return new WaitForSeconds(fireRow.rest);
            }
        }

        // ---------------------------------------------------------------- 5.2 armour

        private IEnumerator ArmourPhase(bool fromFire)
        {
            if (!fromFire) events.RaiseStageChanged(QuestStage.DragonArmour);
            events.RaiseStepChanged(QuestStage.DragonArmour, 0, 1);
            BossPlay("Idle");
            events.RaiseDragonStateChanged(QuestDragonState.Idle);       // it shakes off the stun: the plates flare
            yield return new WaitForSeconds(0.35f);
            DemoShot("plates-flare");
            yield return new WaitForSeconds(1.6f);
            DemoShot("plates-pulse");
            if (chestTarget != null) yield return Highlight(chestTarget, 1f);
            yield return new WaitForSeconds(0.8f);
            DemoShot("plates-aimed");
            events.RaiseCastBegan();
            yield return new WaitForSeconds(0.7f);
            QuestCast cast = Cast(events.spells.For(QuestSpell.Disintegration), chestTarget);
            if (boss != null && boss.plates.Length > 0 && boss.plates[0] != null) cast.aimPoint = boss.plates[0].transform.position;   // off the middle: the cracks start somewhere
            events.RaiseSpellSucceeded(cast);
            if (chestTarget != null) StartCoroutine(Highlight(chestTarget, 0f));
            yield return new WaitForSeconds(0.3f);
            DemoShot("cracks");
            yield return new WaitForSeconds(0.34f);
            events.RaiseDragonStateChanged(QuestDragonState.Hit);
            BossPlay("GetHit");
            yield return new WaitForSeconds(0.1f);
            DemoShot("shatter");
            yield return new WaitForSeconds(0.6f);
            DemoShot("shards");
            yield return new WaitForSeconds(1.0f);
            // The reaction: it shrieks and takes to the air (5 s); the dive's card comes up now.
            events.RaiseStageChanged(QuestStage.DragonDive);
            events.RaiseDragonStateChanged(QuestDragonState.Raging);
            BossPlay("Roar");
            yield return new WaitForSeconds(1.2f);
            DemoShot("rage");
            yield return new WaitForSeconds(1.8f);
        }

        // ---------------------------------------------------------------- 5.3 the dive

        private IEnumerator DivePhase()
        {
            if (events.Stage != QuestStage.DragonDive) events.RaiseStageChanged(QuestStage.DragonDive);
            events.RaiseStepChanged(QuestStage.DragonDive, 0, 1);
            QuestStageEntry dive = events.spells.Stage(QuestStage.DragonDive);
            Transform pull = level.Anchor(QuestNames.DragonPullUp), start = level.Anchor(QuestNames.DragonDiveStart);
            Vector3[] orbit = Orbit();

            // The take-off: TakeOff, the lift from airborneAt, then the circling.
            events.RaiseDragonStateChanged(QuestDragonState.TakingOff);
            BossPlay("TakeOff");
            Vector3 ground = bossWrapper.position;
            float airborne = fireRow.dragon.takeOffAirborneAt;
            for (float t = 0f; t < 2.5f; t += Time.deltaTime)
            {
                if (t >= 2f && t - Time.deltaTime < 2f) BossPlay("Hover");
                float u = Mathf.Clamp01((t - airborne) / (2.5f - airborne));
                bossWrapper.position = Vector3.Lerp(ground, orbit[0], u * u * (3f - 2f * u));
                if (Mathf.Abs(t - (airborne + 0.5f)) < Time.deltaTime * 0.5f) DemoShot("take-off");
                yield return null;
            }
            yield return Circle(orbit, dive.circleSeconds, "circling");
            // The first dive: a Shield's gesture raises a useless shield; unanswered, it pulls up and climbs.
            yield return Dive(start, pull, dive, "dive-one", 1.3f, false);
            events.RaiseDragonStateChanged(QuestDragonState.PullingUp);
            events.RaiseAttackEnded(QuestAttackKind.Dive, false);
            BossPlay("Hover");
            yield return new WaitForSeconds(0.25f);
            DemoShot("pull-up");
            Vector3 low = bossWrapper.position;
            for (float t = 0f; t < 1.6f; t += Time.deltaTime)
            {
                bossWrapper.position = Vector3.Lerp(low, orbit[2], Mathf.SmoothStep(0f, 1f, t / 1.6f));
                yield return null;
            }
            yield return Circle(RotateFrom(orbit, 2), 2.2f, null);
            // The second dive: Ignite flares in its eyes; blinded, it veers right into the gatehouse.
            yield return Dive(start, pull, dive, "dive-two", 1.7f, true);
            yield return Crash();
        }

        private Vector3[] Orbit()
        {
            var points = new System.Collections.Generic.List<Vector3>();
            for (int i = 1; i <= 8; i++)
            {
                Transform t = level.Anchor(QuestNames.DragonOrbit + i);
                if (t != null) points.Add(t.position);
            }
            if (points.Count < 3)
            {
                points.Clear();
                for (int i = 0; i < 6; i++) points.Add(new Vector3(9f * Mathf.Sin(i * Mathf.PI / 3f), 19f, 98f + 9f * Mathf.Cos(i * Mathf.PI / 3f)));
            }
            return points.ToArray();
        }

        private static Vector3[] RotateFrom(Vector3[] points, int first)
        {
            var r = new Vector3[points.Length];
            for (int i = 0; i < points.Length; i++) r[i] = points[(first + i) % points.Length];
            return r;
        }

        private IEnumerator Circle(Vector3[] orbit, float seconds, string shot)
        {
            events.RaiseDragonStateChanged(QuestDragonState.Circling);
            BossPlay("Hover");
            Vector3 last = bossWrapper.position;
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float along = t / seconds * (orbit.Length - 1);
                int leg = Mathf.Min((int)along, orbit.Length - 2);
                Vector3 p = Vector3.Lerp(orbit[leg], orbit[leg + 1], along - leg);
                Vector3 heading = p - last;
                bossWrapper.position = p;
                if (heading.sqrMagnitude > 1e-6f)
                    bossWrapper.rotation = Quaternion.Slerp(bossWrapper.rotation, Quaternion.LookRotation(Vector3.ProjectOnPlane(heading, Vector3.up), Vector3.up) * Quaternion.Euler(0f, 0f, -14f), Time.deltaTime * 3f);
                last = p;
                if (shot != null && Mathf.Abs(t - seconds * 0.5f) < Time.deltaTime * 0.5f) DemoShot(shot);
                yield return null;
            }
        }

        /// <summary>The bank (the wind-up, 1.0 s), then the dive along a curve to the pull-up; 'castAt' s into it a cast (the Ignite if 'hits', else a useless shield).</summary>
        private IEnumerator Dive(Transform start, Transform pull, QuestStageEntry dive, string name, float castAt, bool hits)
        {
            Vector3 eye = level.stations[dive.station].position;
            Vector3 from = bossWrapper.position, to = pull != null ? pull.position : new Vector3(0f, 10.5f, 92.5f);
            Vector3 begin = start != null ? start.position : from;
            events.RaiseDragonStateChanged(QuestDragonState.WindUp);
            Quaternion facing = Quaternion.LookRotation(Vector3.ProjectOnPlane(eye - begin, Vector3.up), Vector3.up);
            for (float t = 0f; t < dive.windUp; t += Time.deltaTime)
            {
                float u = t / dive.windUp;
                bossWrapper.position = Vector3.Lerp(from, begin, Mathf.SmoothStep(0f, 1f, u));
                bossWrapper.rotation = Quaternion.Slerp(bossWrapper.rotation, facing * Quaternion.Euler(20f * u, 0f, 0f), Time.deltaTime * 6f);
                yield return null;
            }
            DemoShot(name + "-bank");
            float seconds = dive.flight;
            events.RaiseDragonStateChanged(QuestDragonState.Diving);
            events.RaiseAttackStarted(QuestAttackKind.Dive, seconds);
            BossPlay("Dive");
            Vector3 control = Vector3.Lerp(begin, to, 0.5f) + Vector3.down * 4f;
            QuestSpellEntry shield = events.spells.For(QuestSpell.Shield), igniteSpell = events.spells.For(QuestSpell.Ignite);
            for (float t = 0f; t < seconds; t += Time.deltaTime)
            {
                float u = t / seconds, a = 1f - u;
                Vector3 p = a * a * begin + 2f * a * u * control + u * u * to;
                Vector3 tangent = 2f * a * (control - begin) + 2f * u * (to - control);
                bossWrapper.position = p;
                if (tangent.sqrMagnitude > 1e-6f) bossWrapper.rotation = Quaternion.Slerp(bossWrapper.rotation, Quaternion.LookRotation(tangent.normalized, Vector3.up), Time.deltaTime * 8f);
                if (Mathf.Abs(t - seconds * 0.45f) < Time.deltaTime * 0.5f) DemoShot(name + "-diving");
                if (burst && Mathf.Abs(t - seconds * 0.8f) < Time.deltaTime * 0.5f) DemoShot(name + "-diving-late");
                if (t >= castAt && t - Time.deltaTime < castAt)
                {
                    events.RaiseCastBegan();
                    if (hits)
                    {
                        events.RaiseSpellSucceeded(Cast(igniteSpell, headTarget));
                        yield return null;
                        yield return null;
                        DemoShot(name + "-eye-flare");
                        if (burst)
                        {
                            yield return new WaitForSeconds(0.15f);
                            DemoShot(name + "-eye-flare-b");
                        }
                        yield break;
                    }
                    QuestCast wrong = Cast(events.spells.ForGesture(shield.gesture), headTarget);
                    wrong.gesture = shield.gesture;
                    events.RaiseSpellFizzled(QuestFizzle.WrongSpell, wrong);
                    yield return new WaitForSeconds(0.1f);
                    DemoShot(name + "-useless-shield");
                    t += 0.1f;
                }
                yield return null;
            }
        }

        private IEnumerator Crash()
        {
            Transform crash = level.Anchor(QuestNames.DragonCrash);
            QuestDragonTimes times = fireRow.dragon;
            events.RaiseDragonStateChanged(QuestDragonState.Crashing);
            QuestStageEntry gate = events.spells.Stage(QuestStage.DragonPortcullis);
            int to = gate != null ? gate.station : 9;
            // The camera turns and walks to the gatehouse meanwhile (path 10, starting with the crash).
            QuestPath path = level.paths[level.PathIndex(fireRow.station, to)];
            StartCoroutine(Walk(fireRow.station, to, path.seconds));
            Vector3 from = bossWrapper.position, end = crash.position;
            Vector3 control = from + (crash.right * 4f) + Vector3.down * 1.5f;
            float veer = 0.45f;
            BossPlay("Crash");
            for (float t = 0f; t < veer + times.crashImpactAt - 0.45f; t += Time.deltaTime)
            {
                float u = Mathf.Clamp01(t / (veer + times.crashImpactAt - 0.45f)), a = 1f - u;
                bossWrapper.position = a * a * from + 2f * a * u * control + u * u * end;
                bossWrapper.rotation = Quaternion.Slerp(bossWrapper.rotation, crash.rotation, u);
                yield return null;
            }
            bossWrapper.SetPositionAndRotation(end, crash.rotation);
            yield return new WaitForSeconds(0.12f);
            DemoShot("crash-impact");
            if (burst)
            {
                yield return new WaitForSeconds(0.4f);
                DemoShot("crash-billow");
                yield return new WaitForSeconds(0.8f);
            }
            else yield return new WaitForSeconds(1.2f);
            DemoShot("crash-dust");
            yield return new WaitForSeconds(path.seconds - 1.4f);
            DemoShot("gatehouse");
        }

        // ---------------------------------------------------------------- 5.4 the portcullis

        private IEnumerator PortcullisPhase()
        {
            QuestStageEntry gate = events.spells.Stage(QuestStage.DragonPortcullis);
            events.RaiseStageChanged(QuestStage.DragonPortcullis);
            events.RaiseStepChanged(QuestStage.DragonPortcullis, 0, 1);
            events.RaiseDragonStateChanged(QuestDragonState.Pinned);
            // One heave per Downed loop; played at 3.0 / heaveSeconds so a heave takes the row's 6 s.
            float heave = gate != null && gate.heaveSeconds > 0f ? gate.heaveSeconds : 6f;
            if (boss != null && boss.animator != null) boss.animator.speed = 3f / heave;
            BossPlay("Downed");
            float k = heave / 3f;
            yield return new WaitForSeconds(0.9f * k);
            DemoShot("pinned");
            yield return new WaitForSeconds(0.6f * k);
            DemoShot("pinned-heave");
            yield return new WaitForSeconds(0.55f * k);
            DemoShot("pinned-cough");
            yield return new WaitForSeconds(1.2f * k);
            events.RaiseCastBegan();
            yield return new WaitForSeconds(0.7f);
            // Disintegration breaks the chain (decision 48): it parts after 1.05 s, the grate hangs 0.15 s and falls 0.5 s (QuestPortcullisFx).
            events.RaiseSpellSucceeded(Cast(events.spells.For(QuestSpell.Disintegration), portcullisTarget));
            yield return new WaitForSeconds(0.5f);
            DemoShot("chain-crackle");
            yield return new WaitForSeconds(0.65f);
            DemoShot("chain-snap");
            yield return new WaitForSeconds(0.55f);
            if (boss != null && boss.animator != null) boss.animator.speed = 1f;
            events.RaiseDragonStateChanged(QuestDragonState.Dying);
            BossPlay("Death");
            yield return new WaitForSeconds(0.35f);
            DemoShot("death-eyes");
            yield return new WaitForSeconds(0.8f);
            DemoShot("death-mouth");
            yield return new WaitForSeconds(1.2f);
            DemoShot("death-fissures");
            yield return new WaitForSeconds(1.4f);
            events.RaiseDragonStateChanged(QuestDragonState.Dead);
            yield return new WaitForSeconds(0.6f);
            DemoShot("dead");
            yield return new WaitForSeconds(1.5f);
        }

        // ---------------------------------------------------------------- helpers

        // The targets' roots ride on the sockets, as QuestDragon moves them.
        private IEnumerator FollowSockets()
        {
            while (followSockets)
            {
                if (boss != null)
                {
                    if (breathTarget != null && boss.mouth != null) breathTarget.transform.position = boss.mouth.position;
                    if (chestTarget != null && boss.chest != null) chestTarget.transform.position = boss.chest.position;
                    if (headTarget != null && boss.head != null) headTarget.transform.position = boss.head.position;
                }
                yield return null;
            }
        }

        private void BossPlay(string clip)
        {
            if (boss != null && boss.animator != null) boss.animator.CrossFadeInFixedTime(clip, 0.2f, 0, 0f);
        }

        // The yard's moon and far clip, if FX / WORLD's QuestLighting has not set them at RoomsSwapped(2).
        private void YardLight()
        {
            Light moon = level.moon;
            QuestMoonState yard = level.moonYard;
            if (moon == null || !yard.IsSet) return;
            bool set = moon.cookie == yard.cookie && Mathf.Abs(moon.intensity - yard.intensity) < 0.01f;
            Camera cam = cameraRig != null ? cameraRig.GetComponentInChildren<Camera>() : null;
            if (cam != null) cam.farClipPlane = level.farClipOutdoor;
            if (set) return;
            moon.color = yard.color;
            moon.intensity = yard.intensity;
            moon.transform.rotation = yard.rotation;
            moon.cookie = yard.cookie;
            moon.shadows = yard.shadows;
            moon.shadowStrength = yard.shadowStrength;
            level.ApplyLighting(3, 1f, 0f);
            if (GraphicsSettings.currentRenderPipeline is UniversalRenderPipelineAsset urp)
            {
                urp.shadowDistance = 45f;
                urp.shadowCascadeCount = 2;
            }
            Debug.Log("[QuestFx] demo: the yard's moon set by the reel (QuestLighting did not)");
        }
    }
}
