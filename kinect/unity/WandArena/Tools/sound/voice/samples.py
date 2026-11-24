"""Narrator voice samples for Wizard Quest: the same four lines in several Kokoro voices, raw WAVs.
Run with the venv's python: .venv/bin/python samples.py <model dir> <out dir>
"""
import sys

import soundfile as sf
from kokoro_onnx import Kokoro

LINES = [
    ("opening", "Long ago, the light of this castle was stolen. Only a wizard can bring it back."),
    ("lantern", "The hall lies in darkness. Wake the lantern with fire."),
    ("dragon", "The dragon has woken. Raise your shield, wizard, and do not falter."),
    ("dawn", "The dragon is dead. The light is free. Dawn breaks over the castle."),
]
VOICES = [  # (voice, language, speed): deep British and American men
    ("bm_george", "en-gb", 0.88), ("bm_lewis", "en-gb", 0.88), ("bm_fable", "en-gb", 0.88),
    ("am_onyx", "en-us", 0.88), ("am_fenrir", "en-us", 0.88), ("am_michael", "en-us", 0.88),
]

model_dir, out = sys.argv[1], sys.argv[2]
k = Kokoro(f"{model_dir}/kokoro-v1.0.onnx", f"{model_dir}/voices-v1.0.bin")
for voice, lang, speed in VOICES:
    for key, text in LINES:
        samples, rate = k.create(text, voice=voice, speed=speed, lang=lang)
        sf.write(f"{out}/{voice}-{key}.wav", samples, rate)
    print(voice, "done", rate)
