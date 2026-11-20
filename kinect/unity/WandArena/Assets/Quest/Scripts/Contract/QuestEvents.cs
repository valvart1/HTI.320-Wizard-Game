using System;
using System.Globalization;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// What happens in the quest, as events. The gameplay scripts raise them (the Raise... methods); the effects,
    /// the sounds and the HUD listen. Nobody else needs to know who is on the other side.
    ///
    ///   private void Start()     { QuestEvents.Instance.SpellSucceeded += OnSpell; }
    ///   private void OnDestroy() { if (QuestEvents.Instance != null) QuestEvents.Instance.SpellSucceeded -= OnSpell; }
    ///
    /// One instance sits on the scene's "Quest" object. Restarting the quest reloads the scene, so listeners
    /// never have to reset themselves. Every event is also logged as a "[Quest] ..." line: automated runs read
    /// Player.log to see how far a playthrough got.
    /// A listener that throws is logged and skipped, so one broken effect cannot stop the game.
    /// </summary>
    [DefaultExecutionOrder(-80)]    // Instance is set before any other quest script wakes up
    public class QuestEvents : MonoBehaviour
    {
        public static QuestEvents Instance { get; private set; }

        [Tooltip("The gesture -> story spell table (Assets/Quest/Settings/QuestSpells.asset).")]
        public QuestSpellTable spells;

        // ---------------------------------------------------------------- state everyone may read

        /// <summary>The obstacle the player is at (Victory after the crystal is restored).</summary>
        public QuestStage Stage { get; private set; } = QuestStage.Lantern;

        /// <summary>True from PlankGrabbed until PlankPlaced: the plank floats and follows the wand.</summary>
        public bool PlankHeld { get; private set; }

        /// <summary>True while the camera moves between two stations.</summary>
        public bool CameraMoving { get; private set; }

        // ---------------------------------------------------------------- events

        /// <summary>A new obstacle is active. Raised once at the start (Lantern) and after every camera move.</summary>
        public event Action<QuestStage> StageChanged;

        /// <summary>The player started a gesture (WandInput.CastStarted). A success or a fizzle follows.</summary>
        public event Action CastBegan;

        /// <summary>The right spell hit the current obstacle's target. cast.spell.successSeconds later the game moves on.</summary>
        public event Action<QuestCast> SpellSucceeded;

        /// <summary>A cast that did nothing, and why.</summary>
        public event Action<QuestFizzle, QuestCast> SpellFizzled;

        /// <summary>Levitation took hold of the plank: it rises and follows the wand until it is placed.</summary>
        public event Action PlankGrabbed;

        /// <summary>The plank snapped into the bridge slot (it is at QuestLevel.plankSlot from now on).</summary>
        public event Action PlankPlaced;

        /// <summary>The camera leaves a station: (from station, to station, seconds the move takes).</summary>
        public event Action<int, int, float> CameraMoveStarted;

        /// <summary>The camera arrived at a station (index into QuestLevel.stations).</summary>
        public event Action<int> CameraArrived;

        /// <summary>The crystal is fully restored (the end of Restoration's successSeconds).</summary>
        public event Action Victory;

        /// <summary>The quest is about to start over: the screen fades out and the scene reloads.</summary>
        public event Action Restarting;

        // ---------------------------------------------------------------- raised by the gameplay scripts only

        public void RaiseStageChanged(QuestStage stage)
        {
            Stage = stage;
            Debug.Log("[Quest] stage " + stage);
            Invoke(StageChanged, stage);
        }

        public void RaiseCastBegan()
        {
            Invoke(CastBegan);
        }

        public void RaiseSpellSucceeded(QuestCast cast)
        {
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] spell {0} on {1} ({2}, {3:0.00})",
                cast.spell != null ? cast.spell.displayName : "?", cast.target != null ? cast.target.id : "nothing",
                cast.gesture, cast.confidence));
            Invoke(SpellSucceeded, cast);
        }

        public void RaiseSpellFizzled(QuestFizzle why, QuestCast cast)
        {
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] fizzle {0} ({1}) at {2}",
                why, string.IsNullOrEmpty(cast.gesture) ? cast.reason : cast.gesture, Stage));
            Invoke(SpellFizzled, why, cast);
        }

        public void RaisePlankGrabbed()
        {
            PlankHeld = true;
            Debug.Log("[Quest] plank grabbed");
            Invoke(PlankGrabbed);
        }

        public void RaisePlankPlaced()
        {
            PlankHeld = false;
            Debug.Log("[Quest] plank placed");
            Invoke(PlankPlaced);
        }

        public void RaiseCameraMoveStarted(int fromStation, int toStation, float seconds)
        {
            CameraMoving = true;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[Quest] camera {0} -> {1} ({2:0.0} s)", fromStation, toStation, seconds));
            Invoke(CameraMoveStarted, fromStation, toStation, seconds);
        }

        public void RaiseCameraArrived(int station)
        {
            CameraMoving = false;
            Debug.Log("[Quest] camera arrived " + station);
            Invoke(CameraArrived, station);
        }

        public void RaiseVictory()
        {
            Stage = QuestStage.Victory;
            Debug.Log("[Quest] VICTORY");
            Invoke(Victory);
        }

        public void RaiseRestarting()
        {
            Debug.Log("[Quest] restart");
            Invoke(Restarting);
        }

        // ---------------------------------------------------------------- plumbing

        private void Awake()
        {
            Instance = this;
        }

        private void OnDestroy()
        {
            if (Instance == this) Instance = null;
        }

        // Each listener is called on its own, so an exception in one does not skip the others.
        private static void Invoke(Action handlers)
        {
            if (handlers == null) return;
            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try { ((Action)handler)(); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        private static void Invoke<T>(Action<T> handlers, T value)
        {
            if (handlers == null) return;
            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try { ((Action<T>)handler)(value); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        private static void Invoke<T1, T2>(Action<T1, T2> handlers, T1 a, T2 b)
        {
            if (handlers == null) return;
            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try { ((Action<T1, T2>)handler)(a, b); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }

        private static void Invoke<T1, T2, T3>(Action<T1, T2, T3> handlers, T1 a, T2 b, T3 c)
        {
            if (handlers == null) return;
            foreach (Delegate handler in handlers.GetInvocationList())
            {
                try { ((Action<T1, T2, T3>)handler)(a, b, c); }
                catch (Exception e) { Debug.LogException(e); }
            }
        }
    }
}
