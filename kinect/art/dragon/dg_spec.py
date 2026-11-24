# The numbers of DESIGN.md (boss scale, metres, dragon space f/u/s) in one place:
# stations of the rest pose, the bone table, the clip contract.
import math
import numpy as np

# ---------------------------------------------------------------- trunk (DESIGN 5.2)
# f, u, half-width, half-height: tail tip -> back of the skull
SPINE = [(-4.20, 0.95, 0.035, 0.035), (-3.60, 0.98, 0.09, 0.10), (-2.95, 1.08, 0.14, 0.16), (-2.30, 1.25, 0.20, 0.23),
         (-1.65, 1.47, 0.28, 0.32), (-1.00, 1.70, 0.37, 0.41), (-0.40, 1.88, 0.46, 0.49), (0.10, 1.98, 0.52, 0.54),
         (0.70, 2.08, 0.50, 0.50), (1.40, 2.05, 0.74, 0.86), (1.90, 2.22, 0.62, 0.72), (2.30, 2.45, 0.46, 0.52),
         (2.70, 2.85, 0.37, 0.42), (3.02, 3.25, 0.33, 0.36), (3.30, 3.62, 0.31, 0.33), (3.55, 3.85, 0.30, 0.29)]
# cross-section shaping per station: spine ridge (m), keel (m), taper (+ = wider above), flat belly (0..1)
SPINE_SHAPE = [(0.00, 0.00, -0.10, 0.00), (0.015, 0.00, -0.15, 0.10), (0.025, 0.00, -0.18, 0.20), (0.035, 0.00, -0.18, 0.25),
               (0.045, 0.00, -0.15, 0.25), (0.055, 0.00, -0.10, 0.25), (0.06, 0.00, -0.04, 0.20), (0.06, 0.00, 0.02, 0.15),
               (0.05, 0.02, 0.06, 0.15), (0.07, 0.15, 0.24, 0.00), (0.06, 0.11, 0.20, 0.00), (0.05, 0.04, 0.10, 0.05),
               (0.04, 0.00, 0.03, 0.12), (0.04, 0.00, 0.00, 0.12), (0.035, 0.00, 0.00, 0.12), (0.03, 0.00, 0.00, 0.10)]
# rings per station interval (15 intervals)
TRUNK_RINGS = [4, 5, 5, 5, 5, 5, 5, 6, 7, 6, 6, 6, 6, 5, 5]
TRUNK_AROUND = 28
TAIL_ROOT_STATION = 6            # the trunk's UV island is split here (tail | torso + neck)

# ---------------------------------------------------------------- head (DESIGN 5.3)
OCC = (3.55, 3.85)               # back of the skull
HEAD_PITCH = -20.0               # degrees, rest pose
# d, half-width, above the axis, below the axis (to the mouth line)
HEAD = [(-0.12, 0.21, 0.16, 0.15), (0.00, 0.30, 0.24, 0.20), (0.22, 0.40, 0.30, 0.20), (0.50, 0.37, 0.27, 0.16),
        (0.72, 0.28, 0.21, 0.13), (1.00, 0.22, 0.165, 0.10), (1.25, 0.175, 0.14, 0.088), (1.40, 0.105, 0.088, 0.062),
        (1.45, 0.045, 0.04, 0.03)]
JAW_HINGE = (0.18, -0.20)        # d, y in head space
JAW_W = [(0.04, 0.30), (0.18, 0.36), (0.50, 0.325), (0.95, 0.20), (1.28, 0.13), (1.38, 0.05)]
JAW_D = [(0.04, 0.14), (0.18, 0.16), (0.50, 0.125), (0.95, 0.09), (1.28, 0.065), (1.38, 0.035)]
EYE = (0.62, 0.10, 0.285)        # d, y, x
EYE_R = 0.068
EYE_YAW = 22.0                   # degrees outward from the head axis: both eyes look at the player

# ---------------------------------------------------------------- legs (left)
# f, u, s, radius. The first two rows round the thigh off inside the body.
LEG = [(0.00, 2.14, 0.40, 0.22), (0.04, 2.00, 0.47, 0.38), (0.10, 1.80, 0.55, 0.44), (0.38, 1.42, 0.70, 0.42),
       (0.72, 0.98, 0.80, 0.27), (0.30, 0.78, 0.78, 0.245), (-0.28, 0.50, 0.76, 0.16), (-0.08, 0.27, 0.78, 0.14),
       (0.12, 0.10, 0.80, 0.10)]
HIP = (0.10, 1.80, 0.55)
KNEE = (0.72, 0.98, 0.80)
ANKLE = (-0.28, 0.50, 0.76)
BALL = (0.12, 0.10, 0.80)
TOES = [(-30.0, 0.68), (0.0, 0.80), (30.0, 0.68), (180.0, 0.32)]    # yaw (deg, + = outward), length
CLAW = 0.30

# ---------------------------------------------------------------- wings (left)
SHOULDER = (1.45, 2.70, 0.70)
ELBOW = (1.20, 2.90, 2.15)
WRIST = (1.95, 3.00, 3.80)
F1 = (1.05, 2.90, 7.00)
F2 = (-1.10, 2.72, 5.65)
F3 = (-1.45, 2.58, 3.90)
FLANK_SH = (1.20, 2.25, 0.70)
FLANK_HIP = (-0.30, 2.00, 0.45)
TAILROOT = (-0.90, 1.75, 0.33)
FINGER_SPLIT = (0.40, 0.72)      # joints of the three finger segments

# ---------------------------------------------------------------- ward plates
PLATE_C = (2.12, 1.70)
PLATE_TILT = -50.0               # the normal, degrees below horizontal
PLATE_R = 0.26
PLATE_ROWS = [(0.42, (-0.48, 0.0, 0.48)), (0.0, (-0.24, 0.24)), (-0.42, (0.0,))]   # player's left = dragon's right = -x

# ---------------------------------------------------------------- the crest: dorsal spikes that can be laid flat
CREST_HEAD = (1.80, 3.00)        # bone head, on the back above the breast
CREST_F = (0.75, 1.05, 2.45, 2.75)   # rest f: no effect before / full from / full to / no effect after
CREST_SIZE = 0.46                # a spike this long (or longer) follows the bone fully at its tip
CREST_FLAT = (-0.20, -0.33)      # tip displacement (f, u) in chest space that lays such a spike flat

# ---------------------------------------------------------------- bones: name, parent, head (f,u,s), tail (f,u,s)
def _bones():
    B = []

    def add(name, parent, head, tail):
        B.append((name, parent, tuple(float(x) for x in head), tuple(float(x) for x in tail)))

    add('Root', None, (0, 0, 0), (0.40, 0, 0))
    add('Hips', 'Root', (0.10, 1.98, 0), (0.55, 2.06, 0))
    add('Spine1', 'Hips', (0.55, 2.06, 0), (1.00, 2.07, 0))
    add('Spine2', 'Spine1', (1.00, 2.07, 0), (1.45, 2.06, 0))
    add('Chest', 'Spine2', (1.45, 2.06, 0), (2.30, 2.45, 0))
    add('Ribs', 'Chest', (1.40, 1.75, 0), (1.40, 1.45, 0))
    # the dorsal spikes over the shoulders hang on this leaf: moved back and down it lays them flat (the prone pose)
    add('Crest', 'Chest', CREST_HEAD + (0,), (CREST_HEAD[0] - 0.22, CREST_HEAD[1] + 0.26, 0))
    neck = [(2.30, 2.45), (2.58, 2.73), (2.84, 3.02), (3.08, 3.33), (3.32, 3.63), (3.55, 3.85)]
    for i in range(5):
        add('Neck%d' % (i + 1), 'Chest' if i == 0 else 'Neck%d' % i, neck[i] + (0,), neck[i + 1] + (0,))
    add('Throat', 'Neck2', (2.75, 2.55, 0), (2.90, 2.40, 0))
    hp = math.radians(HEAD_PITCH)
    add('Head', 'Neck5', (3.55, 3.85, 0), (3.55 + 0.6 * math.cos(hp), 3.85 + 0.6 * math.sin(hp), 0))
    add('Jaw', 'Head', (3.65, 3.60, 0), (3.65 + 0.6 * math.cos(hp), 3.60 + 0.6 * math.sin(hp), 0))
    tail = [(-0.30, 1.90), (-0.85, 1.75), (-1.40, 1.56), (-1.95, 1.37), (-2.50, 1.19), (-3.05, 1.07), (-3.55, 0.99),
            (-3.90, 0.96), (-4.20, 0.95)]
    for i in range(8):
        add('Tail%d' % (i + 1), 'Hips' if i == 0 else 'Tail%d' % i, tail[i] + (0,), tail[i + 1] + (0,))
    for sg, sfx in ((1, '_L'), (-1, '_R')):
        def m(p):
            return (p[0], p[1], sg * p[2])
        add('Thigh' + sfx, 'Hips', m(HIP), m(KNEE))
        add('Shin' + sfx, 'Thigh' + sfx, m(KNEE), m(ANKLE))
        add('Foot' + sfx, 'Shin' + sfx, m(ANKLE), m(BALL))
        add('Toes' + sfx, 'Foot' + sfx, m(BALL), m((0.62, 0.10, 0.80)))
        add('WingShoulder' + sfx, 'Chest', m((1.35, 2.55, 0.30)), m(SHOULDER))
        add('WingArm' + sfx, 'WingShoulder' + sfx, m(SHOULDER), m(ELBOW))
        add('WingForearm' + sfx, 'WingArm' + sfx, m(ELBOW), m(WRIST))
        w = np.array(WRIST)
        mid = w + (np.array(F2) - w) * 0.10
        add('WingHand' + sfx, 'WingForearm' + sfx, m(WRIST), m(tuple(mid)))
        add('WingThumb' + sfx, 'WingHand' + sfx, m(WRIST), m((WRIST[0] + 0.30, WRIST[1] - 0.03, WRIST[2] + 0.05)))
        for fi, tip in ((1, F1), (2, F2), (3, F3)):
            t = np.array(tip)
            cuts = [0.0, FINGER_SPLIT[0], FINGER_SPLIT[1], 1.0]
            for si, seg in enumerate('abc'):
                h = w + (t - w) * cuts[si]
                tl = w + (t - w) * cuts[si + 1]
                par = 'WingHand' + sfx if si == 0 else 'WingF%d%s%s' % (fi, 'abc'[si - 1], sfx)
                add('WingF%d%s%s' % (fi, seg, sfx), par, m(tuple(h)), m(tuple(tl)))
    return B


BONES = _bones()
BONE_NAMES = [b[0] for b in BONES]
assert len(BONES) == 59, len(BONES)

SPINE_CHAIN = ['Tail8', 'Tail7', 'Tail6', 'Tail5', 'Tail4', 'Tail3', 'Tail2', 'Tail1', 'Hips', 'Spine1', 'Spine2',
               'Chest', 'Neck1', 'Neck2', 'Neck3', 'Neck4', 'Neck5', 'Head']

# ---------------------------------------------------------------- clips: name -> (frames, loop)
# name, frames at 30 fps, loop. The times the game reads (seconds) are in CLIP_KEYS; both go into Dragon.clips.json.
CLIPS = [('Idle', 120, True), ('Hover', 36, True), ('TakeOff', 60, False), ('Land', 60, False),
         ('FireBreath', 120, False), ('FireballShot', 42, False), ('Roar', 90, False), ('GetHit', 30, False),
         ('Stunned', 90, True), ('Dive', 30, True), ('Crash', 72, False), ('Death', 108, False), ('Downed', 90, True),
         # polish (23 Nov), extras after Downed: forward flight, a glide, and two mirrored variants on their originals' timing
         ('Fly', 30, True), ('Glide', 75, True), ('GetHitB', 30, False), ('FireBreathB', 120, False)]
CONTRACT = [c[0] for c in CLIPS[:12]]
GROUND_CLIPS = ['Idle', 'FireBreath', 'FireballShot', 'Roar', 'GetHit', 'Stunned', 'GetHitB', 'FireBreathB']
# the clips the game plays only in the air: they may reach under Root's ground plane (gate H6)
AIR_ONLY = ['Dive', 'Fly', 'Glide']
# a mirrored variant and the clip it mirrors: the same length, loop flag and key times
VARIANTS = {'GetHitB': 'GetHit', 'FireBreathB': 'FireBreath'}
CLIP_KEYS = {
    'Idle': {},
    'Hover': {'downstrokeEndsAt': 0.47},
    'TakeOff': {'airborneAt': 0.85},
    'Land': {'touchdownAt': 1.0},
    'FireBreath': {'inhaleFrom': 0.0, 'inhaleTo': 1.0, 'fireFrom': 1.2, 'fireTo': 3.2},
    'FireballShot': {'launchAt': 0.55},
    'Roar': {'roarFrom': 0.6, 'roarTo': 2.3},
    'GetHit': {'impactAt': 0.0, 'recoilAt': 0.13},
    'Stunned': {},
    'Dive': {},
    'Crash': {'impactAt': 0.5, 'restAt': 1.9},
    'Death': {'portcullisAt': 0.0, 'headDownAt': 2.3, 'stillFrom': 3.1},
    'Downed': {'heaveFrom': 0.3, 'heavePeakAt': 1.5, 'sagAt': 1.95, 'restFrom': 2.5},
    'Fly': {'downstrokeEndsAt': 0.4},
    'Glide': {},
}
for _b, _a in VARIANTS.items():
    CLIP_KEYS[_b] = dict(CLIP_KEYS[_a])

# ---------------------------------------------------------------- the portcullis (game spec 5.4, 6.5, 6.8)
PORTCULLIS_F = 1.9               # the arch's plane crosses the prone dragon this far in front of Root
SHOULDER_BAND = (1.4, 2.4)       # the band of f the game measures
RAIL_HEIGHT = 2.2                # the rail's rest height above the floor
RAIL_SLACK = 0.15                # the top of the shoulders may be this far under the rail, not more
PLAYER_EYE = 1.6
STUN_VIEW = (10.0, 12.5)         # distances from which the plates must be visible in Stunned
