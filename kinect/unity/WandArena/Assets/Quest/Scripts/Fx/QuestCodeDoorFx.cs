using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The hall's code door (QUEST-SPEC-ACTS-2-3.md 3.1, 3.2; medium and full: the door is a length part). It plays
    /// on the code's events and decides nothing:
    ///   CodeShown       the lantern's light reaches the door: motes of its light drift from the lantern to the door
    ///                   and a warm pool of light grows on the oak and iron (a spell light of the arena's pool, held
    ///                   until the door has opened), then the run's four numerals burn into it, left to right,
    ///                   amber-white embers in charred grooves (CodeNumeral1 .. 4, Quest/Numeral); a soft rush of
    ///                   embers. Their flares (gold, red, white) tint the pool.
    ///   CodeKey         a digit typed on the box: the numeral at that place flares gold for a moment (the door
    ///                   answers the box); '*' (the slots cleared): all four dip; '#' nothing.
    ///   CodeChecked     wrong: the numerals flicker red and the lock rattles; right: they flare white-gold.
    ///   CodeDoorOpened  the lock turns and the two leaves grind open (2.5 s, away from the player), dust from the
    ///                   floor and the lintel, a small shake. With "no keypad" or "itself" the numerals first flare
    ///                   one after another (the door reads the light). The numerals ride on their leaves and cool.
    /// The leaves and the numerals are LEVEL's (QuestNames: LeafL / LeafR, each turning about its hinge's local +y,
    /// LeafL by a negative angle); FX only turns them and draws on the numerals.
    /// </summary>
    public class QuestCodeDoorFx : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestLevel level;
        [Tooltip("CodeNumeral1 .. 4, left to right (their material is Quest/Numeral, set by the builder).")]
        public Renderer[] numerals = new Renderer[0];
        public Transform leafL, leafR;

        [Header("Look")]
        public float revealSeconds = 1.3f, revealStagger = 0.3f;
        [Tooltip("The embers' brightness once burnt in.")]
        public float glow = 1.15f;
        public Color goldFlare = new Color(3.6f, 2.8f, 1.4f, 1f);
        public Color redFlare = new Color(4.5f, 0.55f, 0.22f, 1f);
        public Color whiteFlare = new Color(4.2f, 3.8f, 3f, 1f);

        [Header("The lantern's light on the door")]
        [Tooltip("The light pool grows over this long before the first numeral burns in.")]
        public float lightLead = 0.7f;
        public Color poolColor = new Color(1f, 0.72f, 0.42f);
        public float poolIntensity = 2.6f, poolRange = 4.2f;
        [Tooltip("How far in front of the numerals the pool's light hangs (toward the hall).")]
        public float poolOffset = 1.3f;

        [Header("The door")]
        public float openDegrees = 100f, openSeconds = 2.5f;
        [Tooltip("The lock turns this long before the leaves move.")]
        public float lockSeconds = 0.25f;

        private QuestEvents events;
        private MaterialPropertyBlock block;
        private readonly int[] digits = new int[4];
        private readonly float[] flare = new float[4];
        private readonly Color[] flareColor = new Color[4];
        private float revealAt = -1f, openAt = -1f, cool = 1f, sequenceAt = -1f;
        private int shown;
        private bool opened;
        private Light pool;                     // the lantern's light on the door (held from the arena's pool)
        private float lightAt = -1f, poolFlare, moteCarry;
        private Color poolFlareColor;
        private Quaternion restL, restR;
        private Transform[] rideOn;             // the leaf each numeral rides on
        private Vector3[] rideOffset;           // the numeral's position in its leaf's space
        private Quaternion[] rideTurn;          // and its rotation

        private static readonly int RevealId = Shader.PropertyToID("_Reveal");
        private static readonly int GlowId = Shader.PropertyToID("_Glow");
        private static readonly int FlareId = Shader.PropertyToID("_Flare");
        private static readonly int FlareColorId = Shader.PropertyToID("_FlareColor");
        private static readonly int StId = Shader.PropertyToID("_MainTex_ST");

        private void Awake()
        {
            block = new MaterialPropertyBlock();
            if (leafL != null) restL = leafL.localRotation;
            if (leafR != null) restR = leafR.localRotation;
            rideOn = new Transform[numerals.Length];
            rideOffset = new Vector3[numerals.Length];
            rideTurn = new Quaternion[numerals.Length];
            for (int i = 0; i < numerals.Length; i++)
            {
                if (numerals[i] == null) continue;
                Transform n = numerals[i].transform;
                // A numeral rides on the leaf it is written on: the one whose hinge is nearer.
                Transform leaf = leafL == null ? leafR : leafR == null ? leafL
                    : (Vector3.Distance(n.position, leafL.position) < Vector3.Distance(n.position, leafR.position) ? leafL : leafR);
                rideOn[i] = leaf;
                if (leaf != null)
                {
                    rideOffset[i] = leaf.InverseTransformPoint(n.position);
                    rideTurn[i] = Quaternion.Inverse(leaf.rotation) * n.rotation;
                }
                Apply(i, 0f, 0f, 0f);
            }
        }

        // A point on the floor halfway along a leaf: each reaches from its hinge toward the doorway's middle (LeafL along
        // its local +x, LeafR along -x), about 1.5 m.
        private Vector3 LeafFoot(Transform leaf)
        {
            return leaf.TransformPoint(new Vector3(leaf == leafL ? 0.75f : -0.75f, 0.1f, 0f));
        }

        private void Start()
        {
            events = QuestEvents.Instance;
            if (events == null) return;
            events.CodeShown += OnCodeShown;
            events.CodeKey += OnCodeKey;
            events.CodeChecked += OnCodeChecked;
            events.CodeDoorOpened += OnDoorOpened;
        }

        private void OnDestroy()
        {
            if (events == null) return;
            events.CodeShown -= OnCodeShown;
            events.CodeKey -= OnCodeKey;
            events.CodeChecked -= OnCodeChecked;
            events.CodeDoorOpened -= OnDoorOpened;
        }

        /// <summary>The atlas cell of a digit 1-9 (T_QFxNumerals: 3 x 3, the first row at the top) as _MainTex_ST.</summary>
        public static Vector4 NumeralCell(int digit)
        {
            int cell = Mathf.Clamp(digit, 1, 9) - 1, col = cell % 3, row = cell / 3;
            return new Vector4(1f / 3f, 1f / 3f, col / 3f, (2 - row) / 3f);
        }

        private Vector3 DoorCentre()
        {
            Vector3 sum = Vector3.zero;
            int n = 0;
            foreach (Renderer r in numerals) if (r != null) { sum += r.transform.position; n++; }
            return n > 0 ? sum / n : transform.position;
        }

        // ---------------------------------------------------------------- events

        private void OnCodeShown(string code)
        {
            shown = Mathf.Min(code != null ? code.Length : 0, numerals.Length);
            for (int i = 0; i < shown; i++)
            {
                int d = code[i] - '0';
                digits[i] = d >= 1 && d <= 9 ? d : 1;
            }
            // The light reaches the door first (polish, 22 Nov: the numerals popped in, floating in a black arch): the
            // pool grows on the leaves, then the numerals burn in.
            lightAt = Time.unscaledTime;
            revealAt = lightAt + lightLead;
            QuestAudio.Play(QuestSfx.NumeralsIgnite, DoorCentre(), 0.8f, 1f, lightLead * 0.6f);
        }

        // Where the pool's light hangs: in front of the numerals, toward the hall (the lantern's side).
        private Vector3 PoolPoint()
        {
            Vector3 centre = DoorCentre();
            Vector3 toward = level != null && level.lantern != null ? level.lantern.transform.position - centre : Vector3.back;
            toward.y = 0f;
            toward = toward.sqrMagnitude > 0.01f ? toward.normalized : Vector3.back;
            return centre + toward * poolOffset + Vector3.up * 0.15f;
        }

        // The lantern's light on the door: motes drift to it, the pool grows, flickers like the flame and takes the
        // numerals' flares; it fades as the leaves swing open.
        private void UpdatePool(float now, float dt)
        {
            if (lightAt < 0f) return;
            float age = now - lightAt;
            FxLibrary fx = FxLibrary.Instance;
            // Motes of the lantern's light drift along to the door while the pool grows.
            if (fx != null && age < lightLead + 0.6f && level != null && level.lantern != null)
            {
                Vector3 from = level.lanternFlame != null ? level.lanternFlame.position : level.lantern.transform.position + Vector3.up * 0.5f;
                Vector3 to = DoorCentre();
                Vector3 dir = to - from;
                float d = dir.magnitude;
                moteCarry += dt * 40f;
                int n = (int)moteCarry;
                moteCarry -= n;
                if (d > 0.5f)
                    for (int i = 0; i < n; i++)
                    {
                        float speed = Random.Range(5f, 8f);
                        fx.Motes(Vector3.Lerp(from, to, Random.value * 0.35f), 0.15f, dir / d, 6f, 1, new Color(1f, 0.75f, 0.45f), speed, 0.035f, d / speed * 0.9f);
                    }
            }
            if (pool == null && fx != null && fx.lights != null) pool = fx.lights.Hold(PoolPoint(), poolColor, 0f, poolRange);
            if (pool == null) return;
            float grow = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / (lightLead + 0.4f)));
            float open = openAt >= 0f ? Mathf.Clamp01((now - openAt) / Mathf.Max(0.1f, openSeconds)) : opened ? 1f : 0f;
            poolFlare = Mathf.MoveTowards(poolFlare, 0f, dt * 2.2f);
            float flicker = 0.88f + 0.12f * Mathf.PerlinNoise(now * 7f, 0.4f);
            pool.transform.position = PoolPoint();
            pool.color = Color.Lerp(poolColor, poolFlareColor, Mathf.Clamp01(poolFlare * 0.5f));
            pool.intensity = poolIntensity * grow * flicker * (1f + 0.6f * poolFlare) * (1f - open);
            if (open >= 1f)
            {
                fx.lights.Release(pool, 0.3f);
                pool = null;
                lightAt = -1f;
            }
        }

        private void PoolFlare(float amount, Color color)
        {
            poolFlare = Mathf.Max(poolFlare, amount);
            poolFlareColor = color;
        }

        private void OnCodeKey(char key, string entry)
        {
            if (key == '*')
            {
                for (int i = 0; i < shown; i++) Flare(i, 0.6f, redFlare);
                QuestAudio.Play(QuestSfx.KeyAccept, DoorCentre(), 0.5f, 0.7f);
                return;
            }
            if (key < '0' || key > '9') return;
            // The entry shows the digits typed so far ("47__"): the newest is the last one that is not a slot.
            int typed = 0;
            if (entry != null) foreach (char c in entry) if (c >= '0' && c <= '9') typed++;
            int at = Mathf.Clamp(typed - 1, 0, Mathf.Max(0, shown - 1));
            Flare(at, 1.6f, goldFlare);
            PoolFlare(0.5f, new Color(1f, 0.8f, 0.45f));
            QuestAudio.Play(QuestSfx.KeyAccept, numerals.Length > at && numerals[at] != null ? numerals[at].transform.position : DoorCentre(), 0.7f);
        }

        private void OnCodeChecked(bool right, int wrongCodes)
        {
            FxLibrary fx = FxLibrary.Instance;
            if (right)
            {
                PoolFlare(1.6f, new Color(1f, 0.92f, 0.75f));
                for (int i = 0; i < shown; i++) Flare(i, 2.6f, whiteFlare);
                QuestAudio.Play(QuestSfx.CodeRight, DoorCentre(), 0.8f);
                if (fx != null) fx.Glow(DoorCentre(), new Vector4(4f, 3f, 1.6f, 1f), 0.6f, 2.4f, 0.4f);
            }
            else
            {
                PoolFlare(1.2f, new Color(1f, 0.3f, 0.15f));
                for (int i = 0; i < shown; i++) Flare(i, 2.2f, redFlare);
                QuestAudio.Play(QuestSfx.KeyReject, DoorCentre(), 0.8f);
                if (fx != null)
                    for (int i = 0; i < shown; i++)
                        if (numerals[i] != null) fx.Sparks(numerals[i].transform.position, -numerals[i].transform.forward, 60f, 5, new Color(1f, 0.35f, 0.15f), 0.8f, 2f, 0.025f, 0.4f);
            }
        }

        private void OnDoorOpened(string how)
        {
            if (opened) return;
            opened = true;
            // The door reads the light: without the keypad (and when it yields by itself) the numerals flare one
            // after another before the lock turns.
            bool reads = how == "no keypad" || how == "itself";
            if (revealAt < 0f) revealAt = Time.unscaledTime - 10f;     // opened before the numerals showed (a skip)
            sequenceAt = reads ? Time.unscaledTime : -1f;
            openAt = Time.unscaledTime + (reads ? 0.25f * shown + 0.2f : 0.15f);
        }

        private void Flare(int i, float amount, Color color)
        {
            if (i < 0 || i >= flare.Length) return;
            flare[i] = Mathf.Max(flare[i], amount);
            flareColor[i] = color;
        }

        // ---------------------------------------------------------------- every frame

        private void LateUpdate()
        {
            float now = Time.unscaledTime, dt = Time.unscaledDeltaTime;
            if (sequenceAt >= 0f)
            {
                // One numeral after another, a quarter of a second apart.
                for (int i = 0; i < shown; i++)
                {
                    float at = sequenceAt + 0.25f * i;
                    if (now >= at && now - dt < at) Flare(i, 2.4f, whiteFlare);
                }
            }
            Door(now);
            UpdatePool(now, dt);
            if (revealAt < 0f) return;
            for (int i = 0; i < shown; i++)
            {
                if (numerals[i] == null) continue;
                float reveal = Mathf.Clamp01((now - revealAt - revealStagger * i) / revealSeconds);
                if (reveal > 0f && reveal < 0.08f && flare[i] < 0.3f)
                {
                    // A numeral catches: a few embers jump from it.
                    FxLibrary fx = FxLibrary.Instance;
                    if (fx != null) fx.Embers(numerals[i].transform.position, 0.12f, 3, new Color(1f, 0.6f, 0.25f), 0.4f, 0.02f, 1.2f);
                    flare[i] = 0.35f;
                    flareColor[i] = goldFlare;
                }
                flare[i] = Mathf.MoveTowards(flare[i], 0f, dt * 2.6f);
                Apply(i, reveal, glow * cool * (0.4f + 0.6f * reveal), flare[i]);
            }
        }

        private void Apply(int i, float reveal, float glowLevel, float flareLevel)
        {
            Renderer r = numerals[i];
            if (r == null) return;
            r.GetPropertyBlock(block);
            block.SetVector(StId, NumeralCell(digits[i] > 0 ? digits[i] : 1));
            block.SetFloat(RevealId, reveal);
            block.SetFloat(GlowId, glowLevel);
            block.SetFloat(FlareId, flareLevel);
            block.SetColor(FlareColorId, flareColor[i] == default ? goldFlare : flareColor[i]);
            r.SetPropertyBlock(block);
        }

        // The lock turns, then the leaves swing away from the player: quick at first, slowing as they open wide.
        private void Door(float now)
        {
            if (openAt < 0f) return;
            float age = now - openAt;
            if (age < 0f) return;
            FxLibrary fx = FxLibrary.Instance;
            if (age - Time.unscaledDeltaTime < 0f)
            {
                // The lock turns: a clunk; then the grind and dust from the lintel and along the floor.
                Vector3 centre = DoorCentre();
                QuestAudio.Play(QuestSfx.DoorLock, centre, 0.9f);
                QuestAudio.Play(QuestSfx.DoorGrind, centre, 0.85f, 1f, lockSeconds);
                if (fx != null)
                {
                    fx.Dust(new Vector3(centre.x, centre.y + 2.1f, centre.z), 1.2f, Vector3.down, 30f, 8, 0.6f, 0.9f, 2.4f);
                    fx.Debris(new Vector3(centre.x, centre.y + 2.2f, centre.z), Vector3.down, 30f, 10, new Color(0.36f, 0.3f, 0.26f), 0.3f, 1.5f, 0.04f, 1.6f);
                }
                if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.12f);
            }
            float swing = Mathf.Clamp01((age - lockSeconds) / Mathf.Max(0.1f, openSeconds - lockSeconds));
            float eased = 1f - Mathf.Pow(1f - swing, 3f);
            // A small judder while the lock lets go.
            float judder = age < lockSeconds ? Mathf.Sin(age * 90f) * 0.6f * (1f - age / lockSeconds) : 0f;
            float angle = openDegrees * eased + judder;
            if (leafL != null) leafL.localRotation = restL * Quaternion.Euler(0f, -angle, 0f);
            if (leafR != null) leafR.localRotation = restR * Quaternion.Euler(0f, angle, 0f);
            // The numerals ride on their leaves and cool as the door opens.
            for (int i = 0; i < numerals.Length; i++)
            {
                if (numerals[i] == null || rideOn[i] == null) continue;
                numerals[i].transform.SetPositionAndRotation(rideOn[i].TransformPoint(rideOffset[i]), rideOn[i].rotation * rideTurn[i]);
            }
            cool = Mathf.Lerp(1f, 0.35f, swing);
            // Dust scuffed up along the floor where the leaves sweep.
            if (fx != null && swing > 0f && swing < 0.7f && Mathf.Repeat(age, 0.18f) < Time.unscaledDeltaTime)
            {
                if (leafL != null) fx.Dust(LeafFoot(leafL), 0.4f, Vector3.up, 70f, 1, 0.4f, 0.7f, 1.4f);
                if (leafR != null) fx.Dust(LeafFoot(leafR), 0.4f, Vector3.up, 70f, 1, 0.4f, 0.7f, 1.4f);
            }
            if (swing >= 1f) openAt = -1f;      // open: nothing more to do
        }
    }
}
