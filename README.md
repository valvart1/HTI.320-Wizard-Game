# Wizard Game: Arduino box

Arduino Mega 2560 sketch for the Wizard Quest box. Open `WizardBox/WizardBox.ino` in the Arduino IDE, choose the
board **Arduino Mega or Mega 2560**, and upload. No libraries needed.

## Pins

| Part | Mega pins | Connect |
|---|---|---|
| Red LED | 5 | through its resistor to GND (as in the first sketch) |
| Blue LED | 8 | through its resistor to GND |
| Yellow LED | 10 | through its resistor to GND |
| Passive buzzer | 13 | other leg to GND |
| RGB LED red / green / blue | 2 / 3 / 4 | 220 Ω on each; the long leg to GND |
| Matrix module (MAX7219) | DIN 23, CS 25, CLK 27 | VCC to 5V, GND to GND |
| 4x4 keypad, pins 1-8 left to right | 22, 24, 26, 28, 30, 32, 34, 36 | no resistors |
| Do not use | 0, 1 | the USB link to the laptop |

RGB LED with the long leg to 5V (common anode)? Set `RGB_COMMON_ANODE = true` in the sketch. Matrix pictures turned
or mirrored? Change `MATRIX_ROTATION` or `MATRIX_MIRROR`.

## Commands

Serial Monitor at 9600 baud, line ending "Newline", upper or lower case. The box answers each command with
`Spell cast: <command>`, or `Unknown command: <line>` for anything else.

| Command | What happens |
|---|---|
| `FIRE` | red LED, red RGB, flame on the matrix, 220 Hz. Stays on until the next command |
| `SHIELD` | blue LED, blue RGB, circle on the matrix, 523 Hz. Stays on |
| `LIGHT` | yellow LED, yellow RGB, Z on the matrix, 880 Hz. Stays on |
| `HEAL` | green RGB, an arrow rises on the matrix, rising tone. Stays on |
| `HIT` | red double flash and a low buzz, then back to rest |
| `WIN` | a 3 s show on everything with a tune, then dark |
| `OFF` | everything off; the matrix goes back to its `SHOW` symbol, if one is set |
| `SHOW FIRE` / `SHIELD` / `LIGHT` / `HEAL` | keeps that symbol on the matrix, breathing, when nothing else plays |
| `SHOW NONE` | clears the symbol |
| `TEST` | plays every effect in turn (about 9 s) |

Keypad:

- Right after power-up or reset, before any command: `1` FIRE, `2` SHIELD, `3` LIGHT, `4` HEAL, `5` HIT, `6` WIN,
  `0` OFF, `D` plays everything. Tests the box without the game.
- After the first command, every key is sent to the game as `KEY A`, `KEY 1`, ... and does nothing on the box.

![Wiring](wiring.png)
