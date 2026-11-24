using System;
using UnityEngine;

namespace WandQuest
{
    /// <summary>What a music cue is: a loop (one file), synced layers (several files of the same length that always play
    /// together, each with its own level), or a one-shot.</summary>
    public enum QuestMusicKind { Loop, Layers, Shot }

    /// <summary>
    /// One music cue (QuestMusic): its clip or clips and, for a loop, its tempo, its length in bars and its chord on
    /// every beat (the "step solved" flourish picks the one that fits the beat it lands on). Written by
    /// QuestMusicBuilder from Assets/Quest/Audio/Music/QuestMusicCues.txt, which Tools/sound/music/cues.py renders
    /// together with the clips. A loop's clip is exactly <see cref="bars"/> bars long, to the sample.
    /// </summary>
    [Serializable]
    public class QuestMusicCue
    {
        public string name;
        public QuestMusicKind kind;
        [Tooltip("Beats per minute (4 beats a bar); 0 for a one-shot.")]
        public float bpm;
        [Tooltip("The loop's length in bars; 0 for a one-shot.")]
        public int bars;
        [Tooltip("The clips: one for a loop or a one-shot, the synced stems for layers (same length, started together).")]
        public AudioClip[] stems = new AudioClip[0];
        public string[] stemNames = new string[0];
        [Tooltip("A loop's chord on each beat (bars x 4 names); empty for a one-shot.")]
        public string[] chords = new string[0];
        [Tooltip("This cue's level on top of QuestMusic.volume (QuestMusicBuilder.Gains; 1 = as rendered).")]
        [Range(0f, 2f)] public float gain = 1f;

        public bool IsLoop => kind != QuestMusicKind.Shot;
        public double BeatSeconds => bpm > 0f ? 60.0 / bpm : 0.0;
        public double BarSeconds => 4.0 * BeatSeconds;
        public double LoopSeconds => bars * BarSeconds;

        /// <summary>The loop's length in samples at the clip's rate (what cues.py renders: a whole number at 48 kHz).</summary>
        public int ExpectedSamples(int rate) => (int)Math.Round(LoopSeconds * rate);

        /// <summary>The longest stem (a one-shot's length).</summary>
        public double Seconds
        {
            get
            {
                double s = 0.0;
                foreach (AudioClip clip in stems) if (clip != null) s = Math.Max(s, clip.length);
                return IsLoop ? LoopSeconds : s;
            }
        }

        public int StemIndex(string stem) => Array.IndexOf(stemNames, stem);

        /// <summary>The chord on the beat that 'secondsIn' falls in (seconds since the loop's start, any number of turns).</summary>
        public string ChordAt(double secondsIn)
        {
            if (chords == null || chords.Length == 0 || BeatSeconds <= 0.0) return "";
            double t = secondsIn % LoopSeconds;
            if (t < 0.0) t += LoopSeconds;
            int beat = (int)Math.Floor(t / BeatSeconds + 1e-6);
            return chords[Mathf.Clamp(beat, 0, chords.Length - 1)];
        }
    }
}
