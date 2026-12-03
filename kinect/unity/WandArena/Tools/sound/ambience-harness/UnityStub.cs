// Minimal stand-ins for the UnityEngine types the synth code uses, so it can be compiled and run with mono
// outside Unity (scratch harness, not part of the project).
using System;
namespace UnityEngine
{
    public static class Mathf
    {
        public const float PI = (float)Math.PI;
        public static float Sin(float x) => (float)Math.Sin(x);
        public static float Cos(float x) => (float)Math.Cos(x);
        public static float Tan(float x) => (float)Math.Tan(x);
        public static float Exp(float x) => (float)Math.Exp(x);
        public static float Log(float x) => (float)Math.Log(x);
        public static float Log10(float x) => (float)Math.Log10(x);
        public static float Sqrt(float x) => (float)Math.Sqrt(x);
        public static float Pow(float a, float b) => (float)Math.Pow(a, b);
        public static float Abs(float x) => Math.Abs(x);
        public static int Abs(int x) => Math.Abs(x);
        public static float Max(float a, float b) => a > b ? a : b;
        public static float Min(float a, float b) => a < b ? a : b;
        public static int Max(int a, int b) => a > b ? a : b;
        public static int Min(int a, int b) => a < b ? a : b;
        public static float Floor(float x) => (float)Math.Floor(x);
        public static int FloorToInt(float x) => (int)Math.Floor(x);
        public static int RoundToInt(float x) => (int)Math.Round(x);
        public static float Round(float x) => (float)Math.Round(x);
        public static float Sign(float x) => x >= 0f ? 1f : -1f;
        public static float Clamp(float v, float a, float b) => v < a ? a : v > b ? b : v;
        public static int Clamp(int v, int a, int b) => v < a ? a : v > b ? b : v;
        public static float Clamp01(float v) => v < 0f ? 0f : v > 1f ? 1f : v;
        public static float Lerp(float a, float b, float t) => a + (b - a) * Clamp01(t);
        public static float LerpUnclamped(float a, float b, float t) => a + (b - a) * t;
        public static float InverseLerp(float a, float b, float v) => a != b ? Clamp01((v - a) / (b - a)) : 0f;
        public static float SmoothStep(float from, float to, float t) { t = Clamp01(t); t = -2f * t * t * t + 3f * t * t; return to * t + from * (1f - t); }
        public static float Repeat(float t, float length) => Clamp(t - Floor(t / length) * length, 0f, length);
        public static float MoveTowards(float c, float target, float d) => Math.Abs(target - c) <= d ? target : c + Math.Sign(target - c) * d;
        public static bool Approximately(float a, float b) => Math.Abs(b - a) < Math.Max(1e-6f * Math.Max(Math.Abs(a), Math.Abs(b)), 1.1754944E-38f * 8f);
        public static float PerlinNoise(float x, float y) => 0.5f;
    }

    public class Object { public string name; public static void DestroyImmediate(Object o) { } }

    public class AudioClip : Object
    {
        public float[] data;
        public int frequency, channels = 1;
        public int samples => data.Length / channels;
        public float length => samples / (float)frequency;
        public static AudioClip Create(string name, int lengthSamples, int channels, int frequency, bool stream)
            => new AudioClip { name = name, data = new float[lengthSamples * channels], channels = channels, frequency = frequency };
        public bool SetData(float[] d, int offset) { Array.Copy(d, 0, data, offset, Math.Min(d.Length, data.Length - offset)); return true; }
        public bool GetData(float[] d, int offset) { Array.Copy(data, offset, d, 0, Math.Min(d.Length, data.Length - offset)); return true; }
    }

    public static class Debug { public static void Log(object o) => Console.WriteLine(o); }
}
