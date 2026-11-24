# Wizard box (Arduino Mega 2560)

The quest's hardware feedback: today's red, blue and yellow LEDs and buzzer, plus an RGB LED, an 8x8 LED matrix
(MAX7219) and a 4x4 keypad. Sketch: `wizard_box/wizard_box.ino`. No libraries needed.

- **No rewiring.** Today's parts stay where `WIzard_game_LED_BUZZ.ino` has them (5, 8, 10, 13). The new parts use
  free pins.
- **Works with today's game unchanged.** Same commands and the same answer (`Spell cast: <command>`), which the game
  uses to find the board.
- **Never waits.** No `delay()`: an `OFF` ends any effect at once. Replies leave through a queue.

## Wiring

| Part | Mega pins | Notes |
|---|---|---|
| Red, blue, yellow LED | 5, 8, 10 | as today (each through its resistor to GND) |
| Passive buzzer | 13 | as today. Optional: 100 Ω in series protects the pin |
| RGB LED, common cathode | R 2, G 3, B 4 | 220 Ω on each colour leg; the long leg to GND. Common anode: long leg to 5V and set `RGB_COMMON_ANODE = true` |
| MAX7219 8x8 module | DIN 23, CS 25, CLK 27, VCC 5V, GND | in the order of the module's input header |
| 4x4 keypad (8 pins, left to right) | R1-R4: 22, 24, 26, 28; C1-C4: 30, 32, 34, 36 | one straight row of the double header; no resistors (the Mega's pull-ups are used) |
| reserved | 0/1 USB serial, 44 servo, 49-53 RFID | do not use |

Why these pins: `tone()` takes timer 2 (PWM on 9 and 10), a servo would take timer 5 (44-46). Pins 2, 3 and 4 are PWM
on timers 3 and 0, which neither touches. Slide 12 of the "what comes next" proposal assumed the buzzer on 8 and the LEDs
on 22-26; the team's sketch has them on 13 and 5/8/10, so this design keeps those.

Power: everything runs from the laptop's USB. The matrix at brightness 6 of 15 draws at most ~130 mA with every dot on
(`HIT` flashes the full panel for 0.1 s).

## Commands (9600 baud, one per line, any case)

| Game sends | LEDs | RGB | Matrix | Sound | |
|---|---|---|---|---|---|
| `FIRE` | red | flickering red-orange | flame | 220 Hz, 0.4 s | Ignite (thrust); as today |
| `SHIELD` | blue | silver-white, breathing | circle | 523 Hz, 0.8 s | Shield (circle); the RGB colour is new |
| `LIGHT` | yellow | violet | zigzag (Z) | 880 Hz, 0.5 s | Disintegration (zigzag); the RGB colour is new |
| `OFF` | off | off | back to the `SHOW` symbol | off | as today |
| `HEAL` | - | light blue, fades in | arrow rises | 440 -> 1320 Hz, 0.9 s | Levitation (swipe up); new |
| `WIN` | chase | colour wheel | rings, then a sun | short tune | new, 3 s, then dark |
| `HIT` | - | red double flash | full flash | low buzz | new, 0.45 s, then rest |
| `OPEN` | all three blink once | warm gold, fading | a check mark, drawn in from the left | 784 then 1175 Hz | the right code at the code door; new, 1.2 s, then rest (the code is cleared) |
| `SHOW FIRE`/`SHIELD`/`LIGHT`/`HEAL`/`NONE` | - | - | the resting symbol, breathing | - | new |
| `SHOW CODE cccc` | - | - | the code door: four characters, each `1`-`9` or `_`, cycled (0.6 s each, 0.2 s dark between, 1.0 s pause after the fourth) with the key echo's digits; `_` is an empty slot, a blinking underline (`SHOW CODE ____`: "type now") | - | new |
| `SHOW BAR n` | - | - | the dragon's health: a framed bar with `n` of 8 columns lit (`n` = 0-8), steady | - | new |
| `TEST` | every effect in turn | | | | new, ~9 s |

FIRE, SHIELD, LIGHT and HEAL stay on until the next command, as today. Any command ends the running effect.
`SHOW` sets what the matrix shows when nothing else runs (the next rune at the door, an enemy's weakness); `OFF` keeps
it, `SHOW NONE` and the end of `WIN` clear it. `SHOW CODE` is kept the same way and shows under a key's echo; any other
`SHOW` replaces it, and `OPEN` (the right code) clears it. `SHOW CODE 47` (too short), `SHOW CODE 4x21` or a `0`
answer `Unknown command`. `SHOW BAR n` is kept through `OFF` and `HIT` too; any other `SHOW`, `SHOW NONE` or the end of
`WIN` clears it. `SHOW BAR 9` or a bare `SHOW BAR` answer `Unknown command`.

The RGB colours follow the spells' colours on the screen (24 Nov 2026: one gesture, one spell): Ignite orange,
Shield silver-white, Disintegration violet, Levitation light blue; `OPEN` is warm gold, no spell's colour.

The box answers every known command with `Spell cast: <command>`, anything else with `Unknown command: <line>` (and
changes nothing). A keypad key sends `KEY <k>` (`0-9`, `A-D`, `*`, `#`), but only after the first command since
power-up or reset, so a key press can never come before the answer to the game's `OFF` probe.

**Without a game** (nothing received since power-up or reset) the keypad tests the box: `1` FIRE, `2` SHIELD,
`3` LIGHT, `4` HEAL, `5` HIT, `6` WIN, `7` OPEN, `0` OFF, `D` TEST. Other keys show their letter.

## Flash and test

1. Arduino IDE: Tools > Board > Arduino Mega or Mega 2560; Tools > Port > the Mega's port. Open
   `wizard_box/wizard_box.ino`, Upload. It compiles to about 10.6 KB of flash and 0.8 KB of RAM.
2. Power-up: the LEDs blink red, blue, yellow, the RGB goes red, green, blue and the matrix fills from the left, then
   all goes dark. If the symbols later look turned or mirrored, change `MATRIX_ROTATION` / `MATRIX_MIRROR`.
3. Without the laptop's game: press `D` on the keypad. Every effect plays once.
4. Serial Monitor at 9600 baud, line ending "Newline": `OFF` answers `Spell cast: OFF`; `TEST` plays everything;
   `WIN` then quickly `OFF` stops the show at once; keys now print `KEY A` and so on.
5. Close the Serial Monitor (only one program can hold the port), start the game. `Player.log` shows
   `connected to the wizard Arduino on COM<n>`.

`test/run-tests.sh` runs the sketch on a computer against a simulated board (95 checks: every answer, the effects,
`OFF` during `WIN` within 0.1 s, the keypad, no waiting). It needs only a C++ compiler.

## What the game sends (with `-quest-box wizard`)

| Moment | Commands |
|---|---|
| Ignite (thrust) | `SHOW FIRE` when its stage goes live, `FIRE` on success, `OFF` after 1 s |
| Shield (circle) | `SHOW SHIELD`, `SHIELD` |
| Disintegration (zigzag) | `SHOW LIGHT`, `LIGHT` |
| Levitation (swipe up) | `SHOW HEAL`, `HEAL` |
| The title's rune circle | `SHOW SHIELD`, `SHIELD` when the player is ready, `WIN` when the circle starts the quest |
| The code door | `SHOW CODE ____`, `HIT` for a wrong code, `OPEN` for the right one, `SHOW CODE dddd` as the help |
| The dragon fight (with `-quest-box-health`) | `SHOW BAR n`, the dragon's health in eighths, at every hit |
| A ward hit, the dawn | `HIT`; `WIN` |
- The keypad (done in the game, spec 8.6): `ArduinoLink` queues every line the board sends by itself and raises it
  on Unity's main thread, and its `OFF` probe skips `KEY` lines. The quest's `QuestKeypad` listens: the code door's
  digits, `*` clears; outside the code door `A`/`B`/`C` pick the next run's length, `#` twice restarts, `*` twice skips.

```csharp
ArduinoLink.Instance.LineReceived += line =>          // "KEY 4", "KEY *", "KEY A" ... (never "Spell cast: ...")
{
    if (ArduinoLink.IsKeyLine(line)) Debug.Log("key " + line[4]);
};
```

- `SHOW` for the rune door (the next rune) and the enemies (their weakness), and `SHOW NONE` on restart.
