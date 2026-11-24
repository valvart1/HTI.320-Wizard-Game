# Sound and music tools

The scripts that made Wizard Quest's designed sounds, footsteps, music demos and narrator lines. They are kept here so
every sound can be made again or changed. None of them runs in the game; the game uses what they produce (WAV files
under `Assets/Quest/Audio/`, or C# synthesis that copies their arithmetic). Large inputs (recordings, the soundfont,
the voice model) are not in the repository: where to get them is listed below.

Run Python scripts with `python3 -I` (isolated mode) and pass input folders as arguments. Downloads go in folders of
their own, never next to these scripts.

## `dragon/`: the dragons' designed sounds

The WAVs in `Assets/Quest/Audio/Dragon/Resources/QuestDragon/` (roars, wings, fire, the young dragon's screeches)
are layered, pitched and filtered public-domain and CC0 recordings. Sources, with links: `CREDITS.md`, "The dragons'
sounds".

- `design.py`: the first set (all the sounds); `design_orig.py` is its earlier state, kept for reference.
- `young.py` (and the earlier `young_v3.py`): the young dragon's screeches, rebuilt from the big dragon's recordings
  pitched up (bison, grizzly) with growl pulses, a rasp and the alligator hiss; no bird calls.
- `boss.py`: the big dragon's roars, rage, shriek, snarl and last breath, re-rendered with a release after the
  compressor so each call ends when the jaw closes.
- `npfx.py`, `layertest.py`: helpers and layer experiments. `dsp.py`: the DSP building blocks (filters, pitch,
  convolution with the rooms' impulse responses), `loud.py`/`env.py`/`events.py`/`mseries.py`: levels and envelopes,
  `commons.py`/`cdl.py`/`wikitext.py`: fetching the sources' pages and files, `preview.py`/`overview.sh`/`specs.sh`:
  listening sheets and spectrograms.
- Layout the scripts expect: this folder's parent holds `work/src/` (mono 44.1 kHz copies of the downloads),
  `work/tmp/`, `work/ir/` and `out/` (see the top of `dsp.py`). Copy the folder somewhere to work in it.

## `steps/`: the footsteps

The game synthesises its footsteps in C# (`Assets/Quest/Scripts/Fx/QuestSynth.Steps.cs`, `SynthStep`); this is the
same design in Python, used to tune it against real recordings.

- `synth_step.py <out dir>`: six stone and three wood steps (heel, toe, scuff, grit; a stone hall's echo; on wood the
  plank's three low modes) as WAV.
- `make_steps.py <fantozzi flac dir> <kdd dir> <out dir>`: the recorded alternative (CC0: CREDITS.md "Footsteps"),
  cleaned and levelled; the game uses them only with `-quest-recorded-steps`.
- `compare_walks.py <steps-out dir>`: equally loud walks of the old, new and recorded steps, to compare.

## `music/`: the music

Written note by note as General MIDI and rendered with FluidSynth and the MuseScore General soundfont (MIT licence;
its notice is in `Assets/Quest/CREDITS.md`, "The music"). Style B "mystical" (harp, celesta, flute, solo cello, slow
strings, voices); the orchestra (horns, low brass, choir, timpani, taiko) only for the dragons and the dawn.

- `compose.py <out dir>`: the main theme in three styles (A dark orchestral, B mystical: the chosen style, C epic) and
  the shared material (the theme, the bridge, chords, the MIDI writer and helpers).
- `act12.py <out dir>` (+ `act12-notes.md`, the scene map) and `fight.py <out dir>`: the linear mockups of Acts I-II
  and of the fight and the dawn, timed to recorded runs (seconds, from their events).
- `render.sh [file.mid ...]`: renders a mockup to MP3 at -16 LUFS (`PRELIMIT=1` for cues with orchestral hits); the
  celesta and glockenspiel are rendered as a separate stem and filtered (their metallic ring read as a cymbal).
- `cues.py <out dir> [--sf <sf2>] [--only A,B] [--wav <dir>]`: **the game's music** (QuestMusic): every cue rendered
  from the same material, written to `<out dir>` = `Assets/Quest/Audio/Music/` as OGG (oggenc, q4 for loops, q5 for
  one-shots) in `Loops/` (long beds: streamed), `Layers/` (the fight's synced stems, compressed in memory),
  `Stingers/` (one-shots), plus `QuestMusicCues.txt` (name, kind, tempo, bars, stems, the chord on each beat), which
  `QuestMusicBuilder` reads. A loop is written three times with the same random numbers and rendered once; the middle
  pass is cut out (bars x 4 x 60 / bpm seconds: at 60, 64, 75, 96 and 100 bpm a whole number of milliseconds and of
  FluidSynth's 64-sample blocks, so every pass renders alike), so it is seamless with its reverb; the script prints,
  per loop, its length in samples and how far the loop's start differs from what the render played after its end
  (about -140 dB: the same). Each cue is set to its own loudness (from -28 LUFS for the cave to -14 for the fight with
  every layer); a layered cue's stems share one gain. Every docstring says whether the cue is NEW (written for the
  game) or ADAPTED (from the mockups). Needs `numpy` and `scipy` (e.g. `uv venv venv && uv pip install --python
  venv/bin/python numpy scipy`), `brew install fluid-synth vorbis-tools`, and the soundfont at
  `../downloads/musescore-general/MuseScore_General.sf2` relative to the scripts (or `--sf`), from
  https://ftp.osuosl.org/pub/musescore/soundfont/MuseScore_General/ (MuseScore_General.sf2, ~215 MB).
  After a change: run it, then the self test (QuestMusicBuilder.SelfTest checks the lengths and the import).

## `voice/`: the narrator

An open-source voice model, Kokoro (Apache 2.0), voice `am_onyx`, then a dark treatment: about two semitones lower,
more low end, a darker top, light compression and a stone hall's echo.

- Setup: `brew install uv`, then in this folder `uv venv -p 3.12 .venv && uv pip install --python .venv/bin/python
  kokoro-onnx soundfile`; the model files `kokoro-v1.0.onnx` and `voices-v1.0.bin` from
  https://github.com/thewh1teagle/kokoro-onnx/releases (model-files-v1.0), in a folder of their own.
- `narration.txt`: the script (twelve lines; the narrator guides and sets the mood, he never solves anything).
- `say.py <model dir> <voice> <lang> <speed> <out.wav> <text>`: one line. `samples.py`: the voice audition.
- `make_ir.py <out.wav>`: the stone hall's impulse response. `process.sh`: the dark treatment of `raw/*.wav`.
- `mix_preview.py`: a recorded run + the music + the narrator, each placed by the run's own `[Quest]` events.

## `ambience-harness/`: quick renders of the synthesised sounds

Compiles `QuestSynth.cs` and `QuestSynth.World.cs` with Unity's bundled Mono against a small stub of UnityEngine and
writes chosen clips as WAV in seconds, without a Unity run: `render.sh <folder with the two files> <out dir>
FireLoop CaveDrone ...`. (For the full set inside Unity: `-executeMethod QuestAudioImport.RenderSynth`.)
