// Scratch probe (harness only): the fire loop's two halves, rendered apart, so each can be measured.
using UnityEngine;
using WandArena;
namespace WandQuest
{
    public static partial class QuestSynth
    {
        // FireLoop's crackle bus (peak 1 after TameCrackle), unscaled (Clip with peak 1).
        public static AudioClip ProbeFireCrackle()
        {
            float[] d = SynthClips.Samples(12f);
            FireCrackles(d, 0f, 12f, 4f, 20f, 0.5f, 1f, new System.Random(5309), true);
            TameCrackle(d, 3f);
            return Raw("ProbeFireCrackle", d);
        }
        // FireLoop's body at its mix level (FlameRoar x FlameBody), in the same units.
        public static AudioClip ProbeFireBody()
        {
            float[] d = SynthClips.Samples(12f);
            var roar = new FlameRoar();
            for (int i = 0; i < d.Length; i++) d[i] = roar.Step() * FlameBody;
            return Raw("ProbeFireBody", d);
        }
        private static AudioClip Raw(string name, float[] d)
        {
            AudioClip clip = AudioClip.Create(name, d.Length, 1, Rate, false);
            clip.SetData(d, 0);
            return clip;
        }
    }
}
