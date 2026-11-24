# Wizard Game: Arduino box

Arduino Mega 2560 sketch for the Wizard Quest box: open `WizardBox/WizardBox.ino` in the Arduino IDE, board
**Arduino Mega or Mega 2560**, upload. No libraries needed. The pins (and the RGB LED type, the matrix orientation)
are set at the top of the sketch: change them there.

## Commands

Serial at 9600 baud, one command per line, any case. The box answers `Spell cast: <command>`, or
`Unknown command: <line>`.

| Command | What it shows |
|---|---|
| `FIRE` | Ignite (thrust): red LED, orange RGB, flame, 220 Hz |
| `SHIELD` | Shield (circle): blue LED, silver-white RGB, circle, 523 Hz |
| `LIGHT` | Disintegration (zigzag): yellow LED, violet RGB, zigzag, 880 Hz |
| `HEAL` | Levitation (swipe up): light blue RGB, rising arrow, rising tone |
| `OFF` | everything off (the `SHOW` picture stays) |
| `HIT` | red flash and a low buzz (a ward hit) |
| `OPEN` | the right code: check mark, gold flash, chime |
| `WIN` | 3 s light show and tune, then dark |
| `SHOW FIRE` / `SHIELD` / `LIGHT` / `HEAL` / `NONE` | the matrix's resting symbol |
| `SHOW CODE 4721` | the code's digits cycle on the matrix (`_` = empty slot) |
| `SHOW BAR 5` | the dragon's health bar (0-8 columns) |
| `TEST` | every effect once |

FIRE, SHIELD, LIGHT and HEAL stay on until the next command. Keypad keys are sent as `KEY 4`, `KEY *` and so on.
Without a game connected the keypad tests the box: `1`-`7` = FIRE, SHIELD, LIGHT, HEAL, HIT, WIN, OPEN, `0` = OFF,
`D` = TEST.
