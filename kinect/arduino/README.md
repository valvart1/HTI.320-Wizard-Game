# Wizard box (Arduino Mega 2560)

Sketch: `wizard_box/wizard_box.ino` (WizardBox3, no libraries). An RGB LED, an 8x8 LED matrix (MAX7219) and a 4x4
keypad; the pins are set at the top of the sketch.

## Commands (USB serial, 9600 baud, one per line, any case)

| Command | RGB LED | Matrix |
|---|---|---|
| `FIRE` | flickering red-orange | flame |
| `SHIELD` | silver-white, breathing | circle |
| `LIGHT` or `ZIGZAG` | violet | zigzag |
| `HEAL` or `LEVITATE` | light blue, fading in | arrow rises |
| `HIT` | red double flash, 0.45 s | full flash |
| `OPEN` | gold 2 s, fading 1 s | check mark; clears the code |
| `WIN` | colour wheel, 6 s | rings, then a sun; then clears the matrix |
| `OFF` | ends the effect; a spell stays at least 7 s (2 s with `BG`) | back to the resting display |
| `OFF NOW` | ends everything at once | back to the resting display |
| `SHOW FIRE` / `SHIELD` / `LIGHT` / `HEAL` / `ZIGZAG` / `LEVITATE` / `NONE` | - | the resting symbol, breathing |
| `SHOW CODE cccc` | - | four characters (`0`-`9`, `_` = empty, blinking), cycled |
| `SHOW BAR n` | - | the dragon's health, `n` of 8 columns (0-8) |
| `BG r g b` | the game's background colour (0-255 each) as the resting glow | - |
| `TEST` | every effect once | every effect once |

The box answers `Spell cast: <command>` (`BG` normalised: `Spell cast: BG 40 60 120`), anything else
`Unknown command: <line>`. After the first command a key sends `KEY <k>`; before it, keys `1`-`7` play the effects,
`0` stops, `D` runs `TEST`.

**Background and spell fade:** `BG` makes the RGB LED glow at 80% of the screen's colour (gliding 0.5 s); while a `BG`
came in the last 5 s, a spell shows its colour 2 s and then fades 0.8 s into the glow, and `HIT`, `OPEN`, `WIN` and
`OFF` return to it. Without `BG` the box rests dark and holds a spell 7 s.

Tests: `sh test/run-tests.sh` runs the sketch against a simulated board (needs only a C++ compiler).
