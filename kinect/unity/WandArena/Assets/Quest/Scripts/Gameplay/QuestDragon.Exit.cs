using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// How each fight phase ends (25 Nov 2026, the fight plan: QuestFightPlan): the end move follows the NEXT phase the
    /// run plays (QuestFightPlan.ExitBefore), so any phase can be switched off and the dragon still gets where the next
    /// one needs it:
    ///  - before the armour or the rage (Ground): from the ground it is stunned (the fire's end); from the air the
    ///    crash-landing (a hard LandBack, then WoundLeg and Stun: the dive's end);
    ///  - before the dive (Air): from the ground it reels and shrieks, takes off and climbs onto its circle (the armour's
    ///    end); in the air it circles on;
    ///  - before the portcullis (Gatehouse): in the air the blinded veer (the rage's end); from the ground it reels and
    ///    shrieks, takes off, rises (QuestDragonFlight.Rise*: 4.5 m straight up off its mark, turning toward the
    ///    gatehouse) and then veers in from the rise's end, as the dive's veers do. The walk to the gatehouse waits for it
    ///    (CrashHeld) up to GroundExitHoldSeconds from the exit's start (QuestDirector.Flow.cs).
    /// Each phase keeps its own beat first (the armour's last plates and shriek; the dive's torn wing). A phase that ends
    /// while the dragon is still in a take-off's crouch keeps that take-off (no second hit or shriek). The phase end logs
    /// "[Quest] dragon: &lt;Stage&gt; ends (next &lt;Stage&gt;): &lt;move&gt;" (QuestFightPlan.ExitMove; Tools/b2-check.py).
    /// Also here: the dives' variants per phase from the table's diveOrder (UseDiveOrder).
    /// </summary>
    public partial class QuestDragon
    {
        /// <summary>The walk to the gatehouse waits at most this long for a gatehouse exit from the ground, counted from its start
        /// (the hit, the shriek, the take-off, the rise, the veer and the impact take about 7 s with the contract's clips).</summary>
        public const float GroundExitHoldSeconds = 12f;

        /// <summary>When the running phase's gatehouse exit from the ground began (unscaled time; +infinity when there is none):
        /// the walk's own cap counts from here (QuestDirector.Flow.cs).</summary>
        public float GroundExitSince { get; private set; } = float.PositiveInfinity;

        /// <summary>The dive phase's last dive is answered (or the phase skipped): its end move plays, so no dive of the phase
        /// is coming (its crash-landing fall, or a take-off into the gatehouse veer). The HUD's dive card and the box's dive
        /// SHOW do not come back then.</summary>
        public bool DivePhaseEnding => bossStage == QuestStage.DragonDive && phaseDone;

        private QuestFightExit phaseExit = QuestFightExit.Ground;
        private bool veerAtLiftOff;         // the take-off under way rises, then veers into the gatehouse
        private bool gatehouseExit;         // a gatehouse exit is under way and not yet in its veer (the walk waits; the portcullis does not Pin)
        private QuestDragonFlight.DiveVariant[] diveOrder = QuestDragonFlight.DiveVariants;    // this phase's dives in turn

        /// <summary>BeginBoss of a yard phase: no exit under way.</summary>
        private void ResetExit()
        {
            veerAtLiftOff = gatehouseExit = false;
            phaseExit = QuestFightExit.Ground;
            GroundExitSince = float.PositiveInfinity;
        }

        /// <summary>The phase's end move, from the next phase the run plays and from where it is (logged).</summary>
        private void ChooseExit()
        {
            QuestSpellTable t = Table;
            QuestStage next = QuestFightPlan.NextFightStage(t, t != null ? t.StagesOf(QuestRun.Length) : null, bossStage);
            phaseExit = QuestFightPlan.ExitBefore(next);
            gatehouseExit = phaseExit == QuestFightExit.Gatehouse;
            bool up = (Airborne || move == Move.Veer) && move != Move.Approach;
            if (gatehouseExit && !up) GroundExitSince = Time.unscaledTime;     // the walk's own cap counts from here
            Debug.Log("[Quest] dragon: " + bossStage + " ends (next " + next + "): " + QuestFightPlan.ExitMove(phaseExit, up));
        }

        /// <summary>The end move itself (after the phase's own beat, or the shriek): from where it is now.</summary>
        private void Exit(float now)
        {
            bool up = Airborne || move == Move.Veer;
            switch (phaseExit)
            {
                case QuestFightExit.Gatehouse:
                    if (up)
                    {
                        Debug.Log("[Quest] dragon: blinded, it veers into the gatehouse");
                        StartVeer(now);
                    }
                    else
                    {
                        Debug.Log("[Quest] dragon: it takes to the air and veers into the gatehouse");
                        leaping = false;
                        veerAtLiftOff = true;
                        StartTakeOff(now);
                    }
                    return;
                case QuestFightExit.Air:
                    // From the ground the climb onto its circle (UpdateTakeOff). In the air (no plan reaches it: the phases
                    // before the dive are ground phases) a climb or a join reaches the circle by itself; else it flies back.
                    if (!up) StartTakeOff(now);
                    else if (move == Move.Bank || move == Move.Dive || move == Move.PullUp || move == Move.LandBack) FlyBackToCircle(now);
                    return;
                default:
                    if (bossStage == QuestStage.DragonDive) Debug.Log("[Quest] dragon: blinded, it falls out of the sky");
                    if (up) LandBack(now, true);                        // the crash-landing: WoundLeg and Stun once down (UpdateLandBack)
                    else
                    {
                        if (bossStage == QuestStage.DragonDive) WoundLeg();
                        Stun(now);
                    }
                    return;
            }
        }

        /// <summary>Ended in a take-off's crouch: the take-off goes on, into the rise and the veer (Gatehouse) or the climb (Air).</summary>
        private void KeepTakeOff()
        {
            leaping = false;
            if (phaseExit != QuestFightExit.Gatehouse) return;
            Debug.Log("[Quest] dragon: it takes to the air and veers into the gatehouse");
            veerAtLiftOff = true;
        }

        /// <summary>A grounded phase whose next phase needs it off the ground: it reels and shrieks first (as after the last plates).</summary>
        private void ShriekBeforeExit(float now)
        {
            StartBlend();
            Enter(QuestDragonState.Hit);
            Play(NextHitClip(), 1f, 0.18f, true, 0f);
            StartKick(now);
            To(Move.Shatter, now);      // UpdateShatter -> the shriek -> UpdateShriek -> Exit
        }

        /// <summary>Where the veer hits the ground (as StartVeer: crashSlideMetres short of DragonCrash, at its height).</summary>
        private Vector3 ImpactPos
        {
            get
            {
                Vector3 crash = CrashPos;
                Vector3 hit = QuestDragonFlight.ImpactPoint(crash, CrashRot * Vector3.forward, crashSlideMetres);
                hit.y = crash.y;
                return hit;
            }
        }

        /// <summary>At lift-off with veerAtLiftOff: the rise's path (QuestDragonFlight.Rise*), turning from its mark's yaw toward the gatehouse.</summary>
        private void PlanRise()
        {
            leaping = false;
            StartBlend();
            Vector3 hit = ImpactPos;
            pathFrom = bossPos;
            pathTo = QuestDragonFlight.RisePoint(pathFrom, hit);
            pathM0 = QuestDragonFlight.RiseStartVelocity(pathFrom, hit) * QuestDragonFlight.RiseSeconds;
            pathM1 = QuestDragonFlight.RiseEndVelocity(pathFrom, hit) * QuestDragonFlight.RiseSeconds;
            bankYaw0 = bossRot.eulerAngles.y;
        }

        /// <summary>The rise (from UpdateTakeOff): up off its mark; at its top the blinded veer with the rise's own end velocity.</summary>
        private void UpdateRise(float now)
        {
            float u = Mathf.Clamp01((now - airborneAt) / QuestDragonFlight.RiseSeconds);
            Vector3 tangent = QuestDragonFlight.HermiteTangent(pathFrom, pathM0, pathTo, pathM1, u);
            bossPos = QuestDragonFlight.Hermite(pathFrom, pathM0, pathTo, pathM1, u);
            bossRot = QuestDragonFlight.RiseRotation(tangent, u, bankYaw0, clip == "Fly");
            if (u < 1f) return;
            veerAtLiftOff = false;
            StartVeer(now, pathM1 / QuestDragonFlight.RiseSeconds);
        }

        /// <summary>
        /// BeginBoss: the dives' variants for a dive phase or the rage from the table's diveOrder (QuestFightPlan's
        /// variants). With one list both phases share it and one run-long counter (classic); with two each counts from its
        /// own start, so the rage's dives are its own whatever happened in the dive phase.
        /// </summary>
        private void UseDiveOrder(QuestStage s)
        {
            if (s != QuestStage.DragonDive && s != QuestStage.DragonRage) return;
            string names = Table != null ? Table.diveOrder : "";
            diveOrder = QuestDragonFlight.Order(names, s == QuestStage.DragonRage);
            if (s == QuestStage.DragonRage && QuestDragonFlight.PerPhase(names)) diveCount = 0;
        }
    }
}
