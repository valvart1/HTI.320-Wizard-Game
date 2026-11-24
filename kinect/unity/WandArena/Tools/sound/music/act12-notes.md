# Acts I-II music (A12): notes

Linear mockup of the adaptive score for 0-113.8 s of `steps-out/medium-newsteps.mp4` (times from
`medium-newsteps-events.txt`; video time = event time). `act12.py` writes `A12-acts-1-2.mid` and the stems
`stems/A12-acts-1-2.{bell,rest}.mid` (bell = channels 2 celesta, 5 glockenspiel). Song at 60 bpm = seconds; every
section keeps its own tempo. Style B palette; the young dragon adds celli tremolo, taiko, timpani, low brass, horns.

Build: `python3 -I act12.py . && PRELIMIT=1 ./render.sh A12-acts-1-2.mid`

## Scene map (event times used)
| time (s) | event | music |
|---|---|---|
| 0.3-5.65 | dark hall | basses D2 + low strings D-A-D (soft, swelling in), solo cello sighs A-Bb-A, four soft high harp notes ("harmonics") |
| 5.649 | Ignite, done Lantern | harp gliss on Dm9 + glock D6; celesta sings the THEME head (D A G F, E D C); the warm strings swell; Act I loop starts |
| 5.65-45.65 | Act I loop, 66 bpm, 8 bars: Dm9, C, Bbmaj7 F/A, Gm7 Asus A, Dm, Bbmaj7, Gm9 C, Asus A | strings, harp eighths, pizz basses |
| 12.9-20.2 | code door / walk | flute long notes D C Bb A |
| 15.325 | done CodeDoor (on F/A) | gliss F major, celesta A C F, glock |
| 20.2-34.7 | chasm | solo cello sings THEME's second half (D C Bb A, G A F, Bb A G E, D C#); harp in quarters; basses |
| 29.535 | done Chasm, plank placed (on C) | gliss C major, celesta G C E |
| 34.7-42.0 | walk to the barrier | flute plays the BRIDGE's first half (C A F, E D C) |
| 37.3-42.67 | barrier | high violin tremolo A-E grows; cut when it breaks |
| 42.668 | done Barrier (on Bbmaj7) | gliss Bbmaj7, celesta D F A Bb A (THEME bar 3) |
| 44.6-48.0 | walk to the corridor | loop fades; celli tremolo D-A creeps in, a soft timpani roll, harp D2 then Eb2 |
| 48.03-52.6 | young dragon arrives (92 bpm) | DRAGON motif D Eb A: trombone + basses, horns an octave up; taiko heartbeat; harp "music box" A D Eb D; celesta pings |
| 53.5-55.43 | wind-up 1 / fireball / Shield | duck (CC11 -24), harp and taiko rest; voices hold A-D with an Eb rub |
| 56.035 | fireball hits it | small hit: timpani, taiko, trombone/basses, horn fifth |
| 56.97-59.3 | step 2/2 | motif again, quicker; taiko every beat; celli add D3 |
| 59.47-60.90 | wind-up 2 / Shield (done CorridorDragon) | duck; the motif's A held under it |
| 61.503 | hit | larger hit + one concert cymbal |
| 62.413 | it flees | release: tremolo fades, F major in strings and voices, gliss + celesta F C A, glock |
| 64.93-71.47 | walk to the sanctum (73.5 bpm) | Bbmaj7 / Gm7 Asus, harp, pizz, flute finishes the BRIDGE (D C Bb A, G A) |
| 71.47-76.84 | crystal stage | build on Asus7: strings 50->106, violins + voices swell, accelerating harp, timpani roll on A, reverse cymbal peaking at the cast |
| 76.835 | Restoration | bloom: THEME head at 84 bpm in the B arrangement (celesta + flute), Dm9 / Bbmaj7 / A, harp sweep + 16ths, voices and violin halo, timpani, soft cymbal, glock |
| 80.868-86.4 | the vision -> act 1 ends 83.868 | voices hold Dm -> Ebmaj7 -> Asus (flute keeps D); DRAGON motif D Eb A creeps in basses + trombone + low harp; left open on A |
| 85.868-100.93 | Act II climb (95.6 bpm, 6 bars) | bass rises D E F G A Bb C (-> D): pizz basses + harp rising arpeggios from bar 1, strings bar 2, flute countermelody bars 3-6 ending with THEME's cadence Bb A G E -> D, cello + violins bar 4, voices bar 5, timpani; roll + soft reverse cymbal into 100.93 |
| 100.93-110.96 | gate key | lighter: violin pizz on tiptoe, harp bass notes, celesta "questions" (D A G F E; D F A Bb A; G Bb D E rising as the key floats at 106.27; E D E A D C#) |
| 110.959 | done GateKey, the gate opens | C# resolves to D major: gliss, celesta D / A / F#, glock A6, strings + voices; everything faded by 112.8 |
| 113.80 | | F-dragon-fight.mp3 starts (its 0 = 6.314 s before the big dragon's "dragon Arriving" at 120.114) |

## Lessons applied
- No retriggered cymbals/snares: 2 single concert-cymbal hits (61.5, 76.8), 2 reverse-cymbal swells (76.8, 100.9),
  timpani rolls via troll() at 0.10-0.12 s steps.
- Celesta and glock on the bell stem, celesta vel <= 72, reverb 40.
- Horns only on the slow DRAGON motif line and two short stabs, never doubling a fast melody.

## Measurements
- Raw render: I -33.1 LUFS, sample peak -16.6 dBFS -> peak-to-loudness 16.5 dB. render.sh's linear loudnorm can't
  reach -16 LUFS at TP -1.5 with that, so it falls back to loudnorm's dynamic mode, which lifted the Act I loop by up
  to ~6 dB relative to the crystal. Added an opt-in `PRELIMIT=1` to render.sh (default behaviour unchanged): linear
  gain to -16 LUFS + lookahead limiter at -3 dBFS (latency compensated) before the two-pass loudnorm, which then stays
  linear. Original render.sh kept as act12tmp/render.sh.orig.
- Final out/A12-acts-1-2.mp3: 113.6 s, I -16.2 LUFS, LRA 9.9 LU, peak -2.8 dBFS, no clipping; time-aligned with the
  raw render (0.0 ms lag at 5 s and 110.5 s).
- Short-term loudness (3 s): dark hall -24, loop -18..-22, chasm -16..-18, transition -22, young dragon -12.6..-14
  (duck -23), walk -18, build -19 -> bloom -11.0 (the cue's peak), vision -15..-17, climb -21 -> -12.5, gate key
  -22..-24, then silence.
- out/full-run-music.mp3: A12 x0.75 (-2.5 dB, so Act I sits under the fight) + F-dragon-fight.mp3 at 113.80 s;
  205.1 s, I -17.9 LUFS, peak -1.7 dBFS.
- out/full-run-music-preview.mp4: game + music x0.38, sidechain-ducked by the game (threshold 0.05, ratio 3,
  attack 15, release 400), loudnorm -16 (TP -2.5). Music before ducking ~5.3 dB under the game (-26.3 vs -21.0 LUFS),
  after ducking ~7.8 dB under. Video 2-pass 430 kb/s (crf 28 gave 18.5 MB); 14.4 MB, 960x540, 203.4 s, I -15.9 LUFS,
  peak -1.4 dBFS.

## Open
- voice/mix_preview.py mixes A12 and the fight at equal gain; to match full-run-music.mp3, scale A12 by 0.75.
- The first duck (53.3-55.4) drops the music ~10 dB for 2 s (by design; `duck(depth=...)` to make it shallower).
- The game's first 3 s are digital silence; the music's drone starts at 0.3 s.
