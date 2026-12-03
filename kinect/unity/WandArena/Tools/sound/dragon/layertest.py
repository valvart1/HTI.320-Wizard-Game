import sys, os
sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import young as Y
from dsp import *
L = {
 "snap": layer(Y.BISON2, 9.64, 0.9, semis=4, gain=0, hp=120),
 "growl": layer(Y.BISON2, 6.18, 1.12, semis=4, tempo=0.85, gain=-1, hp=120),
 "growl2": layer(Y.BISON, 1.62, 1.15, semis=5, tempo=0.85, gain=-2, hp=140),
 "bawl": layer(Y.GRIZ, 16.4, 2.0, semis=4, gain=-5, hp=150),
 "breath": layer(Y.GRIZ, 89.05, 1.3, semis=3, gain=-9, hp=400),
 "cry": Y.screech_layer(Y.ELK1, 2.9, 1.3, -6, 21, 0),
 "snarl2": layer(Y.GRIZ, 64.52, 1.6, semis=3, gain=0, hp=150),
 "bawl2": layer(Y.GRIZ, 66.4, 1.7, semis=4, gain=-4, hp=150),
 "growl3": layer(Y.BISON2, 26.3, 1.5, semis=4, gain=-5, hp=120),
}
os.makedirs(os.path.join(ROOT, "out", "layers"), exist_ok=True)
for k, p in L.items():
    q = os.path.join(ROOT, "out", "layers", k + ".wav")
    ff(["-i", p, "-af", "aresample=44100:osf=s16", "-c:a", "pcm_s16le", q])
