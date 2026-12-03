# Fake box: the wizard box on a pseudo-terminal (Mac)

A stand-in for the Arduino Mega with `kinect/arduino/wizard_box/wizard_box.ino`, so the game's Arduino link and the
code door's keypad can be tested end to end on the Mac without a board (QUEST-SPEC-ACTS-2-3.md 8.6, 8.7, 12.2).
INTEGRATOR tools. Nothing here goes into the game or the laptop.

| File | What |
|---|---|
| `fake-box.py` | the fake box (`python3 -I`). Opens a pseudo-terminal, points a link at it, answers the game's commands as `wizard_box.ino` does and types keys from a script. `--engine sketch` runs the real sketch instead of its model |
| `sketch-host.cpp` | the real sketch in real time: `wizard_box.ino` (or a patched copy) compiled against HARDWARE's mock core `kinect/arduino/test/Arduino.h`, on the sketch's own pins; reports what its RGB LED and matrix show |
| `pty-modem-shim.c` | a tiny dylib the Mac player needs to open a pseudo-terminal (below). `Tools/mac-run.sh --fake-box` builds and loads it |

## Quick start

```bash
cd kinect/unity/WandArena
python3 -I Tools/fake-box/fake-box.py --code 4721 &          # prints READY <link>; types 4721 after SHOW CODE ____
Tools/mac-run.sh <builder|real> --fake-box -- -quest-autopilot -quest-length medium \
    -quest-box wizard -quest-keypad on -quest-code 4721
kill %1                                                       # the fake box prints its SUMMARY line
```

`Tools/b2-runs.sh <builder|real> fakebox` does exactly this (and the unplug run) and checks the logs (Build 1's
`Tools/b1-runs.sh fakebox` still exists for Build 1's rules). Under THE PLAYER DOES IT (21 Nov 2026) the b2 fakebox run
also presses `**` on the box at the chasm, outside the code door: the keypad no longer skips, so nothing may happen;
the unplug run checks that the door stays shut after the cable is pulled and opens only when the code is typed on the
computer's keyboard.

## What the fake box does

- Answers every command line like the sketch (WizardBox3): `Spell cast: <LINE>` for `FIRE`, `SHIELD`, `LIGHT`,
  `ZIGZAG`, `HEAL`, `LEVITATE`, `WIN`, `HIT`, `OPEN`, `OFF`, `OFF NOW`, `TEST`,
  `SHOW FIRE|SHIELD|LIGHT|HEAL|ZIGZAG|LEVITATE|NONE`, `SHOW CODE cccc` (four of `0`-`9` or `_`) and `SHOW BAR n`
  (0-8); `BG r g b` (three numbers 0-255) normalised, `Spell cast: BG 40 60 120` (single spaces, no leading zeros);
  `Unknown command: <LINE>` for anything else (an argument where none belongs, a line over 32 characters, `SHOW` with
  another symbol, `BG 256 0 0`). The self test checks all of it against the real sketch too. Upper or lower case,
  spaces trimmed, `\r` and `\n` both end a line.
- `--sketch-version` (model only) plays an older box: `current` (the default; `proposed` is its old name), `no-bg`
  (WizardBox2, the hardware team's sketch before BG: every `BG` is `Unknown command`, so the game's fallback for an
  old sketch can be tested), `today` (the first `wizard_box.ino`: no `BG`, `OFF NOW`, aliases, `SHOW CODE` or
  `SHOW BAR`).
- Keys go out as `KEY <k>` only after the game's first command since power-up, as on the board; a key before that is
  the box testing itself (logged, not sent).
- `unplug` removes the link and closes the terminal: the game sees the device go away within 0.5 s, as with a USB
  cable pulled (`[ArduinoLink] lost the Arduino ... is gone (unplugged)`). `replug` brings a fresh board back.
- Not modelled: the reset that opening a real port causes (the model keeps its "game seen" state across the game's
  reconnects), the 2 s bootloader, the RGB LED and the matrix (`--engine sketch` reports those).
- `--engine sketch --rgb-trace <file.csv>` writes every change of the RGB LED (20 ms steps) as
  `seconds,r,g,b,duty_r,duty_g,duty_b` on the log's clock: the sketch's colour (0-255, before the LED's gamma and
  balance; at rest 80% of the game's last `BG`) and the PWM duty, to lay a run next to the screen and the `<- BG`
  lines.

Script steps (`--script "a; b; c"`): `wait <COMMAND>` (a trailing `*` matches any rest), `sleep <s>`, `key <k>`,
`type <keys> [gap]`, `unplug`, `replug`, `say <text>`, `quit`. Presets: `--code dddd` (types it `--type-after` s,
default 1.0, after `SHOW CODE ____`, keys `--key-gap` s apart, default 0.5); `--code dddd --wrong dddd` (a wrong code,
then two digits and `*`, then the right code: the mistakes run of 3.2); `--unplug-after s` (pulls the cable s seconds
after `SHOW CODE ____`: the door must stay shut). A preset and `--script` add up, the preset first. `--log <file>` keeps the log; `--seconds s` stops by itself. `--selftest` checks the fake box
with all engines (about 25 s, no Unity).

The log: `<- X` a command from the game, `-> Spell cast: X` / `-> Unknown command: X` the answer, `key 4 -> KEY 4`,
`plugged in`, `unplugged`; with the sketch engine `box matrix=glyph 4` when the matrix changes and
`box rgb=160 80 0 (orange) duty=100 13 0` when the RGB LED moved by 16 or more on a channel, or where it settled; at the
end `SUMMARY commands=.. spell_cast=.. unknown=.. keys_sent=.. keys_local=.. unplugged=.. bg=..` (`bg`: the `BG`
lines heard).

## Why the shim

Mono's `System.IO.Ports.SerialPort.Open()` always sets the DTR and RTS lines (`ioctl TIOCMGET/TIOCMSET`). A macOS
pseudo-terminal has no modem lines, so `Open()` throws "Inappropriate ioctl for device" (tested with Unity's own Mono
and in the Mac player). A USB serial port has them. `pty-modem-shim.c` answers exactly these four requests, only on a
terminal that refuses them, and passes every other `ioctl` through. `mac-run.sh --fake-box` builds it into
`<scratch>/pty-modem-shim.dylib` and starts only that player with `DYLD_INSERT_LIBRARIES` (the Mac player is not
hardened, so dyld honours it). The game's code is not changed for the fake box: `ArduinoLink` opens the link with
`-arduino-port <link>` like any port name.

## On the laptop (not done)

8.7 names a `com0com` pair on Windows for the same test. The laptop has none installed; the real box on COM3 is the
laptop's test. Deferred.
