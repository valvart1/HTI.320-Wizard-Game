"""One narrator line with Kokoro: .venv/bin/python say.py <model dir> <voice> <lang> <speed> <out.wav> <text>"""
import sys

import soundfile as sf
from kokoro_onnx import Kokoro

model_dir, voice, lang, speed, out, text = sys.argv[1], sys.argv[2], sys.argv[3], float(sys.argv[4]), sys.argv[5], sys.argv[6]
k = Kokoro(f"{model_dir}/kokoro-v1.0.onnx", f"{model_dir}/voices-v1.0.bin")
samples, rate = k.create(text, voice=voice, speed=speed, lang=lang)
sf.write(out, samples, rate)
print(out, round(len(samples) / rate, 2), "s")
