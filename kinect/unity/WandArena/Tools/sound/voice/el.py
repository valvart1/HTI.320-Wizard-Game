"""ElevenLabs text to speech for the narrator, standard library only. The API key is read from
~/.config/elevenlabs/key (one line, readable only by its owner) and never printed or written anywhere else.
  python3 -I el.py voices                          -> the account's voices (male ones first): id, name, accent, age, description
  python3 -I el.py say <voice_id> <out.mp3> <text> [model]   -> one line as MP3 (44.1 kHz, 128 kb/s)
"""
import json
import os
import stat
import sys
import urllib.error
import urllib.request

API = 'https://api.elevenlabs.io/v1'
KEY_FILE = os.path.expanduser('~/.config/elevenlabs/key')


def key():
    st = os.stat(KEY_FILE)
    if st.st_mode & (stat.S_IRGRP | stat.S_IROTH):
        sys.exit(f'{KEY_FILE} is readable by others: chmod 600 it first')
    k = open(KEY_FILE).read().strip()
    if not k:
        sys.exit(f'{KEY_FILE} is empty')
    return k


def call(path, body=None, accept='application/json'):
    req = urllib.request.Request(API + path, data=None if body is None else json.dumps(body).encode(),
                                 headers={'xi-api-key': key(), 'Accept': accept, 'Content-Type': 'application/json'},
                                 method='GET' if body is None else 'POST')
    try:
        with urllib.request.urlopen(req, timeout=90) as r:
            return r.read()
    except urllib.error.HTTPError as e:
        detail = e.read().decode(errors='replace')[:400]
        sys.exit(f'ElevenLabs {e.code}: {detail}')


if __name__ == '__main__':
    if sys.argv[1:2] == ['voices']:
        voices = json.loads(call('/voices'))['voices']
        voices.sort(key=lambda v: (v.get('labels', {}).get('gender') != 'male', v.get('name', '')))
        for v in voices:
            lab = v.get('labels', {}) or {}
            print(f"{v['voice_id']}  {v.get('name', ''):22s} {lab.get('gender', ''):7s} {lab.get('accent', ''):12s} "
                  f"{lab.get('age', ''):12s} {lab.get('description', '') or lab.get('descriptive', '')} {lab.get('use_case', '')} [{v.get('category', '')}]")
    elif sys.argv[1:2] == ['say'] and len(sys.argv) >= 5:
        voice, out, text = sys.argv[2], sys.argv[3], sys.argv[4]
        model = sys.argv[5] if len(sys.argv) > 5 else 'eleven_multilingual_v2'
        audio = call(f'/text-to-speech/{voice}?output_format=mp3_44100_128',
                     {'text': text, 'model_id': model,
                      'voice_settings': {'stability': 0.5, 'similarity_boost': 0.8, 'style': 0.25, 'use_speaker_boost': True}},
                     accept='audio/mpeg')
        open(out, 'wb').write(audio)
        print(out, len(audio), 'bytes')
    else:
        sys.exit(__doc__)
