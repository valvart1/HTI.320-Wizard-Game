using UnityEngine;
using WandArena;

namespace WandQuest
{
    /// <summary>
    /// The gate chamber (QUEST-SPEC-ACTS-2-3.md 4.2, GateKey): the key on its chain, the lock and the gate.
    /// The key's flight itself is the carry's (PlankController moves it; QuestLevitationFx draws the blue tether,
    /// the rim and the lock's marker). This script does the rest:
    ///  - SpellSucceeded on the key: the chain lets go with a clink; the empty chain swings and settles; rust and
    ///    dust fall from the hook
    ///  - CarryPlaced (the key lies in the lock, PlankController has glided it in): the key turns (turnSeconds,
    ///    0.6 s) with the lock's clicks, the bars draw back, then the leaves swing open (openSeconds, 2.5 s) on the
    ///    moonlit yard: the iron creaks, dust lifts along the floor, cold air and the yard's wind come in
    ///    (QuestWorldAudio.GateOpen). Together they fill the row's placedSeconds (3.1 s); ActStarted(3) follows.
    ///  - ActStarted(3) with the gate still shut (a jump, -quest-start-act 3): it stands open at once.
    /// The leaves turn about their hinges (QuestNames: LeafL by a negative angle, LeafR by a positive one).
    /// </summary>
    public class QuestGateFx : MonoBehaviour
    {
        [Header("Scene references")]
        public QuestLevel level;
        public Transform viewCamera;

        [Header("Timing and look")]
        public float turnSeconds = 0.6f;
        public float openSeconds = 2.5f;
        [Tooltip("How far each leaf swings open, degrees.")]
        public float openAngle = 96f;
        [Tooltip("How far the bars (children of the leaves named Bar*/Bolt*) slide back along their local x, metres.")]
        public float barTravel = 0.3f;
        public float chainSwingDegrees = 9f;
        public Color coldAir = new Color(0.55f, 0.66f, 0.85f);

        private enum Phase { Shut, Turning, Opening, Open }

        private Phase phase;
        private QuestTarget key;
        private Transform slot, chain, leafL, leafR;
        private Quaternion chainRest, leafLRest, leafRRest;
        private Transform[] bars = new Transform[0];
        private Vector3[] barRest = new Vector3[0];
        private float age, turned, chainAge = -1f, airCarry;

        private void Start()
        {
            key = level.TargetFor(QuestStage.GateKey);
            if (key != null && level.CarryFor(key, out QuestCarry carry)) slot = carry.slot;
            if (slot == null) slot = level.Anchor(QuestNames.GateKeySlot);
            chain = level.Anchor(QuestNames.GateKeyChain);
            if (chain != null) chainRest = chain.localRotation;
            Transform leaves = level.Anchor(QuestNames.GateLeaves);
            if (leaves != null)
            {
                leafL = leaves.Find(QuestNames.LeafL);
                leafR = leaves.Find(QuestNames.LeafR);
                var found = new System.Collections.Generic.List<Transform>();
                foreach (Transform t in leaves.GetComponentsInChildren<Transform>(true))
                    if (t.name.StartsWith("Bar") || t.name.StartsWith("Bolt")) found.Add(t);
                bars = found.ToArray();
                barRest = new Vector3[bars.Length];
                for (int i = 0; i < bars.Length; i++) barRest[i] = bars[i].localPosition;
            }
            if (leafL != null) leafLRest = leafL.localRotation;
            if (leafR != null) leafRRest = leafR.localRotation;

            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            events.SpellSucceeded += OnSpellSucceeded;
            events.CarryPlaced += OnCarryPlaced;
            events.ActStarted += OnActStarted;
        }

        private void OnDestroy()
        {
            QuestEvents events = QuestEvents.Instance;
            if (events == null) return;
            events.SpellSucceeded -= OnSpellSucceeded;
            events.CarryPlaced -= OnCarryPlaced;
            events.ActStarted -= OnActStarted;
        }

        private void OnSpellSucceeded(QuestCast cast)
        {
            if (key == null || cast.target != key) return;
            FxLibrary fx = FxLibrary.Instance;
            Vector3 hook = chain != null ? chain.position : key.AimPoint + Vector3.up * 1.5f;
            QuestWorldAudio.Play(QuestWorldSfx.KeyClink, key.AimPoint, 0.9f);
            fx.Debris(hook, Vector3.down, 35f, 6, new Color(0.36f, 0.25f, 0.18f), 0.3f, 1.4f, 0.025f, 1.4f);
            fx.Dust(hook, 0.15f, Vector3.down, 30f, 4, 0.4f, 0.35f, 1.6f);
            fx.Sparks(key.AimPoint + Vector3.up * 0.25f, Vector3.up, 70f, 6, new Color(1f, 0.85f, 0.6f), 0.6f, 1.8f, 0.015f, 0.35f);
            chainAge = 0f;
        }

        private void OnCarryPlaced(QuestTarget target)
        {
            if (key == null || target != key || phase != Phase.Shut) return;
            phase = Phase.Turning;
            age = turned = 0f;
            QuestWorldAudio.Play(QuestWorldSfx.KeyTurn, slot != null ? slot.position : key.AimPoint, 0.9f);
        }

        private void OnActStarted(int act)
        {
            // A jump past the key (or GAMEPLAY moved on early): the gate stands open.
            if (act < 3 || phase == Phase.Open) return;
            SetOpen(1f);
            SetBars(1f);
            phase = Phase.Open;
            QuestWorldAudio.GateOpen = 1f;
        }

        private void Update()
        {
            UpdateChain();
            if (phase == Phase.Shut || phase == Phase.Open) return;
            float dt = Time.deltaTime;
            age += dt;
            FxLibrary fx = FxLibrary.Instance;
            if (phase == Phase.Turning)
            {
                // The key turns a quarter in the lock (about the slot's axis, the way it went in), then the bars slide back.
                float k = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(age / turnSeconds));
                float angle = k * 90f - turned;
                if (slot != null && key != null) key.transform.RotateAround(slot.position, slot.forward, angle);
                turned += angle;
                SetBars(Mathf.Clamp01((age - turnSeconds * 0.6f) / (turnSeconds * 0.5f)));
                if (age >= turnSeconds)
                {
                    phase = Phase.Opening;
                    age = 0f;
                    Vector3 at = slot != null ? slot.position : key.AimPoint;
                    QuestWorldAudio.Play(QuestWorldSfx.GateCreak, at, 0.9f);
                    fx.Sparks(at, -slot.forward, 70f, 8, new Color(0.31f, 0.72f, 1f), 0.6f, 2f, 0.018f, 0.4f);
                    if (CameraFeedback.Instance != null) CameraFeedback.Instance.AddTrauma(0.06f);
                }
                return;
            }

            // Opening: a heavy start, then the iron swings, slowing at the end.
            float open = Mathf.Clamp01(age / openSeconds);
            float eased = open < 0.15f ? 0.12f * (open / 0.15f) * (open / 0.15f) : Mathf.Lerp(0.12f, 1f, 1f - Mathf.Pow(1f - (open - 0.15f) / 0.85f, 2.2f));
            SetOpen(eased);
            SetBars(1f);
            QuestWorldAudio.GateOpen = eased;
            Transform leaves = leafL != null ? leafL.parent : null;
            if (leaves != null)
            {
                // Dust lifting along the floor where the leaves sweep, and cold air flowing in through the widening gap.
                // (Short-lived and small: the camera walks through here 3 s later.)
                if (open < 0.6f && Random.value < dt * 12f)
                {
                    Transform leaf = Random.value < 0.5f ? leafL : leafR;
                    if (leaf != null) fx.Dust(leaf.TransformPoint(new Vector3(leaf == leafL ? 1.4f : -1.4f, 0.1f, 0f)), 0.25f, Vector3.up, 60f, 1, 0.4f, 0.45f, 1.0f);
                }
                airCarry += dt * 22f * eased;
                int n = (int)airCarry;
                airCarry -= n;
                Vector3 inward = viewCamera != null ? viewCamera.position - leaves.position : -leaves.forward;
                inward.y = 0f;
                inward = inward.sqrMagnitude > 0.01f ? inward.normalized : -leaves.forward;
                for (int i = 0; i < n; i++)
                {
                    Vector3 at = leaves.position + leaves.right * Random.Range(-1.5f, 1.5f) * eased + Vector3.up * Random.Range(0.2f, 3.5f) + inward * 0.4f;
                    fx.Motes(at, 0.2f, inward, 12f, 1, coldAir * 0.5f, 2.2f, 0.035f, 2.2f);
                }
            }
            if (age >= openSeconds)
            {
                phase = Phase.Open;
                SetOpen(1f);
                QuestWorldAudio.GateOpen = 1f;
            }
        }

        private void SetOpen(float amount)
        {
            if (leafL != null) leafL.localRotation = leafLRest * Quaternion.Euler(0f, -openAngle * amount, 0f);
            if (leafR != null) leafR.localRotation = leafRRest * Quaternion.Euler(0f, openAngle * amount, 0f);
        }

        private void SetBars(float amount)
        {
            for (int i = 0; i < bars.Length; i++)
                if (bars[i] != null) bars[i].localPosition = barRest[i] + Vector3.right * (barTravel * amount * (barRest[i].x >= 0f ? 1f : -1f));
        }

        // The empty chain swings after the key lets go, and settles (about its own origin: the hook in the vault).
        private void UpdateChain()
        {
            if (chainAge < 0f || chain == null) return;
            chainAge += Time.deltaTime;
            float swing = chainSwingDegrees * Mathf.Exp(-chainAge * 0.9f) * Mathf.Sin(chainAge * 4.2f);
            chain.localRotation = chainRest * Quaternion.Euler(swing, 0f, swing * 0.4f);
            if (chainAge > 6f)
            {
                chain.localRotation = chainRest;
                chainAge = -1f;
            }
        }
    }
}
