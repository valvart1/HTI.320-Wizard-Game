using System.Collections.Generic;
using KinectWand;
using UnityEngine;

namespace WandQuest
{
    /// <summary>
    /// The team's Arduino (LEDs + buzzer) shows the quest's successes. The game decides: the scene's ArduinoLink
    /// has Follow Wand Input off, and only a successful spell on the right target sends its command
    /// (QuestSpellEntry.arduinoCommand: FIRE red, SHIELD blue, LIGHT yellow). A fizzle never sends anything.
    ///   success      the command, OFF after offAfterSeconds (the sketch keeps an LED on until the next command)
    ///   pulses &gt; 1   the command once a second over the success time, OFF shortly after each (Restoration: 6)
    ///   victory      the last command once more, OFF after offAfterSeconds
    ///   restart, quit, leaving the scene: OFF
    /// ArduinoLink.Instance may be missing or not connected; Send then does nothing.
    /// </summary>
    public class QuestArduino : MonoBehaviour
    {
        private const string Off = "OFF";

        [Header("Scene references")]
        public QuestEvents events;

        [Header("Timing (seconds)")]
        public float offAfterSeconds = 3f;
        public float pulseInterval = 1f;
        [Tooltip("A pulse's LED stays on this long.")]
        public float pulseOnSeconds = 0.45f;

        private struct Step
        {
            public float at;           // unscaled time
            public string command;
        }

        private readonly List<Step> schedule = new List<Step>(16);
        private string lastCommand = "";

        private void Start()
        {
            if (events == null) events = QuestEvents.Instance;
            if (events == null) return;
            events.SpellSucceeded += OnSpellSucceeded;
            events.Victory += OnVictory;
            events.Restarting += OnRestarting;
        }

        private void OnDestroy()
        {
            if (events != null)
            {
                events.SpellSucceeded -= OnSpellSucceeded;
                events.Victory -= OnVictory;
                events.Restarting -= OnRestarting;
            }
            SendNow(Off);       // leaving the scene (F2, quit): never leave an LED burning
        }

        private void OnApplicationQuit()
        {
            SendNow(Off);
        }

        private void OnSpellSucceeded(QuestCast cast)
        {
            if (cast.spell == null || string.IsNullOrEmpty(cast.spell.arduinoCommand)) return;
            schedule.Clear();
            lastCommand = cast.spell.arduinoCommand;
            int pulses = Mathf.Max(1, cast.spell.arduinoPulses);
            if (pulses == 1)
            {
                Add(0f, lastCommand);
                Add(offAfterSeconds, Off);
                return;
            }
            // Spread the pulses over the success time, at most one a second.
            float interval = Mathf.Min(pulseInterval, Mathf.Max(0.5f, cast.spell.successSeconds) / pulses);
            float on = Mathf.Min(pulseOnSeconds, interval * 0.7f);
            for (int i = 0; i < pulses; i++)
            {
                Add(i * interval, lastCommand);
                Add(i * interval + on, Off);
            }
        }

        private void OnVictory()
        {
            schedule.Clear();
            if (lastCommand.Length == 0) return;
            Add(0f, lastCommand);
            Add(offAfterSeconds, Off);
        }

        private void OnRestarting()
        {
            schedule.Clear();
            SendNow(Off);
        }

        private void Add(float delay, string command)
        {
            schedule.Add(new Step { at = Time.unscaledTime + delay, command = command });
        }

        private void Update()
        {
            float now = Time.unscaledTime;
            // The schedule is in time order (it is only ever filled in order).
            while (schedule.Count > 0 && schedule[0].at <= now)
            {
                SendNow(schedule[0].command);
                schedule.RemoveAt(0);
            }
        }

        private static void SendNow(string command)
        {
            ArduinoLink link = ArduinoLink.Instance;
            if (link != null) link.Send(command);
        }
    }
}
