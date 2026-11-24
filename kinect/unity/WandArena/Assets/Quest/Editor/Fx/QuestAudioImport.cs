using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;
using WandQuest;
using Object = UnityEngine.Object;

/// <summary>
/// The import settings of the dragons' designed sounds (QuestSynth.Dragon.cs, "the designed sounds") and of the
/// footsteps (QuestSynth.Steps.cs): an AssetPostprocessor for every audio file in Assets/Quest/Audio/Dragon/ and Steps/, so a re-import on the Mac or the laptop gives
/// the same result whatever the .meta files said before.
///  - one-shots: Vorbis (quality 0.7), decompressed on load (short, played often, no decoding while they play);
///  - loops (the file name ends in "Loop"): Vorbis, compressed in memory (decoded as they play, seamless);
///  - the file's own sample rate (44.1 kHz), preloaded, not loaded in the background (QuestAudio takes them behind
///    the start fade, with the synthesised ones). The files are mono already: Force To Mono stays off, because with it
///    Unity also normalises each clip and would undo the levels the sounds were mixed to.
/// The title screen's sound (QuestTitleAudio, Assets/Quest/Audio/Title/, GAMEPLAY's): the music (a loop of a minute,
/// stereo) is streamed (Vorbis 0.7, not preloaded: no decoding of the whole minute into memory); the narrator's line
/// is decompressed on load (Vorbis 0.7, preloaded, clear the moment it is asked for). Stereo stays stereo. The Keeper's
/// ten lines (QuestNarrator, Assets/Quest/Audio/Keeper/, phase 3) are voices like it: decompressed on load.
/// The music (QuestMusic, Assets/Quest/Audio/Music/, phase 3; Tools/sound/music/cues.py renders it as OGG, stereo,
/// 48 kHz): Vorbis 0.7, stereo kept, the file's rate; Loops/ (the long beds, 20-120 s) streamed and not preloaded;
/// Layers/ (the fight's synced stems: they must start and stay together to the sample) and Stingers/ (the one-shots,
/// scheduled on the audio clock) compressed in memory and preloaded. QuestMusicBuilder.SelfTest checks them.
/// Also two batch-mode helpers:
///  - <see cref="Check"/> (-executeMethod QuestAudioImport.Check): loads every designed sound the game asks for and
///    logs its length and settings; fails (exit code 1) on a file with the wrong settings.
///  - <see cref="RenderSynth"/> (-executeMethod QuestAudioImport.RenderSynth): every synthesised quest sound
///    (QuestSynth's clips) as a WAV file in QUEST_SYNTH_DIR (or Library/QuestSynth), with its peak and RMS logged:
///    the "before" of the designed sounds, and the levels they are matched to.
/// </summary>
public class QuestAudioImport : AssetPostprocessor
{
    public const string Folder = "Assets/Quest/Audio/Dragon/";
    public const string StepsFolder = "Assets/Quest/Audio/Steps/";       // the footsteps (QuestSynth.Steps.cs), same settings
    public const string TitleFolder = "Assets/Quest/Audio/Title/";       // the title's music (QuestTitleAudio)
    public const string KeeperFolder = "Assets/Quest/Audio/Keeper/";     // the Keeper's lines (QuestNarrator), voices like the title's
    public const string MusicFolder = "Assets/Quest/Audio/Music/";       // the in-game music (QuestMusic): Loops/ streamed, Layers/ and Stingers/ in memory
    public const float Quality = 0.7f;

    // Raise when the settings below change: Unity then imports the sounds again.
    public override uint GetVersion() => 6;

    private static bool IsDragonSound(string path) => path.StartsWith(Folder, StringComparison.Ordinal) || path.StartsWith(StepsFolder, StringComparison.Ordinal);

    /// <summary>True for a loop (its name ends in "Loop").</summary>
    public static bool IsLoop(string path) => Path.GetFileNameWithoutExtension(path).EndsWith("Loop", StringComparison.Ordinal);

    private void OnPreprocessAudio()
    {
        if (!(assetImporter is AudioImporter importer)) return;
        if (assetPath.StartsWith(TitleFolder, StringComparison.Ordinal)) { ApplyTitle(importer, IsLoop(assetPath)); return; }
        if (assetPath.StartsWith(KeeperFolder, StringComparison.Ordinal)) { ApplyTitle(importer, false); return; }     // a voice: decompressed on load
        if (assetPath.StartsWith(MusicFolder, StringComparison.Ordinal)) { ApplyMusic(importer, assetPath.Contains("/Loops/")); return; }
        if (!IsDragonSound(assetPath)) return;
        Apply(importer, IsLoop(assetPath));
    }

    /// <summary>The title's settings: the music (a loop) streamed, the narrator decompressed on load; Vorbis, stereo kept.</summary>
    public static void ApplyTitle(AudioImporter importer, bool loop)
    {
        importer.forceToMono = false;
        importer.loadInBackground = false;
        importer.ambisonic = false;
        AudioImporterSampleSettings s = importer.defaultSampleSettings;
        s.loadType = loop ? AudioClipLoadType.Streaming : AudioClipLoadType.DecompressOnLoad;
        s.compressionFormat = AudioCompressionFormat.Vorbis;
        s.quality = Quality;
        s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
        s.preloadAudioData = !loop;
        importer.defaultSampleSettings = s;
    }

    /// <summary>The music's settings: a long bed streamed, the layers and one-shots compressed in memory; Vorbis, stereo kept.</summary>
    public static void ApplyMusic(AudioImporter importer, bool streamed)
    {
        importer.forceToMono = false;
        importer.loadInBackground = false;
        importer.ambisonic = false;
        AudioImporterSampleSettings s = importer.defaultSampleSettings;
        s.loadType = streamed ? AudioClipLoadType.Streaming : AudioClipLoadType.CompressedInMemory;
        s.compressionFormat = AudioCompressionFormat.Vorbis;
        s.quality = Quality;
        s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
        s.preloadAudioData = !streamed;
        importer.defaultSampleSettings = s;
    }

    /// <summary>The settings of a designed sound.</summary>
    public static void Apply(AudioImporter importer, bool loop)
    {
        importer.forceToMono = false;        // mono files; on, it would also normalise them
        importer.loadInBackground = false;
        importer.ambisonic = false;
        AudioImporterSampleSettings s = importer.defaultSampleSettings;
        s.loadType = loop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
        s.compressionFormat = AudioCompressionFormat.Vorbis;
        s.quality = Quality;
        s.sampleRateSetting = AudioSampleRateSetting.PreserveSampleRate;
        s.preloadAudioData = true;
        importer.defaultSampleSettings = s;
    }

    private static bool Right(AudioImporter importer, bool loop)
    {
        AudioImporterSampleSettings s = importer.defaultSampleSettings;
        return !importer.forceToMono && !importer.loadInBackground && s.compressionFormat == AudioCompressionFormat.Vorbis
               && s.loadType == (loop ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad)
               && Mathf.Approximately(s.quality, Quality) && s.preloadAudioData;
    }

    // ------------------------------------------------------------------ check

    /// <summary>
    /// Loads each designed sound the game asks for (QuestSynth.DesignedNames), re-imports any whose settings are not
    /// these, and logs what it found. Throws (exit code 1 in batch mode) if one is still wrong after that.
    /// </summary>
    public static void Check()
    {
        var problems = new List<string>();
        int found = 0;
        foreach (string name in QuestSynth.DesignedNames)
        {
            string path = Folder + "Resources/" + QuestSynth.DesignedFolder + name + ".wav";
            if (!File.Exists(path))
            {
                Debug.Log("[QuestAudioImport] " + name + ": no file, the synthesised sound plays");
                continue;
            }
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) { problems.Add(path + " is not imported as audio"); continue; }
            bool loop = IsLoop(path);
            if (!Right(importer, loop))
            {
                Apply(importer, loop);
                importer.SaveAndReimport();
            }
            if (!Right(importer, loop)) problems.Add(path + ": the import settings did not take");
            AudioClip clip = Resources.Load<AudioClip>(QuestSynth.DesignedFolder + name);
            if (clip == null) { problems.Add(name + ": Resources.Load found nothing"); continue; }
            found++;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[QuestAudioImport] {0}: {1:0.00} s, {2} ch, {3} Hz, {4}", name, clip.length, clip.channels,
                                    clip.frequency, loop ? "loop, compressed in memory" : "decompress on load"));
        }
        int steps = 0;
        foreach (string name in QuestSynth.StepNames)
        {
            string path = StepsFolder + "Resources/" + QuestSynth.StepsFolder + name + ".wav";
            var importer = AssetImporter.GetAtPath(path) as AudioImporter;
            if (importer == null) { Debug.Log("[QuestAudioImport] " + name + ": no file, the synthesised step plays"); continue; }
            if (!Right(importer, false)) { Apply(importer, false); importer.SaveAndReimport(); }
            if (!Right(importer, false)) problems.Add(path + ": the import settings did not take");
            AudioClip clip = Resources.Load<AudioClip>(QuestSynth.StepsFolder + name);
            if (clip == null) { problems.Add(name + ": Resources.Load found nothing"); continue; }
            steps++;
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[QuestAudioImport] {0}: {1:0.00} s, {2} ch, {3} Hz", name, clip.length, clip.channels, clip.frequency));
        }
        if (problems.Count > 0) throw new InvalidOperationException("[QuestAudioImport] " + problems.Count + " problem(s):\n  " + string.Join("\n  ", problems));
        Debug.Log("[QuestAudioImport] " + found + " of " + QuestSynth.DesignedNames.Length + " designed dragon sounds in place");
        Debug.Log("[QuestAudioImport] " + steps + " of " + QuestSynth.StepNames.Length + " footsteps in place");
    }

    // ------------------------------------------------------------------ the synthesised sounds as files

    /// <summary>Every public static parameterless AudioClip method of QuestSynth as a WAV, with its levels logged.</summary>
    public static void RenderSynth()
    {
        string dir = Environment.GetEnvironmentVariable("QUEST_SYNTH_DIR");
        if (string.IsNullOrEmpty(dir)) dir = Path.Combine(Directory.GetCurrentDirectory(), "Library", "QuestSynth");
        Directory.CreateDirectory(dir);
        int n = 0;
        foreach (MethodInfo m in typeof(QuestSynth).GetMethods(BindingFlags.Public | BindingFlags.Static))
        {
            if (m.ReturnType != typeof(AudioClip) || m.GetParameters().Length != 0) continue;
            var clip = (AudioClip)m.Invoke(null, null);
            if (clip == null) continue;
            var data = new float[clip.samples * clip.channels];
            clip.GetData(data, 0);
            float peak = 0f;
            double sum = 0;
            foreach (float v in data) { peak = Mathf.Max(peak, Mathf.Abs(v)); sum += v * v; }
            float rms = data.Length > 0 ? (float)Math.Sqrt(sum / data.Length) : 0f;
            WriteWav(Path.Combine(dir, m.Name + ".wav"), data, clip.channels, clip.frequency);
            Debug.Log(string.Format(CultureInfo.InvariantCulture, "[QuestAudioImport] synth {0}: {1:0.00} s, peak {2:0.00}, rms {3:0.0} dBFS",
                                    m.Name, clip.length, peak, 20f * Mathf.Log10(Mathf.Max(rms, 1e-6f))));
            Object.DestroyImmediate(clip);
            n++;
        }
        Debug.Log("[QuestAudioImport] " + n + " synthesised sounds written to " + dir);
    }

    private static void WriteWav(string path, float[] data, int channels, int rate)
    {
        using (var w = new BinaryWriter(File.Create(path)))
        {
            int bytes = data.Length * 2;
            w.Write(new[] { 'R', 'I', 'F', 'F' }); w.Write(36 + bytes); w.Write(new[] { 'W', 'A', 'V', 'E' });
            w.Write(new[] { 'f', 'm', 't', ' ' }); w.Write(16); w.Write((short)1); w.Write((short)channels); w.Write(rate);
            w.Write(rate * channels * 2); w.Write((short)(channels * 2)); w.Write((short)16);
            w.Write(new[] { 'd', 'a', 't', 'a' }); w.Write(bytes);
            foreach (float v in data) w.Write((short)Mathf.Clamp(Mathf.RoundToInt(v * 32767f), -32768, 32767));
        }
    }
}
