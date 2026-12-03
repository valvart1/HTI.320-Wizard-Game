using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>The world's one-shot sounds of Acts II and III (QuestSynth.World.cs).</summary>
    public enum QuestWorldSfx
    {
        BeamStrike, StairDoor, TorchCatch, KeyClink, KeyTurn, GateCreak, PortcullisRise, ChainSnap, PortcullisSlam,
        CrystalCrack, DawnChord,
    }

    /// <summary>The world's loops (hold them every frame).</summary>
    public enum QuestWorldLoop { YardWind, CaveDrone, VisionHum }

    /// <summary>
    /// Plays the world's sounds of the dragon storyline the way QuestAudio plays the quest's (its own small pool of
    /// voices and loop sources, built by QuestFxBuilder.World, so QuestAudio stays as it is): the clips are
    /// synthesised once, behind the start fade, and kept across restarts. -arena-mute switches it off; the
    /// restart's fade is QuestAudio's (it fades the listener).
    ///   QuestWorldAudio.Play(QuestWorldSfx.ChainSnap, position);
    ///   QuestWorldAudio.Hold(QuestWorldLoop.YardWind, 0.3f);      // every frame while it should sound
    /// It also plays the places' beds by where the camera is: the yard's wind (in the yard, and in the gate
    /// chamber once the gate stands open: GateOpen) and the cave's still bed (its hollow, drops and echo). Inside the
    /// cave the wind is only what comes in at the mouth behind the camera: a quarter at the mouth, a twelfth deeper in.
    /// </summary>
    public class QuestWorldAudio : MonoBehaviour
    {
        private static QuestWorldAudio instance;
        private static AudioClip[] clips, loopClips;

        public AudioSource[] voices;        // one-shot pool, built by QuestFxBuilder.World
        public AudioSource[] loops;         // indexed by QuestWorldLoop

        [Header("The places' beds")]
        public QuestLevel level;
        public Transform viewCamera;
        [Range(0f, 1f)] public float windVolume = 0.32f;
        [Range(0f, 1f)] public float droneVolume = 0.26f;
        [Tooltip("The yard: from this z on (the gate's line) with the floor at the yard's height; the cave from its mouth's z.")]
        public float yardZ = 76f, caveZ = 108f, yardFloor = 5f;

        /// <summary>0..1: how far the gate stands open (QuestGateFx): the yard's wind reaches the gate chamber.</summary>
        public static float GateOpen { get; set; }

        private float[] loopTarget, loopLevel;
        private int nextVoice;
        private float windDuck = 1f;

        private void Awake()
        {
            GateOpen = 0f;
            if (ArenaCommandLine.Mute)
            {
                enabled = false;
                return;
            }
            instance = this;
            if (clips == null || clips[0] == null) Synthesise();
            loopTarget = new float[loops.Length];
            loopLevel = new float[loops.Length];
            for (int i = 0; i < loops.Length; i++)
            {
                loops[i].clip = i < loopClips.Length ? loopClips[i] : null;
                loops[i].loop = true;
                loops[i].volume = 0f;
            }
        }

        private void OnDestroy()
        {
            if (instance == this) instance = null;
        }

        private static void Synthesise()
        {
            clips = new AudioClip[System.Enum.GetValues(typeof(QuestWorldSfx)).Length];
            clips[(int)QuestWorldSfx.BeamStrike] = QuestSynth.BeamStrike();
            clips[(int)QuestWorldSfx.StairDoor] = QuestSynth.StairDoor();
            clips[(int)QuestWorldSfx.TorchCatch] = QuestSynth.TorchCatch();
            clips[(int)QuestWorldSfx.KeyClink] = QuestSynth.KeyClink();
            clips[(int)QuestWorldSfx.KeyTurn] = QuestSynth.KeyTurn();
            clips[(int)QuestWorldSfx.GateCreak] = QuestSynth.GateCreak();
            clips[(int)QuestWorldSfx.PortcullisRise] = QuestSynth.PortcullisRise();
            clips[(int)QuestWorldSfx.ChainSnap] = QuestSynth.ChainSnap();
            clips[(int)QuestWorldSfx.PortcullisSlam] = QuestSynth.PortcullisSlam();
            clips[(int)QuestWorldSfx.CrystalCrack] = QuestSynth.CrystalCrack();
            clips[(int)QuestWorldSfx.DawnChord] = QuestSynth.DawnChord();
            loopClips = new AudioClip[System.Enum.GetValues(typeof(QuestWorldLoop)).Length];
            loopClips[(int)QuestWorldLoop.YardWind] = QuestSynth.YardWind();
            loopClips[(int)QuestWorldLoop.CaveDrone] = QuestSynth.CaveDrone();
            loopClips[(int)QuestWorldLoop.VisionHum] = QuestSynth.VisionHum();
        }

        /// <summary>Plays a one-shot at a world position. pitch 1 = as synthesised; delay in seconds.</summary>
        public static void Play(QuestWorldSfx sound, Vector3 position, float volume = 1f, float pitch = 1f, float delay = 0f)
        {
            if (instance == null || instance.voices.Length == 0) return;
            AudioSource voice = instance.voices[instance.nextVoice];
            instance.nextVoice = (instance.nextVoice + 1) % instance.voices.Length;
            voice.Stop();
            voice.transform.position = position;
            voice.clip = clips[(int)sound];
            voice.volume = volume;
            voice.pitch = pitch * Random.Range(0.98f, 1.02f);
            if (delay > 0f) voice.PlayDelayed(delay); else voice.Play();
        }

        /// <summary>Keeps a loop audible at 'volume' while called every frame; it fades out when you stop.</summary>
        public static void Hold(QuestWorldLoop loop, float volume, float pitch = 1f)
        {
            if (instance == null) return;
            instance.loopTarget[(int)loop] = Mathf.Max(instance.loopTarget[(int)loop], volume);
            instance.loops[(int)loop].pitch = pitch;
        }

        private void Update()
        {
            if (level == null || viewCamera == null) return;
            Vector3 at = viewCamera.position;
            bool high = at.y - 1.62f > yardFloor;
            // The yard's wind: outside, and through the open gate into the chamber (fading with distance from it).
            float yard = high && at.z > yardZ ? 1f : high ? GateOpen * Mathf.Clamp01(1f - (yardZ - at.z) / 10f) : 0f;
            float inCave = high ? Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(caveZ - 2f, caveZ + 4f, at.z)) : 0f;
            // Past the mouth the wind keeps falling, to a twelfth by the cave's station (caveZ + 5.5): the cave is still.
            float deep = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(caveZ + 2f, caveZ + 5.5f, at.z));
            // The dragon's time (the SWD, 21 Nov): from the boss's stages to the dawn's end the wind sits 6 dB lower, so it
            // never stands alone as a steady bed under the fight; it comes back up for the open view at Victory.
            QuestEvents events = QuestEvents.Instance;
            bool dragonTime = events != null && events.Stage >= QuestStage.DragonFire && events.Stage < QuestStage.Victory;
            windDuck = Mathf.MoveTowards(windDuck, dragonTime ? 0.5f : 1f, Time.unscaledDeltaTime * 0.25f);
            if (yard > 0.001f) Hold(QuestWorldLoop.YardWind, windVolume * windDuck * yard * (1f - inCave * (0.75f + 0.17f * deep)));
            if (inCave > 0.001f) Hold(QuestWorldLoop.CaveDrone, droneVolume * inCave);
        }

        private void LateUpdate()
        {
            for (int i = 0; i < loops.Length; i++)
            {
                loopLevel[i] = Mathf.MoveTowards(loopLevel[i], loopTarget[i], Time.unscaledDeltaTime * 1.2f);
                loopTarget[i] = 0f;
                AudioSource loop = loops[i];
                loop.volume = loopLevel[i];
                if (loopLevel[i] > 0.001f && !loop.isPlaying) loop.Play();
                else if (loopLevel[i] <= 0.001f && loop.isPlaying) loop.Stop();
            }
        }
    }
}
