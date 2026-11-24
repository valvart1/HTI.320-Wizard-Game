"""What does a voice file say? Offline speech recognition (faster-whisper, tiny.en, on the CPU) to identify and check
narrator lines. ffmpeg decodes the file (16 kHz mono). Run with the venv's python: .venv/bin/python hear.py <file> ..."""
import subprocess
import sys

import numpy as np
from faster_whisper import WhisperModel

model = WhisperModel('tiny.en', device='cpu', compute_type='int8')
for path in sys.argv[1:]:
    pcm = subprocess.run(['ffmpeg', '-v', 'error', '-i', path, '-ac', '1', '-ar', '16000', '-f', 's16le', '-'],
                         capture_output=True, check=True).stdout
    audio = np.frombuffer(pcm, dtype=np.int16).astype(np.float32) / 32768.0
    segments, _ = model.transcribe(audio, beam_size=5, language='en')
    print(f'{path.rsplit("/", 1)[-1]}: {" ".join(s.text.strip() for s in segments)}')
