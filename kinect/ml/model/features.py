"""Stroke features for the trained spell classifier.

THIS FILE AND kinect/src/Wand.Gestures/Ml/StrokeFeatures.cs MUST COMPUTE THE SAME NUMBERS.
If you change a feature here, change it there too (and the other way round), retrain, and run the
C# test MlStrokeClassifierTests (it compares both on every stroke of the dataset).

A stroke is what the bridge's Segmenter hands to the classifier (GestureSegment): the wand tip
positions (game space, meters: +x right, +y up, +z toward the screen, origin = centre between the
shoulders) and their times (seconds). `segment_from_frames` rebuilds exactly that from the dataset's
frames.

The features (FEATURE_NAMES lists them in order):
  - where the stroke starts and ends, and how far it went (meters, NOT normalised: an arm raise and a
    swipe up are both "up", but the raise ends at chest height and the swipe above the head),
  - the size of its bounding box, its highest/lowest point, path length, how closed it is,
  - how often it turns back in x, y and z, how much it winds around (a circle: about once),
  - how much of the path goes up, down, toward the screen, back, sideways (the direction of travel:
    a return stroke is a spell played backwards),
  - how far the wand went toward the screen while in front of the chest (a thrust; raising the arm
    forward from the hanging position does most of it lower down), and how far it went up above the
    shoulders (a swipe up; an arm raise ends at about chest height),
  - duration, mean and peak speed,
  - the shape itself: the path resampled to SHAPE_POINTS points, centred and scaled to size 1
    (like the template recognizer's paths).
"""
import math

import numpy as np

# The Segmenter fills gaps between tracked frames with straight-line samples this far apart
# (SegmenterOptions.InterpolationStep), up to MaxFrameGap.
INTERPOLATION_STEP = 1.0 / 30.0
MAX_FRAME_GAP = 0.3

# PathMath.Prepare: two passes of a [1 2 1] filter, then the jitter blob at both ends is dropped.
SMOOTHING_PASSES = 2
END_TRIM_RADIUS = 0.015

SHAPE_POINTS = 16          # the shape is described by this many evenly spaced points
TURN_POINTS = 32           # winding and turning are measured on this many points
REVERSAL_STEP = 0.04       # a turn back counts once the tip moved back this far (meters)
CHEST_Y = -0.45            # the wand in front of the chest is at least this high (README: ready position)
SHOULDER_Y = 0.0           # the shoulders (game space origin)
SPEED_SPAN = 3             # peak speed: over this many samples (0.1 s at 30 Hz)

DESCRIPTOR_NAMES = [
    "start_x", "start_y", "start_z",
    "end_x", "end_y", "end_z",
    "move_x", "move_y", "move_z",
    "size_x", "size_y", "size_z",
    "min_y", "max_y", "max_z",
    "length", "closedness",
    "reversals_x", "reversals_y", "reversals_z",
    "winding_xy", "turning",
    "up", "down", "forward", "back", "sideways",
    "forward_at_chest", "up_above_shoulders",
    "duration", "mean_speed", "peak_speed",
]
SHAPE_NAMES = [f"shape{i}_{axis}" for i in range(SHAPE_POINTS) for axis in "xyz"]
FEATURE_NAMES = DESCRIPTOR_NAMES + SHAPE_NAMES


# ----------------------------------------------------------------------------------------------
# From the dataset's frames to what the bridge's classifier sees


def segment_from_frames(frames):
    """(times, points) as the Segmenter builds a GestureSegment from these wand frames.

    Only tracked frames count; a gap between two tracked frames of 1.5 to MaxFrameGap/InterpolationStep
    steps is filled with straight-line samples (Segmenter.FillGap). Positions are float32, as in the
    bridge (Vec3 uses float), so Python and C# start from the same numbers.
    """
    tracked = [f for f in frames if f[8] == 1]
    times, points = [], []
    for f in tracked:
        t, p = f[0], np.array(f[1:4], dtype=np.float64)
        if times:
            gap = t - times[-1]
            if 1.5 * INTERPOLATION_STEP <= gap <= MAX_FRAME_GAP:
                parts = int(round(gap / INTERPOLATION_STEP))
                last_t, last_p = times[-1], points[-1]
                for k in range(1, parts):
                    s = k / parts
                    times.append(last_t + s * gap)
                    points.append(last_p + (p - last_p) * s)
        times.append(t)
        points.append(p)
    return np.array(times, dtype=np.float64), np.array(points, dtype=np.float32).astype(np.float64)


# ----------------------------------------------------------------------------------------------
# Path helpers (the same steps as PathMath in Wand.Gestures, in double precision)


def smooth(points, passes=SMOOTHING_PASSES):
    """[1 2 1]/4 moving average; the ends use a mirrored neighbour (PathMath.Smooth)."""
    current = np.array(points, dtype=np.float64)
    if len(current) < 3:
        return current
    for _ in range(passes):
        nxt = np.empty_like(current)
        nxt[0] = (current[0] * 3 + current[1]) / 4
        nxt[-1] = (current[-1] * 3 + current[-2]) / 4
        nxt[1:-1] = (current[:-2] + current[1:-1] * 2 + current[2:]) / 4
        current = nxt
    return current


def trim_ends(points, radius=END_TRIM_RADIUS):
    """Drops points within `radius` of the first point (keeping the first) and of the last one (PathMath.TrimEnds)."""
    n = len(points)
    if n < 3:
        return points.copy()
    first = 1
    while first < n - 1 and np.linalg.norm(points[first] - points[0]) < radius:
        first += 1
    last = n - 2
    while last > first and np.linalg.norm(points[last] - points[-1]) < radius:
        last -= 1
    return np.vstack([points[:1], points[first:last + 1], points[-1:]])


def prepare(points):
    """The cleanup every path gets before it is matched (PathMath.Prepare)."""
    return trim_ends(smooth(points))


def path_length(points):
    if len(points) < 2:
        return 0.0
    return float(np.sum(np.linalg.norm(np.diff(points, axis=0), axis=1)))


def resample(points, count):
    """`count` points evenly spaced along the path by arc length; first and last kept (PathMath.Resample)."""
    result = np.empty((count, 3))
    total = path_length(points)
    if len(points) == 1 or total < 1e-9:
        result[:] = points[0]
        return result
    step = total / (count - 1)
    result[0] = points[0]
    n, walked = 1, 0.0
    for i in range(1, len(points)):
        if n >= count - 1:
            break
        a, b = points[i - 1], points[i]
        segment = float(np.linalg.norm(b - a))
        while n < count - 1 and walked + segment >= n * step:
            t = (n * step - walked) / segment if segment > 1e-12 else 0.0
            result[n] = a + (b - a) * t
            n += 1
        walked += segment
    result[n:] = points[-1]
    return result


def reversals(values, min_step=REVERSAL_STEP):
    """How often a coordinate turns back by at least `min_step` (a zigzag: several times in x)."""
    count, direction, anchor = 0, 0, values[0]
    for v in values[1:]:
        if direction >= 0 and v < anchor - min_step:
            if direction > 0:
                count += 1
            direction, anchor = -1, v
        elif direction <= 0 and v > anchor + min_step:
            if direction < 0:
                count += 1
            direction, anchor = 1, v
        elif (direction > 0 and v > anchor) or (direction < 0 and v < anchor):
            anchor = v
    return count


def wrap_angle(a):
    """An angle in radians, wrapped to -pi..pi."""
    while a > math.pi:
        a -= 2 * math.pi
    while a < -math.pi:
        a += 2 * math.pi
    return a


def travel_in_zone(points, axis, sign, min_y):
    """Meters moved along `axis` in direction `sign` by the steps that lie above height `min_y`
    (both ends of the step), e.g. toward the screen in front of the chest."""
    total = 0.0
    for a, b in zip(points, points[1:]):
        if a[1] > min_y and b[1] > min_y:
            total += max(0.0, sign * (b[axis] - a[axis]))
    return total


def winding_and_turning(points):
    """Winding: signed turns around in the front (x-y) plane (a circle: about +-1, a zigzag: about 0).
    Turning: total change of the 3D travel direction, in half turns (a straight line: 0)."""
    steps = np.diff(points, axis=0)
    winding = 0.0
    previous = None
    for dx, dy, _ in steps:
        if dx * dx + dy * dy < 1e-12:
            continue
        angle = math.atan2(dy, dx)
        if previous is not None:
            winding += wrap_angle(angle - previous)
        previous = angle
    turning = 0.0
    lengths = np.linalg.norm(steps, axis=1)
    units = [s / l for s, l in zip(steps, lengths) if l > 1e-9]
    for u, v in zip(units, units[1:]):
        # The angle between two directions; atan2 stays accurate for small angles (acos does not).
        cross = np.cross(u, v)
        turning += math.atan2(math.sqrt(float(cross @ cross)), float(u @ v))
    return winding / (2 * math.pi), turning / math.pi


def peak_speed(times, points, span=SPEED_SPAN):
    """Fastest movement over `span` samples of the smoothed path, m/s."""
    s = smooth(points)
    best = 0.0
    for i in range(len(s) - span):
        dt = times[i + span] - times[i]
        if dt > 1e-6:
            best = max(best, float(np.linalg.norm(s[i + span] - s[i])) / dt)
    return best


def normalized_shape(points, count=SHAPE_POINTS):
    """Resampled, centred on its centroid and scaled so the largest bounding-box side is 1 (PathMath.Normalize)."""
    r = resample(points, count)
    r = r - r.mean(axis=0)
    size = float(np.max(r.max(axis=0) - r.min(axis=0)))
    if size > 1e-6:
        r = r / size
    return r


# ----------------------------------------------------------------------------------------------


def stroke_features(times, points):
    """The feature vector (FEATURE_NAMES) of one stroke, or None if the wand did not really move."""
    times = np.asarray(times, dtype=np.float64)
    points = np.asarray(points, dtype=np.float64)
    if len(points) < 2:
        return None
    p = prepare(points)
    lo, hi = p.min(axis=0), p.max(axis=0)
    size = hi - lo
    if float(np.max(size)) < 1e-3:
        return None  # the classifier's "degenerate path" rule

    length = path_length(p)
    start, end = p[0], p[-1]
    move = end - start
    steps = np.diff(p, axis=0)
    winding, turning = winding_and_turning(resample(p, TURN_POINTS))
    duration = float(times[-1] - times[0])

    descriptors = [
        start[0], start[1], start[2],
        end[0], end[1], end[2],
        move[0], move[1], move[2],
        size[0], size[1], size[2],
        lo[1], hi[1], hi[2],
        length, float(np.linalg.norm(move)) / max(length, 1e-6),
        reversals(p[:, 0]), reversals(p[:, 1]), reversals(p[:, 2]),
        winding, turning,
        float(np.sum(np.maximum(steps[:, 1], 0))) / max(length, 1e-6),
        float(np.sum(np.maximum(-steps[:, 1], 0))) / max(length, 1e-6),
        float(np.sum(np.maximum(steps[:, 2], 0))) / max(length, 1e-6),
        float(np.sum(np.maximum(-steps[:, 2], 0))) / max(length, 1e-6),
        float(np.sum(np.abs(steps[:, 0]))) / max(length, 1e-6),
        travel_in_zone(p, 2, +1, CHEST_Y), travel_in_zone(p, 1, +1, SHOULDER_Y),
        duration, length / max(duration, 1e-3), peak_speed(times, points),
    ]
    shape = normalized_shape(p).reshape(-1)
    return np.concatenate([np.array(descriptors, dtype=np.float64), shape])
