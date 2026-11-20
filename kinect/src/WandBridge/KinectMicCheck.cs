using System;
using System.Collections.Generic;
using System.Threading;

namespace WandBridge
{
    /// <summary>One audio recording device (an "endpoint" in Windows' terms).</summary>
    internal sealed class MicEndpoint
    {
        public MicEndpoint(string id, string name)
        {
            Id = id;
            Name = name;
        }

        /// <summary>Windows' endpoint id, e.g. {0.0.1.00000000}.{11a1b2f9-1fdc-4c6d-b5bc-8aa6f7a6ddd8}.</summary>
        public string Id { get; }

        /// <summary>The name shown in the Sound settings, e.g. "Microphone Array (Xbox NUI Sensor)".</summary>
        public string Name { get; }
    }

    /// <summary>
    /// Finds the Kinect's microphone and reads or changes its "audio enhancements" setting. The real one is
    /// <see cref="WindowsAudioEndpoints"/>; the tests use a fake.
    /// </summary>
    internal interface IMicEnhancementSettings
    {
        /// <summary>The recording devices whose name contains "Xbox NUI Sensor" (the Kinect v2), usually one.</summary>
        List<MicEndpoint> FindKinectMicrophones();

        /// <summary>
        /// The value of PKEY_AudioEndpoint_Disable_SysFx: 1 = enhancements off, 0 = on, null = not set
        /// (Windows' default: on). Throws if it cannot be read.
        /// </summary>
        uint? ReadDisableSysFx(string endpointId);

        /// <summary>Sets PKEY_AudioEndpoint_Disable_SysFx. Throws (e.g. UnauthorizedAccessException) if Windows refuses.</summary>
        void WriteDisableSysFx(string endpointId, uint value);
    }

    /// <summary>
    /// Windows 11 and the Kinect microphone (kinect/KINECT-WIN11-NOTES.md): when Windows applies its audio
    /// enhancements to the Kinect's microphone array, the Kinect stalls and resets every 10-15 s. Windows
    /// Update can turn them back on. So at startup, run and record check the setting and turn the
    /// enhancements off if they are on (the same setting as kinect/tools/kinect-mic-enhancements.ps1 and the
    /// "Enable audio enhancements" box in the Sound control panel). If that fails, for example without
    /// administrator rights, they print a warning that says how to fix it by hand.
    /// <para>
    /// The check never stops the bridge from starting: every error becomes a warning, and if Windows does
    /// not answer within a few seconds the bridge goes on without waiting for it. --skip-mic-check turns it off.
    /// </para>
    /// </summary>
    internal static class KinectMicCheck
    {
        /// <summary>The value of PKEY_AudioEndpoint_Disable_SysFx that turns the enhancements off.</summary>
        public const uint EnhancementsOff = 1;

        /// <summary>How long the bridge waits for the check at most.</summary>
        public static readonly TimeSpan DefaultTimeout = TimeSpan.FromSeconds(5);

        private const string HowToFixByHand =
            "Windows 11 then makes the Kinect stall and reset every 10-15 s. To fix it, run " +
            "kinect\\tools\\kinect-mic-enhancements.ps1 in an administrator PowerShell, or untick Sound settings > " +
            "Recording > Microphone Array (Xbox NUI Sensor) > Properties > Advanced > \"Enable audio enhancements\". " +
            "See kinect/KINECT-WIN11-NOTES.md.";

        public enum Outcome
        {
            /// <summary>No Kinect microphone among the recording devices (e.g. the Kinect is not plugged in).</summary>
            NotFound,

            /// <summary>The enhancements were already off.</summary>
            AlreadyOff,

            /// <summary>They were on, and the bridge turned them off.</summary>
            TurnedOff,

            /// <summary>They are (or may be) on and could not be turned off; a warning was printed.</summary>
            Failed,

            /// <summary>Windows did not answer in time; a warning was printed.</summary>
            TimedOut,
        }

        /// <summary>
        /// Runs <see cref="Check"/> on a background thread and waits for it at most <paramref name="timeout"/>,
        /// so that a hanging audio service can never block the bridge. Never throws.
        /// </summary>
        public static Outcome Run(Func<IMicEnhancementSettings> createSettings, TimeSpan timeout, Action<string> say, Action<string> warn)
        {
            Outcome outcome = Outcome.TimedOut;
            var messages = new List<KeyValuePair<bool, string>>(); // (is a warning, text), printed by this thread
            var thread = new Thread(() =>
            {
                try
                {
                    Outcome result = Check(createSettings(),
                        text => { lock (messages) messages.Add(new KeyValuePair<bool, string>(false, text)); },
                        text => { lock (messages) messages.Add(new KeyValuePair<bool, string>(true, text)); });
                    outcome = result;
                }
                catch (Exception ex)
                {
                    lock (messages)
                        messages.Add(new KeyValuePair<bool, string>(true, "Warning: could not check the Kinect microphone (" + ex.Message + "). " + HowToFixByHand));
                    outcome = Outcome.Failed;
                }
            });
            thread.IsBackground = true; // a thread that hangs in Windows must not keep the bridge alive
            thread.Name = "Kinect microphone check";
            thread.Start();
            bool finished = thread.Join(timeout);

            lock (messages)
            {
                foreach (KeyValuePair<bool, string> message in messages)
                {
                    if (message.Key)
                        warn(message.Value);
                    else
                        say(message.Value);
                }
                messages.Clear();
            }
            if (!finished)
            {
                warn("Warning: Windows did not answer the Kinect microphone check within " + timeout.TotalSeconds.ToString("0", System.Globalization.CultureInfo.InvariantCulture)
                     + " s, so it was skipped. If the Kinect keeps stalling, its audio enhancements may be on. " + HowToFixByHand);
                return Outcome.TimedOut;
            }
            return outcome;
        }

        /// <summary>
        /// Checks every Kinect microphone and turns its enhancements off if they are on. Prints what it
        /// found and did through <paramref name="say"/>, and problems through <paramref name="warn"/>.
        /// Never throws.
        /// </summary>
        public static Outcome Check(IMicEnhancementSettings settings, Action<string> say, Action<string> warn)
        {
            List<MicEndpoint> mics;
            try
            {
                mics = settings.FindKinectMicrophones();
            }
            catch (Exception ex)
            {
                warn("Warning: could not look for the Kinect microphone (" + ex.Message + "). If the Kinect keeps stalling, "
                     + "its audio enhancements may be on. " + HowToFixByHand);
                return Outcome.Failed;
            }
            if (mics.Count == 0)
            {
                say("Kinect microphone: not found among the recording devices, so its audio enhancements were not checked.");
                return Outcome.NotFound;
            }

            Outcome overall = Outcome.AlreadyOff;
            foreach (MicEndpoint mic in mics)
            {
                Outcome outcome = CheckOne(settings, mic, say, warn);
                if (outcome == Outcome.Failed || (outcome == Outcome.TurnedOff && overall == Outcome.AlreadyOff))
                    overall = outcome;
            }
            return overall;
        }

        private static Outcome CheckOne(IMicEnhancementSettings settings, MicEndpoint mic, Action<string> say, Action<string> warn)
        {
            string name = "Kinect microphone (" + mic.Name + ")";
            uint? before;
            try
            {
                before = settings.ReadDisableSysFx(mic.Id);
            }
            catch (Exception ex)
            {
                warn("Warning: could not read the audio enhancement setting of the " + name + " (" + ex.Message + "). " + HowToFixByHand);
                return Outcome.Failed;
            }
            if (before == EnhancementsOff)
            {
                say(name + ": audio enhancements are off. Good.");
                return Outcome.AlreadyOff;
            }

            say(name + ": audio enhancements are ON (Windows 11 then makes the Kinect stall every 10-15 s). Turning them off...");
            try
            {
                settings.WriteDisableSysFx(mic.Id, EnhancementsOff);
                uint? after = settings.ReadDisableSysFx(mic.Id);
                if (after == EnhancementsOff)
                {
                    say(name + ": audio enhancements turned off. The Kinect may need up to a minute to recover; "
                        + "if it still stalls after that, unplug it and plug it in again.");
                    return Outcome.TurnedOff;
                }
                warn("Warning: the audio enhancements of the " + name + " are still on after turning them off (the setting reads "
                     + (after.HasValue ? after.Value.ToString(System.Globalization.CultureInfo.InvariantCulture) : "nothing") + "). " + HowToFixByHand);
            }
            catch (UnauthorizedAccessException)
            {
                warn("Warning: the audio enhancements of the " + name + " are ON and WandBridge may not turn them off "
                     + "(that needs administrator rights). " + HowToFixByHand);
            }
            catch (Exception ex)
            {
                warn("Warning: the audio enhancements of the " + name + " are ON and could not be turned off (" + ex.Message + "). " + HowToFixByHand);
            }
            return Outcome.Failed;
        }
    }
}
