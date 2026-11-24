using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The light of the quest as a whole. In Act I, two steps the spells turn up:
    ///  - Lit: the dark hall -> the lantern burns (ambient light and fog; QuestIgniteFx calls RaiseLit)
    ///  - the restored crystal: Restored (ambient and fog), CrystalLight (the crystal's own lamp), Spread (the
    ///    other "restored" lamps and glows of the level come up as a wave outward from the crystal) and Breath
    ///    (all of them pulse together). QuestCrystalFx sets these every frame.
    /// The dragon storyline (QUEST-SPEC-ACTS-2-3.md 8.3, 8.4) adds:
    ///  - each act's own ambient light and fog (QuestLevel.actLights: dark, lit, restored), blended from one act
    ///    to the next in 2 s: Act I -> II once the camera is on the stair's first flight (or at the room swap,
    ///    whichever comes first), II -> III when the gate opens (ActStarted(3)). A jump (-quest-start-act) snaps.
    ///    Act II is lit as its torches catch (QuestStairDoorFx: SetLit(2, ...)); Act III is lit as the camera
    ///    enters the cave and restored by the dawn (QuestDawnFx: SetRestored(3, ...)). One writer per value.
    ///  - the yard's moon at RoomsSwapped(2) (also raised behind the black of -quest-start-act 3's jump): the
    ///    moon's colour, intensity, direction, no cookie, real shadows; the pipeline's shadow distance 45 m and 2
    ///    cascades (put back to what they were, 18 m and 1, in OnDestroy: restart, F2, quit, so the editor never
    ///    leaves ArenaURP.asset changed). The camera's far clip for outdoors comes when the gate starts to open
    ///    (the gate key placed, or ActStarted(3); at once on a jump to Act III): nothing past 45 m can be seen from
    ///    the closed shaft and chamber, and changing the far clip moves the depth buffer's steps (LEVEL / ACT II's
    ///    render checks of the swap compare the climb's frames pixel by pixel).
    ///  - the cave's restored state (QuestLevel.finalLights, finalGlows): off at the start; FinalLight (0..1,
    ///    QuestDawnFx) raises them.
    /// This is the only script that writes RenderSettings' ambient light and fog, and the only one that touches
    /// the level's restoredLights, restoredGlows, finalLights, finalGlows and the moon's settings.
    /// </summary>
    public class QuestLighting : MonoBehaviour
    {
        public QuestLevel level;
        [Tooltip("The quest's camera: its far clip changes outdoors, and its position starts Act II's blend on the stair.")]
        public Camera viewCamera;

        [Header("Acts")]
        [Tooltip("Seconds of the blend from one act's ambient light and fog to the next.")]
        public float actBlendSeconds = 2f;
        [Tooltip("The yard's shadows (8.3): distance and cascades while the yard's moon is up.")]
        public float yardShadowDistance = 45f;
        public int yardShadowCascades = 2;
        [Tooltip("Act III's 'lit' state (the dark cave) comes up between these two z values of the camera.")]
        public Vector2 caveLitZ = new Vector2(104f, 111f);
        [Tooltip("The light on smoke and dust outdoors (MoonBeams.particleAmbient): the arena's particles are lit by the moon only " +
                 "inside its window beams, which do not reach the yard; under the open sky the moon lights them all.")]
        public Color yardParticleLight = new Color(0.42f, 0.47f, 0.6f);

        /// <summary>0 = the dark hall, 1 = the lantern burns.</summary>
        public float Lit { get; private set; }

        /// <summary>0..1: how far the ambient light and fog have gone toward the restored crystal's.</summary>
        public float Restored { get; set; }

        /// <summary>0..1 and a little above: the crystal's own lamp (restoredLights[0]) as a part of its saved intensity.</summary>
        public float CrystalLight { get; set; }

        /// <summary>0..1: the wave that lights the other restored lamps and the glows, nearest to the crystal first.</summary>
        public float Spread { get; set; }

        /// <summary>Multiplies every restored lamp and glow (the crystal breathes: about 0.9..1.1).</summary>
        public float Breath { get; set; } = 1f;

        /// <summary>0..1 (and a little above): the cave's restored lamps and glows (finalLights, finalGlows). QuestDawnFx sets it.</summary>
        public float FinalLight { get; set; }

        /// <summary>The act whose ambient light and fog show (or are being blended to).</summary>
        public int ShownAct { get; private set; } = 1;

        /// <summary>True once the yard's moon is up (RoomsSwapped(2)).</summary>
        public bool YardMoon { get; private set; }

        /// <summary>True once the camera's far clip is the outdoor one (the gate opens, or a jump to Act III).</summary>
        public bool OutdoorFarClip { get; private set; }

        private float[] lightFull, lightDistance, glowDistance;
        private Vector4[] glowFull;
        private float[] finalFull;
        private Vector4[] finalGlowFull;
        private int[] finalGlowProperty;
        private MaterialPropertyBlock block;
        private float litFrom, litTo, litSeconds, litAge = -1f;

        // Per act (index 1..3): lit and restored; act 1 is Lit and Restored above.
        private readonly float[] actLit = new float[4], actRestored = new float[4];
        private int fromAct = 1, seenAct;
        private float blend = 1f;               // 0..1 from fromAct to ShownAct
        private bool pendingStairBlend;         // Act II's blend waits for the first flight
        private float stairZ = 54.5f;
        private float appliedHash = float.NaN;
        private float appliedFinal = -1f;

        // The sanctum's rune ring (LEVEL's restored glow "WallSigil") hangs across the stair door: it fades out as the
        // door's leaves open, so the walk up does not pass through it (LEVEL / ACT II's request, 13:45).
        private Renderer wallSigil;
        private Transform stairLeaf;

        private UniversalRenderPipelineAsset urp;
        private float savedShadowDistance = -1f;
        private int savedCascades = -1;

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");
        private const float WaveWidth = 0.35f;      // how much of the wave's way a lamp takes to come up

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            Vector3 centre = level.crystalCore.position;

            // The level saved every restored lamp at full intensity and every glow with its full colour.
            Light[] lights = level.restoredLights;
            lightFull = new float[lights.Length];
            lightDistance = new float[lights.Length];
            for (int i = 0; i < lights.Length; i++)
            {
                lightFull[i] = lights[i].intensity;
                lightDistance[i] = Vector3.Distance(lights[i].transform.position, centre);
                // A flicker script would write the intensity every frame; these lamps are ours.
                var flicker = lights[i].GetComponent<FlickerLight>();
                if (flicker != null) flicker.enabled = false;
            }
            Renderer[] glows = level.restoredGlows;
            glowFull = new Vector4[glows.Length];
            glowDistance = new float[glows.Length];
            for (int i = 0; i < glows.Length; i++)
            {
                glowFull[i] = glows[i].sharedMaterial.GetVector(ColorId);
                glowDistance[i] = Vector3.Distance(glows[i].transform.position, centre);
            }
            Normalise(lightDistance, glowDistance);

            // The cave's restored lamps and glows, the same way (QuestDawnFx raises them at the dawn).
            Light[] finals = level.finalLights ?? new Light[0];
            finalFull = new float[finals.Length];
            for (int i = 0; i < finals.Length; i++)
            {
                if (finals[i] == null) continue;
                finalFull[i] = finals[i].intensity;
                var flicker = finals[i].GetComponent<FlickerLight>();
                if (flicker != null) flicker.enabled = false;
            }
            Renderer[] finalGlows = level.finalGlows ?? new Renderer[0];
            finalGlowFull = new Vector4[finalGlows.Length];
            finalGlowProperty = new int[finalGlows.Length];
            for (int i = 0; i < finalGlows.Length; i++)
            {
                Material m = finalGlows[i] != null ? finalGlows[i].sharedMaterial : null;
                if (m == null) continue;
                finalGlowProperty[i] = m.HasProperty(ColorId) ? ColorId : m.HasProperty(BaseColorId) ? BaseColorId : 0;
                if (finalGlowProperty[i] != 0) finalGlowFull[i] = m.GetVector(finalGlowProperty[i]);
            }

            Transform door = level.Anchor(QuestNames.StairDoorLeaves);
            if (door != null) stairZ = door.position.z + 0.5f;
            stairLeaf = door != null ? door.Find(QuestNames.LeafL) : null;
            wallSigil = System.Array.Find(level.restoredGlows, g => g != null && g.name == "WallSigil");
            urp = GraphicsSettings.currentRenderPipeline as UniversalRenderPipelineAsset;
            Apply();
        }

        private void Start()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            events.ActStarted += OnActStarted;
            events.RoomsSwapped += OnRoomsSwapped;
            events.CarryPlaced += OnCarryPlaced;
        }

        private void OnDestroy()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events != null)
            {
                events.ActStarted -= OnActStarted;
                events.RoomsSwapped -= OnRoomsSwapped;
                events.CarryPlaced -= OnCarryPlaced;
            }
            // The pipeline asset is shared with the arena and saved in git: put back what the yard changed.
            if (urp != null && savedShadowDistance >= 0f)
            {
                urp.shadowDistance = savedShadowDistance;
                urp.shadowCascadeCount = savedCascades;
            }
        }

        /// <summary>The lantern is lit: the hall's ambient light and fog go from dark to lit over 'seconds', fast first.</summary>
        public void RaiseLit(float seconds)
        {
            litFrom = Lit;
            litTo = 1f;
            litSeconds = Mathf.Max(seconds, 0.01f);
            litAge = 0f;
        }

        /// <summary>An act's 'lit' amount, 0..1 (act 2: its torches; act 1 is Lit, raised by RaiseLit).</summary>
        public void SetLit(int act, float amount)
        {
            if (act <= 1) { Lit = Mathf.Clamp01(amount); return; }
            if (act < actLit.Length) actLit[act] = Mathf.Clamp01(amount);
        }

        /// <summary>An act's 'restored' amount, 0..1 (act 3: the dawn; act 1 is Restored, set by QuestCrystalFx).</summary>
        public void SetRestored(int act, float amount)
        {
            if (act <= 1) { Restored = Mathf.Clamp01(amount); return; }
            if (act < actRestored.Length) actRestored[act] = Mathf.Clamp01(amount);
        }

        public float ActLit(int act) => act <= 1 ? Lit : act < actLit.Length ? actLit[act] : 0f;
        public float ActRestored(int act) => act <= 1 ? Restored : act < actRestored.Length ? actRestored[act] : 0f;

        // ---------------------------------------------------------------- acts and the moon

        private void OnActStarted(int act)
        {
            if (act >= 3) ApplyOutdoorFarClip();
            bool jump = act != seenAct + 1;
            seenAct = act;
            if (act <= 1 && !jump) return;
            if (jump)
            {
                // -quest-start-act: the screen is black. Act 2 starts in the sanctum (the climb follows): Act I's light
                // as it is once the crystal shines, and Act II's on the first flight as usual. Act 3: the yard's at once.
                // The warm lights (torches, braziers) are lit as the end of the act before leaves them: only Act I's
                // lantern calls IgniteAll in a full run, and a jump never casts it (polish, 22 Nov).
                if (act >= 2 && RoomReactions.Instance != null)
                {
                    RoomReactions.Instance.IgniteAll();
                    Debug.Log("[QuestFx] the jump lights the warm lights (torches, braziers) as a run arrives with them lit");
                }
                if (act == 2)
                {
                    Lit = 1f;
                    Restored = 1f;
                    pendingStairBlend = true;
                    return;
                }
                fromAct = ShownAct = Mathf.Clamp(act, 1, 3);
                blend = 1f;
                pendingStairBlend = false;
                if (act >= 3) ApplyYardMoon();
                return;
            }
            if (act == 2) pendingStairBlend = true;     // over the first flight (Update), or at the swap
            else BeginBlend(act);
        }

        private void OnRoomsSwapped(int act)
        {
            if (act < 2) return;
            if (pendingStairBlend) BeginBlend(2);
            ApplyYardMoon();
        }

        // The gate key lies in the lock: the gate turns and opens now, the yard and the open view beyond show.
        private void OnCarryPlaced(QuestTarget target)
        {
            if (target != null && target.stage == QuestStage.GateKey) ApplyOutdoorFarClip();
        }

        /// <summary>The camera's far clip for outdoors (the open yard's range stands up to 80 m off); once.</summary>
        private void ApplyOutdoorFarClip()
        {
            if (OutdoorFarClip) return;
            OutdoorFarClip = true;
            if (viewCamera != null) viewCamera.farClipPlane = level.farClipOutdoor;
            Debug.Log("[QuestFx] the outdoor far clip: " + level.farClipOutdoor + " m");
        }

        private void BeginBlend(int act)
        {
            pendingStairBlend = false;
            if (act == ShownAct) return;
            fromAct = ShownAct;
            ShownAct = Mathf.Clamp(act, 1, 3);
            blend = 0f;
        }

        /// <summary>The yard's moon (8.3): no cookie, its colour and intensity, real shadows to 45 m in 2 cascades (the far clip: ApplyOutdoorFarClip).</summary>
        private void ApplyYardMoon()
        {
            if (YardMoon) return;
            YardMoon = true;
            Light moon = level.moon;
            if (moon != null && level.moonYard.IsSet)
            {
                QuestMoonState s = level.moonYard;
                // MoonBeams writes the light's intensity and colour every frame: give it the yard's values.
                MoonBeams beams = moon.GetComponent<MoonBeams>();
                if (beams == null) beams = MoonBeams.Instance;
                if (beams != null && beams.moon == moon)
                {
                    beams.moonIntensity = s.intensity;
                    beams.moonColor = s.color;
                    beams.particleAmbient = yardParticleLight;
                }
                else
                {
                    moon.intensity = s.intensity;
                    moon.color = s.color;
                }
                moon.transform.rotation = s.rotation;
                moon.cookie = s.cookie;
                moon.shadows = s.shadows;
                moon.shadowStrength = s.shadowStrength;
            }
            if (urp != null)
            {
                if (savedShadowDistance < 0f)
                {
                    savedShadowDistance = urp.shadowDistance;
                    savedCascades = urp.shadowCascadeCount;
                }
                urp.shadowDistance = yardShadowDistance;
                urp.shadowCascadeCount = Mathf.Clamp(yardShadowCascades, 1, 4);
            }
            Debug.Log("[QuestFx] the yard's moon is up (shadows " + yardShadowDistance + " m, " + yardShadowCascades + " cascades)");
        }

        // ---------------------------------------------------------------- every frame

        private void Update()
        {
            if (litAge >= 0f)
            {
                litAge += Time.deltaTime;
                float k = Mathf.Clamp01(litAge / litSeconds);
                Lit = Mathf.Lerp(litFrom, litTo, 1f - (1f - k) * (1f - k) * (1f - k));     // ease out
                if (k >= 1f) litAge = -1f;
            }
            if (viewCamera != null)
            {
                Vector3 at = viewCamera.transform.position;
                // Act II's ambient takes over once the camera is in the stair's shaft (its own light layer).
                if (pendingStairBlend && at.z > stairZ) BeginBlend(2);
                // Act III: the cave's darker state comes up as the camera walks in.
                if (ShownAct >= 3) actLit[3] = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(caveLitZ.x, caveLitZ.y, at.z));
            }
            if (blend < 1f) blend = Mathf.MoveTowards(blend, 1f, Time.deltaTime / Mathf.Max(0.01f, actBlendSeconds));
            Apply();
        }

        private void Apply()
        {
            // Ambient light and fog: only when something changed.
            float hash = Lit * 1.3f + Restored * 2.7f + blend * 5.1f + ShownAct * 11.3f + fromAct * 17.9f
                         + actLit[2] * 3.7f + actLit[3] * 7.3f + actRestored[2] * 13.1f + actRestored[3] * 19.7f;
            if (!(hash == appliedHash))
            {
                appliedHash = hash;
                QuestAmbient to = ActAmbient(ShownAct);
                ApplyAmbient(blend >= 1f ? to : QuestAmbient.Lerp(ActAmbient(fromAct), to, Mathf.SmoothStep(0f, 1f, blend)));
            }

            Light[] lights = level.restoredLights;
            for (int i = 0; i < lights.Length; i++)
            {
                float amount = (i == 0 ? CrystalLight : Wave(lightDistance[i])) * Breath;
                lights[i].intensity = lightFull[i] * amount;
                if (lights[i].enabled != amount > 0.002f) lights[i].enabled = amount > 0.002f;
            }
            Renderer[] glows = level.restoredGlows;
            for (int i = 0; i < glows.Length; i++)
            {
                float amount = Wave(glowDistance[i]) * Breath;
                if (glows[i] == wallSigil && stairLeaf != null)
                    amount *= 1f - Mathf.SmoothStep(0f, 1f, Mathf.Abs(Mathf.DeltaAngle(0f, stairLeaf.localEulerAngles.y)) / 35f);
                // A black additive card still costs its pixels: switch it off instead.
                if (glows[i].enabled != amount > 0.002f) glows[i].enabled = amount > 0.002f;
                if (amount <= 0.002f) continue;
                block.SetVector(ColorId, glowFull[i] * amount);
                glows[i].SetPropertyBlock(block);
            }
            ApplyFinal();
        }

        private void ApplyFinal()
        {
            if (Mathf.Approximately(FinalLight, appliedFinal)) return;
            appliedFinal = FinalLight;
            Light[] lights = level.finalLights ?? new Light[0];
            for (int i = 0; i < lights.Length && i < finalFull.Length; i++)
            {
                if (lights[i] == null) continue;
                lights[i].intensity = finalFull[i] * FinalLight;
                if (lights[i].enabled != FinalLight > 0.002f) lights[i].enabled = FinalLight > 0.002f;
            }
            Renderer[] glows = level.finalGlows ?? new Renderer[0];
            for (int i = 0; i < glows.Length && i < finalGlowFull.Length; i++)
            {
                if (glows[i] == null) continue;
                bool on = FinalLight > 0.002f;
                if (glows[i].enabled != on) glows[i].enabled = on;
                if (!on || finalGlowProperty[i] == 0) continue;
                block.Clear();
                block.SetVector(finalGlowProperty[i], finalGlowFull[i] * FinalLight);
                glows[i].SetPropertyBlock(block);
            }
            block.Clear();
        }

        /// <summary>One act's ambient light and fog at its current lit and restored amounts.</summary>
        private QuestAmbient ActAmbient(int act)
        {
            if (act <= 1 || level.actLights == null || level.actLights.Length < act)
                return QuestAmbient.Lerp(QuestAmbient.Lerp(level.ambientDark, level.ambientLit, Mathf.Clamp01(Lit)), level.ambientRestored, Mathf.Clamp01(Restored));
            QuestActLight l = level.actLights[act - 1];
            return QuestAmbient.Lerp(QuestAmbient.Lerp(l.dark, l.lit, actLit[act]), l.restored, actRestored[act]);
        }

        // As QuestLevel.ApplyLighting writes it.
        private static void ApplyAmbient(QuestAmbient a)
        {
            RenderSettings.ambientMode = AmbientMode.Trilight;
            RenderSettings.ambientSkyColor = a.sky;
            RenderSettings.ambientEquatorColor = a.equator;
            RenderSettings.ambientGroundColor = a.ground;
            RenderSettings.fogColor = a.fog;
            RenderSettings.fogDensity = a.fogDensity;
        }

        // How far a lamp at 'distance' from the crystal's core (0 = there, 1 = the farthest one) has come up at the current Spread.
        private float Wave(float distance)
        {
            return Mathf.SmoothStep(0f, 1f, (Spread * (1f + WaveWidth) - distance) / WaveWidth);
        }

        // Distances as a part of the farthest one, so the wave reaches everything exactly at Spread = 1.
        private static void Normalise(float[] a, float[] b)
        {
            float farthest = 0.01f;
            foreach (float d in a) farthest = Mathf.Max(farthest, d);
            foreach (float d in b) farthest = Mathf.Max(farthest, d);
            for (int i = 0; i < a.Length; i++) a[i] /= farthest;
            for (int i = 0; i < b.Length; i++) b[i] /= farthest;
        }
    }
}
