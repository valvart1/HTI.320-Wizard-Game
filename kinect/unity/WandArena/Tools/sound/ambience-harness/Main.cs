// Renders chosen QuestSynth clips to WAV (scratch harness). Usage: mono render.exe <outdir> Name1 Name2 ...
using System;
using System.IO;
using System.Reflection;
using UnityEngine;
using WandQuest;
public static class HarnessMain
{
    public static int Main(string[] args)
    {
        string dir = args[0];
        Directory.CreateDirectory(dir);
        for (int a = 1; a < args.Length; a++)
        {
            MethodInfo m = typeof(QuestSynth).GetMethod(args[a], BindingFlags.Public | BindingFlags.Static, null, Type.EmptyTypes, null);
            if (m == null) { Console.WriteLine("no method " + args[a]); return 1; }
            var sw = System.Diagnostics.Stopwatch.StartNew();
            var clip = (AudioClip)m.Invoke(null, null);
            float peak = 0; double sum = 0;
            foreach (float v in clip.data) { peak = Math.Max(peak, Math.Abs(v)); sum += v * v; }
            double rms = Math.Sqrt(sum / clip.data.Length);
            Write(Path.Combine(dir, args[a] + ".wav"), clip.data, clip.frequency);
            Console.WriteLine(string.Format("{0}: {1:0.00} s, peak {2:0.00}, rms {3:0.0} dBFS, {4} ms", args[a], clip.length, peak, 20 * Math.Log10(Math.Max(rms, 1e-9)), sw.ElapsedMilliseconds));
        }
        return 0;
    }
    static void Write(string path, float[] data, int rate)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            int bytes = data.Length * 2;
            w.Write(System.Text.Encoding.ASCII.GetBytes("RIFF")); w.Write(36 + bytes); w.Write(System.Text.Encoding.ASCII.GetBytes("WAVEfmt "));
            w.Write(16); w.Write((short)1); w.Write((short)1); w.Write(rate); w.Write(rate * 2); w.Write((short)2); w.Write((short)16);
            w.Write(System.Text.Encoding.ASCII.GetBytes("data")); w.Write(bytes);
            foreach (float v in data) w.Write((short)Math.Max(-32767, Math.Min(32767, Math.Round(v * 32767))));
        }
    }
}
