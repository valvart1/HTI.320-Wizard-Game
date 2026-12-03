#!/usr/bin/env -S python3 -I
"""A fake wizard box on a pseudo-terminal: the Arduino Mega with kinect/arduino/wizard_box/wizard_box.ino, for testing
the game's Arduino link and keypad on the Mac without a board (QUEST-SPEC-ACTS-2-3.md 8.6, 8.7, 12.2). INTEGRATOR tool.

It opens a pseudo-terminal and points a link at it (default <scratch>/fake-box/port), and the Mac player is started
with -arduino-port <link> (Tools/mac-run.sh --fake-box does that, and gives the player the small shim Mono's serial
port needs to open a pseudo-terminal; see pty-modem-shim.c). Then it acts like the box:

  - every command line is answered as wizard_box.ino (WizardBox3) answers it: "Spell cast: <LINE>" for FIRE, SHIELD,
    LIGHT, ZIGZAG, HEAL, LEVITATE, OPEN, WIN, HIT, OFF, OFF NOW, TEST, SHOW FIRE|SHIELD|LIGHT|HEAL|ZIGZAG|LEVITATE|NONE,
    SHOW CODE cccc (four of 0-9 or _) and SHOW BAR n (0-8); BG r g b (three numbers 0-255) is answered normalised,
    "Spell cast: BG 40 60 120" (single spaces, no leading zeros); "Unknown command: <LINE>" for anything else, a line
    longer than 32 characters is "Unknown command: (longer than 32 characters)". Upper or lower case, spaces trimmed,
    "\\r" and "\\n" both end a line. --sketch-version picks an older box for the model: no-bg (the hardware team's
    WizardBox2: everything but BG, so the game's fallback for an old sketch can be tested) or today (the first
    wizard_box.ino: no BG, OFF NOW, aliases, SHOW CODE or SHOW BAR).
  - a key sends "KEY <k>\\r\\n", but only after the first command since power-up (the board holds keys back so they
    never spoil the game's OFF probe); a key before that is the box testing itself, logged and not sent.
  - --engine sketch runs the REAL sketch instead of this model: wizard_box.ino (or --sketch FILE) compiled with c++
    against kinect/arduino/test/Arduino.h and sketch-host.cpp, in real time; its answers and what its RGB LED and
    matrix show go to the log ("box ..." lines; the RGB LED's colour when it changes by 16 or more, and where it
    settles), and with --rgb-trace FILE every change of the RGB LED (20 ms steps) goes to a CSV with the log's clock,
    to compare a run with the screen and the game's BG lines.

What it does and when is a script (--script, or the presets below), steps separated by ';':
  wait <COMMAND>      until the game sends this command (case ignored; a trailing * matches any rest)
  sleep <s>           wait this many seconds
  key <k>             press one key (0-9, A-D, *, #)
  type <keys> [gap]   press the keys one after another, gap seconds apart (default --key-gap)
  unplug              the cable is pulled: the link goes away and the terminal closes (the game must notice)
  replug              a new terminal behind the same link, the board fresh from power-up
  say <text>          write a line to the log
  quit                stop
Presets: --code 4721 types the code --type-after s after "SHOW CODE ____"; with --wrong 4712 it first types a wrong
code, after the game's HIT two digits and "*" (cleared), then the right code (the mistakes run of 3.2); --unplug-after
s pulls the cable s seconds after "SHOW CODE ____" (the door must stay shut: THE PLAYER DOES IT, the code then
comes from the computer's keyboard). A preset and --script add up
(the preset first).

Usage:
  python3 -I Tools/fake-box/fake-box.py [--link PATH] [--log FILE] [--engine model|sketch] [--sketch FILE]
          [--rgb-trace FILE] [--sketch-version current|no-bg|today] [--code dddd [--wrong dddd]] [--unplug-after s]
          [--type-after s] [--key-gap s] [--script "..."] [--seconds s] [--quiet]
  python3 -I Tools/fake-box/fake-box.py --selftest       checks the fake box itself (both engines; no Unity)
It prints "READY <link>" once the link exists, then one log line per event, and a summary when it stops (SIGTERM,
SIGINT, quit, --seconds). Exit code 0, or 2 for bad arguments.
"""

import argparse
import errno
import hashlib
import os
import pty
import select
import shutil
import signal
import subprocess
import sys
import tempfile
import time
import tty

HERE = os.path.dirname(os.path.abspath(__file__))
TOOLS = os.path.dirname(HERE)
REPO_KINECT = os.path.abspath(os.path.join(TOOLS, "..", "..", ".."))       # .../kinect
SKETCH = os.path.join(REPO_KINECT, "arduino", "wizard_box", "wizard_box.ino")
ARDUINO_H_DIR = os.path.join(REPO_KINECT, "arduino", "test")

EFFECTS = {"FIRE", "SHIELD", "LIGHT", "HEAL", "WIN", "HIT", "OFF", "TEST", "OPEN"}
SYMBOLS = {"FIRE", "SHIELD", "LIGHT", "HEAL", "NONE"}
ALIASES = {"ZIGZAG", "LEVITATE"}                 # LIGHT and HEAL, as commands and as SHOW symbols (WizardBox2 on)
VERSIONS = ("current", "no-bg", "today")         # the model's sketch: WizardBox3, WizardBox2, the first wizard_box.ino
KEYS = set("0123456789ABCD*#")
MAX_LINE = 32
DIGITS = set("0123456789")
RGB_LOG_STEP = 16                                # the sketch engine logs the RGB LED when a channel moved this much,
RGB_SETTLE_S = 0.3                               #   else where it settles (this long after the last logged colour)


def parse_bg(argument):
    """BG's argument as the sketch reads it (parseBackground): three numbers 0-255 apart by spaces, leading zeros
    allowed. -> (r, g, b), or None for any other form."""
    numbers = [part for part in argument.split(" ") if part]
    if len(numbers) != 3 or not all(part and set(part) <= DIGITS for part in numbers):
        return None
    values = tuple(int(part) for part in numbers)
    return values if all(v <= 255 for v in values) else None


def scratch_root():
    if os.environ.get("WANDARENA_MAC_SCRATCH"):
        return os.environ["WANDARENA_MAC_SCRATCH"]
    marker = os.path.join(TOOLS, ".mac-scratch-root")
    if os.path.isfile(marker) and os.path.getsize(marker) > 0:
        with open(marker) as f:
            return f.readline().strip()
    return os.path.join(tempfile.gettempdir(), "wandarena-mac-scratch")


# ---------------------------------------------------------------------------------------------------- the model


class ModelBox:
    """wizard_box.ino's serial protocol, as the sketch implements it (handleLine, runCommand, onKey)."""

    def __init__(self, version):
        self.version = "current" if version == "proposed" else version     # "proposed": its old name
        self.reset()

    def reset(self):
        self.host_seen = False          # the sketch's hostSeen: KEY lines only after the first command
        self.pinned = "NONE"
        self.code = None
        self.bar = None
        self.bg = None                  # the last BG colour (the model does not light anything)
        self.rx = bytearray()
        self.overflow = False

    def receive(self, data):
        """Bytes from the game -> list of (line, answer) for every finished line."""
        out = []
        for byte in data:
            c = chr(byte)
            if c in "\r\n":
                if self.overflow:
                    self.host_seen = True
                    out.append(("(longer than %d characters)" % MAX_LINE, "Unknown command: (longer than 32 characters)"))
                elif self.rx:
                    line = self.rx.decode("latin-1")
                    out.append(self.handle(line))
                self.rx = bytearray()
                self.overflow = False
            elif len(self.rx) < MAX_LINE:
                self.rx.append(ord(c.upper()) if c.isascii() else byte)
            else:
                self.overflow = True
        return [entry for entry in out if entry is not None]

    def handle(self, line):
        line = line.strip(" \t")
        if not line:
            return None
        self.host_seen = True
        command, _, argument = line.partition(" ")
        argument = argument.lstrip(" ")
        if command == "BG" and self.version == "current":
            rgb = parse_bg(argument)
            if rgb is None:
                return (line, "Unknown command: " + line)
            self.bg = rgb
            return (line, "Spell cast: BG %d %d %d" % rgb)        # normalised, as the sketch answers it
        ok = self.run(command, argument)
        return (line, ("Spell cast: " if ok else "Unknown command: ") + line)

    def run(self, command, argument):
        newer = self.version != "today"                # WizardBox2 and on: aliases, OFF NOW, SHOW CODE 0-9, SHOW BAR
        if command == "SHOW":
            if argument in SYMBOLS or (newer and argument in ALIASES):
                self.pinned, self.code, self.bar = argument, None, None
                return True
            if newer and argument.startswith("CODE "):
                code = argument[5:].lstrip(" ")
                if len(code) == 4 and all(ch in "0123456789_" for ch in code):
                    self.code, self.bar = code, None
                    return True
            if newer and argument.startswith("BAR "):
                n = argument[4:]
                if len(n) == 1 and n in "012345678":
                    self.bar, self.code = int(n), None
                    return True
            return False
        if newer and command == "OFF" and argument == "NOW":
            return True
        if argument:
            return False
        if command not in EFFECTS and not (newer and command in ALIASES):
            return False
        if command == "WIN":
            self.pinned, self.code, self.bar = "NONE", None, None     # the end of WIN clears the resting display
        return True

    def key(self, k):
        """A key press -> the bytes the box sends (None: no game yet, the box tests itself)."""
        if not self.host_seen:
            return None
        return ("KEY %s\r\n" % k).encode()


# ---------------------------------------------------------------------------------------------------- the real sketch


def build_sketch_host(sketch, log):
    """Compiles sketch-host.cpp with the sketch; returns the binary (cached by the sources' hash)."""
    cxx = shutil.which(os.environ.get("CXX", "c++")) or shutil.which("clang++")
    if not cxx:
        raise SystemExit("fake box: --engine sketch needs a C++ compiler (c++ / clang++)")
    host = os.path.join(HERE, "sketch-host.cpp")
    digest = hashlib.sha1()
    for path in (host, sketch, os.path.join(ARDUINO_H_DIR, "Arduino.h")):
        with open(path, "rb") as f:
            digest.update(f.read())
    out_dir = os.path.join(scratch_root(), "fake-box")
    os.makedirs(out_dir, exist_ok=True)
    binary = os.path.join(out_dir, "sketch-host-" + digest.hexdigest()[:12])
    if not os.path.exists(binary):
        cmd = [cxx, "-std=c++14", "-O1", "-Wall", "-Wno-unused-function", "-I", ARDUINO_H_DIR,
               '-DWIZARD_BOX_INO="%s"' % os.path.abspath(sketch), "-o", binary, host]
        result = subprocess.run(cmd, capture_output=True, text=True)
        if result.returncode != 0:
            raise SystemExit("fake box: the sketch does not compile:\n" + result.stderr[-3000:])
        log("built the sketch host %s from %s" % (os.path.basename(binary), sketch))
    return binary


class SketchBox:
    """The real sketch in a child process: stdin/stdout are its Serial, a pipe its keypad, stderr what it shows."""

    def __init__(self, sketch, log):
        self.binary = build_sketch_host(sketch, log)
        self.log = log
        self.child = None
        self.start()

    def start(self):
        self.stop()
        keys_r, keys_w = os.pipe()
        self.child = subprocess.Popen([self.binary, str(keys_r)], stdin=subprocess.PIPE, stdout=subprocess.PIPE,
                                      stderr=subprocess.PIPE, pass_fds=(keys_r,), bufsize=0)
        os.close(keys_r)
        self.keys = keys_w
        for stream in (self.child.stdout, self.child.stderr):
            os.set_blocking(stream.fileno(), False)

    def stop(self):
        if self.child is None:
            return
        try:
            os.close(self.keys)
        except OSError:
            pass
        try:
            self.child.stdin.close()
        except OSError:
            pass
        try:
            self.child.wait(timeout=1)
        except subprocess.TimeoutExpired:
            self.child.kill()
        self.child = None

    def send(self, data):
        try:
            self.child.stdin.write(data)
        except (BrokenPipeError, OSError):
            self.log("the sketch host stopped")

    def key(self, k):
        os.write(self.keys, k.encode())

    def fds(self):
        return [self.child.stdout.fileno(), self.child.stderr.fileno()] if self.child else []


# ---------------------------------------------------------------------------------------------------- the fake box


class FakeBox:
    def __init__(self, args):
        self.args = args
        self.t0 = time.monotonic()
        self.log_file = open(args.log, "a", buffering=1) if args.log else None
        self.link = os.path.abspath(args.link)
        self.master = self.slave = None
        self.plugged = False
        self.engine = SketchBox(args.sketch, self.log) if args.engine == "sketch" else ModelBox(args.sketch_version)
        self.lines = bytearray()            # the game's bytes, split here into lines for the script's waits
        self.board_out = bytearray()        # the sketch's replies, split for the log
        self.board_err = bytearray()
        self.heard = []                     # every command line heard (upper case, trimmed)
        self.counts = {"commands": 0, "spell_cast": 0, "unknown": 0, "keys_sent": 0, "keys_local": 0, "unplugged": 0,
                       "bg": 0}
        # The sketch engine's RGB LED: every change to the --rgb-trace CSV; to the log when it moved by RGB_LOG_STEP
        # or more since the last logged colour, or once it settles (RGB_SETTLE_S without a big change).
        self.rgb_trace = open(args.rgb_trace, "w", buffering=1) if getattr(args, "rgb_trace", None) else None
        if self.rgb_trace:
            self.rgb_trace.write("seconds,r,g,b,duty_r,duty_g,duty_b\n")
        self.rgb_logged = None              # (r, g, b) last written to the log
        self.rgb_logged_at = 0.0
        self.rgb_pending = None             # (text, (r, g, b)) a small change not logged yet
        self.unknown = []
        self.steps = parse_script(args)
        self.step_index = 0
        self.sleep_until = None
        self.wait_for = None
        self.wait_from = 0                  # only commands heard after the wait began count
        self.stopping = False

    # ---- log

    def log(self, text):
        line = "%8.3f %s" % (time.monotonic() - self.t0, text)
        if self.log_file:
            self.log_file.write(line + "\n")
        if not self.args.quiet or text.startswith(("READY", "SUMMARY", "fake box")):
            print(line, flush=True)

    # ---- the terminal

    def plug(self):
        self.master, self.slave = pty.openpty()
        tty.setraw(self.slave)                      # no echo, no line editing: bytes as they come, like a USB port
        os.set_blocking(self.master, False)
        name = os.ttyname(self.slave)
        os.makedirs(os.path.dirname(self.link), exist_ok=True)
        try:
            os.unlink(self.link)
        except FileNotFoundError:
            pass
        os.symlink(name, self.link)
        self.plugged = True
        self.log("plugged in: %s -> %s (%s engine%s)" % (self.link, name, self.args.engine,
                 ", sketch " + os.path.relpath(self.args.sketch, REPO_KINECT) if self.args.engine == "sketch"
                 else ", sketch version " + self.args.sketch_version))

    def unplug(self, why="unplugged"):
        if not self.plugged:
            return
        try:
            os.unlink(self.link)
        except FileNotFoundError:
            pass
        for fd in (self.master, self.slave):
            try:
                os.close(fd)
            except OSError:
                pass
        self.master = self.slave = None
        self.plugged = False
        if why == "unplugged":
            self.counts["unplugged"] += 1
        self.log(why + ": the link is gone and the terminal closed")

    def write(self, data):
        if not self.plugged:
            return
        try:
            os.write(self.master, data)
        except OSError as e:
            self.log("write failed: %s" % e)

    # ---- traffic

    def from_game(self, data):
        if isinstance(self.engine, SketchBox):
            self.engine.send(bytes(data))
        else:
            for line, answer in self.engine.receive(data):
                self.answered(answer)
                self.write((answer + "\r\n").encode())
        # The script's waits watch the command lines, whichever engine answers them.
        self.lines.extend(data)
        while True:
            cut = [i for i in (self.lines.find(b"\n"), self.lines.find(b"\r")) if i >= 0]
            if not cut:
                break
            i = min(cut)
            line = self.lines[:i].decode("latin-1").strip(" \t").upper()
            del self.lines[:i + 1]
            if line:
                self.heard.append(line)
                self.counts["commands"] += 1
                if line.startswith("BG "):
                    self.counts["bg"] += 1
                self.log("<- " + line)

    def answered(self, answer):
        if answer.startswith("Spell cast: "):
            self.counts["spell_cast"] += 1
        else:
            self.counts["unknown"] += 1
            self.unknown.append(answer)
        self.log("-> " + answer)

    def from_sketch(self, fd):
        try:
            data = os.read(fd, 4096)
        except BlockingIOError:
            return
        if not data:
            return
        if fd == self.engine.child.stdout.fileno():
            self.write(data)
            self.board_out.extend(data)
            while b"\n" in self.board_out:
                line, _, rest = bytes(self.board_out).partition(b"\n")
                self.board_out = bytearray(rest)
                text = line.decode("latin-1").strip()
                if not text:
                    continue
                if text.startswith("KEY "):
                    self.log("-> " + text)
                else:
                    self.answered(text)
        else:
            self.board_err.extend(data)
            while b"\n" in self.board_err:
                line, _, rest = bytes(self.board_err).partition(b"\n")
                self.board_err = bytearray(rest)
                text = line.decode("latin-1").strip()
                if text.startswith("box rgb "):
                    self.rgb(text)
                else:
                    self.log(text)

    def rgb(self, text):
        """'box rgb R G B name duty r g b' from the sketch host: what the RGB LED shows now."""
        parts = text.split()
        try:
            color = tuple(int(v) for v in parts[2:5])
            duty = tuple(int(v) for v in parts[7:10])
            name = parts[5]
        except (ValueError, IndexError):
            self.log(text)
            return
        now = time.monotonic()
        if self.rgb_trace:
            self.rgb_trace.write("%.3f,%d,%d,%d,%d,%d,%d\n" % ((now - self.t0,) + color + duty))
        shown = "box rgb=%d %d %d (%s) duty=%d %d %d" % (color + (name,) + duty)
        if self.rgb_logged is None or max(abs(a - b) for a, b in zip(color, self.rgb_logged)) >= RGB_LOG_STEP:
            self.log_rgb(shown, color, now)
        else:
            self.rgb_pending = (shown, color)

    def log_rgb(self, shown, color, now):
        self.log(shown)
        self.rgb_logged, self.rgb_logged_at, self.rgb_pending = color, now, None

    def flush_rgb(self, now, force=False):
        """A small change that has not been followed by a big one: log where the colour settled."""
        if self.rgb_pending and (force or now - self.rgb_logged_at >= RGB_SETTLE_S):
            shown, color = self.rgb_pending
            if color != self.rgb_logged:
                self.log_rgb(shown, color, now)
            self.rgb_pending = None

    def press(self, k):
        if isinstance(self.engine, SketchBox):
            # The sketch decides itself whether the key goes out (hostSeen); the log shows its KEY line or not.
            sent = self.heard_any()
            self.counts["keys_sent" if sent else "keys_local"] += 1
            self.log("key %s pressed%s" % (k, "" if sent else " (no command yet: the box tests itself, no KEY line)"))
            self.engine.key(k)
            return
        data = self.engine.key(k)
        if data is None:
            self.counts["keys_local"] += 1
            self.log("key %s pressed before the game's first command: the box tests itself, no KEY line" % k)
            return
        if not self.plugged:
            self.log("key %s pressed while unplugged: nothing goes out" % k)
            return
        self.counts["keys_sent"] += 1
        self.log("key %s -> KEY %s" % (k, k))
        self.write(data)

    def heard_any(self):
        return self.counts["commands"] > 0

    # ---- the script

    def advance(self, now):
        while self.step_index < len(self.steps) and not self.stopping:
            if self.sleep_until is not None:
                if now < self.sleep_until:
                    return
                self.sleep_until = None
                self.step_index += 1
                continue
            if self.wait_for is not None:
                if not any(matches(self.wait_for, line) for line in self.heard[self.wait_from:]):
                    return
                self.log("heard %s" % self.wait_for)
                self.wait_for = None
                self.step_index += 1
                continue
            verb, rest = self.steps[self.step_index]
            if verb == "wait":
                self.wait_for = rest.upper()
                self.wait_from = len(self.heard)
                continue
            if verb == "sleep":
                self.sleep_until = now + float(rest)
                continue
            if verb == "type":
                parts = rest.split()
                keys, gap = parts[0], float(parts[1]) if len(parts) > 1 else self.args.key_gap
                # one key now, the rest as new steps after a sleep each
                expanded = []
                for i, k in enumerate(keys.upper()):
                    if i:
                        expanded.append(("sleep", str(gap)))
                    expanded.append(("key", k))
                self.steps[self.step_index:self.step_index + 1] = expanded
                continue
            self.step_index += 1
            if verb == "key":
                self.press(rest.upper())
            elif verb == "unplug":
                self.unplug()
            elif verb == "replug":
                if not self.plugged:
                    if isinstance(self.engine, SketchBox):
                        self.engine.start()
                    else:
                        self.engine.reset()
                    self.plug()
            elif verb == "say":
                self.log(rest)
            elif verb == "quit":
                self.stopping = True

    def next_timeout(self, now):
        timeouts = [0.25]
        if self.sleep_until is not None:
            timeouts.append(max(0.0, self.sleep_until - now))
        if self.args.seconds:
            timeouts.append(max(0.0, self.t0 + self.args.seconds - now))
        return min(timeouts)

    # ---- main loop

    def run(self):
        self.plug()
        self.log("READY " + self.link)
        if self.steps:
            self.log("script: " + "; ".join((verb + " " + rest).strip() for verb, rest in self.steps))
        while not self.stopping:
            now = time.monotonic()
            if self.args.seconds and now - self.t0 >= self.args.seconds:
                self.log("stopping after %g s" % self.args.seconds)
                break
            self.advance(now)
            self.flush_rgb(now)
            if self.stopping:
                break
            fds = ([self.master] if self.plugged else []) + (self.engine.fds() if isinstance(self.engine, SketchBox) else [])
            try:
                ready, _, _ = select.select(fds, [], [], self.next_timeout(time.monotonic()))
            except InterruptedError:
                continue
            for fd in ready:
                if fd == self.master:
                    try:
                        data = os.read(self.master, 4096)
                    except BlockingIOError:
                        continue
                    except OSError as e:
                        if e.errno == errno.EIO:     # nobody holds the other end (cannot happen: we keep the slave)
                            continue
                        raise
                    if data:
                        self.from_game(data)
                else:
                    self.from_sketch(fd)
        self.finish()

    def finish(self):
        if isinstance(self.engine, SketchBox):
            time.sleep(0.05)
            for fd in self.engine.fds():
                self.from_sketch(fd)
            self.flush_rgb(time.monotonic(), force=True)
            self.engine.stop()
        self.unplug(why="stopped")
        c = self.counts
        self.log("SUMMARY commands=%d spell_cast=%d unknown=%d keys_sent=%d keys_local=%d unplugged=%d bg=%d script=%s"
                 % (c["commands"], c["spell_cast"], c["unknown"], c["keys_sent"], c["keys_local"], c["unplugged"], c["bg"],
                    "done" if self.step_index >= len(self.steps) else "stopped at step %d of %d" % (self.step_index + 1, len(self.steps))))
        for answer in self.unknown:
            self.log("SUMMARY unknown: " + answer)
        if self.rgb_trace:
            self.rgb_trace.close()
        if self.log_file:
            self.log_file.close()


def matches(pattern, line):
    if pattern.endswith("*"):
        return line.startswith(pattern[:-1].rstrip())
    return line == pattern


def parse_script(args):
    steps = []
    if args.code:
        steps += [("wait", "SHOW CODE ____"), ("sleep", str(args.type_after))]
        if args.wrong:
            steps += [("type", args.wrong), ("wait", "HIT"), ("sleep", "1.0"), ("type", args.code[:2]), ("sleep", str(args.key_gap)),
                      ("key", "*"), ("sleep", "1.0")]
        steps += [("type", args.code)]
    if args.unplug_after is not None:
        steps += [("wait", "SHOW CODE ____"), ("sleep", str(args.unplug_after)), ("unplug", "")]
    for part in (args.script or "").split(";"):
        part = part.strip()
        if not part:
            continue
        verb, _, rest = part.partition(" ")
        verb = verb.lower()
        if verb not in ("wait", "sleep", "key", "type", "unplug", "replug", "say", "quit"):
            raise SystemExit("fake box: unknown script step '%s'" % part)
        steps.append((verb, rest.strip()))
    for verb, rest in steps:
        if verb == "key" and (len(rest) != 1 or rest.upper() not in KEYS):
            raise SystemExit("fake box: 'key' needs one of 0-9 A-D * #, not '%s'" % rest)
        if verb == "type" and not all(k in KEYS for k in rest.split()[0].upper()):
            raise SystemExit("fake box: 'type' needs keys of 0-9 A-D * #, not '%s'" % rest)
        if verb == "sleep":
            float(rest)
    return steps


# ---------------------------------------------------------------------------------------------------- self test


def selftest():
    """Starts the fake box as a child, talks to it through the link like the game, checks the answers."""
    failures = 0

    def check(ok, what):
        nonlocal failures
        print(("   ok   " if ok else "   FAIL ") + what, flush=True)
        failures += 0 if ok else 1

    base = tempfile.mkdtemp(prefix="fake-box-selftest-")
    engines = [("model", "current"), ("model", "no-bg"), ("model", "today")]
    if shutil.which(os.environ.get("CXX", "c++")) or shutil.which("clang++"):
        engines.append(("sketch", None))
    sketch_text = open(SKETCH).read()
    for engine, version in engines:
        print("== %s engine%s" % (engine, " (sketch version %s)" % version if version else " (" + os.path.relpath(SKETCH, REPO_KINECT) + ")"), flush=True)
        link = os.path.join(base, "port-" + engine + (version or ""))
        log = os.path.join(base, "log-" + engine + (version or "") + ".txt")
        trace = os.path.join(base, "rgb-" + engine + ".csv")
        cmd = [sys.executable, "-I", os.path.abspath(__file__), "--link", link, "--log", log, "--quiet",
               "--engine", engine, "--script", "key 5; wait OFF; sleep 0.3; key 4; key *; wait SHOW CODE ____; sleep 0.3; unplug; sleep 1; quit"]
        if version:
            cmd += ["--sketch-version", version]
        if engine == "sketch":
            cmd += ["--rgb-trace", trace]
        child = subprocess.Popen(cmd, stdout=subprocess.PIPE, text=True)
        deadline = time.monotonic() + 30
        while not os.path.islink(link) and time.monotonic() < deadline and child.poll() is None:
            time.sleep(0.05)
        check(os.path.islink(link), "the link appears")
        if not os.path.islink(link):
            child.kill()
            failures += 1
            continue
        fd = os.open(link, os.O_RDWR | os.O_NOCTTY)
        os.set_blocking(fd, False)
        time.sleep(0.6 if engine == "sketch" else 0.3)      # the key 5 is pressed now: before any command

        def talk(text, wait=0.4):
            if text:
                os.write(fd, text.encode())
            end = time.monotonic() + wait
            got = b""
            while time.monotonic() < end:
                r, _, _ = select.select([fd], [], [], 0.05)
                if r:
                    try:
                        chunk = os.read(fd, 4096)
                    except OSError:
                        break
                    if not chunk:
                        break
                    got += chunk
            return [line.strip() for line in got.decode("latin-1").replace("\r", "").split("\n") if line.strip()]

        check(talk("") == [], "nothing before the first command (key 5 tests the box, no KEY line)")
        got = talk("OFF\n", 0.9)
        check(got[:1] == ["Spell cast: OFF"], "OFF -> 'Spell cast: OFF' first (got %s)" % got[:1])
        check("KEY 4" in got and "KEY *" in got, "keys after the first command -> KEY 4, KEY * (got %s)" % got[1:])
        got = talk("fire\r\nshow shield\nWIN NOW\n")
        check(got == ["Spell cast: FIRE", "Spell cast: SHOW SHIELD", "Unknown command: WIN NOW"], "case, CR LF, an argument where none belongs (got %s)" % got)
        # Build 2's commands with -quest-box wizard (8.6): HEAL, WIN, HIT and every SHOW symbol, as the sketch answers them.
        build2 = ["HEAL", "WIN", "HIT", "SHOW FIRE", "SHOW LIGHT", "SHOW HEAL", "SHOW NONE", "SHOW DRAGON"]
        got = talk("\n".join(build2) + "\n", 0.6)
        want = ["Spell cast: " + c for c in build2[:-1]] + ["Unknown command: SHOW DRAGON"]
        check(got == want, "HEAL, WIN, HIT, SHOW FIRE/LIGHT/HEAL/NONE answered 'Spell cast', SHOW DRAGON unknown (got %s)" % got)
        got = talk("SHOW CODE 47\nSHOW CODE 4x21\n" + "X" * 40 + "\n")
        check(got == ["Unknown command: SHOW CODE 47", "Unknown command: SHOW CODE 4X21", "Unknown command: (longer than 32 characters)"],
              "SHOW CODE 47 / 4x21 and an overlong line are unknown (got %s)" % got)
        # WizardBox2's words (the hardware team's revision): OFF NOW, the aliases, SHOW CODE with a 0, SHOW BAR.
        newer = version != "today" and (engine != "sketch" or "OFF NOW" in sketch_text)
        words = ["OFF NOW", "ZIGZAG", "LEVITATE", "SHOW ZIGZAG", "SHOW LEVITATE", "SHOW CODE 4021", "SHOW BAR 5"]
        got = talk("\n".join(words) + "\nSHOW NONE\n", 0.6)
        want = [("Spell cast: " if newer else "Unknown command: ") + w for w in words] + ["Spell cast: SHOW NONE"]
        check(got == want, "OFF NOW, ZIGZAG, LEVITATE, SHOW ZIGZAG/LEVITATE, SHOW CODE 4021, SHOW BAR 5 %s (got %s)"
              % ("known" if newer else "unknown (the first sketch)", got))
        # BG (WizardBox3): answered normalised, wrong forms unknown; an older sketch answers every BG unknown, so the
        # game stops sending it. The last BG is 200 100 0: the sketch's RGB LED settles at 80% of it, 160 80 0.
        knows_bg = version == "current" or (engine == "sketch" and "parseBackground" in sketch_text)
        got = talk("OFF NOW\nbg 007  08 9\nBG 1 2\nBG 256 0 0\nBG 200 100 0\n", 1.0)
        if knows_bg:
            want = ["Spell cast: OFF NOW", "Spell cast: BG 7 8 9", "Unknown command: BG 1 2", "Unknown command: BG 256 0 0",
                    "Spell cast: BG 200 100 0"]
        else:
            want = [("Spell cast: " if newer else "Unknown command: ") + "OFF NOW", "Unknown command: BG 007  08 9",
                    "Unknown command: BG 1 2", "Unknown command: BG 256 0 0", "Unknown command: BG 200 100 0"]
        check(got == want, "BG %s (got %s)" % ("answered normalised, wrong forms unknown" if knows_bg else "unknown (an older sketch)", got))
        got = talk("SHOW CODE 4721\nshow code ____\n")
        known = version != "today" and (engine != "sketch" or "SHOW CODE" in sketch_text)
        want = ["Spell cast: SHOW CODE 4721", "Spell cast: SHOW CODE ____"] if known else ["Unknown command: SHOW CODE 4721", "Unknown command: SHOW CODE ____"]
        check(got == want, "SHOW CODE 4721 / ____ %s (got %s)" % ("known" if known else "unknown (today's sketch)", got))
        time.sleep(0.6)
        check(not os.path.lexists(link), "unplug removes the link")
        try:
            os.write(fd, b"OFF\n")
            dead = False
        except OSError:
            dead = True
        check(dead, "after unplug the terminal is dead (a write fails)")
        os.close(fd)
        child.wait(timeout=10)
        text = open(log).read()
        check("SUMMARY" in text and "keys_local=1" in text, "the summary counts the key before the first command")
        check(" bg=4 " in text, "the summary counts the 4 BG lines heard")
        if engine == "sketch":
            check("box matrix=" in text, "the sketch host reports what the matrix shows")
            check("box rgb=160 80 0 (orange) duty=100 13 0" in text,
                  "the log shows the RGB LED settled at 80% of BG 200 100 0 (160 80 0, duty 100 13 0)")
            rows = open(trace).read().splitlines() if os.path.exists(trace) else []
            check(len(rows) > 10 and rows[0].startswith("seconds,r,g,b") and any(",160,80,0,100,13,0" in row for row in rows),
                  "--rgb-trace has the RGB LED over time (%d rows), the glide to 160 80 0 in it" % len(rows))
    shutil.rmtree(base, ignore_errors=True)
    print("== fake box self test: %s" % ("OK" if failures == 0 else "%d FAILED" % failures))
    return 0 if failures == 0 else 1


# ---------------------------------------------------------------------------------------------------- main


def main():
    parser = argparse.ArgumentParser(description="A fake wizard box on a pseudo-terminal (see the file's header).")
    parser.add_argument("--link", default=os.path.join(scratch_root(), "fake-box", "port"),
                        help="the link to the terminal, for -arduino-port (default <scratch>/fake-box/port)")
    parser.add_argument("--log", help="also write the log to this file")
    parser.add_argument("--engine", choices=("model", "sketch"), default="model")
    parser.add_argument("--sketch", default=SKETCH, help="the .ino for --engine sketch (default wizard_box.ino)")
    parser.add_argument("--rgb-trace", help="sketch engine: write every change of the RGB LED to this CSV "
                        "(seconds on the log's clock, the colour r g b, the PWM duty)")
    parser.add_argument("--sketch-version", choices=VERSIONS + ("proposed",), default="current",
                        help="model only: current = wizard_box.ino (WizardBox3, knows BG); no-bg = WizardBox2 (answers "
                             "BG 'Unknown command'); today = the first wizard_box.ino (no BG, OFF NOW, aliases, "
                             "SHOW CODE, SHOW BAR); proposed = current (its old name)")
    parser.add_argument("--code", help="type this code after the game sends SHOW CODE ____")
    parser.add_argument("--wrong", help="with --code: type this wrong code first, then two digits and *")
    parser.add_argument("--type-after", type=float, default=1.0, help="seconds after SHOW CODE ____ (default 1.0)")
    parser.add_argument("--key-gap", type=float, default=0.5, help="seconds between typed keys (default 0.5)")
    parser.add_argument("--unplug-after", type=float, help="pull the cable this many seconds after SHOW CODE ____")
    parser.add_argument("--script", help="steps separated by ';' (see the file's header)")
    parser.add_argument("--seconds", type=float, default=0, help="stop after this long (default: never)")
    parser.add_argument("--quiet", action="store_true", help="print only READY and the summary")
    parser.add_argument("--selftest", action="store_true", help="check the fake box itself and exit")
    args = parser.parse_args()
    if args.selftest:
        return selftest()
    for name in ("code", "wrong"):
        value = getattr(args, name)
        if value is not None and (len(value) != 4 or not value.isdigit()):
            parser.error("--%s needs four digits" % name)
    if args.wrong and not args.code:
        parser.error("--wrong needs --code")
    box = FakeBox(args)

    def stop(signum, frame):
        box.stopping = True
    signal.signal(signal.SIGTERM, stop)
    signal.signal(signal.SIGINT, stop)
    box.run()
    return 0


if __name__ == "__main__":
    sys.exit(main())
