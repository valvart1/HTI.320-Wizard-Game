using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Serialization;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The portcullis (QUEST-SPEC-ACTS-2-3.md 5.4, phase 4; decision 48, one gesture, one spell): the jammed, raised
    /// portcullis of the gatehouse hangs on its chain over the pinned dragon. DISINTEGRATION (the zigzag) breaks the
    /// chain and the grate crashes down on the dragon. It is one cast (Disintegration on the Portcullis target); this
    /// script moves the target's root (nobody else does: QuestDragon moves only the dragon and its attack targets) and
    /// dresses it.
    ///  - SpellSucceeded on the portcullis (breakSeconds, 1.05 s): a jagged violet beam from the wand to where it
    ///    struck; then a violet crackle runs from there along the chain both ways (up over the pulley, down to the
    ///    grate and along its bars; down to the winch), or, struck on the grate, up its bars to the chain (the same
    ///    line, kinked anew every frame). The links glow hotter and hotter (QuestTargetGlow's aura on the target's
    ///    overlays, which LEVEL puts on the chain, and motes), the grate shudders a few cm in its grooves and the iron
    ///    creaks under the strain
    ///  - the snap (Snap): the links where it struck burst into violet dust, the chain is gone; its loose end whips up
    ///    over the pulley as the grate falls, its links rain down along where it hung, the pulley wheel spins and the
    ///    winch's drum jerks back (LEVEL's PortcullisWinch: PulleyWheel, WinchDrum), with the chain's crack and a shatter
    ///  - the grate hangs a breath (hangSeconds) and slams down (slamSeconds, gathering speed) onto PortcullisDown, its
    ///    flat bottom rail on the shoulders. The moment it lands is hidden in a burst of dust and grit (8.4) with a
    ///    deep clang and a shake; dust and grit keep raining from the arch for a while
    ///  - DragonStateChanged(Dying) before it has landed (GAMEPLAY's clock ran ahead): the chain parts and it lands at once.
    /// It lands breakSeconds + hangSeconds + slamSeconds (1.7 s) after the cast: Death's first frame (6.2;
    /// QuestDragonFlight.DyingAfter, the dragon self test checks the sum).
    /// The chain is LEVEL's (Room6_Yard/PortcullisChains), whatever its shape: its path is read once from its meshes
    /// (their points clustered and walked into strands from the end nearest the grate; the overlay copies left out).
    /// LEVEL's anchors under it, when there: ChainShackle (its end on the grate) and ChainBreak (where it breaks: the
    /// target's aim point sits there, since QuestAim keeps a flat target's cast point on the grate).
    /// No blood, no wound: the dust and the dragon's own dying light (QuestDragonFx) tell the rest.
    /// </summary>
    public class QuestPortcullisFx : MonoBehaviour
    {
        private const int LinePoints = 64;
        private const float Cell = 0.25f;           // the chain's points are clustered into cells this big (metres)

        [Header("Scene references")]
        public QuestLevel level;
        public Transform viewCamera;
        public WandRig rig;
        public WandTip tip;
        [Tooltip("The jagged beam from the wand to where it aimed; then the same line is the crackle along the bars and the chain (world space).")]
        public LineRenderer beam;
        [Tooltip("LEVEL's chain that holds the jammed portcullis (Room6_Yard/PortcullisChains): it snaps and is hidden.")]
        public GameObject chains;

        [Header("Timing (lands at break + hang + slam = 1.7 s, Death's first frame)")]
        [Tooltip("From the cast to the snap: the beam, the crackle up the bars and along the chain, the links glowing.")]
        [FormerlySerializedAs("riseSeconds")]
        public float breakSeconds = 1.05f;
        public float hangSeconds = 0.15f;
        public float slamSeconds = 0.5f;
        [Tooltip("How long the beam from the wand shows before the crackle takes the line over.")]
        public float beamSeconds = 0.18f;
        [Tooltip("The crackle has run the whole chain by this part of breakSeconds; the links then glow white-hot until the snap.")]
        public float crawlEnd = 0.72f;
        [Tooltip("How far the grate shudders in its grooves while the chain strains (metres): no rise, only a shudder.")]
        public float shudderMetres = 0.03f;
        [Tooltip("The portcullis' size (flat 5 x 6 m): grooves at +-x/2, its bottom rail -y/2 below the root.")]
        public Vector2 size = new Vector2(5f, 6f);

        [Header("Look")]
        public Color dustColor = new Color(0.62f, 0.58f, 0.52f);
        public Color sparkColor = new Color(1f, 0.62f, 0.3f);
        public Color ironColor = new Color(0.2f, 0.19f, 0.18f);
        [Tooltip("The crackle's width (metres) and how far its kinks stray from the bars and links.")]
        public float crackleWidth = 0.13f, crackleJitter = 0.11f;

        [Header("Idle highlight (the stage live, before the cast)")]
        [Tooltip("A faint violet aura on the chain's links (QuestTargetGlow.Aura on the target's overlays) from the moment " +
                 "DragonPortcullis' card shows (the walk to station 9) until the cast, so the dark iron is found on a washed-out " +
                 "projector: its floor, plus a slow swell. Far under the aimed rim (QuestTargetGlow's rim 0.4), and it gives way " +
                 "to the aim ring as that comes on (the aimed glow stays as it is). Never outside the stage; gone with the chain.")]
        public float idleAura = 0.04f;
        public float idleSwell = 0.07f;
        [Tooltip("One slow swell of the idle aura (seconds).")]
        public float idleSeconds = 2.8f;

        private enum Phase { Waiting, Breaking, Hanging, Slamming, Landed }

        private Phase phase;
        private QuestTarget portcullis;
        private Transform root, down;
        private Vector3 raised;
        private Quaternion raisedRotation;
        private float age, rainUntil, rainCarry, glowCarry, starAt, gritAt;
        private bool preBurst, snapped, beamShowing;
        private QuestDragonFx dragonFx;     // its pale yard dust reads in the moonlight (the arena's dust barely shows there)
        private QuestTargetGlow targetGlow; // the target's overlays (LEVEL puts them on the chain): the links glow through its aura
        private Tint tint = new Tint(0xB9, 0x8C, 0xFF, 5f);     // Disintegration's violet (its table entry when there is one)
        private Light held;
        private AnimationCurve beamCurve, flatCurve;
        // LEVEL's winch (PortcullisWinch): the pulley wheel spins about its local z and the drum jerks about its local x at the snap.
        private Transform wheel, drum;
        private Quaternion wheelRest, drumRest;
        private float wheelTurn = 1f, snapAt = -1f;
        private int whipFrom = -1, whipMain = -1, whipDone;

        // The chain read from LEVEL's meshes: strands of points, each from its end nearest the grate.
        private readonly List<Vector3[]> strands = new List<Vector3[]>();
        private Vector3 snapPoint;
        private bool hasSnapPoint;
        // The crackle's path for this cast: the bars from the grate, then the main strand; arc lengths along it.
        private readonly List<Vector3> path = new List<Vector3>();
        private readonly List<float> pathAt = new List<float>();
        private float hitAt, reachMax;
        private Vector3 hit;
        // Every link point of every strand, with the crackle's distance to it (it glows once the crackle got there).
        private readonly List<Vector3> links = new List<Vector3>();
        private readonly List<float> linkAt = new List<float>();
        private readonly Vector3[] line = new Vector3[LinePoints];

        private void Start()
        {
            portcullis = level.TargetFor(QuestStage.DragonPortcullis);
            down = level.Anchor(QuestNames.PortcullisDown);
            if (portcullis != null)
            {
                root = portcullis.transform;
                raised = root.position;
                raisedRotation = root.rotation;
                if (portcullis.flatSize.x > 0f) size = portcullis.flatSize;
            }
            dragonFx = FindFirstObjectByType<QuestDragonFx>();
            targetGlow = FindFirstObjectByType<QuestTargetGlow>();
            if (beam != null)
            {
                beam.enabled = false;
                beamCurve = new AnimationCurve(beam.widthCurve.keys);
                flatCurve = AnimationCurve.Constant(0f, 1f, 1f);
            }
            if (chains != null && chains.transform.parent != null)
            {
                Transform winch = chains.transform.parent.Find("PortcullisWinch");
                wheel = winch != null ? Deep(winch, "PulleyWheel") : null;
                drum = winch != null ? Deep(winch, "WinchDrum") : null;
                if (wheel != null) wheelRest = wheel.localRotation;
                if (drum != null) drumRest = drum.localRotation;
            }
            if (root != null) ReadChain();
            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            QuestSpellEntry spell = events.spells != null ? events.spells.For(QuestSpell.Disintegration) : null;
            if (spell != null) tint = spell.tint;
            events.SpellSucceeded += OnSpellSucceeded;
            events.DragonStateChanged += OnDragonState;
        }

        private void OnDestroy()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            events.SpellSucceeded -= OnSpellSucceeded;
            events.DragonStateChanged -= OnDragonState;
        }

        private static Transform Deep(Transform parent, string name)
        {
            foreach (Transform t in parent.GetComponentsInChildren<Transform>(true)) if (t.name == name) return t;
            return null;
        }

        // The spell's colour, nearly white: the burst at the snap, the crackle's head.
        private Vector4 HotColor()
        {
            Vector4 hot = tint.Hdr * 0.6f + new Vector4(3f, 3f, 3f, 0f);
            hot.w = 1f;
            return hot;
        }

        // ---------------------------------------------------------------- the chain, read once from LEVEL's meshes

        /// <summary>
        /// The chain's strands from its meshes: every vertex in world space, clustered into Cell-sized points, then
        /// walked from the point nearest the grate to its nearest neighbour, and on (a link's points next to the path
        /// are absorbed so it never doubles back). What is left over starts the next strand. Any shape works: hanging
        /// straight, over a pulley, several chains.
        /// </summary>
        private void ReadChain()
        {
            strands.Clear();
            if (chains == null) return;
            var cells = new Dictionary<Vector3Int, Vector4>();
            foreach (MeshFilter filter in chains.GetComponentsInChildren<MeshFilter>(true))
            {
                Mesh mesh = filter.sharedMesh;
                if (mesh == null || !mesh.isReadable || filter.name.EndsWith("Overlay")) continue;      // the aim rim's copies: the same links
                Matrix4x4 toWorld = filter.transform.localToWorldMatrix;
                foreach (Vector3 v in mesh.vertices)
                {
                    Vector3 p = toWorld.MultiplyPoint3x4(v);
                    var key = new Vector3Int(Mathf.FloorToInt(p.x / Cell), Mathf.FloorToInt(p.y / Cell), Mathf.FloorToInt(p.z / Cell));
                    cells.TryGetValue(key, out Vector4 sum);
                    cells[key] = sum + new Vector4(p.x, p.y, p.z, 1f);
                }
            }
            var left = new List<Vector3>(cells.Count);
            foreach (Vector4 s in cells.Values) left.Add(new Vector3(s.x, s.y, s.z) / s.w);

            Transform grateEnd = Deep(chains.transform, "ChainShackle"), snap = Deep(chains.transform, "ChainBreak");
            var strand = new List<Vector3>();
            while (left.Count >= 3 && strands.Count < 6)
            {
                // Start at the point nearest the grate (the first strand at LEVEL's grate end, if it named one).
                int first = 0;
                float best = float.MaxValue;
                for (int i = 0; i < left.Count; i++)
                {
                    float d = strands.Count == 0 && grateEnd != null ? Vector3.Distance(left[i], grateEnd.position) : FromGrate(left[i]);
                    if (d < best) { best = d; first = i; }
                }
                strand.Clear();
                Vector3 at = left[first];
                left.RemoveAt(first);
                strand.Add(at);
                while (true)
                {
                    // Absorb the points beside this one (the same link), then step to the nearest one beyond them.
                    for (int i = left.Count - 1; i >= 0; i--)
                        if ((left[i] - at).sqrMagnitude < Cell * Cell * 1.3f) left.RemoveAt(i);
                    int next = -1;
                    float near = Cell * 2.6f;
                    for (int i = 0; i < left.Count; i++)
                    {
                        float d = Vector3.Distance(left[i], at);
                        if (d < near) { near = d; next = i; }
                    }
                    if (next < 0) break;
                    at = left[next];
                    left.RemoveAt(next);
                    strand.Add(at);
                }
                if (strand.Count >= 3 && Length(strand) >= 0.6f) strands.Add(Smooth(strand));
            }
            // The break: LEVEL's point, else the top of the longest strand, a little toward the grate (below a pulley).
            // The wheel turns so that the chain's side toward the grate runs down (the grate falls on its end).
            if (wheel != null) wheelTurn = wheel.InverseTransformPoint(raised).x < 0f ? 1f : -1f;
            hasSnapPoint = snap != null;
            if (hasSnapPoint) snapPoint = snap.position;
            else if (strands.Count > 0)
            {
                Vector3[] main = strands[0];
                foreach (Vector3[] s in strands) if (Length(s) > Length(main)) main = s;
                int top = 0;
                for (int i = 1; i < main.Length; i++) if (main[i].y > main[top].y) top = i;
                snapPoint = main[Mathf.Max(0, top - 1)];
                hasSnapPoint = true;
            }
            int points = 0;
            foreach (Vector3[] s in strands) points += s.Length;
            Debug.Log(string.Format(System.Globalization.CultureInfo.InvariantCulture,
                "[QuestFx] portcullis: the chain read from LEVEL's meshes: {0} strand(s), {1} point(s), {2:0.0} m{3}",
                strands.Count, points, TotalLength(), hasSnapPoint ? ", it breaks at " + snapPoint.ToString("F1") : ""));
        }

        /// <summary>The distance from a point to the grate's rectangle (where it hangs, raised).</summary>
        private float FromGrate(Vector3 p)
        {
            Vector3 local = Quaternion.Inverse(raisedRotation) * (p - raised);
            float x = Mathf.Clamp(local.x, -size.x * 0.5f, size.x * 0.5f), y = Mathf.Clamp(local.y, -size.y * 0.5f, size.y * 0.5f);
            return Vector3.Distance(local, new Vector3(x, y, 0f));
        }

        /// <summary>The point on the grate's plane nearest p, kept inside it.</summary>
        private Vector3 OnGrate(Vector3 p, float inset)
        {
            Vector3 local = Quaternion.Inverse(raisedRotation) * (p - raised);
            local.x = Mathf.Clamp(local.x, -size.x * 0.5f + inset, size.x * 0.5f - inset);
            local.y = Mathf.Clamp(local.y, -size.y * 0.5f + inset, size.y * 0.5f - inset);
            local.z = 0f;
            return raised + raisedRotation * local;
        }

        private static float Length(IList<Vector3> s)
        {
            float l = 0f;
            for (int i = 1; i < s.Count; i++) l += Vector3.Distance(s[i - 1], s[i]);
            return l;
        }

        private float TotalLength()
        {
            float l = 0f;
            foreach (Vector3[] s in strands) l += Length(s);
            return l;
        }

        // A light three-point average: the clusters' centres zigzag a little across the links.
        private static Vector3[] Smooth(List<Vector3> s)
        {
            var r = new Vector3[s.Count];
            for (int i = 0; i < s.Count; i++)
                r[i] = i == 0 || i == s.Count - 1 ? s[i] : (s[i - 1] + s[i] * 2f + s[i + 1]) * 0.25f;
            return r;
        }

        // ---------------------------------------------------------------- the cast

        private void OnSpellSucceeded(QuestCast cast)
        {
            if (root == null || down == null || cast.target != portcullis || phase != Phase.Waiting) return;
            phase = Phase.Breaking;
            age = 0f;
            starAt = gritAt = 0f;
            FxLibrary fx = FxLibrary.Instance;

            // Where the spell struck: LEVEL's break point on the chain (the target's aim point sits there), else the
            // target's aim point when it is on the chain, else the wand's point on the grate.
            Transform breakPoint = chains != null ? Deep(chains.transform, "ChainBreak") : null;
            hit = cast.aimPoint;
            if (breakPoint != null) hit = breakPoint.position;
            else if (NearestOnChain(portcullis.AimPoint, out _, out _) < 0.6f) hit = portcullis.AimPoint;
            else if (hit == Vector3.zero || (FromGrate(hit) > 1.2f && NearestOnChain(hit, out _, out _) > 1.2f)) hit = portcullis.AimPoint;
            PlanPath();

            Vector3 toPlayer = viewCamera != null ? (viewCamera.position - hit).normalized : -root.forward;
            if (tip != null) tip.Tint(tint.Hdr, 1f);
            if (rig != null) rig.Recoil(0.05f);
            if (beam != null)
            {
                // The beam from the wand first (without the wand, the crackle at once).
                beamShowing = rig != null;
                beam.widthCurve = beamShowing ? beamCurve : flatCurve;
                beam.widthMultiplier = 0.09f;
                beam.enabled = true;
            }
            fx.Star(hit, HotColor(), 0.4f, 2f, 0.25f, 120f);
            fx.Glow(hit, tint.Scaled(0.5f), 0.6f, 1.8f, 0.3f);
            fx.Sparks(hit, toPlayer, 70f, 24, tint.color, 2f, 6f, 0.03f, 0.6f);
            held = fx.lights.Hold(hit + toPlayer * 0.4f, tint.color, 5f, 6f);
            if (targetGlow != null) targetGlow.Flash(portcullis);
            QuestAudio.Play(QuestSfx.Zap, hit);
            // The iron strains in its grooves: the old grinding, short and high.
            QuestWorldAudio.Play(QuestWorldSfx.PortcullisRise, raised, 0.55f, 1.3f, 0.12f);
            if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.12f);
        }

        /// <summary>The distance from p to the nearest chain point, and that point's strand and index.</summary>
        private float NearestOnChain(Vector3 p, out int strand, out int index)
        {
            strand = index = -1;
            float best = float.MaxValue;
            for (int s = 0; s < strands.Count; s++)
                for (int i = 0; i < strands[s].Length; i++)
                {
                    float d = (strands[s][i] - p).sqrMagnitude;
                    if (d < best) { best = d; strand = s; index = i; }
                }
            return strand < 0 ? float.MaxValue : Mathf.Sqrt(best);
        }

        /// <summary>
        /// This cast's path for the crackle: the bars, from the grate's bottom rail (or the hit on it) up an upright and
        /// along a crossbar to where the chain is fixed, then the chain's main strand (the one the wand hit, else the one
        /// nearest the hit). The crackle spreads both ways from the hit along it; every link of every strand glows once
        /// it got there.
        /// </summary>
        private void PlanPath()
        {
            path.Clear();
            pathAt.Clear();
            links.Clear();
            linkAt.Clear();
            float onChain = NearestOnChain(hit, out int main, out int hitIndex);
            bool chainHit = onChain < 0.6f;
            if (!chainHit && strands.Count > 0)
            {
                // The strand whose grate end is nearest the hit.
                float best = float.MaxValue;
                for (int s = 0; s < strands.Count; s++)
                {
                    float d = Vector3.Distance(strands[s][0], hit);
                    if (d < best) { best = d; main = s; }
                }
            }
            Vector3[] strand = main >= 0 ? strands[main] : null;
            Vector3 grateEnd = strand != null ? strand[0] : OnGrate(raised + root.up * size.y, 0.3f);
            Vector3 endLocal = Quaternion.Inverse(raisedRotation) * (OnGrate(grateEnd, 0.1f) - raised);
            // The bars: struck on the grate, up the nearest upright to the chain's height and along that bar to the
            // chain's end; struck on the chain, from where it is fixed along that bar across the grate (its far side).
            Vector3 local = chainHit ? new Vector3(-Mathf.Sign(endLocal.x == 0f ? 1f : endLocal.x) * (size.x * 0.5f - 0.3f), endLocal.y, 0f)
                                     : Quaternion.Inverse(raisedRotation) * (OnGrate(hit, 0.1f) - raised);
            Add(raised + raisedRotation * new Vector3(local.x, local.y, 0f));
            Add(raised + raisedRotation * new Vector3(local.x, endLocal.y, 0f));
            Add(raised + raisedRotation * new Vector3(endLocal.x, endLocal.y, 0f));
            float bars = pathAt[pathAt.Count - 1];
            if (strand != null) foreach (Vector3 p in strand) Add(p);
            // The hit: on the chain, its link along the path (the strand starts at path[3]); on the grate, the path's start.
            hitAt = chainHit && strand != null ? pathAt[3 + hitIndex] : 0f;
            float total = pathAt[pathAt.Count - 1];
            reachMax = Mathf.Max(hitAt, total - hitAt, 0.5f);

            // Every link: the main strand along the path; the others from the hit to their grate end, then along.
            for (int s = 0; s < strands.Count; s++)
            {
                Vector3[] st = strands[s];
                float baseAt = s == main ? pathAt[3] : Mathf.Abs(hitAt - bars) + Vector3.Distance(path[2], st[0]);
                float arc = 0f;
                for (int i = 0; i < st.Length; i++)
                {
                    if (i > 0) arc += Vector3.Distance(st[i - 1], st[i]);
                    links.Add(st[i]);
                    linkAt.Add(s == main ? Mathf.Abs(baseAt + arc - hitAt) : baseAt + arc);
                    reachMax = Mathf.Max(reachMax, linkAt[linkAt.Count - 1]);
                }
            }
            // The grate's bars glow too where the crackle runs along them: points up the uprights above the bar it follows.
            float inward = endLocal.y <= 0f ? 1f : -1f;         // from the bar toward the grate's middle
            for (float along = 0f; along <= bars; along += 0.45f)
            {
                Vector3 on = PathPoint(along);
                for (int up = 1; up <= 3; up++)
                {
                    Vector3 p = OnGrate(on + raisedRotation * Vector3.up * (inward * up * 0.55f), 0.1f);
                    links.Add(p);
                    linkAt.Add(Mathf.Abs(along - hitAt) + up * 0.55f);
                    reachMax = Mathf.Max(reachMax, linkAt[linkAt.Count - 1]);
                }
            }
            if (!hasSnapPoint) snapPoint = path[path.Count - 1];
            // The loose end whips back from the break up over the pulley to the grate after the snap (main strand, the hit's link).
            whipFrom = chainHit ? hitIndex : -1;
            whipMain = main;
        }

        private void Add(Vector3 p)
        {
            float at = path.Count == 0 ? 0f : pathAt[pathAt.Count - 1] + Vector3.Distance(path[path.Count - 1], p);
            path.Add(p);
            pathAt.Add(at);
        }

        /// <summary>The point at arc length 'at' along this cast's path.</summary>
        private Vector3 PathPoint(float at)
        {
            if (path.Count == 0) return hit;
            if (at <= 0f) return path[0];
            for (int i = 1; i < path.Count; i++)
                if (pathAt[i] >= at)
                {
                    float span = pathAt[i] - pathAt[i - 1];
                    return Vector3.Lerp(path[i - 1], path[i], span > 1e-4f ? (at - pathAt[i - 1]) / span : 1f);
                }
            return path[path.Count - 1];
        }

        private void OnDragonState(QuestDragonState state)
        {
            // The dragon's death starts as the portcullis lands: never let it die under a portcullis still in the air.
            if (state == QuestDragonState.Dying && (phase == Phase.Breaking || phase == Phase.Hanging || phase == Phase.Slamming)) Land();
        }

        // A point on the bottom rail: along = -0.5 .. 0.5 of its width.
        private Vector3 Rail(Vector3 centre, float along)
        {
            return centre + root.right * (along * size.x) - root.up * (size.y * 0.5f);
        }

        private Vector3 Groove(Vector3 centre, int side, float height)
        {
            return centre + root.right * (side * size.x * 0.5f) + root.up * height;
        }

        /// <summary>
        /// The idle highlight: while DragonPortcullis is live (its card shows from the walk to station 9 on: the camera on its
        /// way there, or the stage itself once arrived) and the chain is still whole and waiting for its cast, the links
        /// glow faintly in Disintegration's violet, swelling slowly. Asked every frame (QuestTargetGlow.Aura fades when no
        /// longer asked); it yields to the aim ring (scaled by 1 - the target's highlight), so the aimed glow is unchanged.
        /// </summary>
        private void IdleGlow()
        {
            if (targetGlow == null || portcullis == null || chains == null || !chains.activeInHierarchy || snapped) return;
            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            bool live = events.CameraMoving ? events.NextStage == QuestStage.DragonPortcullis : events.Stage == QuestStage.DragonPortcullis;
            if (!live) return;
            float swell = 0.5f - 0.5f * Mathf.Cos(Time.unscaledTime * 2f * Mathf.PI / Mathf.Max(0.5f, idleSeconds));
            float amount = (idleAura + idleSwell * swell) * (1f - Mathf.Clamp01(portcullis.Highlight));
            if (amount > 0.001f) targetGlow.Aura(portcullis, amount);
        }

        private void Update()
        {
            if (phase == Phase.Waiting) IdleGlow();
            if (phase == Phase.Waiting || root == null) { Rain(); return; }
            FxLibrary fx = FxLibrary.Instance;
            float dt = Time.deltaTime;
            age += dt;
            switch (phase)
            {
                case Phase.Breaking:
                {
                    // No rise: the grate shudders a few cm in its grooves, harder as the chain strains.
                    float k = Mathf.Clamp01(age / breakSeconds);
                    float strain = 0.35f + 0.65f * k;
                    Vector3 shake = root.right * (Mathf.Sin(age * 71f) * shudderMetres * strain) + root.forward * (Mathf.Sin(age * 53f) * shudderMetres * 0.6f * strain)
                                  + Vector3.up * (Mathf.Abs(Mathf.Sin(age * 9f)) * shudderMetres * 0.5f * k);
                    root.SetPositionAndRotation(raised + shake, raisedRotation * Quaternion.Euler(0f, 0f, Mathf.Sin(age * 37f) * 0.3f * strain));
                    Crackle(fx, age, dt);
                    // Twice, grit and a little rust shake out of the grooves.
                    if (age >= gritAt + 0.35f)
                    {
                        gritAt = age;
                        for (int side = -1; side <= 1; side += 2)
                        {
                            Vector3 g = Groove(root.position, side, -size.y * 0.5f + 0.4f);
                            fx.Debris(g, Vector3.down, 40f, 4, new Color(0.35f, 0.24f, 0.18f), 0.5f, 2f, 0.03f, 1.2f);
                        }
                        fx.Dust(Rail(root.position, 0f) + Vector3.up * 0.2f, size.x * 0.4f, Vector3.down, 30f, 4, 0.6f, 0.6f, 1.6f);
                        if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.06f);
                    }
                    if (age >= breakSeconds)
                    {
                        Snap(false);
                        phase = Phase.Hanging;
                        age = 0f;
                    }
                    break;
                }
                case Phase.Hanging:
                    root.SetPositionAndRotation(raised + Vector3.down * (0.04f * age / hangSeconds), raisedRotation);
                    if (age >= hangSeconds)
                    {
                        phase = Phase.Slamming;
                        age = 0f;
                    }
                    break;
                case Phase.Slamming:
                {
                    // Gathering speed all the way down (a fall, not an ease).
                    float k = Mathf.Clamp01(age / slamSeconds);
                    Vector3 from = raised + Vector3.down * 0.04f;
                    root.SetPositionAndRotation(Vector3.LerpUnclamped(from, down.position, k * k), raisedRotation);
                    if (Random.value < dt * 30f)
                        fx.Sparks(Groove(root.position, Random.value < 0.5f ? -1 : 1, Random.Range(-1f, 2f)), Vector3.down, 30f, 2, sparkColor, 2f, 5f, 0.02f, 0.4f);
                    // The dust is already bursting from the shoulders as the rail meets them: the very moment is hidden.
                    if (!preBurst && age >= slamSeconds - 0.1f)
                    {
                        preBurst = true;
                        Vector3 rail = Rail(down.position, 0f);
                        for (int i = 0; i < 4; i++)
                            fx.Dust(Rail(down.position, -0.375f + i * 0.25f), 0.7f, Vector3.up, 80f, 6, 4.5f, 2.6f, 2.2f);
                        fx.Dust(rail, size.x * 0.4f, Vector3.up, 60f, 6, 2.5f, 3.0f, 2.6f);
                    }
                    if (age >= slamSeconds) Land();
                    break;
                }
                case Phase.Landed:
                {
                    // A small bounce on the shoulders, then still.
                    float bounce = Mathf.Sin(Mathf.Clamp01(age / 0.35f) * Mathf.PI) * 0.06f * Mathf.Exp(-age * 3f);
                    root.SetPositionAndRotation(down.position + Vector3.up * bounce, raisedRotation);
                    break;
                }
            }
            if (snapAt >= 0f) AfterSnap(fx, Time.time - snapAt);
            Rain();
        }

        /// <summary>
        /// After the snap: the loose end whips back from the break, up over the pulley and down to the grate as it falls
        /// (links and sparks shed along the way, 0.45 s); the pulley wheel spins a turn and a half and runs down; the
        /// winch's drum, its load gone, jerks back against its ratchet and settles.
        /// </summary>
        private void AfterSnap(FxLibrary fx, float t)
        {
            if (whipFrom > 0 && whipMain >= 0 && whipDone > 0)
            {
                Vector3[] st = strands[whipMain];
                float w = Mathf.Clamp01(t / 0.45f);
                int to = Mathf.RoundToInt(Mathf.Lerp(whipFrom, 0f, w * (2f - w)));
                while (whipDone > to)
                {
                    whipDone--;
                    Vector3 p = st[Mathf.Clamp(whipDone, 0, st.Length - 1)];
                    fx.Debris(p, Vector3.down, 50f, 1, ironColor, 1f, 3f, 0.07f, 1.2f);
                    if (whipDone % 2 == 0) fx.Sparks(p, Random.onUnitSphere, 120f, 2, sparkColor, 1.5f, 4f, 0.025f, 0.4f);
                }
            }
            if (wheel != null && t < 2f)
            {
                float spin = 1f - Mathf.Pow(1f - Mathf.Clamp01(t / 1.6f), 3f);           // fast, then running down
                wheel.localRotation = wheelRest * Quaternion.Euler(0f, 0f, wheelTurn * 540f * spin);
            }
            if (drum != null && t < 2f)
                drum.localRotation = drumRest * Quaternion.Euler(-10f * (1f - Mathf.Exp(-t * 14f)) + 5f * Mathf.Exp(-t * 5f) * Mathf.Sin(t * 30f), 0f, 0f);
        }

        // ---------------------------------------------------------------- the crackle (0 .. breakSeconds)

        /// <summary>
        /// The beam from the wand for its first moments; then the same line is the crackle: from the hit it runs both
        /// ways along the bars and the chain, kinked anew every frame, its heads sparking; the links behind it glow
        /// (motes, a few dripping sparks), hotter and whiter toward the snap. A held violet light rides the head.
        /// </summary>
        private void Crackle(FxLibrary fx, float t, float dt)
        {
            float k = Mathf.Clamp01(t / breakSeconds);
            float crawl = Mathf.Clamp01((t - beamSeconds * 0.5f) / Mathf.Max(0.1f, breakSeconds * crawlEnd - beamSeconds * 0.5f));
            float reach = reachMax * Mathf.Pow(crawl, 1.3f);
            float heatAll = Mathf.Clamp01((k - crawlEnd) / (1f - crawlEnd));        // white-hot at the end
            Color hot = Color.Lerp(tint.color, Color.white, 0.35f + 0.5f * heatAll);

            if (beam != null)
            {
                if (beamShowing && t >= beamSeconds)
                {
                    beamShowing = false;
                    beam.widthCurve = flatCurve;
                }
                int n;
                if (beamShowing)
                {
                    // The wand's beam: straight from the tip, kinks only in its middle.
                    Vector3 from = rig.TipPosition;
                    n = 9;
                    for (int i = 0; i < n; i++)
                    {
                        float u = i / (float)(n - 1);
                        line[i] = Vector3.Lerp(from, hit, u) + Random.insideUnitSphere * (0.14f * Mathf.Sin(u * Mathf.PI));
                    }
                    beam.widthMultiplier = 0.09f;
                }
                else
                {
                    // The crackle: the reached stretch of the path, every 0.2 m or so, flickering in width.
                    float a = Mathf.Max(0f, hitAt - reach), b = Mathf.Min(pathAt.Count > 0 ? pathAt[pathAt.Count - 1] : 0f, hitAt + reach);
                    n = Mathf.Clamp(Mathf.CeilToInt((b - a) / 0.2f) + 1, 2, LinePoints);
                    for (int i = 0; i < n; i++)
                    {
                        float at = Mathf.Lerp(a, b, i / (float)(n - 1));
                        line[i] = PathPoint(at) + (i == 0 || i == n - 1 ? Vector3.zero : Random.insideUnitSphere * crackleJitter);
                    }
                    beam.widthMultiplier = crackleWidth * (0.6f + 0.6f * Random.value) * (1f + 0.6f * heatAll);
                }
                beam.positionCount = n;
                for (int i = 0; i < n; i++) beam.SetPosition(i, line[i]);
                Color c = hot * (beamShowing ? 1f - 0.5f * t / beamSeconds : 0.75f + 0.25f * Random.value);
                c.a = 1f;
                beam.startColor = beamShowing ? c * 0.5f : c;
                beam.endColor = c;
            }

            // The heads: a spark and now and then a small star where the crackle runs on.
            Vector3 headUp = PathPoint(hitAt + reach), headDown = PathPoint(hitAt - reach);
            if (crawl > 0f && crawl < 1f && t >= starAt + 0.07f)
            {
                starAt = t;
                fx.Star(headUp, tint.Scaled(0.5f), 0.12f, 0.55f, 0.14f, 300f);
                fx.Sparks(headUp, Random.onUnitSphere, 180f, 3, hot, 1f, 3f, 0.025f, 0.35f);
                if (hitAt - reach > 0f)
                {
                    fx.Star(headDown, tint.Scaled(0.4f), 0.1f, 0.45f, 0.12f, 300f);
                    fx.Sparks(headDown, Random.onUnitSphere, 180f, 2, hot, 1f, 3f, 0.025f, 0.35f);
                }
            }
            if (held != null)
            {
                held.transform.position = Vector3.Lerp(headUp, snapPoint, heatAll) + (viewCamera != null ? (viewCamera.position - headUp).normalized * 0.5f : Vector3.zero);
                held.intensity = 5f + 6f * k;
            }
            // The links glow: the target's overlays (on the chain) in Disintegration's violet, rising to the snap.
            if (targetGlow != null) targetGlow.Aura(portcullis, 0.35f + 0.65f * Mathf.Max(crawl, heatAll));

            // The links the crackle has reached glow: motes on them, hotter toward the snap; a few hot drops fall.
            if (links.Count == 0) return;
            int lit = 0;
            for (int i = 0; i < linkAt.Count; i++) if (linkAt[i] <= reach) lit++;
            if (lit == 0) return;
            glowCarry += dt * (60f + 160f * k) * Mathf.Clamp01(lit / 12f);
            int emit = (int)glowCarry;
            glowCarry -= emit;
            for (int e = 0; e < emit; e++)
            {
                int pick = Random.Range(0, linkAt.Count);
                if (linkAt[pick] > reach) continue;
                float heat = Mathf.Clamp01((reach - linkAt[pick]) / 1.5f) * 0.6f + 0.4f * heatAll + 0.2f;
                Color glow = Color.Lerp(tint.color, Color.white, heat * 0.55f);
                fx.Motes(links[pick], 0.06f, Random.onUnitSphere, 180f, 1, glow, 0.15f, 0.12f + 0.1f * heat, 0.22f);
                if (Random.value < 0.12f + 0.2f * heatAll) fx.Sparks(links[pick], Vector3.down, 50f, 1, glow, 0.3f, 1.2f, 0.022f, 0.5f);
            }
        }

        // ---------------------------------------------------------------- the snap

        /// <summary>
        /// The chain parts: a violet burst where it breaks, the chain is gone (the winch keeps its wound turns), its links
        /// rain down along where it hung. 'quiet': the dragon's death came first (it lands at once): no burst.
        /// </summary>
        private void Snap(bool quiet)
        {
            if (snapped) return;
            snapped = true;
            snapAt = Time.time;
            whipDone = quiet ? 0 : whipFrom;
            FxLibrary fx = FxLibrary.Instance;
            if (beam != null) beam.enabled = false;
            if (held != null) { fx.lights.Release(held, 0.25f); held = null; }
            Vector3 at = hasSnapPoint ? snapPoint : Rail(raised, 0f) + root.up * size.y;
            Vector3 toPlayer = viewCamera != null ? (viewCamera.position - at).normalized : -root.forward;
            if (!quiet)
            {
                QuestWorldAudio.Play(QuestWorldSfx.ChainSnap, at, 1f);
                QuestAudio.Play(QuestSfx.Shatter, at, 0.75f, 1.3f);
                Vector4 flash = HotColor() * 0.5f;
                flash.w = 1f;
                fx.Glow(at, flash, 0.6f, 3.2f, 0.25f);
                fx.Star(at, HotColor(), 0.3f, 2.8f, 0.3f, 200f);
                fx.AirRing(at, tint.Scaled(0.4f), 0.2f, 2.2f, 0.4f);
                fx.Sparks(at, toPlayer, 180f, 36, Color.Lerp(tint.color, Color.white, 0.4f), 3f, 8f, 0.03f, 0.8f);
                fx.Sparks(at, Vector3.up * 0.3f + toPlayer, 80f, 14, sparkColor, 3f, 7f, 0.03f, 0.7f);
                // The links where it struck are gone in a puff of violet dust.
                fx.Embers(at, 0.18f, 22, tint.color, 0.9f, 0.035f, 1.2f);
                fx.Motes(at, 0.2f, toPlayer, 120f, 24, Color.Lerp(tint.color, Color.white, 0.3f), 1.4f, 0.06f, 0.7f);
                fx.lights.Flash(at + toPlayer * 0.6f, tint.color, 16f, 10f, 0.35f);
                if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.2f);
                if (PostPulse.Instance != null) PostPulse.Instance.Pulse(PostBeat.BoltImpact, 0.01f, 0.05f, 0.2f);
            }
            // The links rain down along where the chain hung: dark iron, some still glowing violet.
            int step = Mathf.Max(1, links.Count / 40);
            for (int i = 0; i < links.Count; i += step)
            {
                fx.Debris(links[i], Vector3.down + toPlayer * 0.2f, 35f, 2, ironColor, 0.5f, 2.5f, 0.07f, 1.4f);
                if (!quiet && i % (step * 2) == 0) fx.Sparks(links[i], Vector3.down, 60f, 1, tint.color, 0.5f, 2f, 0.03f, 0.8f);
            }
            if (links.Count == 0 && chains != null)
            {
                // No chain read (its meshes not readable): the links fall along the chain's bounds, as before.
                foreach (Renderer r in chains.GetComponentsInChildren<Renderer>())
                {
                    Bounds b = r.bounds;
                    for (int i = 0; i < 5; i++)
                        fx.Debris(new Vector3(b.center.x, Mathf.Lerp(b.min.y, b.max.y, i / 4f), b.center.z), Vector3.down, 30f, 3, ironColor, 0.5f, 2.5f, 0.06f, 1.4f);
                }
            }
            if (chains != null) chains.SetActive(false);
            rainUntil = Time.time + 2f;
        }

        private void Land()
        {
            if (phase == Phase.Landed) return;
            Snap(true);                     // the chain has parted (at once, if the dragon's death came first)
            phase = Phase.Landed;
            age = 0f;
            root.SetPositionAndRotation(down.position, raisedRotation);
            FxLibrary fx = FxLibrary.Instance;
            Vector3 rail = Rail(down.position, 0f);
            QuestWorldAudio.Play(QuestWorldSfx.PortcullisSlam, rail, 1f);
            QuestAudio.Play(QuestSfx.DragonThump, rail, 0.8f, 0.8f);

            // The burst hides the moment it lands: a wall of dust out along the rail, toward the camera too.
            Vector3 toCamera = viewCamera != null ? (viewCamera.position - rail) : -root.forward;
            toCamera.y = 0f;
            toCamera = toCamera.sqrMagnitude > 0.01f ? toCamera.normalized : -root.forward;
            // (Within the room's dust budget: 8 x 16 + 20 = 148 puffs, each well under 0.15 of the screen at 12 m.)
            for (int i = 0; i < 8; i++)
            {
                Vector3 at = Rail(down.position, -0.47f + i * 0.134f);
                fx.Dust(at, 0.6f, Vector3.up + toCamera * 0.8f, 75f, 10, 3.6f, 2.6f, 2.8f);
                fx.Dust(at + Vector3.down * 0.5f, 0.8f, toCamera + Vector3.up * 0.15f, 55f, 6, 4.5f, 2.0f, 2.4f);
                fx.Debris(at, Vector3.up + toCamera * 0.4f, 70f, 5, new Color(0.3f, 0.27f, 0.24f), 2f, 6.5f, 0.06f, 1.4f);
                fx.Sparks(at, Vector3.up, 80f, 4, sparkColor, 2f, 6f, 0.025f, 0.5f);
            }
            // The yard's floor under it: a ring of dust rolling out, and a slow pall of smoke over the arch.
            float floorY = rail.y - QuestRestHeight();
            fx.Dust(new Vector3(rail.x, floorY + 0.3f, rail.z), size.x * 0.55f, toCamera, 85f, 20, 3.4f, 2.2f, 2.6f);
            fx.Smoke(rail + Vector3.up * 0.4f, size.x * 0.45f, 10, 3.2f, 5f, 0.7f);
            fx.lights.Flash(rail - root.forward * 0.8f, sparkColor, 6f, 9f, 0.3f);
            // Polish, 22 Nov (the kill barely read from station 9): a big burst of the yard's pale dust and grit bursts
            // out from under the rail, over its back and toward the player, and the blow shakes the view hard.
            if (dragonFx != null)
            {
                Vector3 along = root.right;
                for (int i = 0; i < 26; i++)
                {
                    Vector3 at = Rail(down.position, Random.Range(-0.5f, 0.5f)) + Vector3.up * Random.Range(-0.6f, 0.4f);
                    Vector3 v = toCamera * Random.Range(2.5f, 6f) + Vector3.up * Random.Range(1f, 3.2f) + along * Random.Range(-2.5f, 2.5f);
                    dragonFx.YardDust(at, v, Random.Range(2.4f, 4.2f), Random.Range(2.4f, 3.6f));
                }
                for (int i = 0; i < 10; i++)
                {
                    Vector3 at = new Vector3(rail.x, floorY + 0.4f, rail.z) + along * Random.Range(-3f, 3f) + toCamera * Random.Range(0f, 1.5f);
                    dragonFx.YardDust(at, toCamera * Random.Range(4f, 7f) + along * Random.Range(-2f, 2f) + Vector3.up * 0.3f, Random.Range(2f, 3.4f), Random.Range(1.8f, 2.6f));
                }
            }
            fx.Debris(rail + Vector3.up * 0.5f, Vector3.up + toCamera * 0.6f, 60f, 40, new Color(0.34f, 0.31f, 0.28f), 3f, 8f, 0.08f, 1.6f);
            rainUntil = Time.time + 2.5f;
            if (CameraFeedback.Instance != null)
            {
                CameraFeedback.Instance.AddTrauma(0.7f);
                CameraFeedback.Instance.Rumble(0.28f, 1f);
                CameraFeedback.Instance.KickPitch(1.2f);
            }
        }

        // The rail's rest height above the yard (the row's portcullisRestHeight, 2.2 m).
        private float QuestRestHeight()
        {
            QuestStageEntry row = QuestEvents.Instance != null && QuestEvents.Instance.spells != null ? QuestEvents.Instance.spells.Stage(QuestStage.DragonPortcullis) : null;
            return row != null && row.portcullisRestHeight > 0f ? row.portcullisRestHeight : 2.2f;
        }

        // Grit and dust keep raining from the arch's slot for a while after the snap and the slam.
        private void Rain()
        {
            if (Time.time > rainUntil || root == null) return;
            FxLibrary fx = FxLibrary.Instance;
            rainCarry += Time.deltaTime * 16f;
            int n = (int)rainCarry;
            rainCarry -= n;
            Vector3 slot = Rail(raised, 0f) + Vector3.up * 0.3f;
            for (int i = 0; i < n; i++)
            {
                Vector3 at = slot + root.right * Random.Range(-size.x * 0.5f, size.x * 0.5f);
                if (Random.value < 0.6f) fx.Debris(at, Vector3.down, 15f, 1, new Color(0.3f, 0.28f, 0.25f), 0.2f, 1f, 0.025f, 1.8f);
                else fx.Dust(at, 0.2f, Vector3.down, 20f, 1, 0.4f, 0.5f, 1.8f);
            }
        }
    }
}
