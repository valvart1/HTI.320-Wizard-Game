using KinectWand;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// Test runs (-quest-autopilot, -quest-ignore-bridge, -quest-loopback) listen on 127.0.0.1 only.
    /// Why: a program that opens a UDP port on the network makes Windows Firewall ask "allow access?" the first
    /// time that exe runs. Every private test copy of the player is a new exe, and nobody sits at the laptop to
    /// answer, so the prompt stayed on top of the screen (and swallowed the mouse) for the next real player.
    /// A loopback-only socket never brings the prompt up, and the test runs only talk to this PC anyway.
    /// The game as the launcher starts it is unchanged: it listens on every interface, as KinectWand's README says.
    /// </summary>
    public static class QuestTestNetwork
    {
        // Before the scene loads: WandReceiver opens its socket in OnEnable.
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.BeforeSceneLoad)]
        private static void Apply()
        {
            if (!QuestCommandLine.Loopback) return;
            WandReceiver.LoopbackOnly = true;
            Debug.Log("[Quest] test run: listening on 127.0.0.1 only (no Windows Firewall prompt)");
        }
    }
}
