using KinectWand;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// Lets the quest be played with the mouse and the keys 1-4 while WandBridge runs but has no Kinect (the
    /// sensor is unplugged, or the launcher was started on a PC without one). WandInput only fakes the wand by
    /// itself when it hears no bridge at all; here the bridge is heard and says "sensor unavailable". After a
    /// few seconds of that this script switches WandInput to FakeMode.Always, and back as soon as the bridge
    /// reports a working sensor again.
    ///
    /// While WandInput fakes, it ignores what the bridge sends, so its SensorStatus stands still: the script
    /// listens to the bridge's status messages itself (WandReceiver.MessageReceived) to notice the Kinect's
    /// return. The autopilot is its own stand-in bridge and plays "sensor unavailable" on purpose: not then.
    /// </summary>
    public class QuestNoKinect : MonoBehaviour
    {
        [Tooltip("Seconds the bridge must report the sensor unavailable before the mouse and keys take over. Longer than a short stall of the Kinect.")]
        public float takeOverAfter = 6f;
        [Tooltip("The same after a restart of the quest, when the Kinect was already known to be missing: no need to wait and show the message again.")]
        public float takeOverAgainAfter = 0.3f;

        /// <summary>True while the mouse and keys play because the bridge has no Kinect.</summary>
        public static bool Active { get; private set; }

        // The quest restarts by loading its scene again: this remembers across the load that there is no Kinect.
        private static bool knownMissing;

        private WandInput wand;
        private WandReceiver receiver;
        private FakeMode modeBefore;
        private float unavailableSince = -1f;

        private void Start()
        {
            Active = false;
            wand = WandInput.Instance;
            receiver = wand != null ? wand.Receiver : null;
            if (receiver == null || QuestCommandLine.Autopilot) { enabled = false; return; }
            receiver.MessageReceived += OnBridgeMessage;
        }

        private void OnDestroy()
        {
            if (receiver != null) receiver.MessageReceived -= OnBridgeMessage;
            if (Active && wand != null) wand.FakeMode = modeBefore;     // the arena (F2) gets WandInput back as it was
            Active = false;
        }

        private void Update()
        {
            if (Active) return;
            if (!wand.IsConnected || wand.SensorStatus != "unavailable") { unavailableSince = -1f; return; }
            if (unavailableSince < 0f) unavailableSince = Time.unscaledTime;
            if (Time.unscaledTime - unavailableSince < (knownMissing ? takeOverAgainAfter : takeOverAfter)) return;
            modeBefore = wand.FakeMode;
            wand.FakeMode = FakeMode.Always;
            Active = knownMissing = true;
            Debug.Log("[Quest] no Kinect (WandBridge reports the sensor unavailable): the mouse and keys 1-4 play");
        }

        private void OnBridgeMessage(WandMessage message)
        {
            if (!Active || message.type != WandMessage.TypeStatus) return;
            if (string.IsNullOrEmpty(message.sensor) || message.sensor == "unavailable") return;
            wand.FakeMode = modeBefore;
            Active = knownMissing = false;
            unavailableSince = -1f;
            Debug.Log("[Quest] the Kinect is back (sensor " + message.sensor + "): the wand plays again");
        }
    }
}
