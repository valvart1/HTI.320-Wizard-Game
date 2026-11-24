using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The sanctum's far wall opens on the stair (QUEST-SPEC-ACTS-2-3.md 3.5, 9 - 11.5 s of the new ending):
    ///  - ActStarted(2): the two stone leaves under the round panel (StairDoorLeaves: LeafL, LeafR) grind apart
    ///    (openSeconds, 2.5 s; a heavy start, a stutter, a soft knock at the end), dust pours from the seam and the
    ///    lintel and rolls along the floor, grit falls; the stone grinds, the view trembles a little
    ///  - the torches beyond catch one after another up the flight (the stair's and the gate chamber's: their
    ///    lights, and the Arena/Flame meshes through their own _ArenaFlameIgnite, which sweeps up the flight);
    ///    each catch puffs and crackles; Act II's ambient light comes up with them (QuestLighting.SetLit(2, ...))
    ///  - the torchlight spills out through the widening gap into the cold sanctum, round the crystal that stands in
    ///    front of the door as seen from Station3 (a held spell light of the arena's pool, warm, for a few seconds)
    ///  - ActStarted(2) as the first act (-quest-start-act 2) or ActStarted(3) without it (a jump): open and lit at once.
    /// Until then the stair's torches stay dark (nobody can see them: the far wall is shut, rooms 4-5 are behind it).
    /// </summary>
    public class QuestStairDoorFx : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestLevel level;
        public QuestLighting lighting;
        [Tooltip("The stair's and the gate chamber's torch lights (built from rooms 4-5), nearest to the door first.")]
        public Light[] torchLights = new Light[0];
        [Tooltip("Their flame meshes (shader Arena/Flame): lit through their own _ArenaFlameIgnite.")]
        public Renderer[] flames = new Renderer[0];
        [Tooltip("Their halos and washes on the walls: shown once the nearest torch has caught.")]
        public Renderer[] glows = new Renderer[0];

        [Header("Timing and look")]
        public float openSeconds = 2.5f;
        public float openAngle = 88f;
        [Tooltip("The first torch catches this long after the leaves start to move; the rest follow, torchGap apart.")]
        public float firstTorch = 1.0f, torchGap = 0.6f;
        public Color dustColor = new Color(0.66f, 0.6f, 0.52f);
        [Tooltip("The torchlight spilling out of the opening door into the sanctum (polish, 22 Nov: from Station3 the crystal hides the leaves).")]
        public Color spillColor = new Color(1f, 0.62f, 0.32f);
        public float spillIntensity = 3.2f, spillRange = 8f, spillHold = 3.5f;

        private enum Phase { Shut, Opening, Open }

        private Phase phase;
        private Transform leafL, leafR;
        private Quaternion leafLRest, leafRRest;
        private float age, dustCarry;
        private float[] lightFull;
        private FlickerLight[] flicker;
        private bool[] caught;
        private int[] glowTorch;
        private float sweep = -1f;
        private MaterialPropertyBlock block;
        private int seenAct;
        private Light spill;
        private float spillAge = -1f;

        private static readonly int IgniteId = Shader.PropertyToID("_ArenaFlameIgnite");

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            Transform leaves = level.Anchor(QuestNames.StairDoorLeaves);
            if (leaves != null)
            {
                leafL = leaves.Find(QuestNames.LeafL);
                leafR = leaves.Find(QuestNames.LeafR);
            }
            if (leafL != null) leafLRest = leafL.localRotation;
            if (leafR != null) leafRRest = leafR.localRotation;

            lightFull = new float[torchLights.Length];
            flicker = new FlickerLight[torchLights.Length];
            caught = new bool[torchLights.Length];
            for (int i = 0; i < torchLights.Length; i++)
            {
                if (torchLights[i] == null) continue;
                flicker[i] = torchLights[i].GetComponent<FlickerLight>();
                lightFull[i] = flicker[i] != null ? flicker[i].baseIntensity : torchLights[i].intensity;
            }
            glowTorch = new int[glows.Length];
            for (int g = 0; g < glows.Length; g++)
            {
                glowTorch[g] = -1;
                float best = 1.5f;
                for (int i = 0; i < torchLights.Length; i++)
                {
                    if (glows[g] == null || torchLights[i] == null) continue;
                    float d = Vector3.Distance(glows[g].bounds.center, torchLights[i].transform.position);
                    if (d < best) { best = d; glowTorch[g] = i; }
                }
            }
            SetTorches(-1f, false);
        }

        private void Start()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events != null) events.ActStarted += OnActStarted;
        }

        private void OnDestroy()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events != null) events.ActStarted -= OnActStarted;
        }

        private void OnActStarted(int act)
        {
            bool jump = act != seenAct + 1;
            seenAct = act;
            if (act < 2 || phase != Phase.Shut) return;
            if (jump)
            {
                // -quest-start-act: the door stands open and the torches burn.
                SetOpen(1f);
                phase = Phase.Open;
                sweep = 1e6f;
                SetTorches(sweep, false);
                if (lighting != null) lighting.SetLit(2, 1f);
                return;
            }
            phase = Phase.Opening;
            age = 0f;
            sweep = 0f;
            spillAge = 0f;
            Vector3 middle = Seam();
            QuestWorldAudio.Play(QuestWorldSfx.StairDoor, middle + Vector3.up * 1.6f, 1f);
            FxLibrary fx = FxLibrary.Instance;
            fx.Dust(middle + Vector3.up * 3.1f, 0.4f, Vector3.down, 25f, 10, 0.8f, 0.7f, 2f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.Rumble(0.12f, openSeconds * 0.8f);
        }

        // The middle of the doorway at the floor (between the two hinges).
        private Vector3 Seam()
        {
            if (leafL != null && leafR != null) return (leafL.position + leafR.position) * 0.5f;
            Transform leaves = level.Anchor(QuestNames.StairDoorLeaves);
            return leaves != null ? leaves.position : Vector3.zero;
        }

        private void Update()
        {
            if (sweep >= 0f && sweep < 1e5f)
            {
                sweep += Time.deltaTime;
                SetTorches(sweep, true);
            }
            Spill(Time.deltaTime);
            if (phase != Phase.Opening) return;
            float dt = Time.deltaTime;
            age += dt;
            float k = Mathf.Clamp01(age / openSeconds);
            // A heavy start, a stutter as the stone catches, then a steady grind to a stop.
            float eased = Mathf.SmoothStep(0f, 1f, k) - 0.02f * Mathf.Sin(k * Mathf.PI * 6f) * (1f - k);
            SetOpen(Mathf.Clamp01(eased));

            FxLibrary fx = FxLibrary.Instance;
            Vector3 middle = Seam();
            Vector3 toRoom = leafL != null ? -leafL.forward : Vector3.back;      // the leaves face the player at identity
            dustCarry += dt * (k < 0.85f ? 26f : 6f);
            int n = (int)dustCarry;
            dustCarry -= n;
            float gap = Mathf.Clamp01(eased) * 1.2f;
            for (int i = 0; i < n; i++)
            {
                float r = Random.value;
                if (r < 0.4f)
                {
                    // Pouring from the seam's top and the lintel as the gap widens.
                    Vector3 at = middle + Vector3.up * Random.Range(2.8f, 3.25f) + (leafL != null ? leafL.right : Vector3.right) * Random.Range(-1.4f, 1.4f);
                    fx.Dust(at, 0.15f, Vector3.down, 18f, 1, 0.9f, 0.55f, 1.8f);
                }
                else if (r < 0.8f)
                {
                    // Rolling out along the floor from under the leaves, toward the room.
                    Vector3 at = middle + (leafL != null ? leafL.right : Vector3.right) * Random.Range(-1.3f, 1.3f) + Vector3.up * 0.15f;
                    fx.Dust(at, 0.2f, toRoom + Vector3.up * 0.15f, 35f, 1, 1.2f, 0.8f, 1.6f);
                }
                else fx.Debris(middle + Vector3.up * Random.Range(2.5f, 3.2f) + (leafL != null ? leafL.right : Vector3.right) * Random.Range(-gap, gap),
                               Vector3.down, 20f, 1, dustColor * 0.6f, 0.3f, 1.2f, 0.03f, 1.4f);
            }
            if (age >= openSeconds)
            {
                phase = Phase.Open;
                SetOpen(1f);
                fx.Dust(middle + Vector3.up * 0.2f, 1.2f, toRoom + Vector3.up * 0.3f, 50f, 10, 1.3f, 0.9f, 1.8f);
                if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.12f);
            }
        }

        // The warm light of the stair's torches pours out through the gap as it widens, lies on the floor and the far
        // wall round the crystal, then gives way (released) once the walk has begun.
        private void Spill(float dt)
        {
            if (spillAge < 0f) return;
            spillAge += dt;
            FxLibrary fx = FxLibrary.Instance;
            if (fx == null || fx.lights == null) { spillAge = -1f; return; }
            float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((spillAge - 0.3f) / (openSeconds * 0.8f)));
            Vector3 toRoom = leafL != null ? -leafL.forward : Vector3.back;
            Vector3 at = Seam() + Vector3.up * 1.5f + toRoom * 0.7f;
            if (spill == null) spill = fx.lights.Hold(at, spillColor, 0f, spillRange);
            float flicker = 0.9f + 0.1f * Mathf.PerlinNoise(Time.time * 6f, 2.7f);
            spill.transform.position = at;
            spill.intensity = spillIntensity * k * flicker;
            if (spillAge >= openSeconds + spillHold)
            {
                fx.lights.Release(spill, 1.5f);
                spill = null;
                spillAge = -1f;
            }
        }

        private void SetOpen(float amount)
        {
            if (leafL != null) leafL.localRotation = leafLRest * Quaternion.Euler(0f, -openAngle * amount, 0f);
            if (leafR != null) leafR.localRotation = leafRRest * Quaternion.Euler(0f, openAngle * amount, 0f);
        }

        /// <summary>The torches at time 'seconds' after the door began to open (below 0: all dark).</summary>
        private void SetTorches(float seconds, bool effects)
        {
            int n = torchLights.Length;
            int lit = 0;
            for (int i = 0; i < n; i++)
            {
                Light light = torchLights[i];
                if (light == null) continue;
                float catchAt = firstTorch + i * torchGap;
                float since = seconds - catchAt;
                if (since >= 0f && !caught[i])
                {
                    caught[i] = true;
                    if (effects && seconds < 1e5f) Catch(light.transform.position);
                }
                if (since < 0f)
                {
                    if (flicker[i] != null) flicker[i].enabled = false;
                    if (light.enabled) light.enabled = false;
                    light.intensity = 0f;
                    continue;
                }
                lit++;
                if (since < 0.6f)
                {
                    // Flares as it catches, then settles to its fire.
                    if (flicker[i] != null) flicker[i].enabled = false;
                    float k = since / 0.6f;
                    light.enabled = true;
                    light.intensity = lightFull[i] * (Mathf.SmoothStep(0f, 1f, k * 2f) * (1f + 0.5f * Mathf.Sin(k * Mathf.PI)));
                }
                else
                {
                    light.enabled = true;
                    if (flicker[i] != null) { if (!flicker[i].enabled) flicker[i].enabled = true; }
                    else light.intensity = lightFull[i];
                }
            }
            for (int g = 0; g < glows.Length; g++)
            {
                if (glows[g] == null) continue;
                int t = glowTorch[g];
                bool on = t >= 0 ? caught[t] : seconds >= firstTorch;
                if (glows[g].enabled != on) glows[g].enabled = on;
            }
            // The flame meshes: their own ignite value sweeps up the flight (each flame's delay is in its vertices).
            float span = Mathf.Max(0.5f, firstTorch + Mathf.Max(0, n - 1) * torchGap + 0.6f);
            float ignite = seconds < 0f ? 0f : Mathf.Clamp(seconds / span * 1.25f, 0f, 1.3f);
            block.SetFloat(IgniteId, ignite);
            foreach (Renderer flame in flames) if (flame != null) flame.SetPropertyBlock(block);
            if (lighting != null && seconds >= 0f) lighting.SetLit(2, n > 0 ? lit / (float)n : 1f);
        }

        private static void Catch(Vector3 at)
        {
            FxLibrary fx = FxLibrary.Instance;
            fx.Fire(at, 0.08f, 6, new Color(1f, 0.55f, 0.2f), 1.6f, 0.45f, 0.35f);
            fx.Sparks(at, Vector3.up, 60f, 8, new Color(1f, 0.7f, 0.35f), 0.8f, 2.4f, 0.018f, 0.6f);
            fx.Embers(at, 0.1f, 5, new Color(1f, 0.6f, 0.25f), 0.6f, 0.025f, 1.4f);
            QuestWorldAudio.Play(QuestWorldSfx.TorchCatch, at, 0.6f);
        }
    }
}
