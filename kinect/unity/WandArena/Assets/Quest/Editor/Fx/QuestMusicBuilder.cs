using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEngine;
using WandArena;
using WandQuest;

/// <summary>
/// Builds the quest's music (QuestMusic) into the scene, under FX/QuestFx/Music: the component, its 2D sources
/// (QuestMusic.Slots x MaxStems for the beds, ShotVoices for the one-shots) and its cues, read from
/// Assets/Quest/Audio/Music/QuestMusicCues.txt (Tools/sound/music/cues.py writes it with the clips: Loops/, Layers/,
/// Stingers/; QuestAudioImport sets their import). Called from QuestSceneBuilder.Fx.cs.
/// Checks (<see cref="SelfTest"/>, run by the gameplay self test through QuestSceneBuilder.DragonProblems, and alone by
/// -executeMethod QuestMusicBuilder.Check): every cue's clips exist, are stereo, imported as set, and a loop is exactly
/// its bars long to the sample (so it loops seamlessly and its stems stay in step); every cue the map names is there;
/// every QuestStage has a bed (QuestMusic.BedFor) that is a loop; the fight's layers are the ones its phases set.
/// </summary>
public static class QuestMusicBuilder
{
    public const string Folder = "Assets/Quest/Audio/Music/";
    public const string Manifest = Folder + "QuestMusicCues.txt";

    /// <summary>
    /// The in-game balance on top of the renders' own loudness (cues.py): measured against the game's effects in two
    /// recordings of the same medium run, with and without music (8 s windows): Act I sat about 4 dB under the effects,
    /// the fight 6-12 dB under its louder breaths, swipes and impacts, so the fight's beds come up.
    /// </summary>
    public static readonly Dictionary<string, float> Gains = new Dictionary<string, float> { { "Fight", 1.4f }, { "Finale", 1.25f } };

    // ------------------------------------------------------------------ the scene

    public static void Build(QuestBuildContext q)
    {
        GameObject root = ArenaSceneBuilder.Child("Music", q.fxRoot);
        var music = root.AddComponent<QuestMusic>();
        music.events = q.events;
        var problems = new List<string>();
        music.cues = Cues(problems).ToArray();
        music.bedSources = new AudioSource[QuestMusic.Slots * QuestMusic.MaxStems];
        for (int s = 0; s < QuestMusic.Slots; s++)
            for (int i = 0; i < QuestMusic.MaxStems; i++)
                music.bedSources[s * QuestMusic.MaxStems + i] = Source("Bed" + s + "_" + i, root.transform);
        music.shotSources = new AudioSource[QuestMusic.ShotVoices];
        for (int i = 0; i < QuestMusic.ShotVoices; i++) music.shotSources[i] = Source("Shot" + i, root.transform);
        int clips = 0;
        double seconds = 0.0;
        foreach (QuestMusicCue cue in music.cues)
            foreach (AudioClip clip in cue.stems)
                if (clip != null) { clips++; seconds += clip.length; }
        Debug.Log(string.Format(CultureInfo.InvariantCulture, "[QuestMusicBuilder] the music: {0} cue(s), {1} clip(s), {2:0} s of audio, volume {3:0.00}{4}",
                                music.cues.Length, clips, seconds, music.volume, problems.Count > 0 ? "; " + problems.Count + " problem(s): " + string.Join("; ", problems) : ""));
        foreach (string p in problems) Debug.LogWarning("[QuestMusicBuilder] " + p);
    }

    private static AudioSource Source(string name, Transform parent)
    {
        AudioSource s = ArenaSceneBuilder.Source(name, parent, 0f);
        s.bypassReverbZones = true;
        s.reverbZoneMix = 0f;
        s.priority = 16;
        s.volume = 0f;
        return s;
    }

    // ------------------------------------------------------------------ the manifest

    /// <summary>The cues of the manifest with their clips loaded; what is missing goes into 'problems'.</summary>
    public static List<QuestMusicCue> Cues(List<string> problems)
    {
        var cues = new List<QuestMusicCue>();
        if (!File.Exists(Manifest))
        {
            problems.Add("no " + Manifest + " (Tools/sound/music/cues.py writes it)");
            return cues;
        }
        foreach (string raw in File.ReadAllLines(Manifest))
        {
            string line = raw.Trim();
            if (line.Length == 0 || line.StartsWith("#", StringComparison.Ordinal)) continue;
            string[] f = line.Split('|');
            if (f.Length < 7) { problems.Add("a manifest line with " + f.Length + " fields: " + line); continue; }
            var cue = new QuestMusicCue
            {
                name = f[0].Trim(),
                kind = f[1].Trim() == "layers" ? QuestMusicKind.Layers : f[1].Trim() == "loop" ? QuestMusicKind.Loop : QuestMusicKind.Shot,
                bpm = float.Parse(f[2].Trim(), CultureInfo.InvariantCulture),
                bars = int.Parse(f[3].Trim(), CultureInfo.InvariantCulture),
            };
            string folder = f[4].Trim();
            string[] stems = f[5].Trim().Split(',');
            cue.stemNames = new string[stems.Length];
            cue.stems = new AudioClip[stems.Length];
            for (int i = 0; i < stems.Length; i++)
            {
                cue.stemNames[i] = stems[i].Trim();
                string file = cue.kind == QuestMusicKind.Layers ? cue.name + "_" + cue.stemNames[i] : cue.name;
                string path = Folder + folder + "/" + file + ".ogg";
                cue.stems[i] = AssetDatabase.LoadAssetAtPath<AudioClip>(path);
                if (cue.stems[i] == null) problems.Add(cue.name + ": no clip " + path);
            }
            if (Gains.TryGetValue(cue.name, out float gain)) cue.gain = gain;
            string chords = f[6].Trim();
            cue.chords = chords == "-" ? new string[0] : chords.Split(new[] { ' ' }, StringSplitOptions.RemoveEmptyEntries);
            cues.Add(cue);
        }
        return cues;
    }

    /// <summary>The import a music file must have: streamed (long beds), compressed in memory (the layers, the one-shots).</summary>
    public static AudioClipLoadType LoadTypeFor(string path)
    {
        return path.Contains("/Loops/") ? AudioClipLoadType.Streaming : AudioClipLoadType.CompressedInMemory;
    }

    // ------------------------------------------------------------------ checks

    /// <summary>-executeMethod QuestMusicBuilder.Check: the self test's music checks alone; throws on a problem.</summary>
    public static void Check()
    {
        var problems = new List<string>();
        var notes = new List<string>();
        SelfTest(problems, notes);
        foreach (string n in notes) Debug.Log("[QuestMusicBuilder] " + n);
        if (problems.Count > 0) throw new InvalidOperationException("[QuestMusicBuilder] " + problems.Count + " problem(s):\n  " + string.Join("\n  ", problems));
        Debug.Log("[QuestMusicBuilder] the music passes");
    }

    /// <summary>The music's checks (see the class): problems fail the self test, notes say what passed.</summary>
    public static void SelfTest(List<string> problems, List<string> notes)
    {
        int before = problems.Count;
        List<QuestMusicCue> cues = Cues(problems);
        var byName = new Dictionary<string, QuestMusicCue>();
        int loops = 0, shots = 0;
        long bytes = 0;
        foreach (QuestMusicCue cue in cues)
        {
            byName[cue.name] = cue;
            if (cue.IsLoop) loops++; else shots++;
            if (cue.IsLoop && (cue.bpm <= 0f || cue.bars <= 0)) problems.Add("music: " + cue.name + " is a loop without a tempo or bars");
            if (cue.IsLoop && cue.chords.Length != cue.bars * 4)
                problems.Add("music: " + cue.name + " has " + cue.chords.Length + " chord(s), not one per beat (" + cue.bars * 4 + ")");
            for (int i = 0; i < cue.stems.Length; i++)
            {
                AudioClip clip = cue.stems[i];
                if (clip == null) continue;
                string path = AssetDatabase.GetAssetPath(clip);
                if (File.Exists(path)) bytes += new FileInfo(path).Length;
                if (clip.channels != 2) problems.Add("music: " + path + " has " + clip.channels + " channel(s), not 2");
                if (cue.IsLoop)
                {
                    int want = cue.ExpectedSamples(clip.frequency);
                    if (clip.samples != want)
                        problems.Add(string.Format(CultureInfo.InvariantCulture, "music: {0} is {1} samples, its {2} bars at {3} bpm are {4}: it would not loop seamlessly",
                                                   path, clip.samples, cue.bars, cue.bpm, want));
                }
                var importer = AssetImporter.GetAtPath(path) as AudioImporter;
                if (importer == null) { problems.Add("music: " + path + " is not imported as audio"); continue; }
                AudioImporterSampleSettings s = importer.defaultSampleSettings;
                if (s.loadType != LoadTypeFor(path) || s.compressionFormat != AudioCompressionFormat.Vorbis || importer.forceToMono)
                    problems.Add("music: " + path + " is imported as " + s.loadType + "/" + s.compressionFormat + (importer.forceToMono ? " mono" : "") +
                                 ", not " + LoadTypeFor(path) + "/Vorbis stereo (QuestAudioImport)");
            }
            if (cue.kind == QuestMusicKind.Layers)
            {
                int n = -1;
                foreach (AudioClip clip in cue.stems)
                    if (clip != null) { if (n < 0) n = clip.samples; else if (clip.samples != n) problems.Add("music: " + cue.name + "'s stems differ in length: they would drift apart"); }
            }
        }
        foreach (string name in QuestMusic.CueNames)
            if (!byName.ContainsKey(name)) problems.Add("music: the map plays " + name + ", which is not in " + Manifest);
        foreach (string chord in AllChords(cues))
            if (!byName.ContainsKey(QuestMusic.FlourishFor(chord))) problems.Add("music: no flourish for the chord " + chord + " (" + QuestMusic.FlourishFor(chord) + ")");
        int stages = 0;
        foreach (QuestStage stage in (QuestStage[])Enum.GetValues(typeof(QuestStage)))
        {
            string bed = QuestMusic.BedFor(stage);
            if (bed == null) { problems.Add("music: the stage " + stage + " has no bed (QuestMusic.BedFor)"); continue; }
            if (!byName.TryGetValue(bed, out QuestMusicCue c)) problems.Add("music: the stage " + stage + "'s bed " + bed + " is not in the manifest");
            else if (!c.IsLoop) problems.Add("music: the stage " + stage + "'s bed " + bed + " is not a loop");
            else stages++;
        }
        if (byName.TryGetValue("Fight", out QuestMusicCue fight))
        {
            if (string.Join(",", fight.stemNames) != string.Join(",", QuestMusic.FightStems))
                problems.Add("music: the Fight's stems are " + string.Join(",", fight.stemNames) + ", the phases set " + string.Join(",", QuestMusic.FightStems));
            foreach (string phase in new[] { "FIRE", "ARMOUR", "DIVE", "RAGE", "BREATHE" })
                if (QuestMusic.PhaseLevels(phase).Length != fight.stems.Length) problems.Add("music: the phase " + phase + " sets " + QuestMusic.PhaseLevels(phase).Length + " layer(s), the Fight has " + fight.stems.Length);
        }
        if (problems.Count == before)
            notes.Add(string.Format(CultureInfo.InvariantCulture, "music: {0} cue(s) ({1} loops exact to the sample, {2} one-shots), {3:0.0} MB; every one of {4} stage(s) has a bed; the {5} cue(s) the map plays are all there",
                                    cues.Count, loops, shots, bytes / 1048576.0, stages, QuestMusic.CueNames.Length));
    }

    private static IEnumerable<string> AllChords(List<QuestMusicCue> cues)
    {
        var seen = new HashSet<string>();
        foreach (QuestMusicCue cue in cues)
        {
            if (cue.kind != QuestMusicKind.Loop) continue;     // flourishes land on the plain loops (Act I, the gate key, ...)
            foreach (string chord in cue.chords) if (seen.Add(chord)) yield return chord;
        }
    }
}
