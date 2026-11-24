using System;
using System.Globalization;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// QuestMusic's map: which event plays which cue (the cues are cues.py's, Assets/Quest/Audio/Music/).
    ///  - the start: TitleEnded (the title's loop and the prologue are QuestTitleAudio's); without a title (-quest-no-title)
    ///    the first StageChanged / ActStarted. ActI_Dark until the lantern burns
    ///  - Act I: the lantern lit: the D minor flourish on the next beat and ActI_Warm (32 bars: the theme on the celesta,
    ///    the cello, the bridge, a thinner turn) on the next bar while the dark bed fades. Every solved step (StageDone of
    ///    the code door, the chasm, the barrier; a carried object lifted: softer) plays the flourish of the chord its beat
    ///    lands on. The walk to the young dragon thins the loop out; YoungDragon at its Arriving (ducked during its
    ///    wind-ups), YoungHit at each Hit, YoungFlee as it flees. The walk to the sanctum brings CrystalWait (on the next
    ///    bar); the crystal's success CrystalBloom at once; the Keeper's k07 (the vision) the Vision (none when Enter
    ///    skips the line, or Act II starts, in the frame it begins)
    ///  - Act II: ActStarted(2) Climb; GateKey on its stage; the gate's success GateOpen, then silence
    ///  - Act III: the Keeper's k08 in the yard KeeperYard (a dark pad under him); the dragon's Arriving BossArrival (the
    ///    motif, a roll and a swell); its landing (the first StepChanged of a fight stage after Arriving, or 6 s) BossLand
    ///    and the Fight layers from that moment. Each phase's stage brings its layers on the bar line when its first step
    ///    goes live (FIRE horns; ARMOUR violin tremolo and timpani; DIVE the full drums, brass and choir; RAGE everything
    ///    with the strings in sixteenths); between phases (StageDone, a broken ward) the music breathes (the pad, no
    ///    drums). HitSmall when the dragon is hurt (BossHealthChanged down, or Hit/Stunned), Crash as it crashes, the
    ///    Finale (the theme in the choir) on the portcullis' stage, SlamSwell at its spell, Slam and the Lament as it dies,
    ///    Cave on the walk to the cave, FinalWait on the final crystal's stage, the Dawn at its success, EndScreen at
    ///    Victory (over the last 7 s of the dawn or the bloom, fading in)
    ///  - the Keeper: the music ducks while he speaks; a line with no music under it gets KeeperPad
    /// <see cref="BedFor"/> and <see cref="PhaseFor"/> are plain functions (the self test checks that every QuestStage has a bed).
    /// </summary>
    public partial class QuestMusic
    {
        /// <summary>The fight's layers in the order of the Fight cue's stems (cues.py FIGHT_STEMS).</summary>
        public static readonly string[] FightStems = { "Base", "Pad", "Drums", "Fire", "Armour", "Dive", "Rage" };

        /// <summary>The fight's phases and their layer levels (Base, Pad, Drums, Fire, Armour, Dive, Rage).</summary>
        public static float[] PhaseLevels(string phase)
        {
            switch (phase)
            {
                case "FIRE": return new[] { 1f, 0.5f, 1f, 1f, 0f, 0f, 0f };
                case "ARMOUR": return new[] { 1f, 0.4f, 1f, 0.8f, 1f, 0f, 0f };
                case "DIVE": return new[] { 1f, 0.3f, 0.6f, 0.5f, 0.8f, 1f, 0f };
                case "RAGE": return new[] { 1f, 0.3f, 0.5f, 0.8f, 1f, 1f, 1f };
                default: return new[] { 0.75f, 1f, 0f, 0f, 0.3f, 0f, 0f };     // "BREATHE": between the phases
            }
        }

        /// <summary>
        /// The bed a stage plays (null: none): every QuestStage has one. A fight stage not named here (a new phase of the
        /// dragon fight) plays the Fight; one whose name has "Rage" in it is the RAGE phase.
        /// </summary>
        public static string BedFor(QuestStage stage)
        {
            switch (stage)
            {
                case QuestStage.Lantern: return "ActI_Dark";
                case QuestStage.CodeDoor:
                case QuestStage.Chasm:
                case QuestStage.Barrier: return "ActI_Warm";
                case QuestStage.CorridorDragon: return "YoungDragon";
                case QuestStage.Crystal: return "CrystalWait";
                case QuestStage.GateShades: return "YoungDragon";
                case QuestStage.GateKey: return "GateKey";
                case QuestStage.DragonFire:
                case QuestStage.DragonArmour:
                case QuestStage.DragonDive: return "Fight";
                case QuestStage.DragonPortcullis: return "Finale";
                case QuestStage.CaveShades: return "Cave";
                case QuestStage.FinalCrystal: return "FinalWait";
                case QuestStage.Victory: return "EndScreen";
            }
            string n = stage.ToString();
            if (n.StartsWith("Dragon", StringComparison.Ordinal) || n.Contains("Rage")) return "Fight";
            return null;
        }

        /// <summary>The fight phase of a stage ("" for one that is not a fight phase).</summary>
        public static string PhaseFor(QuestStage stage)
        {
            switch (stage)
            {
                case QuestStage.DragonFire: return "FIRE";
                case QuestStage.DragonArmour: return "ARMOUR";
                case QuestStage.DragonDive: return "DIVE";
                case QuestStage.DragonPortcullis: return "FINALE";
            }
            string n = stage.ToString();
            if (n.Contains("Rage")) return "RAGE";
            return BedFor(stage) == "Fight" ? "RAGE" : "";
        }

        /// <summary>Every cue the map names (the self test checks they are all in the manifest).</summary>
        public static readonly string[] CueNames =
        {
            "ActI_Dark", "ActI_Warm", "YoungDragon", "CrystalWait", "Climb", "GateKey", "Fight", "Finale", "Cave", "FinalWait",
            "EndScreen", "Flourish_Dm", "Flourish_D", "Flourish_C", "Flourish_Bb", "Flourish_F", "Flourish_Gm", "Flourish_G",
            "Flourish_A", "YoungHit", "YoungFlee", "CrystalBloom", "Vision", "GateOpen", "KeeperYard", "KeeperPad",
            "BossArrival", "BossLand", "HitSmall", "Crash", "SlamSwell", "Slam", "Lament", "Dawn",
        };

        /// <summary>The flourish that fits a chord (its family: the chord's root and quality).</summary>
        public static string FlourishFor(string chord)
        {
            string c = chord ?? "";
            string f =
                c.StartsWith("Dm", StringComparison.Ordinal) ? "Dm" :
                c.StartsWith("D", StringComparison.Ordinal) ? "D" :
                c.StartsWith("C", StringComparison.Ordinal) ? "C" :
                c.StartsWith("Bb", StringComparison.Ordinal) ? "Bb" :
                c.StartsWith("Bm", StringComparison.Ordinal) ? "D" :
                c.StartsWith("F", StringComparison.Ordinal) ? "F" :
                c.StartsWith("Gm", StringComparison.Ordinal) ? "Gm" :
                c.StartsWith("G", StringComparison.Ordinal) ? "G" :
                c.StartsWith("Em", StringComparison.Ordinal) ? "G" :
                c.StartsWith("A", StringComparison.Ordinal) ? "A" : "Dm";
            return "Flourish_" + f;
        }

        // ---------------------------------------------------------------- state

        private bool started, titleOn, lanternLit, narrating, windUp, bossArriving, wardBroken;
        private double arriveAt, lastShotEnd;
        private float lastHealth = 1f, hitAgain;
        private string phase = "";
        // A Keeper line's stinger waits for this frame's MapUpdate, so a line skipped as it begins leaves none
        private string pendingShot = "", pendingKey = "";
        private bool pendingVoiced;

        private void Start()
        {
            if (events == null) events = QuestEvents.Instance;
            if (events == null) return;
            events.TitleShown += OnTitleShown;
            events.TitleEnded += OnTitleEnded;
            events.StageChanged += OnStageChanged;
            events.StageDone += OnStageDone;
            events.StepChanged += OnStepChanged;
            events.ActStarted += OnActStarted;
            events.CameraMoveStarted += OnCameraMoveStarted;
            events.CarryStarted += OnCarryStarted;
            events.DragonStateChanged += OnDragonState;
            events.AttackStarted += OnAttackStarted;
            events.AttackEnded += OnAttackEnded;
            events.BossHealthChanged += OnBossHealth;
            events.WardChanged += OnWard;
            events.NarratorLine += OnNarratorLine;
            events.NarratorDone += OnNarratorDone;
            events.Victory += OnVictory;
            events.Restarting += OnRestarting;
            titleOn = events.InTitle;
            Log("ready: " + cues.Length + " cue(s), volume " + volume.ToString("0.00", CultureInfo.InvariantCulture));
        }

        private void Unsubscribe()
        {
            if (events == null) return;
            events.TitleShown -= OnTitleShown;
            events.TitleEnded -= OnTitleEnded;
            events.StageChanged -= OnStageChanged;
            events.StageDone -= OnStageDone;
            events.StepChanged -= OnStepChanged;
            events.ActStarted -= OnActStarted;
            events.CameraMoveStarted -= OnCameraMoveStarted;
            events.CarryStarted -= OnCarryStarted;
            events.DragonStateChanged -= OnDragonState;
            events.AttackStarted -= OnAttackStarted;
            events.AttackEnded -= OnAttackEnded;
            events.BossHealthChanged -= OnBossHealth;
            events.WardChanged -= OnWard;
            events.NarratorLine -= OnNarratorLine;
            events.NarratorDone -= OnNarratorDone;
            events.Victory -= OnVictory;
            events.Restarting -= OnRestarting;
        }

        /// <summary>True once the quest's music may play (after the title, or at once without one).</summary>
        private bool Begin()
        {
            if (started) return true;
            if (titleOn || (events != null && events.InTitle)) return false;
            started = true;
            Log("start (no title)");
            return true;
        }

        private bool FightStage(QuestStage s) => BedFor(s) == "Fight";

        // ---------------------------------------------------------------- the title, the acts, the stages

        private void OnTitleShown()
        {
            titleOn = true;
        }

        private void OnTitleEnded()
        {
            titleOn = false;
            if (started) return;
            started = true;
            Log("start (the title ended)");
            // With -quest-start-act 2/3 the act's own music comes with the jump's ActStarted (a frame later: Climb, or
            // silence until the yard's k08); a length that ignores the switch still gets ActI_Dark from StageChanged.
            if (events.Act <= 1 && !lanternLit && QuestCommandLine.StartAct < 2) StartBed("ActI_Dark", When.Now, 3f, 1f);
        }

        private void OnActStarted(int act)
        {
            DropPending("act " + act + " began");      // the vision is cut by the act's start in the same frame
            if (!Begin()) return;
            if (act <= 1 && current == null && !lanternLit && events.Stage == QuestStage.Lantern) StartBed("ActI_Dark", When.Now, 3f, 1f);
            else if (act == 2) StartBed("Climb", When.Now, 1.0f, 2.5f);
        }

        private void OnStageChanged(QuestStage s)
        {
            if (!Begin()) return;
            Log("stage " + s + " (bed " + (BedFor(s) ?? "none") + ")");
            switch (s)
            {
                case QuestStage.Lantern:
                    if (!lanternLit) StartBed("ActI_Dark", When.Now, 3f, 1f);
                    break;
                case QuestStage.CodeDoor:
                case QuestStage.Chasm:
                case QuestStage.Barrier:
                    StartBed("ActI_Warm", When.Bar, 2f, 3f);
                    break;
                case QuestStage.CorridorDragon:
                    if (current != null && current.cue.name == "ActI_Warm") StopBed(When.Bar, 3f);
                    break;
                case QuestStage.GateShades:
                    StartBed("YoungDragon", When.Bar, 1f, 2f);
                    break;
                case QuestStage.DragonPortcullis:
                    StartBed("Finale", When.Now, 0.4f, 1f);
                    phase = "FINALE";
                    break;
                case QuestStage.Victory:
                    break;      // OnVictory
                default:
                {
                    string bed = BedFor(s);
                    if (bed == "Fight")
                    {
                        // the phase's layers come when its first step goes live (OnStepChanged); until then it breathes
                        if (current != null && current.cue.name == "Fight") SetLayers(PhaseLevels("BREATHE"), When.Bar);
                    }
                    else if (bed != null) StartBed(bed, When.Bar, 2f, 2.5f);
                    break;
                }
            }
        }

        private void OnStepChanged(QuestStage s, int step, int steps)
        {
            if (!started || !FightStage(s)) return;
            if (bossArriving)
            {
                Land("the first step of " + s);
                return;
            }
            if (step == 0 || wardBroken)
            {
                wardBroken = false;
                phase = PhaseFor(s);
                Log("phase " + phase);
                if (current != null && current.cue.name == "Fight") SetLayers(PhaseLevels(phase), When.Bar);
                else StartBed("Fight", When.Now, 0.5f, 1f, PhaseLevels(phase));
            }
        }

        /// <summary>
        /// The dragon is down on the yard: the hit, and the fight's layers from the same moment (the hit waits for the
        /// bed's longer lead, which keeps the synced stems together, so its downbeat and the drums' first one meet).
        /// </summary>
        private void Land(string why)
        {
            bossArriving = false;
            phase = PhaseFor(events.Stage);
            if (phase == "" || phase == "FINALE") phase = "FIRE";
            Log("the dragon lands (" + why + "): phase " + phase);
            StartBed("Fight", When.Now, 0f, 0.5f, PhaseLevels(phase));
            PlayShot("BossLand", When.Now, 1f, Lead - ShotLead);
        }

        private void OnStageDone(QuestStage s, float seconds, int misses, bool helped)
        {
            if (!started) return;
            switch (s)
            {
                case QuestStage.Lantern:
                    lanternLit = true;
                    Flourish(1f);
                    StartBed("ActI_Warm", When.Bar, 0f, 7.5f);
                    break;
                case QuestStage.CodeDoor:
                case QuestStage.Chasm:
                case QuestStage.Barrier:
                case QuestStage.GateShades:
                case QuestStage.CaveShades:
                    Flourish(1f);
                    break;
                case QuestStage.Crystal:
                    PlayShot("CrystalBloom", When.Now);
                    StopBed(When.Now, 0.4f);
                    break;
                case QuestStage.GateKey:
                    PlayShot("GateOpen", When.Now);
                    StopBed(When.Now, 1.0f);
                    break;
                case QuestStage.DragonPortcullis:
                    PlayShot("SlamSwell", When.Now);
                    StopBed(When.Now, 1.6f);
                    break;
                case QuestStage.FinalCrystal:
                    PlayShot("Dawn", When.Now);
                    StopBed(When.Now, 0.5f);
                    break;
                default:
                    if (FightStage(s) && current != null && current.cue.name == "Fight")
                    {
                        phase = "BREATHE";
                        SetLayers(PhaseLevels(phase), When.Bar);
                    }
                    break;
            }
        }

        /// <summary>The "step solved" flourish of the chord on the playing bed's next beat.</summary>
        private void Flourish(float gain)
        {
            double t = TimeFor(When.Beat, ShotLead);
            string chord = ChordAt(t);
            Log("flourish on " + (chord == "" ? "no chord (D minor)" : chord) + (current != null ? " (" + current.cue.name + ")" : ""));
            if (chord == "") chord = "Dm";
            PlayShot(FlourishFor(chord), When.Beat, gain);
        }

        private void OnCarryStarted(QuestTarget target)
        {
            if (!started) return;
            if (events.Stage == QuestStage.Chasm || events.Stage == QuestStage.GateKey) Flourish(0.6f);
        }

        private void OnCameraMoveStarted(int from, int to, float seconds)
        {
            if (!started) return;
            QuestStage next = events.NextStage;
            switch (next)
            {
                case QuestStage.CorridorDragon:
                    if (current != null && current.cue.name == "ActI_Warm") StopBed(When.Bar, Mathf.Max(2f, seconds));
                    break;
                case QuestStage.Crystal:
                    StartBed("CrystalWait", When.Bar, 2.5f, 3f);
                    break;
                case QuestStage.FinalCrystal:
                    StartBed("Cave", When.Now, 4f, 1.5f);
                    break;
            }
        }

        // ---------------------------------------------------------------- the dragons

        private void OnDragonState(QuestDragonState state)
        {
            if (!started) return;
            bool young = events.Stage == QuestStage.CorridorDragon || events.Act <= 1;
            switch (state)
            {
                case QuestDragonState.WindUp:
                    windUp = true;
                    break;
                case QuestDragonState.Idle:
                case QuestDragonState.Fleeing:
                case QuestDragonState.Dead:
                    windUp = false;
                    break;
            }
            switch (state)
            {
                case QuestDragonState.Arriving:
                    if (young) StartBed("YoungDragon", When.Now, 0.2f, 1f);
                    else
                    {
                        PlayShot("BossArrival", When.Now);
                        if (current != null) StopBed(When.Now, 1.5f);
                        bossArriving = true;
                        arriveAt = Dsp;
                        lastHealth = events.BossHealth;
                    }
                    break;
                case QuestDragonState.Hit:
                    windUp = false;
                    if (young) PlayShot("YoungHit", When.Now);
                    else Hurt();
                    break;
                case QuestDragonState.Stunned:
                    windUp = false;
                    if (!young && FightStage(events.Stage)) Hurt();
                    break;
                case QuestDragonState.Fleeing:
                    if (young)
                    {
                        PlayShot("YoungFlee", When.Now);
                        StopBed(When.Beat, 1.0f);
                    }
                    break;
                case QuestDragonState.Crashing:
                    windUp = false;
                    PlayShot("Crash", When.Now);
                    StopBed(When.Now, 1.2f);
                    break;
                case QuestDragonState.Dying:
                    windUp = false;
                    if (young) break;
                    PlayShot("Slam", When.Now);
                    PlayShot("Lament", When.Now, 1f, 1.1);
                    StopBed(When.Now, 0.6f);
                    break;
            }
        }

        /// <summary>The dragon was hurt: one HitSmall (at most one every 1.5 s).</summary>
        private void Hurt()
        {
            if (Time.unscaledTime < hitAgain || !FightStage(events.Stage)) return;
            hitAgain = Time.unscaledTime + 1.5f;
            PlayShot("HitSmall", When.Now, 0.55f);
        }

        private void OnAttackStarted(QuestAttackKind kind, float secondsToLand)
        {
            if (started) windUp = true;
        }

        private void OnAttackEnded(QuestAttackKind kind, bool answered)
        {
            windUp = false;
        }

        private void OnBossHealth(float health)
        {
            if (started && health < lastHealth - 0.01f && health > 0.001f) Hurt();
            lastHealth = health;
        }

        private void OnWard(float ward)
        {
            if (!started || ward > 0.001f || !FightStage(events.Stage)) return;
            wardBroken = true;
            phase = "BREATHE";
            Log("the ward broke: the music breathes until the phase goes on");
            SetLayers(PhaseLevels(phase), When.Bar);
        }

        // ---------------------------------------------------------------- the Keeper, the end

        private void OnNarratorLine(string key, string subtitle, float seconds)
        {
            narrating = seconds > 0.05f;
            if (!started || titleOn) return;
            string k = key ?? "";
            if (k.StartsWith("k07", StringComparison.Ordinal))
            {
                // played by MapUpdate in this same frame (QuestMusic runs after the director), unless skipped first
                pendingShot = "Vision";
                pendingKey = k;
                pendingVoiced = seconds > 0.05f;
            }
            else if (k.StartsWith("k08", StringComparison.Ordinal))
            {
                if (current != null) StopBed(When.Now, 2f);
                PlayShot("KeeperYard", When.Now);
            }
            else if (k.StartsWith("k09", StringComparison.Ordinal) || k.StartsWith("k10", StringComparison.Ordinal)) { }
            else if (current == null && !ShotPlaying && seconds > 0.05f) PlayShot("KeeperPad", When.Now);
        }

        private void OnNarratorDone(string key, bool skipped)
        {
            narrating = false;
            // the operator's Enter in the frame the line began; -quest-no-narrator's silent lines keep their stinger
            if (skipped && pendingVoiced && key == pendingKey) DropPending(key + " skipped as it began");
        }

        /// <summary>A Keeper line's stinger that has not started yet is not played (logs why).</summary>
        private void DropPending(string why)
        {
            if (pendingShot == "") return;
            Log(pendingShot + " dropped: " + why);
            pendingShot = "";
        }

        private void OnVictory()
        {
            if (!Begin()) return;
            double at = Math.Max(Dsp + Lead, lastShotEnd - 7.0);       // over the dawn's (or the bloom's) quiet last bars
            Log(string.Format(CultureInfo.InvariantCulture, "victory: EndScreen in {0:0.0} s", at - Dsp));
            StartBed("EndScreen", When.Now, 3f, 2f, null, at);
        }

        private void OnRestarting()
        {
            restarting = true;
            pendingShot = "";
            Log("restart: fading out");
        }

        /// <summary>Every frame: a Keeper line's stinger said this frame; the landing's fallback (no step 6 s after the dragon's Arriving).</summary>
        private void MapUpdate(double now)
        {
            if (pendingShot != "")
            {
                if (started && !titleOn && !restarting) PlayShot(pendingShot, When.Now);
                pendingShot = "";
            }
            if (bossArriving && now > arriveAt + 6.0) Land("6 s after Arriving");
        }
    }
}
