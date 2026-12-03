# usage: python3 -I preview.py OUTDIR  -> dragon-sounds-preview.mp3/.txt (designed) and dragon-sounds-before.mp3/.txt (synthesised)
import sys, os, subprocess
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
from dsp import ff, tmp, duration, OUT, ROOT, SR
SYN = os.path.join(ROOT, "synth")
outdir = sys.argv[1]
# (moment in the game, designed file, synthesised file, the pitch the game plays the synthesised one at, repeat)
ORDER = [
    ("young dragon lands in the corridor: screech", "YoungScreech1", "Screech", 1.0, 1),
    ("young dragon: wingbeat", "YoungWing1", "Wingbeat", 1.0, 1),
    ("young dragon: fireball launch (whoosh)", "YoungFireball", "FireballLaunch", 1.0, 1),
    ("young dragon: fireball in flight (loop, 2 rounds)", "FireballRoarLoop", "FireballRoar", 1.0, 2),
    ("young dragon: second screech", "YoungScreech2", "Screech", 1.0, 1),
    ("young dragon flees: wingbeat", "YoungWing2", "Wingbeat", 0.85, 1),
    ("young dragon flees: wingbeat", "YoungWing3", "Wingbeat", 1.0, 1),
    ("big dragon arrives: roar out of the dark sky", "BossRoar1", "BossRoar", 0.92, 1),
    ("big dragon lands: wing stroke", "BossWing1", "WingGust", 0.85, 1),
    ("big dragon lands: the landing thud", "BossLand", "Crash", 1.5, 1),
    ("big dragon roars after landing", "BossRoar2", "BossRoar", 1.0, 1),
    ("wind-up: the inhale before the breath", "BossInhale", "FireballCharge", 0.7, 1),
    ("the breath bursts out", "BreathIgnite", "BreathIgnite", 1.0, 1),
    ("the breath streams (loop, 2 rounds)", "BreathRoarLoop", "BreathRoar", 1.0, 2),
    ("Shield: the fire turned back", "FireTurnedBack", "FireTurnedBack", 1.0, 1),
    ("it chokes: cough of smoke", "Cough", "Cough", 0.9, 1),
    ("armour phase: snarl", "BossSnarl", "Screech", 0.5, 1),
    ("plates shatter: rage roar", "BossRoarRage", "BossRoar", 1.18, 1),
    ("plates shatter: shriek (plays with the rage roar; also the dive's scream)", "BossShriek", "Screech", 0.6, 1),
    ("take-off: wing stroke", "BossWing2", "WingGust", 0.9, 1),
    ("circling: wingbeat", "BossWing3", "WingGust", 0.95, 1),
    ("circling: wingbeat", "BossWing4", "WingGust", 0.95, 1),
    ("the dive: it banks and screams", "BossShriek", "Screech", 0.55, 1),
    ("the dive: rush of air (loop, 2 rounds)", "DiveRushLoop", "DiveRush", 1.0, 2),
    ("Ignite in its eyes: pained shriek", "EyeFlare", "EyeFlare", 1.0, 1),
    ("it crashes into the gatehouse", "BossCrash", "Crash", 1.0, 1),
    ("pinned: it heaves", "Heave", "Heave", 1.0, 1),
    ("its last breath", "LastBreath", "LastBreath", 1.0, 1),
]

def render(kind):
    parts, lines, t, seen = [], [], 0.0, set()
    for label, new, old, pitch, rep in ORDER:
        if kind == "preview":
            if new in seen: continue
            seen.add(new)
            f = os.path.join(OUT, new + ".wav"); filt = "anull"; name = new + ".wav"
        else:
            f = os.path.join(SYN, old + ".wav"); name = "%s (synth%s)" % (old, "" if pitch == 1 else ", pitch %.2f" % pitch)
            filt = "asetrate=%d,aresample=%d" % (round(SR * pitch), SR) if pitch != 1 else "anull"
        p = tmp("P")
        loop = ",aloop=loop=%d:size=%d" % (rep - 1, int(duration(f) * SR)) if rep > 1 else ""
        ff(["-i", f, "-af", filt + loop + ",apad=pad_dur=1.0", "-ac", "1", "-ar", str(SR), "-c:a", "pcm_f32le", p])
        d = duration(p)
        lines.append("%6.2f s  %-24s %s" % (t, name if kind == "before" else new, label))
        parts.append(p); t += d
    lst = tmp("list").replace(".wav", ".txt")
    open(lst, "w").write("".join("file '%s'\n" % p for p in parts))
    mp3 = os.path.join(outdir, "dragon-sounds-%s.mp3" % kind)
    ff(["-f", "concat", "-safe", "0", "-i", lst, "-ac", "2", "-c:a", "libmp3lame", "-b:a", "192k", mp3])
    head = ("Wizard Quest: the dragons' sounds, %s, in the order they play in the game (the young dragon in the corridor, then the big\n"
            "dragon's fight), 1 s of silence between them. %s\nTotal %.1f s.\n\n" % (
            "the new designed sounds (from recordings)" if kind == "preview" else "today's synthesised sounds (rendered from QuestSynth, at the pitch the game plays them)",
            "Files: Assets/Quest/Audio/Dragon/Resources/QuestDragon/<name>.wav; loops are played for two rounds." if kind == "preview" else "The landing thud is the synthesised Crash at 1.5x as the game layers it.", t))
    open(os.path.join(outdir, "dragon-sounds-%s.txt" % kind), "w").write(head + "\n".join(lines) + "\n")
    print(mp3, "%.1f s" % t)

render("preview"); render("before")
