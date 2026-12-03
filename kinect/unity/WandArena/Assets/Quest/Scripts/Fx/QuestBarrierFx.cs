using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The magical barrier and DISINTEGRATION (obstacle 3). The wall itself is the shader Quest/Barrier on
    /// the level's Wall quad; this script feeds it and adds light and sound.
    ///  - standing: the aim highlight; a violet light that flickers in front of the wall and reaches only a few
    ///    metres, so the wall stays the one bright thing in a dark corridor; the wall's hexagons cast on the
    ///    floor in front of it; the arch's rune stones pulsing; a hum that gets louder as the camera comes closer
    ///  - 0 .. 0.5 s after the spell: a jagged beam from the wand, then cracks of light run out over the wall
    ///    from the point the wand aimed at
    ///  - 0.5 .. 2.2 s: a white-hot front runs outward from that point; behind it the wall's hexagonal cells let
    ///    go one by one and fly off as burning shards, with sparks; the light flickers and dies; a flash, a
    ///    shatter and a low boom at the start
    ///  - 2.2 s: the wall's renderer and the light are switched off, the hum is gone, the runes are dead
    /// </summary>
    public class QuestBarrierFx : MonoBehaviour
    {
        private const int BeamPoints = 9;

        [Header("Scene references")]
        public QuestLevel level;
        public QuestTargetGlow targetGlow;
        public WandRig rig;
        public WandTip tip;
        public Transform viewCamera;
        public Light glowLight;             // the wall's own light; not part of the level
        public LineRenderer beam;           // world space, from the wand tip to the wall
        public Renderer floorGlow;          // a floor card with Quest/GroundGlow in front of the wall
        [Tooltip("The glowing runes of the arch's stones and the haze in front of the wall (level renderers; may be empty).")]
        public Renderer[] archRunes = new Renderer[0];

        [Header("Standing")]
        [Tooltip("The wall's colour as a part of the spell's colour.")]
        public float wallBrightness = 0.26f;
        [Tooltip("Kept low: the corridor is narrow, so a strong light paints all of its stone violet and the wall stops standing out.")]
        public float lightIntensity = 2.2f;
        [Tooltip("How far the wall's light reaches (metres) and how far in front of the wall it hangs. A point light fades to nothing "
                 + "over the last part of its range, so the violet pool ends about 3 m from the wall: the stone nearer the player belongs to the "
                 + "warm torches there, and warm stone around a cold wall is what makes the wall stand out.")]
        public float lightRange = 3.4f, lightDistance = 0.5f;
        [Tooltip("Brightness of the hexagons on the floor, as a part of the spell's colour.")]
        public float floorLevel = 0.14f;
        [Tooltip("Size of one hexagonal cell of the wall (the material's _CellSize): a shard flies from each.")]
        public float cellSize = 0.55f;
        public float humVolume = 0.4f;
        [Tooltip("The hum is at full volume within this distance of the wall and silent beyond the second one (metres).")]
        public float humNear = 8f, humFar = 24f;         // the barrier's station is 7.8 m from the wall

        [Header("Disintegration (seconds after the spell)")]
        public float beamSeconds = 0.18f;
        public float crackSeconds = 0.5f;
        public float goneAt = 2.2f;
        public float crackReach = 3.4f;     // metres the cracks run before the wall starts to burn

        private enum Phase { Standing, Cracking, Burning, Gone }

        private Phase phase = Phase.Standing;
        private Tint tint = new Tint(0xB9, 0x8C, 0xFF, 5f);
        private Renderer wall;
        private MaterialPropertyBlock block;
        private readonly Vector3[] beamPoints = new Vector3[BeamPoints];
        private Vector2 origin;             // on the wall, metres from its centre
        private Vector3 originWorld;
        private float castAt, farthest, sparkCarry, flickerSeed;
        private Vector2[] cells;            // the middles of the wall's hexagons, metres from its centre
        private bool[] cellGone;
        private Vector4[] runeColors;       // the arch runes' own colours, as the level saved them

        private static readonly int ColorId = Shader.PropertyToID("_Color");
        private static readonly int HotColorId = Shader.PropertyToID("_HotColor");
        private static readonly int SizeId = Shader.PropertyToID("_Size");
        private static readonly int HighlightId = Shader.PropertyToID("_Highlight");
        private static readonly int OriginId = Shader.PropertyToID("_Origin");
        private static readonly int CrackRadiusId = Shader.PropertyToID("_CrackRadius");
        private static readonly int CrackGlowId = Shader.PropertyToID("_CrackGlow");
        private static readonly int BurnId = Shader.PropertyToID("_Burn");
        private static readonly int LevelId = Shader.PropertyToID("_Level");

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            wall = level.barrier.visuals[0];
            flickerSeed = Random.value * 50f;
            beam.enabled = false;
            runeColors = new Vector4[archRunes.Length];
            for (int i = 0; i < archRunes.Length; i++) runeColors[i] = archRunes[i].sharedMaterial.GetVector(ColorId);
            FindCells();
        }

        // The same honeycomb as Quest/Barrier draws: columns one cell apart, every other row shifted by half a cell.
        private void FindCells()
        {
            Vector2 half = level.barrierSize * 0.5f;
            float rowHeight = cellSize * 0.8660254f;
            var found = new System.Collections.Generic.List<Vector2>();
            for (int row = Mathf.FloorToInt(-half.y / rowHeight); row * rowHeight <= half.y; row++)
                for (int column = Mathf.FloorToInt(-half.x / cellSize) - 1; column * cellSize <= half.x; column++)
                {
                    var centre = new Vector2((column + (row % 2 != 0 ? 0.5f : 0f)) * cellSize, row * rowHeight);
                    if (Mathf.Abs(centre.x) <= half.x && Mathf.Abs(centre.y) <= half.y) found.Add(centre);
                }
            cells = found.ToArray();
            cellGone = new bool[cells.Length];
        }

        private void Start()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events != null)
            {
                events.SpellSucceeded += OnSpellSucceeded;
                QuestSpellEntry spell = events.spells != null ? events.spells.For(QuestSpell.Disintegration) : null;
                if (spell != null) tint = spell.tint;
            }
            glowLight.color = tint.color;
            // In front of the wall, on the player's side (the wall faces -z of its own space), below its middle:
            // most of the light should fall on the floor at its foot.
            glowLight.range = lightRange;
            glowLight.transform.position = wall.transform.position - wall.transform.forward * lightDistance + Vector3.down * (level.barrierSize.y * 0.15f);

            block.SetVector(ColorId, tint.Scaled(wallBrightness));
            block.SetVector(HotColorId, HotColor());
            block.SetVector(SizeId, new Vector4(level.barrierSize.x, level.barrierSize.y, 0f, 0f));
            block.SetFloat(BurnId, -2f);
            wall.SetPropertyBlock(block);
        }

        private void OnDestroy()
        {
            if (QuestEvents.Instance != null) QuestEvents.Instance.SpellSucceeded -= OnSpellSucceeded;
        }

        // The spell's colour, nearly white: cracks, the burning edge, the beam's flash.
        private Vector4 HotColor()
        {
            Vector4 hot = tint.Hdr * 0.6f + new Vector4(3f, 3f, 3f, 0f);
            hot.w = 1f;
            return hot;
        }

        // ---------------------------------------------------------------- the spell

        private void OnSpellSucceeded(QuestCast cast)
        {
            // The barrier's effect follows its target, not the spell kind: a Disintegration on the dragon's armour is not the barrier's.
            if (cast.target == null || cast.target != level.barrier || phase != Phase.Standing) return;
            FxLibrary fx = FxLibrary.Instance;
            phase = Phase.Cracking;
            castAt = Time.time;

            // Where the wand aimed, in the wall's own space: the unit quad spans -0.5..0.5, z is metres off the wall.
            Vector2 half = level.barrierSize * 0.5f;
            Vector3 local = wall.transform.InverseTransformPoint(cast.aimPoint);
            if (Mathf.Abs(local.z) > 1.5f) local = Vector3.zero;       // not a point on the wall (a skipped obstacle): its middle
            origin = new Vector2(Mathf.Clamp(local.x * level.barrierSize.x, -half.x + 0.4f, half.x - 0.4f),
                                 Mathf.Clamp(local.y * level.barrierSize.y, -half.y + 0.4f, half.y - 0.4f));
            originWorld = OnWall(origin);
            // The burn has reached everything once it is past the farthest corner.
            farthest = 0f;
            for (int corner = 0; corner < 4; corner++)
                farthest = Mathf.Max(farthest, Vector2.Distance(origin, new Vector2(corner % 2 == 0 ? -half.x : half.x, corner < 2 ? -half.y : half.y)));

            Vector3 toPlayer = -wall.transform.forward;
            tip.Tint(tint.Hdr, 1f);
            rig.Recoil(0.05f);
            beam.enabled = true;
            fx.Star(originWorld, HotColor(), 0.5f, 2.4f, 0.25f, 120f);
            fx.Glow(originWorld, tint.Scaled(0.5f), 0.8f, 2.2f, 0.3f);
            fx.Sparks(originWorld, toPlayer, 70f, 30, tint.color, 2f, 7f, 0.035f, 0.7f);
            fx.lights.Flash(originWorld + toPlayer * 0.4f, tint.color, 22f, 10f, 0.4f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.2f);
            QuestAudio.Play(QuestSfx.Zap, originWorld);
        }

        private Vector3 OnWall(Vector2 metres)
        {
            return wall.transform.TransformPoint(new Vector3(metres.x / level.barrierSize.x, metres.y / level.barrierSize.y, 0f));
        }

        // The wall starts to burn: the loud moment.
        private void BeginBurn()
        {
            FxLibrary fx = FxLibrary.Instance;
            phase = Phase.Burning;
            beam.enabled = false;
            HitStop.Freeze(0.05f);
            fx.Glow(originWorld, HotColor(), 1.5f, 4f, 0.14f, true);
            fx.AirRing(originWorld, tint.Scaled(0.4f), 0.3f, 2.6f, 0.35f);
            QuestAudio.Play(QuestSfx.Shatter, originWorld);
            QuestAudio.Play(QuestSfx.Boom, originWorld, 0.9f, 1f, 0.05f);
            if (CameraFeedback.Instance != null)
            {
                CameraFeedback.Instance.AddTrauma(0.45f);
                CameraFeedback.Instance.KickFov(3f);
            }
            if (PostPulse.Instance != null)
            {
                // -arena-reduce-flash: no exposure jump, only the short distortion of an impact.
                if (ArenaCommandLine.ReduceFlash) PostPulse.Instance.Pulse(PostBeat.BoltImpact, 0.01f, 0.06f, 0.15f);
                else PostPulse.Instance.Pulse(PostBeat.LightningFlash, 0.02f, 0.05f, 0.3f);
            }
        }

        private void Remove()
        {
            FxLibrary fx = FxLibrary.Instance;
            phase = Phase.Gone;
            wall.enabled = false;
            glowLight.enabled = false;
            floorGlow.enabled = false;
            ShowRunes(0.12f);                   // the stones keep a last trace of their glow
            // What is left of the wall drifts in the opening for a moment.
            Vector3 centre = wall.transform.position;
            fx.Motes(centre, 1.6f, Vector3.up, 180f, 30, tint.color, 0.4f, 0.05f, 1.8f);
            fx.Dust(new Vector3(centre.x, 0.2f, centre.z), 1.2f, Vector3.up, 80f, 6, 0.6f, 0.7f, 1.6f);
        }

        // ---------------------------------------------------------------- every frame

        private void Update()
        {
            if (phase == Phase.Gone) return;
            // The level may hide the corridor while it is far ahead.
            bool shown = wall.gameObject.activeInHierarchy;
            if (glowLight.enabled != shown) glowLight.enabled = shown;
            if (floorGlow.enabled != shown) floorGlow.enabled = shown;
            if (!shown) return;

            float age = Time.time - castAt;
            // A slow swell with a quick shiver on top, like a flame behind glass.
            float flicker = 0.7f + 0.45f * Mathf.PerlinNoise(flickerSeed, Time.time * 2.2f) + 0.2f * Mathf.PerlinNoise(Time.time * 11f, flickerSeed);
            float glowNow = flicker, runesNow = 0.6f + 0.5f * flicker;
            float near = 1f - Mathf.InverseLerp(humNear, humFar, Vector3.Distance(viewCamera.position, wall.transform.position));
            float mark = targetGlow.Level(level.barrier);
            float crackRadius = 0f, crackGlow = 0f, burn = -2f;

            switch (phase)
            {
                case Phase.Standing:
                    glowLight.intensity = lightIntensity * flicker * (1f + 0.5f * mark);
                    QuestAudio.Hold(QuestLoop.BarrierHum, humVolume * near * near);
                    break;

                case Phase.Cracking:
                {
                    float k = Mathf.Clamp01(age / crackSeconds);
                    crackRadius = crackReach * (1f - (1f - k) * (1f - k));              // fast first
                    crackGlow = 1f + 0.5f * Mathf.Sin(Time.time * 70f);
                    glowLight.intensity = lightIntensity * (1.5f + Random.value);
                    glowNow = 1.5f + Random.value;
                    runesNow = 2.2f;                        // the stones flare as the wall is struck
                    QuestAudio.Hold(QuestLoop.BarrierHum, humVolume * near * near, 1f + 0.5f * k);
                    UpdateBeam(age);
                    if (age >= crackSeconds) BeginBurn();
                    break;
                }

                case Phase.Burning:
                {
                    float k = Mathf.Clamp01((age - crackSeconds) / (goneAt - crackSeconds));
                    burn = Mathf.Lerp(-0.6f, farthest + 0.9f, Mathf.SmoothStep(0f, 1f, k));
                    crackRadius = Mathf.Max(crackReach, burn + 2.2f);                   // the cracks stay ahead of the fire
                    crackGlow = 1.2f;
                    // The light gutters and dies with the wall.
                    glowLight.intensity = lightIntensity * (1f - k) * (1f - k) * Random.Range(0.4f, 2f);
                    glowNow = (1f - k) * (1f - k) * Random.Range(0.4f, 2f);
                    runesNow = Mathf.Lerp(2.2f, 0.12f, k) * Random.Range(0.7f, 1.2f);
                    QuestAudio.Hold(QuestLoop.BarrierHum, humVolume * near * near * (1f - k), 1.5f + 0.4f * k);
                    ShedFromEdge(burn);
                    if (age >= goneAt) { Remove(); return; }
                    break;
                }
            }

            block.SetVector(ColorId, tint.Scaled(wallBrightness));
            block.SetVector(HotColorId, HotColor());
            block.SetVector(SizeId, new Vector4(level.barrierSize.x, level.barrierSize.y, 0f, 0f));
            block.SetVector(OriginId, new Vector4(origin.x, origin.y, 0f, 0f));
            block.SetFloat(HighlightId, mark);
            block.SetFloat(CrackRadiusId, crackRadius);
            block.SetFloat(CrackGlowId, crackGlow);
            block.SetFloat(BurnId, burn);
            wall.SetPropertyBlock(block);

            block.Clear();
            block.SetVector(ColorId, tint.Hdr);
            block.SetFloat(LevelId, floorLevel * glowNow * (1f + 0.5f * mark));
            floorGlow.SetPropertyBlock(block);
            ShowRunes(runesNow);
        }

        /// <summary>The arch's rune stones: their own colour times 'amount', each a little out of step with the next.</summary>
        private void ShowRunes(float amount)
        {
            for (int i = 0; i < archRunes.Length; i++)
            {
                float own = phase == Phase.Standing ? 0.85f + 0.15f * Mathf.Sin(Time.time * 1.7f + i * 2.1f) : 1f;
                Vector4 c = runeColors[i] * (amount * own);
                c.w = runeColors[i].w;
                block.Clear();
                block.SetVector(ColorId, c);
                archRunes[i].SetPropertyBlock(block);
            }
        }

        /// <summary>A jagged beam from the wand tip to the wall for a few frames: it shows where the spell struck.</summary>
        private void UpdateBeam(float age)
        {
            if (age >= beamSeconds)
            {
                beam.enabled = false;
                return;
            }
            Vector3 from = rig.TipPosition;
            for (int i = 0; i < BeamPoints; i++)
            {
                float k = i / (float)(BeamPoints - 1);
                // New kinks every frame; none at the two ends.
                beamPoints[i] = Vector3.Lerp(from, originWorld, k) + Random.insideUnitSphere * (0.14f * Mathf.Sin(k * Mathf.PI));
            }
            beam.positionCount = BeamPoints;
            beam.SetPositions(beamPoints);
            Color c = Color.Lerp(tint.color, Color.white, 0.5f) * (1f - age / beamSeconds);
            c.a = 1f;
            beam.startColor = c * 0.5f;      // thin and dim at the wand, which is close to the camera
            beam.endColor = c;
        }

        /// <summary>
        /// Every cell the front has reached lets go: one glowing hexagon flies off toward the player and outward,
        /// tumbling, and burns out. Sparks spray from the front itself.
        /// </summary>
        private void ShedFromEdge(float radius)
        {
            if (radius <= 0.05f) return;
            FxLibrary fx = FxLibrary.Instance;
            Vector2 half = level.barrierSize * 0.5f;
            Color hotter = Color.Lerp(tint.color, Color.white, 0.4f);
            for (int i = 0; i < cells.Length; i++)
            {
                if (cellGone[i] || Vector2.Distance(cells[i], origin) > radius) continue;
                cellGone[i] = true;
                Vector2 radial = cells[i] - origin;
                radial = radial.sqrMagnitude > 1e-4f ? radial.normalized : Vector2.up;
                Vector3 away = wall.transform.TransformDirection(new Vector3(radial.x, radial.y + 0.25f, -1.1f));
                fx.Shards(OnWall(cells[i]), 0.05f, away, 30f, 1, hotter, 3.2f, cellSize * 0.75f, 1f);
                fx.Embers(OnWall(cells[i]), 0.15f, 1, tint.color, 0.8f, 0.03f, 1.4f);
            }

            sparkCarry += Time.deltaTime * 90f;
            int sparks = (int)sparkCarry;
            sparkCarry -= sparks;
            for (int i = 0; i < sparks; i++)
            {
                float angle = Random.value * Mathf.PI * 2f;
                var radial = new Vector2(Mathf.Cos(angle), Mathf.Sin(angle));
                Vector2 on = origin + radial * radius;
                if (Mathf.Abs(on.x) > half.x || Mathf.Abs(on.y) > half.y) continue;      // that part of the front is past the wall
                Vector3 away = wall.transform.TransformDirection(new Vector3(radial.x, radial.y, -0.8f));
                fx.Sparks(OnWall(on), away, 40f, 1, tint.color, 1.5f, 5f, 0.03f, 0.7f);
            }
        }
    }
}
