/*
  Wizard Quest hardware box -- Arduino Mega 2560
  Revised from WizardBox2: RGB LED + 4x4 keypad + MAX7219 8x8 matrix ONLY.
  No individual LEDs, no buzzer, no LCD.

  WIRING
    RGB LED: R->330ohm->D44, G->330ohm->D45, B->330ohm->D46
             common -> GND (common-cathode, default)
    Matrix (MAX7219 input header): DIN D30, CS D31, CLK D32, VCC 5V, GND GND
    Keypad R1-R4 -> D8,D7,D6,D5; C1-C4 -> D4,D3,D2,D22
    IMPORTANT: move fourth keypad column from D1 (TX) to D22!

  Protocol (USB serial, 9600 baud, newline-terminated, case-insensitive)
    Unity -> Arduino:
      FIRE, SHIELD, LIGHT, HEAL, HIT, WIN, OPEN, OFF, OFF NOW, TEST
      ZIGZAG alias for LIGHT, LEVITATE alias for HEAL
      SHOW FIRE|SHIELD|LIGHT|HEAL|ZIGZAG|LEVITATE|NONE
      SHOW CODE cccc   (0-9 or '_' per character)
      SHOW BAR n       (0 through 8)
    Arduino -> Unity:
      Spell cast: <command>      accepted command / OFF probe response
      Unknown command: <command>
      KEY <key>                  keypad press after first host command

  Regular spells have a 7-second minimum visible duration, even when Unity sends OFF early.
  OFF NOW bypasses the minimum, and SHOW commands take priority on the matrix.
  Existing non-blocking animations, resting displays, and keypad test mode retained.
  Before the first host command, keypad keys 1-7 and D demo the effects;
  0 clears. After the first host command, all keys are sent as KEY <key>.
  The Unity game (not Arduino) verifies the door password and sends OPEN.

  No external libraries required: the matrix and keypad are driven directly.
*/

// ------------------------------------------------------------------ pins

// RGB LED: three PWM-capable Mega pins.
const uint8_t PIN_RGB_RED = 44;
const uint8_t PIN_RGB_GREEN = 45;
const uint8_t PIN_RGB_BLUE = 46;

// MAX7219 matrix module: in the order of the module's input header (VCC GND DIN CS CLK).
const uint8_t PIN_MATRIX_DIN = 30;
const uint8_t PIN_MATRIX_CS = 31;
const uint8_t PIN_MATRIX_CLK = 32;

// 4x4 keypad, its 8 pins left to right: R1 R2 R3 R4 C1 C2 C3 C4, on one straight row of the double header.
const uint8_t KEYPAD_ROW_PINS[4] = {8, 7, 6, 5};
const uint8_t KEYPAD_COL_PINS[4] = {4, 3, 2, 22};

// D0/D1 are reserved for USB serial. D44-D46 are dedicated to RGB. SPI pins remain free.

// ------------------------------------------------------------------ settings

const long BAUD = 9600;
const bool RGB_COMMON_ANODE = false;                // set true if the RGB LED common leg goes to +5V
const uint8_t RGB_BALANCE[3] = {255, 140, 200};     // green looks brightest; tune until white looks white
const uint8_t MATRIX_BRIGHTNESS = 6;                // 0-15. 4-8 is plenty; 15 with all dots on draws ~300 mA
const uint32_t SPELL_MIN_MS = 7000UL;              // 7 seconds minimum for Fire, Shield, ZigZag, Levitate
const uint16_t SPELL_AFTERGLOW_FADE_MS = 1200;      // fade RGB during the final 1.2 seconds after SHOW
const uint8_t MATRIX_ROTATION = 0;                  // quarter turns clockwise, if the symbols appear turned
const bool MATRIX_MIRROR = false;                   // if they appear mirrored

// Spell colours on the RGB LED (before per-channel balance); preserve the Unity visual palette.
const uint8_t COLOR_FIRE[3] = {255, 40, 0};
const uint8_t COLOR_SHIELD[3] = {170, 200, 255};  // silver-white: Shield (circle), as on the screen
const uint8_t COLOR_LIGHT[3] = {170, 0, 255};     // violet: Disintegration (zigzag); on screen #B98CFF, saturated for an LED
const uint8_t COLOR_HEAL[3] = {60, 160, 255};     // light blue: Levitation (swipe up), as on the screen
const uint8_t COLOR_HIT[3] = {255, 0, 0};
const uint8_t COLOR_OPEN[3] = {255, 190, 90};     // warm gold: the right code (OPEN), no spell's colour

// ------------------------------------------------------------------ matrix pictures (row 0 = top, bit 7 = left)

enum Symbol : uint8_t {
  SYM_NONE, SYM_FLAME, SYM_FLAME2, SYM_CIRCLE, SYM_ZIGZAG, SYM_ARROW,
  SYM_SUN, SYM_RING1, SYM_RING2, SYM_RING3, SYM_RING4, SYM_FULL, SYM_CHECK, SYM_COUNT
};

const uint8_t SYMBOLS[SYM_COUNT][8] PROGMEM = {
  {0, 0, 0, 0, 0, 0, 0, 0},  // NONE
  {                          // FLAME: Ignite (thrust), FIRE
    0b00001000,
    0b00011000,
    0b00011100,
    0b00111100,
    0b01110110,
    0b01100110,
    0b01100110,
    0b00111100,
  },
  {                          // FLAME2: the flame's second frame (it flickers)
    0b00010000,
    0b00011000,
    0b00111000,
    0b00111100,
    0b01101110,
    0b01100110,
    0b01100110,
    0b00111100,
  },
  {                          // CIRCLE: Shield (circle), SHIELD
    0b00111100,
    0b01000010,
    0b10000001,
    0b10000001,
    0b10000001,
    0b10000001,
    0b01000010,
    0b00111100,
  },
  {                          // ZIGZAG: Disintegration (zigzag), LIGHT
    0b11111111,
    0b00000011,
    0b00000110,
    0b00001100,
    0b00011000,
    0b00110000,
    0b01100000,
    0b11111111,
  },
  {                          // ARROW: Levitation (swipe up), HEAL
    0b00011000,
    0b00111100,
    0b01111110,
    0b11011011,
    0b00011000,
    0b00011000,
    0b00011000,
    0b00011000,
  },
  {                          // SUN: the end of WIN (dawn)
    0b10011001,
    0b01000010,
    0b00111100,
    0b10111101,
    0b10111101,
    0b00111100,
    0b01000010,
    0b10011001,
  },
  {0, 0, 0, 0b00011000, 0b00011000, 0, 0, 0},                                      // RING1
  {0, 0, 0b00111100, 0b00100100, 0b00100100, 0b00111100, 0, 0},                    // RING2
  {0, 0b01111110, 0b01000010, 0b01000010, 0b01000010, 0b01000010, 0b01111110, 0},  // RING3
  {0xFF, 0x81, 0x81, 0x81, 0x81, 0x81, 0x81, 0xFF},                                // RING4
  {0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF},                                // FULL
  {                          // CHECK: the right code (OPEN)
    0b00000000,
    0b00000001,
    0b00000011,
    0b00000110,
    0b10001100,
    0b11011000,
    0b01110000,
    0b00100000,
  },
};

// Keypad keys as 5x7 letters (shown briefly when pressed), in the order of KEY_GLYPH_ORDER.
const char KEY_GLYPH_ORDER[] = "0123456789ABCD*#";
const uint8_t KEY_GLYPHS[16][7] PROGMEM = {
  {0b01110, 0b10001, 0b10011, 0b10101, 0b11001, 0b10001, 0b01110},  // 0
  {0b00100, 0b01100, 0b00100, 0b00100, 0b00100, 0b00100, 0b01110},  // 1
  {0b01110, 0b10001, 0b00001, 0b00010, 0b00100, 0b01000, 0b11111},  // 2
  {0b11111, 0b00010, 0b00100, 0b00010, 0b00001, 0b10001, 0b01110},  // 3
  {0b00010, 0b00110, 0b01010, 0b10010, 0b11111, 0b00010, 0b00010},  // 4
  {0b11111, 0b10000, 0b11110, 0b00001, 0b00001, 0b10001, 0b01110},  // 5
  {0b00110, 0b01000, 0b10000, 0b11110, 0b10001, 0b10001, 0b01110},  // 6
  {0b11111, 0b00001, 0b00010, 0b00100, 0b01000, 0b01000, 0b01000},  // 7
  {0b01110, 0b10001, 0b10001, 0b01110, 0b10001, 0b10001, 0b01110},  // 8
  {0b01110, 0b10001, 0b10001, 0b01111, 0b00001, 0b00010, 0b01100},  // 9
  {0b01110, 0b10001, 0b10001, 0b11111, 0b10001, 0b10001, 0b10001},  // A
  {0b11110, 0b10001, 0b10001, 0b11110, 0b10001, 0b10001, 0b11110},  // B
  {0b01110, 0b10001, 0b10000, 0b10000, 0b10000, 0b10001, 0b01110},  // C
  {0b11100, 0b10010, 0b10001, 0b10001, 0b10001, 0b10010, 0b11100},  // D
  {0b00000, 0b00100, 0b10101, 0b01110, 0b10101, 0b00100, 0b00000},  // *
  {0b01010, 0b01010, 0b11111, 0b01010, 0b11111, 0b01010, 0b01010},  // #
};

const char KEYMAP[4][4] = {
  {'1', '2', '3', 'A'},
  {'4', '5', '6', 'B'},
  {'7', '8', '9', 'C'},
  {'*', '0', '#', 'D'},
};

// ------------------------------------------------------------------ state

enum Effect : uint8_t { FX_NONE, FX_BOOT, FX_FIRE, FX_SHIELD, FX_LIGHT, FX_HEAL, FX_HIT, FX_WIN, FX_OPEN };

const uint16_t BOOT_MS = 600;     // the self-check sweep at power-up / when the game connects (silent)
const uint16_t HIT_MS = 450;
const uint16_t WIN_MS = 6000;
const uint16_t OPEN_MS = 3000;    // longer door-opening gold effect
const uint16_t KEY_ECHO_MS = 400;
const uint16_t CODE_CHAR_MS = 600;   // SHOW CODE: each character shows 0.6 s,
const uint16_t CODE_STEP_MS = 800;   //   then 0.2 s dark before the next,
const uint16_t CODE_CYCLE_MS = 4000; //   and after the fourth a pause of 1.0 s (4 x 0.8 - 0.2 + 1.0)
const uint16_t CODE_BLINK_MS = 200;  // an empty slot's underline blinks: 0.2 s on, 0.2 s off
const uint8_t KEY_SCAN_MS = 10;
const uint8_t KEY_STABLE_SCANS = 3;

Effect fx = FX_NONE;
uint32_t fxStart = 0;

// Keep a spell visible for SPELL_MIN_MS, even if the game sends OFF too soon.
// After SHOW CODE/BAR/SYMBOL replaces the animation, the RGB keeps a fading afterglow.
bool spellHoldActive = false;
bool offRequested = false;
uint32_t spellHoldStart = 0;
uint8_t spellHoldColor[3] = {0, 0, 0};
Symbol pinned = SYM_NONE;         // the matrix's resting symbol (SHOW)
char code[5] = "";                // SHOW CODE: the four characters the resting display cycles ("" = none)
int8_t pinnedBar = -1;            // SHOW BAR n: the dragon's health as n lit columns (0-8); -1 = none
uint32_t codeStart = 0;

int8_t echoGlyph = -1;            // index into KEY_GLYPHS, or -1
uint32_t echoUntil = 0;

const Effect TEST_EFFECTS[] = {FX_FIRE, FX_SHIELD, FX_LIGHT, FX_HEAL, FX_HIT, FX_WIN};
const uint16_t TEST_MS[] = {4000, 4000, 4000, 4000, 700, 6200};  // shorter preview per spell than normal hold
const int8_t TEST_STEPS = 6;
int8_t testStep = -1;             // -1 = no self-test running
uint32_t testNextAt = 0;

bool hostSeen = false;            // the game (or a Serial Monitor) has sent a command since power-up

char rxLine[33];
uint8_t rxLength = 0;
bool rxOverflow = false;

char txQueue[200];
uint8_t txHead = 0, txTail = 0;

char keyCandidate = 0;
uint8_t keyStableScans = 0;
char keyDown = 0;
uint32_t nextScanAt = 0;

int16_t shownRgb[3] = {-1, -1, -1};
uint8_t shownRows[8] = {0, 0, 0, 0, 0, 0, 0, 0};
uint8_t shownIntensity = MATRIX_BRIGHTNESS;

// ------------------------------------------------------------------ small helpers

bool reached(uint32_t now, uint32_t at) {
  return (int32_t)(now - at) >= 0;
}

uint8_t noise8(uint32_t n) {
  return (uint8_t)((n * 2654435761UL) >> 24);
}

void scaleColor(const uint8_t color[3], uint8_t level, uint8_t out[3]) {
  for (uint8_t i = 0; i < 3; i++) out[i] = (uint16_t)color[i] * level / 255;
}

void hueColor(uint16_t hue, uint8_t out[3]) {
  uint8_t f = (uint8_t)((hue % 60) * 255 / 60);
  switch ((hue / 60) % 6) {
    case 0: out[0] = 255; out[1] = f; out[2] = 0; break;
    case 1: out[0] = 255 - f; out[1] = 255; out[2] = 0; break;
    case 2: out[0] = 0; out[1] = 255; out[2] = f; break;
    case 3: out[0] = 0; out[1] = 255 - f; out[2] = 255; break;
    case 4: out[0] = f; out[1] = 0; out[2] = 255; break;
    default: out[0] = 255; out[1] = 0; out[2] = 255 - f; break;
  }
}

void loadSymbol(Symbol symbol, uint8_t frame[8]) {
  for (uint8_t row = 0; row < 8; row++) frame[row] = pgm_read_byte(&SYMBOLS[symbol][row]);
}

void loadGlyph(int8_t glyph, uint8_t frame[8]) {
  for (uint8_t row = 0; row < 7; row++) frame[row] = pgm_read_byte(&KEY_GLYPHS[glyph][row]) << 2;
  frame[7] = 0;
}

// SHOW CODE's resting display at this moment: one character after the other, with the key echo's digit glyphs; an
// empty slot ('_') is an underline in the glyphs' bottom row that blinks. Dark between characters and in the pause.
void loadCode(uint32_t now, uint8_t frame[8]) {
  for (uint8_t row = 0; row < 8; row++) frame[row] = 0;
  uint32_t t = (now - codeStart) % CODE_CYCLE_MS;
  uint8_t slot = (uint8_t)(t / CODE_STEP_MS);
  if (slot >= 4 || t % CODE_STEP_MS >= CODE_CHAR_MS) return;
  char c = code[slot];
  if (c == '_') {
    if ((t % CODE_STEP_MS) / CODE_BLINK_MS % 2 == 0) frame[6] = 0b11111 << 2;
    return;
  }
  const char* at = strchr(KEY_GLYPH_ORDER, c);
  if (at) loadGlyph((int8_t)(at - KEY_GLYPH_ORDER), frame);
}

// The health bar (SHOW BAR n): a frame on rows 1 and 6, rows 2-5 filled from the left for n columns. No side edges,
// so all nine levels look different (1 is not the empty frame, 7 is not the full bar).
void loadBar(uint8_t columns, uint8_t frame[8]) {
  uint8_t fill = columns >= 8 ? 0xFF : (uint8_t)(0xFF << (8 - columns));
  for (uint8_t row = 0; row < 8; row++) frame[row] = 0;
  frame[1] = 0xFF;
  frame[6] = 0xFF;
  for (uint8_t row = 2; row <= 5; row++) frame[row] = fill;
}

// What the matrix shows at rest (no effect running): the code, else the health bar (both steady), else the SHOW
// symbol (which breathes).
void loadResting(uint32_t now, uint8_t frame[8], uint8_t* intensity) {
  if (code[0]) {
    loadCode(now, frame);                                  // steady brightness: the digits must be easy to read
  } else if (pinnedBar >= 0) {
    loadBar((uint8_t)pinnedBar, frame);                    // the dragon's health: steady, so the class can read it
  } else if (pinned != SYM_NONE) {                         // the resting symbol breathes: waiting for a spell
    loadSymbol(pinned, frame);
    uint16_t phase = now % 1600;
    uint16_t tri = phase < 800 ? phase : 1600 - phase;
    *intensity = (uint8_t)(1 + (uint32_t)(MATRIX_BRIGHTNESS - 1) * tri / 800);
  }
}

// ------------------------------------------------------------------ serial out (never blocks)

bool queueLine(const char* prefix, const char* text) {
  uint8_t used = (uint8_t)((txHead + sizeof(txQueue) - txTail) % sizeof(txQueue));
  uint8_t needed = (uint8_t)(strlen(prefix) + strlen(text) + 2);
  if (used + needed >= sizeof(txQueue)) return false;   // full: drop the whole line, never half of it
  const char* parts[2] = {prefix, text};
  for (uint8_t p = 0; p < 2; p++) {
    for (const char* c = parts[p]; *c; c++) {
      txQueue[txHead] = *c;
      txHead = (uint8_t)((txHead + 1) % sizeof(txQueue));
    }
  }
  txQueue[txHead] = '\r';
  txHead = (uint8_t)((txHead + 1) % sizeof(txQueue));
  txQueue[txHead] = '\n';
  txHead = (uint8_t)((txHead + 1) % sizeof(txQueue));
  return true;
}

void pumpSerialOut() {
  while (txTail != txHead && Serial.availableForWrite() > 0) {
    Serial.write((uint8_t)txQueue[txTail]);
    txTail = (uint8_t)((txTail + 1) % sizeof(txQueue));
  }
}

// ------------------------------------------------------------------ MAX7219

void matrixWrite(uint8_t reg, uint8_t value) {
  digitalWrite(PIN_MATRIX_CS, LOW);
  uint16_t word = ((uint16_t)reg << 8) | value;
  for (int8_t bit = 15; bit >= 0; bit--) {          // MSB first, read on the rising clock edge
    digitalWrite(PIN_MATRIX_DIN, (word >> bit) & 1);
    digitalWrite(PIN_MATRIX_CLK, HIGH);
    digitalWrite(PIN_MATRIX_CLK, LOW);
  }
  digitalWrite(PIN_MATRIX_CS, HIGH);                // latch
}

void matrixBegin() {
  pinMode(PIN_MATRIX_DIN, OUTPUT);
  pinMode(PIN_MATRIX_CLK, OUTPUT);
  pinMode(PIN_MATRIX_CS, OUTPUT);
  digitalWrite(PIN_MATRIX_CLK, LOW);
  digitalWrite(PIN_MATRIX_CS, HIGH);
  matrixWrite(0x0F, 0);                  // display test off
  matrixWrite(0x09, 0);                  // no digit decoding: raw dots
  matrixWrite(0x0B, 7);                  // scan all 8 rows
  matrixWrite(0x0A, MATRIX_BRIGHTNESS);
  for (uint8_t row = 0; row < 8; row++) matrixWrite(row + 1, 0);
  matrixWrite(0x0C, 1);                  // wake up
}

void orient(const uint8_t in[8], uint8_t out[8]) {
  for (uint8_t y = 0; y < 8; y++) out[y] = 0;
  for (uint8_t y = 0; y < 8; y++) {
    for (uint8_t x = 0; x < 8; x++) {
      if (!((in[y] >> (7 - x)) & 1)) continue;
      uint8_t sx = x, sy = y;
      for (uint8_t turn = 0; turn < (MATRIX_ROTATION & 3); turn++) {
        uint8_t t = sx;
        sx = 7 - sy;
        sy = t;
      }
      if (MATRIX_MIRROR) sx = 7 - sx;
      out[sy] |= (uint8_t)(1 << (7 - sx));
    }
  }
}

void showMatrix(const uint8_t frame[8], uint8_t intensity) {
  uint8_t rows[8];
  orient(frame, rows);
  for (uint8_t row = 0; row < 8; row++) {
    if (rows[row] != shownRows[row]) {
      matrixWrite(row + 1, rows[row]);
      shownRows[row] = rows[row];
    }
  }
  if (intensity != shownIntensity) {
    matrixWrite(0x0A, intensity);
    shownIntensity = intensity;
  }
}

// ------------------------------------------------------------------ RGB LED

void showRgb(const uint8_t color[3]) {
  const uint8_t pins[3] = {PIN_RGB_RED, PIN_RGB_GREEN, PIN_RGB_BLUE};
  for (uint8_t i = 0; i < 3; i++) {
    if (shownRgb[i] == color[i]) continue;
    uint16_t perceived = (uint16_t)color[i] * color[i] / 255;        // rough gamma: half value looks half bright
    uint8_t duty = (uint8_t)(perceived * RGB_BALANCE[i] / 255);
    analogWrite(pins[i], RGB_COMMON_ANODE ? 255 - duty : duty);
    shownRgb[i] = color[i];
  }
}

// ------------------------------------------------------------------ effects

bool isSpellEffect(Effect effect) {
  return effect == FX_FIRE || effect == FX_SHIELD ||
         effect == FX_LIGHT || effect == FX_HEAL;
}

void startEffect(Effect effect, uint32_t now) {
  fx = effect;
  fxStart = now;
  echoGlyph = -1;
  offRequested = false;
  spellHoldActive = isSpellEffect(effect);
  if (spellHoldActive) {
    spellHoldStart = now;
    const uint8_t* color = COLOR_FIRE;
    if (effect == FX_SHIELD) color = COLOR_SHIELD;
    if (effect == FX_LIGHT) color = COLOR_LIGHT;
    if (effect == FX_HEAL) color = COLOR_HEAL;
    for (uint8_t i = 0; i < 3; i++) spellHoldColor[i] = color[i];
  }
}

void stopEverything() {
  fx = FX_NONE;
  echoGlyph = -1;
  testStep = -1;
  spellHoldActive = false;
  offRequested = false;
}

// OFF honors a minimum spell duration. OFF NOW can stop immediately.
void requestOff(uint32_t now) {
  if (spellHoldActive && (uint32_t)(now - spellHoldStart) < SPELL_MIN_MS) {
    offRequested = true;
  } else {
    stopEverything();
  }
}

// Let SHOW CODE / SHOW BAR / SHOW <symbol> take over the matrix immediately.
// The RGB LED can keep its spell afterglow until the 7-second hold ends.
void revealRestingDisplay() {
  fx = FX_NONE;
  testStep = -1;
  echoGlyph = -1;
}

void endFinishedEffect(uint32_t now) {
  if (offRequested && spellHoldActive &&
      (uint32_t)(now - spellHoldStart) >= SPELL_MIN_MS) {
    stopEverything();
  }
  uint32_t t = now - fxStart;
  if (fx == FX_BOOT && t >= BOOT_MS) fx = FX_NONE;
  if (fx == FX_HIT && t >= HIT_MS) fx = FX_NONE;                       // short damage flash
  if (fx == FX_OPEN && t >= OPEN_MS) fx = FX_NONE;                     // gold door effect
  if (fx == FX_WIN && t >= WIN_MS) { fx = FX_NONE; pinned = SYM_NONE; code[0] = 0; pinnedBar = -1; }
}

void startTest(uint32_t now) {
  stopEverything();
  testStep = 0;
  testNextAt = now;
}

void updateTest(uint32_t now) {
  if (testStep < 0 || !reached(now, testNextAt)) return;
  if (testStep >= TEST_STEPS) {
    stopEverything();
    return;
  }
  startEffect(TEST_EFFECTS[testStep], now);
  testNextAt = now + TEST_MS[testStep];
  testStep++;
}

// Render RGB and matrix animations without blocking serial input or keypad scanning.
void render(uint32_t now) {
  uint32_t t = now - fxStart;
  uint8_t color[3] = {0, 0, 0};
  uint8_t frame[8] = {0, 0, 0, 0, 0, 0, 0, 0};
  uint8_t intensity = MATRIX_BRIGHTNESS;

  switch (fx) {
    case FX_BOOT: {   // quick RGB cycle and matrix sweep on startup
      if (t < 150) { color[0] = 255; }             // red
      else if (t < 300) { color[2] = 255; }       // blue
      else if (t < 450) { color[0] = 255; color[1] = 180; } // yellow
      uint8_t columns = t >= 400 ? 8 : (uint8_t)(t / 50);
      uint8_t mask = (uint8_t)(0xFF << (8 - columns));
      if (t < 450) for (uint8_t row = 0; row < 8; row++) frame[row] = mask;
      break;
    }
    case FX_FIRE:     // a flickering flame
      scaleColor(COLOR_FIRE, 150 + noise8(t / 70) % 106, color);
      loadSymbol((t / 180) % 2 ? SYM_FLAME2 : SYM_FLAME, frame);
      break;
    case FX_SHIELD: { // a slow breath
      uint16_t phase = t % 2000;
      uint16_t tri = phase < 1000 ? phase : 2000 - phase;
      scaleColor(COLOR_SHIELD, 170 + (uint32_t)85 * tri / 1000, color);
      loadSymbol(SYM_CIRCLE, frame);
      break;
    }
    case FX_LIGHT:
      scaleColor(COLOR_LIGHT, 255, color);
      loadSymbol(SYM_ZIGZAG, frame);
      break;
    case FX_HEAL: {   // levitation color fades in, the arrow rises into place
      scaleColor(COLOR_HEAL, t >= 800 ? 255 : (uint8_t)(t * 255 / 800), color);
      uint8_t drop = t >= 560 ? 0 : (uint8_t)(8 - t / 70);
      uint8_t arrow[8];
      loadSymbol(SYM_ARROW, arrow);
      for (uint8_t row = 0; row < 8; row++) frame[row] = row >= drop ? arrow[row - drop] : 0;
      break;
    }
    case FX_HIT: {
      bool flash = t < 120 || (t >= 220 && t < 340);
      if (flash) {
        scaleColor(COLOR_HIT, 255, color);
        loadSymbol(SYM_FULL, frame);
      } else {
        loadResting(now, frame, &intensity);
        intensity = MATRIX_BRIGHTNESS;
      }
      break;
    }
    case FX_WIN: {
      const uint16_t fadeStart = WIN_MS - 1000;
      if (t < fadeStart) hueColor((uint16_t)((t * 360 / 900) % 360), color);
      else if (t < WIN_MS) {
        uint8_t rainbow[3];
        hueColor((uint16_t)((t * 360 / 900) % 360), rainbow);
        scaleColor(rainbow, (uint8_t)((WIN_MS - t) * 255UL / 1000), color);
      }
      if (t < 1200) loadSymbol((Symbol)(SYM_RING1 + (t / 100) % 4), frame);
      else loadSymbol(SYM_SUN, frame);
      break;
    }
    case FX_OPEN: {   // hold gold for 2 seconds, then fade over 1 second
      const uint16_t fadeStart = OPEN_MS - 1000;
      uint8_t strength = t < fadeStart ? 255 :
        (t >= OPEN_MS ? 0 : (uint8_t)((OPEN_MS - t) * 255UL / 1000));
      scaleColor(COLOR_OPEN, strength, color);
      uint8_t columns = t >= 280 ? 8 : (uint8_t)(t / 35 + 1);
      uint8_t mask = columns >= 8 ? 0xFF : (uint8_t)(0xFF << (8 - columns));
      loadSymbol(SYM_CHECK, frame);
      for (uint8_t row = 0; row < 8; row++) frame[row] &= mask;
      break;
    }
    case FX_NONE:
      if (echoGlyph >= 0 && !reached(now, echoUntil)) {
        loadGlyph(echoGlyph, frame);     // a key's echo covers the resting display for 0.4 s
      } else {
        loadResting(now, frame, &intensity);
      }
      // SHOW can replace a spell on the matrix immediately while the RGB keeps glowing.
      if (spellHoldActive) {
        uint32_t elapsed = now - spellHoldStart;
        if (elapsed < SPELL_MIN_MS) {
          uint32_t remaining = SPELL_MIN_MS - elapsed;
          uint8_t strength = remaining >= SPELL_AFTERGLOW_FADE_MS ? 255 :
            (uint8_t)(remaining * 255UL / SPELL_AFTERGLOW_FADE_MS);
          scaleColor(spellHoldColor, strength, color);
        }
      }
      break;
  }

  showRgb(color);
  showMatrix(frame, intensity);
}

// ------------------------------------------------------------------ keypad

char scanKeypad() {
  char found = 0;
  for (uint8_t r = 0; r < 4; r++) {
    pinMode(KEYPAD_ROW_PINS[r], OUTPUT);
    digitalWrite(KEYPAD_ROW_PINS[r], LOW);
    delayMicroseconds(10);                       // let the line settle
    for (uint8_t c = 0; c < 4; c++) {
      if (!found && digitalRead(KEYPAD_COL_PINS[c]) == LOW) found = KEYMAP[r][c];
    }
    pinMode(KEYPAD_ROW_PINS[r], INPUT);          // idle rows float: two keys held never short two pins
  }
  return found;
}

void echoKey(char key, uint32_t now) {
  if (fx != FX_NONE) return;                            // never cover a running effect
  const char* at = strchr(KEY_GLYPH_ORDER, key);
  if (!at) return;
  echoGlyph = (int8_t)(at - KEY_GLYPH_ORDER);
  echoUntil = now + KEY_ECHO_MS;
}

void onKey(char key, uint32_t now) {
  if (hostSeen) {                                // the game decides what a key means
    char text[2] = {key, 0};
    queueLine("KEY ", text);
    echoKey(key, now);
    return;
  }
  switch (key) {                                 // no game: test the box from the keypad
    case '0': stopEverything(); break;
    case '1': testStep = -1; startEffect(FX_FIRE, now); break;
    case '2': testStep = -1; startEffect(FX_SHIELD, now); break;
    case '3': testStep = -1; startEffect(FX_LIGHT, now); break;
    case '4': testStep = -1; startEffect(FX_HEAL, now); break;
    case '5': testStep = -1; startEffect(FX_HIT, now); break;
    case '6': testStep = -1; startEffect(FX_WIN, now); break;
    case '7': testStep = -1; startEffect(FX_OPEN, now); break;
    case 'D': startTest(now); break;
    default: testStep = -1; echoKey(key, now); break;
  }
}

void updateKeypad(uint32_t now) {
  if (!reached(now, nextScanAt)) return;
  nextScanAt = now + KEY_SCAN_MS;
  char key = scanKeypad();
  if (key == keyCandidate) {
    if (keyStableScans < 255) keyStableScans++;
  } else {
    keyCandidate = key;
    keyStableScans = 1;
  }
  if (keyStableScans != KEY_STABLE_SCANS) return;   // act once, when a reading has held for ~30 ms
  if (key && key != keyDown) onKey(key, now);
  keyDown = key;
}

// ------------------------------------------------------------------ commands

Symbol symbolNamed(const char* name) {
  if (!strcmp(name, "FIRE")) return SYM_FLAME;
  if (!strcmp(name, "SHIELD")) return SYM_CIRCLE;
  if (!strcmp(name, "LIGHT") || !strcmp(name, "ZIGZAG")) return SYM_ZIGZAG;
  if (!strcmp(name, "HEAL") || !strcmp(name, "LEVITATE")) return SYM_ARROW;
  if (!strcmp(name, "NONE")) return SYM_NONE;
  return SYM_COUNT;                                 // not a symbol
}

// SHOW CODE cccc: exactly four characters, each a digit 0-9 or '_'. Replaces the SHOW symbol; the cycle starts over.
bool showCode(const char* text, uint32_t now) {
  while (*text == ' ') text++;
  if (strlen(text) != 4) return false;
  for (uint8_t i = 0; i < 4; i++) {
    if (!((text[i] >= '0' && text[i] <= '9') || text[i] == '_')) return false;
  }
  strcpy(code, text);
  codeStart = now;
  pinned = SYM_NONE;
  pinnedBar = -1;
  revealRestingDisplay();
  return true;
}

bool runCommand(const char* command, const char* argument, uint32_t now) {
  if (!strcmp(command, "SHOW")) {
    if (!strncmp(argument, "CODE ", 5)) return showCode(argument + 5, now);
    // SHOW BAR n (n = one digit 0-8): the dragon's health bar as the resting display.
    if (!strncmp(argument, "BAR ", 4)) {
      const char* n = argument + 4;
      if (n[0] < '0' || n[0] > '8' || n[1] != 0) return false;
      pinnedBar = (int8_t)(n[0] - '0');
      pinned = SYM_NONE;
      code[0] = 0;
      revealRestingDisplay();
      return true;
    }
    Symbol symbol = symbolNamed(argument);
    if (symbol == SYM_COUNT) return false;
    pinned = symbol;
    code[0] = 0;                                    // any other SHOW ends the code
    pinnedBar = -1;                                 // and the health bar
    revealRestingDisplay();
    return true;
  }
  // Immediate abort for resetting the scene; regular OFF preserves a spell's minimum hold.
  if (!strcmp(command, "OFF") && !strcmp(argument, "NOW")) { stopEverything(); return true; }
  if (*argument) return false;
  Effect effect = FX_NONE;
  if (!strcmp(command, "FIRE")) effect = FX_FIRE;
  else if (!strcmp(command, "SHIELD")) effect = FX_SHIELD;
  else if (!strcmp(command, "LIGHT") || !strcmp(command, "ZIGZAG")) effect = FX_LIGHT;
  else if (!strcmp(command, "HEAL") || !strcmp(command, "LEVITATE")) effect = FX_HEAL;
  else if (!strcmp(command, "HIT")) effect = FX_HIT;
  else if (!strcmp(command, "WIN")) effect = FX_WIN;
  else if (!strcmp(command, "OPEN")) { effect = FX_OPEN; code[0] = 0; }   // the door is open: the code is done
  else if (!strcmp(command, "OFF")) { requestOff(now); return true; }
  else if (!strcmp(command, "TEST")) { startTest(now); return true; }
  else return false;
  testStep = -1;
  startEffect(effect, now);
  return true;
}

void handleLine(char* line, uint32_t now) {
  while (*line == ' ' || *line == '\t') line++;
  uint8_t length = (uint8_t)strlen(line);
  while (length > 0 && (line[length - 1] == ' ' || line[length - 1] == '\t')) line[--length] = 0;
  if (length == 0) return;
  hostSeen = true;

  char command[33];
  strcpy(command, line);
  char* argument = strchr(command, ' ');
  if (argument) {
    *argument++ = 0;
    while (*argument == ' ') argument++;
  } else {
    argument = command + strlen(command);           // ""
  }

  if (runCommand(command, argument, now)) queueLine("Spell cast: ", line);
  else queueLine("Unknown command: ", line);
}

void readSerial(uint32_t now) {
  while (Serial.available() > 0) {
    char c = (char)Serial.read();
    if (c == '\n' || c == '\r') {
      if (rxOverflow) {
        hostSeen = true;
        queueLine("Unknown command: ", "(longer than 32 characters)");
      } else if (rxLength > 0) {
        rxLine[rxLength] = 0;
        handleLine(rxLine, now);
      }
      rxLength = 0;
      rxOverflow = false;
    } else if (rxLength < sizeof(rxLine) - 1) {
      rxLine[rxLength++] = (char)toupper(c);
    } else {
      rxOverflow = true;
    }
  }
}

// ------------------------------------------------------------------ Arduino

void setup() {
  pinMode(PIN_RGB_RED, OUTPUT);
  pinMode(PIN_RGB_GREEN, OUTPUT);
  pinMode(PIN_RGB_BLUE, OUTPUT);
  for (uint8_t i = 0; i < 4; i++) {
    pinMode(KEYPAD_ROW_PINS[i], INPUT);
    pinMode(KEYPAD_COL_PINS[i], INPUT_PULLUP);
  }
  matrixBegin();
  Serial.begin(BAUD);       // prints nothing on its own: the game's first line must be the answer to its OFF
  startEffect(FX_BOOT, millis());
}

void loop() {
  uint32_t now = millis();
  readSerial(now);
  updateKeypad(now);
  updateTest(now);
  endFinishedEffect(now);
  render(now);
  pumpSerialOut();
}
