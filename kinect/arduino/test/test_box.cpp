// Host test for wizard_box.ino: runs the real sketch against a simulated Mega.
// The mock decodes the MAX7219 bit stream, simulates the keypad matrix, and records the RGB LED and serial traffic.
// The pins come from the sketch's own constants (the mock is defined after the sketch); a check pins them to the
// team's wiring. Build and run: kinect/arduino/test/run-tests.sh
#include "Arduino.h"

#include <cstdio>
#include <deque>
#include <string>
#include <vector>

// ------------------------------------------------------------------ the sketch itself

#include "../wizard_box/wizard_box.ino"

// ------------------------------------------------------------------ simulated board

static unsigned long nowMs = 0;
static uint8_t pinLevel[70];
static uint8_t pinModeOf[70];
static int pwm[70];
static bool everOutput[70], everAnalog[70];
static long delayCalls = 0;
static unsigned long microsThisLoop = 0, worstMicrosPerLoop = 0;

static std::deque<char> rx;
static std::string tx;
static bool uartAt9600 = false;      // model the real UART: a 64-byte buffer that sends about 0.96 bytes per ms
static double uartUsed = 0;

// MAX7219
static uint16_t shiftReg = 0;
static uint8_t maxRegs[16];

// keypad: which key is held (row, col) or -1
static int heldRow = -1, heldCol = -1;

void pinMode(uint8_t pin, uint8_t mode) {
  pinModeOf[pin] = mode;
  if (mode == OUTPUT) everOutput[pin] = true;
  else pinLevel[pin] = mode == INPUT_PULLUP;
}

void digitalWrite(uint8_t pin, uint8_t value) {
  uint8_t old = pinLevel[pin];
  pinLevel[pin] = value ? 1 : 0;
  pwm[pin] = value ? 255 : 0;
  if (pin == PIN_MATRIX_CLK && !old && value && !pinLevel[PIN_MATRIX_CS])                 // CLK rise
    shiftReg = (uint16_t)((shiftReg << 1) | pinLevel[PIN_MATRIX_DIN]);
  if (pin == PIN_MATRIX_CS && !old && value) maxRegs[(shiftReg >> 8) & 0x0F] = shiftReg & 0xFF;   // CS rise: latch
}

int digitalRead(uint8_t pin) {
  for (int c = 0; c < 4; c++) {
    if (pin != KEYPAD_COL_PINS[c]) continue;
    if (heldRow >= 0 && heldCol == c && pinModeOf[KEYPAD_ROW_PINS[heldRow]] == OUTPUT &&
        pinLevel[KEYPAD_ROW_PINS[heldRow]] == LOW) return LOW;
    return HIGH;   // pulled up
  }
  return pinLevel[pin];
}

void analogWrite(uint8_t pin, int value) { pwm[pin] = value; pinLevel[pin] = value > 0; everAnalog[pin] = true; }
unsigned long millis() { return nowMs; }
void delayMicroseconds(unsigned int us) { microsThisLoop += us; }
void delay(unsigned long) { delayCalls++; }

MockSerial Serial;
void MockSerial::begin(long) {}
int MockSerial::available() { return (int)rx.size(); }
int MockSerial::read() { if (rx.empty()) return -1; char c = rx.front(); rx.pop_front(); return (uint8_t)c; }
int MockSerial::availableForWrite() { return uartAt9600 ? 63 - (int)uartUsed : 63; }
size_t MockSerial::write(uint8_t c) { tx.push_back((char)c); if (uartAt9600) uartUsed += 1; return 1; }

// ------------------------------------------------------------------ test helpers

static int failures = 0, checks = 0;
#define CHECK(cond, ...) do { checks++; if (!(cond)) { failures++; printf("  FAIL line %d: ", __LINE__); printf(__VA_ARGS__); printf("\n"); } } while (0)

static void run(unsigned long ms) {   // one loop() per simulated millisecond
  for (unsigned long i = 0; i < ms; i++) {
    microsThisLoop = 0;
    loop();
    if (microsThisLoop > worstMicrosPerLoop) worstMicrosPerLoop = microsThisLoop;
    if (uartAt9600) uartUsed = uartUsed > 0.96 ? uartUsed - 0.96 : 0;
    nowMs++;
  }
}
static void runTo(unsigned long t) { if (nowMs < t) run(t - nowMs); }   // the last loop() ran at t - 1

static void send(const char* text) { for (const char* c = text; *c; c++) rx.push_back(*c); }

static std::vector<std::string> takeLines() {
  std::vector<std::string> lines;
  size_t start = 0, nl;
  while ((nl = tx.find('\n', start)) != std::string::npos) {
    std::string line = tx.substr(start, nl - start);
    if (!line.empty() && line.back() == '\r') line.pop_back();
    lines.push_back(line);
    start = nl + 1;
  }
  tx.erase(0, start);
  return lines;
}

// Sends one command, runs 3 ms, returns the one answer (or how many lines came).
static std::string answer(const char* command) {
  send(command);
  send("\n");
  run(3);
  auto lines = takeLines();
  return lines.size() == 1 ? lines[0] : "(" + std::to_string(lines.size()) + " lines)";
}
static void quiet(const char* commands) { send(commands); run(3); takeLines(); }

// The picture on the panel, undoing nothing: MATRIX_ROTATION is 0, so register n = row n-1.
static void panel(uint8_t out[8]) { for (int r = 0; r < 8; r++) out[r] = maxRegs[r + 1]; }
static bool panelIs(Symbol s) {
  uint8_t p[8];
  panel(p);
  for (int r = 0; r < 8; r++) if (p[r] != SYMBOLS[s][r]) return false;
  return true;
}
static bool panelBlank() { uint8_t p[8]; panel(p); for (int r = 0; r < 8; r++) if (p[r]) return false; return true; }
static int red() { return pwm[PIN_RGB_RED]; }
static int green() { return pwm[PIN_RGB_GREEN]; }
static int blue() { return pwm[PIN_RGB_BLUE]; }
static bool rgbDark() { return red() == 0 && green() == 0 && blue() == 0; }
static bool allDark() { return rgbDark(); }   // the RGB LED is the box's only light (no plain LEDs, no buzzer)

// The colour the sketch shows (before the LED's gamma and balance), with a tolerance.
static bool colorIs(int r, int g, int b, int tolerance = 0) {
  return abs(shownRgb[0] - r) <= tolerance && abs(shownRgb[1] - g) <= tolerance && abs(shownRgb[2] - b) <= tolerance;
}
static const char* colorText() {
  static char text[40];
  snprintf(text, sizeof text, "%d %d %d", shownRgb[0], shownRgb[1], shownRgb[2]);
  return text;
}

// The character on the panel: a key glyph, '_' for SHOW CODE's empty slot (the underline), ' ' for dark, '?' else.
static char panelChar() {
  uint8_t p[8];
  panel(p);
  bool blank = true, underline = p[6] == (0b11111 << 2);
  for (int r = 0; r < 8; r++) {
    if (p[r]) blank = false;
    if (r != 6 && p[r]) underline = false;
  }
  if (blank) return ' ';
  if (underline) return '_';
  for (int g = 0; g < 16; g++) {
    bool same = p[7] == 0;
    for (int r = 0; r < 7 && same; r++) same = p[r] == (uint8_t)(KEY_GLYPHS[g][r] << 2);
    if (same) return KEY_GLYPH_ORDER[g];
  }
  return '?';
}

// Runs until this many ms after `start`, then says what the panel shows.
static char charAt(unsigned long start, unsigned long ms) {
  runTo(start + ms);
  return panelChar();
}

static void press(char key, unsigned long holdMs = 80) {
  for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) if (KEYMAP[r][c] == key) { heldRow = r; heldCol = c; }
  run(holdMs);
  heldRow = heldCol = -1;
  run(60);
}

static void section(const char* name) { printf("- %s\n", name); }

// The PWM duty the sketch's colour path gives a colour value on channel i (rough gamma, then balance).
static int dutyOf(int value, int i) { return (value * value / 255) * RGB_BALANCE[i] / 255; }

// ------------------------------------------------------------------ tests

int main() {
  section("the team's wiring: RGB 44/45/46, matrix DIN 30 CS 31 CLK 32, keypad R1-R4 8 7 6 5, C1-C4 4 3 2 22");
  CHECK(PIN_RGB_RED == 44 && PIN_RGB_GREEN == 45 && PIN_RGB_BLUE == 46, "RGB pins changed");
  CHECK(PIN_MATRIX_DIN == 30 && PIN_MATRIX_CS == 31 && PIN_MATRIX_CLK == 32, "matrix pins changed");
  CHECK(KEYPAD_ROW_PINS[0] == 8 && KEYPAD_ROW_PINS[1] == 7 && KEYPAD_ROW_PINS[2] == 6 && KEYPAD_ROW_PINS[3] == 5,
        "keypad rows changed");
  CHECK(KEYPAD_COL_PINS[0] == 4 && KEYPAD_COL_PINS[1] == 3 && KEYPAD_COL_PINS[2] == 2 && KEYPAD_COL_PINS[3] == 22,
        "keypad columns changed (the fourth must be D22, not D1/TX)");

  setup();

  section("power-up: a red, blue, yellow sweep, silent on serial, ends dark, matrix initialised");
  run(50);
  CHECK(red() > 0 && green() == 0 && blue() == 0, "boot sweep not red at 50 ms (%d %d %d)", red(), green(), blue());
  runTo(200);
  CHECK(red() == 0 && green() == 0 && blue() > 0, "boot sweep not blue at 200 ms");
  runTo(350);
  CHECK(red() > 0 && green() > 0 && blue() == 0, "boot sweep not yellow at 350 ms");
  runTo(2200);   // the game waits 2.2 s after opening the port
  CHECK(tx.empty(), "printed %zu bytes before any command (would spoil the game's probe)", tx.size());
  CHECK(maxRegs[0x0C] == 1 && maxRegs[0x09] == 0 && maxRegs[0x0B] == 7 && maxRegs[0x0F] == 0, "MAX7219 not set up");
  CHECK(maxRegs[0x0A] == MATRIX_BRIGHTNESS, "brightness %d", maxRegs[0x0A]);
  CHECK(allDark() && panelBlank(), "not dark after the boot sweep");

  section("the game's probe: OFF -> 'Spell cast: OFF' as the very first line");
  send("OFF\n");
  run(2);
  auto lines = takeLines();
  CHECK(lines.size() == 1 && lines[0] == "Spell cast: OFF", "got '%s'", lines.empty() ? "(nothing)" : lines[0].c_str());

  section("FIRE / SHIELD / LIGHT: answer, RGB lit, rune on the matrix, on until the next command");
  struct { const char* cmd; Symbol sym; } spells[] = {{"FIRE", SYM_FLAME}, {"SHIELD", SYM_CIRCLE}, {"LIGHT", SYM_ZIGZAG}};
  for (auto& s : spells) {
    std::string got = answer(s.cmd);
    CHECK(got == std::string("Spell cast: ") + s.cmd, "%s answered '%s'", s.cmd, got.c_str());
    run(2);
    CHECK(!rgbDark(), "%s RGB dark", s.cmd);
    CHECK(panelIs(s.sym), "%s rune not on the matrix", s.cmd);
    run(3000);
    CHECK(!rgbDark() && (panelIs(s.sym) || s.sym == SYM_FLAME), "%s did not stay on until the next command", s.cmd);
  }

  section("OFF keeps a spell 7 s (no game colour): LIGHT, 3 s old, stays until its 7 s, then dark");
  unsigned long t0 = nowMs - 3005;   // LIGHT started about 3 s ago
  CHECK(answer("OFF") == "Spell cast: OFF", "OFF not answered at once");
  runTo(t0 + 6950);
  CHECK(panelIs(SYM_ZIGZAG) && colorIs(170, 0, 255), "LIGHT ended before its 7 s (%s)", colorText());
  runTo(t0 + 7100);
  CHECK(allDark() && panelBlank(), "LIGHT still on after its 7 s (%s)", colorText());

  section("FIRE flickers: the flame changes frame and the red level moves");
  send("FIRE\n");
  int frames = 0, levels = 0, lastLevel = -1;
  bool lastWasFlame = true;
  for (int i = 0; i < 1000; i++) {
    run(1);
    bool flame = panelIs(SYM_FLAME);
    if (flame != lastWasFlame) { frames++; lastWasFlame = flame; }
    if (red() != lastLevel) { levels++; lastLevel = red(); }
  }
  CHECK(frames >= 4, "flame frame changed only %d times in 1 s", frames);
  CHECK(levels >= 5, "red level changed only %d times in 1 s", levels);
  quiet("OFF NOW\n");
  CHECK(allDark() && panelBlank(), "OFF NOW did not end FIRE at once");

  section("HEAL (Levitation): light blue fades in, the arrow rises into place, stays on");
  send("heal\r\n");   // lower case and CR LF, as a Serial Monitor sends
  run(3);
  lines = takeLines();
  CHECK(lines.size() == 1 && lines[0] == "Spell cast: HEAL", "HEAL answered '%s'", lines.empty() ? "" : lines[0].c_str());
  run(400);
  int halfBlue = blue();
  CHECK(colorIs(30, 80, 128), "without background HEAL does not fade in from dark as before (%s at 0.4 s)", colorText());
  run(550);
  CHECK(halfBlue > 0 && halfBlue < blue(), "HEAL does not fade in (%d then %d)", halfBlue, blue());
  CHECK(blue() > green() && green() > red() && red() > 0, "HEAL not light blue (r%d g%d b%d)", red(), green(), blue());
  CHECK(panelIs(SYM_ARROW), "arrow not in place after 1 s");
  run(4000);
  CHECK(blue() > 0, "HEAL light went out by itself");
  quiet("OFF NOW\n");

  section("SHIELD is silver-white on the RGB LED (Shield)");
  quiet("SHIELD\n");
  run(1100);
  // the colour before the LED's gamma and balance (RGB_BALANCE makes it look white on the real part)
  CHECK(shownRgb[0] > 100 && shownRgb[1] > 100 && shownRgb[2] > 100 && shownRgb[2] >= shownRgb[1] && shownRgb[1] >= shownRgb[0],
        "SHIELD not silver-white (%s)", colorText());
  quiet("OFF NOW\n");

  section("LIGHT is violet on the RGB LED (Disintegration)");
  quiet("LIGHT\n");
  CHECK(red() > 0 && blue() > red() && green() == 0, "LIGHT not violet (r%d g%d b%d)", red(), green(), blue());
  quiet("OFF NOW\n");

  section("aliases: ZIGZAG is LIGHT, LEVITATE is HEAL, also for SHOW");
  CHECK(answer("ZIGZAG") == "Spell cast: ZIGZAG", "ZIGZAG not answered");
  CHECK(fx == FX_LIGHT && panelIs(SYM_ZIGZAG) && colorIs(170, 0, 255), "ZIGZAG is not LIGHT (%s)", colorText());
  CHECK(answer("levitate") == "Spell cast: LEVITATE", "LEVITATE not answered");
  run(1000);
  CHECK(fx == FX_HEAL && panelIs(SYM_ARROW) && colorIs(60, 160, 255), "LEVITATE is not HEAL (%s)", colorText());
  quiet("OFF NOW\n");
  CHECK(answer("SHOW ZIGZAG") == "Spell cast: SHOW ZIGZAG" && panelIs(SYM_ZIGZAG), "SHOW ZIGZAG not the zigzag");
  CHECK(answer("SHOW LEVITATE") == "Spell cast: SHOW LEVITATE" && panelIs(SYM_ARROW), "SHOW LEVITATE not the arrow");
  quiet("SHOW NONE\n");

  section("the 7 s hold: OFF at 1 s keeps FIRE to 7 s; OFF after 7 s and OFF NOW end at once");
  t0 = nowMs;
  quiet("FIRE\n");
  runTo(t0 + 1000);
  CHECK(answer("OFF") == "Spell cast: OFF", "OFF not answered at once");
  runTo(t0 + 6950);
  CHECK((panelIs(SYM_FLAME) || panelIs(SYM_FLAME2)) && red() > 0, "FIRE ended before 7 s after an early OFF");
  runTo(t0 + 7050);
  CHECK(allDark() && panelBlank(), "FIRE did not end at 7 s after an early OFF");
  t0 = nowMs;
  quiet("SHIELD\n");
  runTo(t0 + 7500);
  quiet("OFF\n");
  CHECK(allDark() && panelBlank(), "OFF after 7 s did not end SHIELD at once");
  quiet("HEAL\n");
  run(500);
  quiet("OFF NOW\n");
  CHECK(allDark() && panelBlank(), "OFF NOW did not end HEAL at once");

  section("SHOW during a spell: the matrix at once, the RGB glows on to 7 s, fading in the last 1.2 s");
  t0 = nowMs;
  quiet("LIGHT\n");
  runTo(t0 + 500);
  quiet("SHOW SHIELD\n");
  CHECK(panelIs(SYM_CIRCLE), "SHOW did not take the matrix at once");
  runTo(t0 + 5700);
  CHECK(colorIs(170, 0, 255), "the afterglow is not at full at 5.7 s (%s)", colorText());
  runTo(t0 + 6401);
  CHECK(colorIs(85, 0, 127, 2), "the afterglow is not half way at 6.4 s (%s)", colorText());
  runTo(t0 + 7001);
  CHECK(allDark() && panelIs(SYM_CIRCLE), "the afterglow did not end at 7 s");
  quiet("SHOW NONE\n");

  section("OPEN (the right code): check mark drawn in, gold 2 s then fading 1 s, rest without the code");
  quiet("SHOW CODE 4721\n");
  t0 = nowMs;
  CHECK(answer("OPEN") == "Spell cast: OPEN", "OPEN not answered");
  runTo(t0 + 400);
  CHECK(panelIs(SYM_CHECK), "the check mark not drawn in after 0.4 s");
  runTo(t0 + 1900);
  CHECK(colorIs(255, 190, 90) && red() > green() && green() > blue(), "OPEN not warm gold at 1.9 s (%s)", colorText());
  runTo(t0 + 2501);
  CHECK(colorIs(127, 94, 45, 2), "OPEN not half faded at 2.5 s (%s)", colorText());
  runTo(t0 + 3001);
  CHECK(allDark() && panelBlank(), "after OPEN (3 s) the box should rest dark, the code cleared");
  quiet("SHOW SHIELD\nOPEN\n");
  run(3100);
  CHECK(panelIs(SYM_CIRCLE), "OPEN should keep a SHOW symbol (only the code is cleared)");
  quiet("SHOW NONE\nOFF\n");

  section("WIN: 6 s, colour wheel, rings then a sun, ends dark");
  send("WIN\n");
  bool sawRgbChange = false, sawSun = false, sawRing = false;
  int firstRgb = -1;
  unsigned long darkAt = 0;
  for (int i = 0; i < 6500; i++) {
    run(1);
    int rgb = red() * 65536 + green() * 256 + blue();
    if (firstRgb < 0) firstRgb = rgb; else if (rgb != firstRgb) sawRgbChange = true;
    sawSun |= panelIs(SYM_SUN);
    sawRing |= panelIs(SYM_RING2) || panelIs(SYM_RING3);
    if (!darkAt && i > 100 && allDark() && panelBlank()) darkAt = i;
  }
  CHECK(sawRgbChange && sawSun && sawRing, "WIN show incomplete (rgb %d sun %d ring %d)", sawRgbChange, sawSun, sawRing);
  CHECK(darkAt > 5500 && darkAt <= 6001, "WIN went dark at %lu ms (want 6000)", darkAt);
  takeLines();

  section("OFF during WIN ends it within 0.1 s (spec 7.6 test)");
  send("WIN\n");
  run(700);
  send("OFF\n");
  run(100);
  CHECK(allDark() && panelBlank(), "WIN still running 0.1 s after OFF");
  takeLines();

  section("SHOW: the resting symbol survives OFF, spells cover it, NONE clears it");
  send("SHOW SHIELD\n");
  run(5);
  lines = takeLines();
  CHECK(lines.size() == 1 && lines[0] == "Spell cast: SHOW SHIELD", "SHOW answered '%s'", lines.empty() ? "" : lines[0].c_str());
  CHECK(panelIs(SYM_CIRCLE), "SHOW SHIELD not shown");
  int intensities = 0, lastIntensity = -1;
  for (int i = 0; i < 1600; i++) { run(1); if (maxRegs[0x0A] != lastIntensity) { intensities++; lastIntensity = maxRegs[0x0A]; } }
  CHECK(intensities >= 6, "resting symbol does not breathe (%d levels)", intensities);
  send("FIRE\n"); run(5);
  CHECK(panelIs(SYM_FLAME) || panelIs(SYM_FLAME2), "FIRE did not cover the SHOW symbol");
  CHECK(maxRegs[0x0A] == MATRIX_BRIGHTNESS, "effects should use full brightness");
  send("OFF NOW\n"); run(5);
  CHECK(panelIs(SYM_CIRCLE) && rgbDark(), "OFF NOW did not return to the SHOW symbol");
  send("HIT\n"); run(60);
  uint8_t p[8]; panel(p);
  CHECK(p[0] == 0xFF && red() > 0 && green() == 0, "HIT not a full red flash");
  run(450);
  CHECK(panelIs(SYM_CIRCLE) && rgbDark(), "after HIT the box did not return to rest");
  send("SHOW NONE\n"); run(5);
  CHECK(panelBlank(), "SHOW NONE did not clear");
  send("SHOW HEAL\nWIN\n"); run(6100);
  CHECK(panelBlank(), "WIN should clear the SHOW symbol at the end");
  takeLines();

  section("SHOW CODE: the four digits cycle, steady; dark between them and in the pause");
  t0 = nowMs;
  send("SHOW CODE 4721\n");
  run(2);
  lines = takeLines();
  CHECK(lines.size() == 1 && lines[0] == "Spell cast: SHOW CODE 4721", "SHOW CODE answered '%s'", lines.empty() ? "" : lines[0].c_str());
  std::string cycle;
  for (unsigned long at : {300UL, 700UL, 1100UL, 1500UL, 1900UL, 2300UL, 2700UL, 3300UL, 3700UL, 4300UL}) cycle += charAt(t0, at);
  CHECK(cycle == "4 7 2 1  4", "the code cycles as '%s' (want '4 7 2 1  4': 0.6 s each, 0.2 s dark, 1.0 s pause)", cycle.c_str());
  charAt(t0, 4300);
  CHECK(maxRegs[0x0A] == MATRIX_BRIGHTNESS, "the code should not breathe (brightness %d)", maxRegs[0x0A]);
  CHECK(rgbDark(), "SHOW CODE lit the RGB LED");

  section("SHOW CODE survives OFF and HIT; the key echo covers it for 0.4 s, then it comes back");
  send("OFF\n"); run(2); takeLines();
  t0 = nowMs - (nowMs - t0) % 4000;                // the cycle keeps its phase through OFF
  CHECK(charAt(t0, 4000 + 1100) == '7', "OFF ended the code");
  send("HIT\n"); run(60); takeLines();
  { uint8_t hp[8]; panel(hp); CHECK(hp[0] == 0xFF, "HIT did not flash over the code"); }
  run(500);
  t0 = nowMs - (nowMs - t0) % 4000;
  CHECK(charAt(t0, 4000 + 1900) == '2', "after HIT the code did not come back");
  heldRow = 2; heldCol = 2; run(60);               // '9', look while held
  lines = takeLines();
  CHECK(lines.size() == 1 && lines[0] == "KEY 9", "key 9 not reported over the code");
  CHECK(panelChar() == '9', "the key echo does not cover the code (shows '%c')", panelChar());
  heldRow = heldCol = -1;
  run(450);
  t0 = nowMs - (nowMs - t0) % 4000;
  CHECK(charAt(t0, 4000 + 2700) == '1', "the code did not come back after the key echo");

  section("SHOW CODE ____: four empty slots, each a blinking underline");
  t0 = nowMs;
  send("show code ____\r\n");
  run(2);
  lines = takeLines();
  CHECK(lines.size() == 1 && lines[0] == "Spell cast: SHOW CODE ____", "SHOW CODE ____ answered '%s'", lines.empty() ? "" : lines[0].c_str());
  std::string blink;
  for (unsigned long at : {100UL, 300UL, 500UL, 700UL, 900UL, 1100UL, 2500UL, 2700UL, 2900UL, 3500UL}) blink += charAt(t0, at);
  CHECK(blink == "_ _ _ _ _ ", "empty slots show as '%s' (want '_ _ _ _ _ ': on 0.2 s, off 0.2 s, dark between)", blink.c_str());
  send("OFF\n"); run(2); takeLines();
  CHECK(charAt(t0, 4000 + 1700) == '_', "OFF ended SHOW CODE ____");

  section("SHOW CODE: wrong forms are unknown and change nothing; 0 is a digit");
  send("SHOW CODE 47\nSHOW CODE 4x21\nSHOW CODE 4A21\nSHOW CODE 47211\nSHOW CODE\n");
  run(5);
  lines = takeLines();
  CHECK(lines.size() == 5 && lines[0] == "Unknown command: SHOW CODE 47" && lines[1] == "Unknown command: SHOW CODE 4X21" &&
        lines[2] == "Unknown command: SHOW CODE 4A21" && lines[3] == "Unknown command: SHOW CODE 47211" &&
        lines[4] == "Unknown command: SHOW CODE", "wrong SHOW CODE answers wrong (%zu lines, first '%s')", lines.size(), lines.empty() ? "" : lines[0].c_str());
  CHECK(charAt(t0, 8000 + 100) == '_', "a wrong SHOW CODE changed the display");
  t0 = nowMs;
  CHECK(answer("SHOW CODE 4021") == "Spell cast: SHOW CODE 4021", "SHOW CODE 4021 (with a 0) not known");
  CHECK(charAt(t0, 1100) == '0', "the 0 of 4021 not shown");

  section("SHOW CODE: another SHOW replaces it, SHOW NONE clears it, the end of WIN clears it");
  send("SHOW SHIELD\n"); run(5); takeLines();
  CHECK(panelIs(SYM_CIRCLE), "SHOW SHIELD did not replace the code");
  run(4000);
  CHECK(panelIs(SYM_CIRCLE), "the code came back after SHOW SHIELD");
  send("SHOW CODE 4721\n"); run(5); takeLines();
  send("SHOW NONE\n"); run(5); takeLines();
  bool dark = true;
  for (int i = 0; i < 4000; i++) { run(1); if (!panelBlank()) dark = false; }
  CHECK(dark, "SHOW NONE did not clear the code");
  send("SHOW CODE 4721\nWIN\n"); run(6100); takeLines();
  dark = true;
  for (int i = 0; i < 4000; i++) { run(1); if (!panelBlank()) dark = false; }
  CHECK(dark, "the end of WIN did not clear the code");

  section("SHOW BAR: the dragon's health bar is the resting display (the long fight)");
  send("SHOW BAR 5\n"); run(5);
  lines = takeLines();
  CHECK(lines.size() == 1 && lines[0] == "Spell cast: SHOW BAR 5", "SHOW BAR answered '%s'", lines.empty() ? "" : lines[0].c_str());
  panel(p);
  CHECK(p[0] == 0 && p[1] == 0xFF && p[2] == 0xF8 && p[3] == 0xF8 && p[5] == 0xF8 && p[6] == 0xFF && p[7] == 0, "SHOW BAR 5 is not a frame with 5 columns lit");
  send("HIT\n"); run(500); panel(p);
  CHECK(p[3] == 0xF8, "after HIT the bar did not come back");
  send("OFF\n"); run(5); panel(p);
  CHECK(p[3] == 0xF8, "OFF cleared the bar");
  send("SHOW BAR 0\n"); run(5); panel(p);
  CHECK(p[1] == 0xFF && p[2] == 0 && p[3] == 0 && p[5] == 0 && p[6] == 0xFF, "SHOW BAR 0 is not the empty frame");
  send("SHOW BAR 1\n"); run(5); panel(p);
  CHECK(p[1] == 0xFF && p[2] == 0x80 && p[3] == 0x80 && p[5] == 0x80, "SHOW BAR 1 is not one column (it must differ from 0)");
  uint8_t q[8];
  send("SHOW BAR 7\n"); run(5); panel(p);
  send("SHOW BAR 8\n"); run(5); panel(q);
  CHECK(p[3] == 0xFE && q[3] == 0xFF && p[2] == 0xFE && q[2] == 0xFF, "SHOW BAR 7 is not seven columns (it must differ from 8)");
  takeLines();
  send("SHOW BAR 9\nSHOW BAR\nSHOW BAR 12\n"); run(5);
  lines = takeLines();
  CHECK(lines.size() == 3 && lines[0] == "Unknown command: SHOW BAR 9" && lines[1] == "Unknown command: SHOW BAR" &&
        lines[2] == "Unknown command: SHOW BAR 12", "wrong SHOW BAR forms not refused (%zu lines)", lines.size());
  send("SHOW SHIELD\n"); run(5);
  CHECK(panelIs(SYM_CIRCLE), "another SHOW did not replace the bar");
  send("SHOW BAR 8\nSHOW NONE\n"); run(5);
  CHECK(panelBlank(), "SHOW NONE did not clear the bar");
  takeLines();

  section("unknown commands change nothing and say so");
  send("FIRE\n"); run(5); takeLines();
  send("FOO\nSHOW BANANA\nFIRE NOW\nOFF LATER\n");
  run(5);
  lines = takeLines();
  CHECK(lines.size() == 4 && lines[0] == "Unknown command: FOO" && lines[1] == "Unknown command: SHOW BANANA" &&
        lines[2] == "Unknown command: FIRE NOW" && lines[3] == "Unknown command: OFF LATER", "unknown replies wrong (%zu lines)", lines.size());
  CHECK(fx == FX_FIRE && red() > 0, "an unknown command changed the effect");
  send("THIS LINE IS FAR TOO LONG FOR THE BOX TO READ\n");
  run(5);
  lines = takeLines();
  CHECK(lines.size() == 1 && lines[0].rfind("Unknown command:", 0) == 0, "long line answered '%s'", lines.empty() ? "" : lines[0].c_str());
  send("  shield  \n");
  run(5);
  lines = takeLines();
  CHECK(lines.size() == 1 && lines[0] == "Spell cast: SHIELD", "spaces not trimmed: '%s'", lines.empty() ? "" : lines[0].c_str());

  section("a burst of 8 commands (the game's limit per second) gets 8 answers");
  send("FIRE\nSHIELD\nLIGHT\nOFF\nFIRE\nSHIELD\nLIGHT\nOFF NOW\n");
  run(20);
  lines = takeLines();
  CHECK(lines.size() == 8, "%zu answers", lines.size());
  CHECK(allDark(), "last command was OFF NOW");

  section("keypad with the game connected: reports keys (column 4 on D22 too), changes nothing");
  const char* keys = "123A456B789C*0#D";
  for (const char* k = keys; *k; k++) press(*k);
  lines = takeLines();
  CHECK(lines.size() == 16, "%zu key lines for 16 presses", lines.size());
  bool keysOk = lines.size() == 16;
  for (size_t i = 0; keysOk && i < 16; i++) keysOk = lines[i] == std::string("KEY ") + keys[i];
  CHECK(keysOk, "key lines wrong, first '%s'", lines.empty() ? "" : lines[0].c_str());
  CHECK(rgbDark(), "a key started an effect while the game is connected");
  heldRow = 0; heldCol = 0; run(15); heldRow = heldCol = -1; run(40);   // a 15 ms bounce
  CHECK(takeLines().empty(), "a 15 ms bounce was reported as a key");
  heldRow = 2; heldCol = 3; run(1500); heldRow = heldCol = -1; run(60);   // held 1.5 s
  lines = takeLines();
  CHECK(lines.size() == 1 && lines[0] == "KEY C", "a held key reported %zu times", lines.size());
  heldRow = 2; heldCol = 0; run(60);   // '7', look while held
  CHECK(takeLines().size() == 1, "key 7 not reported");
  uint8_t glyph[8]; panel(glyph);
  CHECK(glyph[0] == (0b11111 << 2), "key echo of 7 not on the matrix (row0 %02x)", glyph[0]);
  heldRow = heldCol = -1;
  run(400);
  CHECK(panelBlank(), "key echo still on the matrix after 0.4 s");

  // ---------------------------------------------------------------- BG: the game's background colour

  section("BG: answered normalised (single spaces, no leading zeros)");
  CHECK(!backgroundActive(nowMs) && rgbDark(), "the rest is not dark before the first BG");
  CHECK(answer("BG 40 60 120") == "Spell cast: BG 40 60 120", "BG 40 60 120 answered wrong");
  CHECK(answer("bg 040  060   120") == "Spell cast: BG 40 60 120", "bg 040  060   120 not normalised");
  CHECK(answer("  BG 0 0 0  ") == "Spell cast: BG 0 0 0", "BG 0 0 0 answered wrong");
  CHECK(answer("BG 255 255 255") == "Spell cast: BG 255 255 255", "BG 255 255 255 answered wrong");
  CHECK(answer("BG 007 0 00") == "Spell cast: BG 7 0 0", "BG 007 0 00 not normalised");
  CHECK(fx == FX_NONE && panelBlank(), "BG started an effect or touched the matrix");
  quiet("BG 0 0 0\n");
  run(600);

  section("BG: the rest glides over 0.5 s to 80% of the colour, through the gamma and balance");
  CHECK(BG_LEVEL_PERCENT == 80, "the resting glow is %d%% of BG (want 80: 45 was too faint on the real LED)", BG_LEVEL_PERCENT);
  t0 = nowMs;
  quiet("BG 200 100 0\n");
  int lastRed = -1, quarter = -1;
  bool monotonic = true, halfWay = false;
  for (unsigned long at = 4; at <= 501; at++) {
    runTo(t0 + at);
    if (shownRgb[0] < lastRed) monotonic = false;
    lastRed = shownRgb[0];
    if (at == 126) quarter = shownRgb[0];
    if (at == 251) halfWay = colorIs(79, 39, 0, 1);
  }
  CHECK(quarter >= 35 && quarter <= 43, "not a quarter of the way at 0.125 s (red %d)", quarter);
  CHECK(halfWay, "not half way at 0.25 s");
  CHECK(monotonic, "the glide goes back and forth");
  CHECK(colorIs(160, 80, 0), "the rest is not 80%% of BG 200 100 0 (%s)", colorText());
  CHECK(red() == dutyOf(160, 0) && green() == dutyOf(80, 1) && blue() == 0 && red() == 100 && green() == 13,
        "the rest does not go through the gamma and balance (duty %d %d %d, want 100 13 0)", red(), green(), blue());
  run(1000);
  CHECK(colorIs(160, 80, 0), "the rest moved after the glide (%s)", colorText());

  section("BG: a new colour glides from what the LED shows now");
  t0 = nowMs;
  quiet("BG 0 100 200\n");
  runTo(t0 + 251);
  CHECK(colorIs(80, 80, 79, 1), "not half way from 160 80 0 to 0 80 160 (%s)", colorText());
  runTo(t0 + 501);
  CHECK(colorIs(0, 80, 160), "the rest is not 80%% of BG 0 100 200 (%s)", colorText());
  t0 = nowMs;
  quiet("BG 200 100 0\n");
  runTo(t0 + 250);
  send("BG 0 0 0\n");                              // in the middle of the glide: from about 100 100 100
  runTo(t0 + 250 + 251);
  CHECK(colorIs(39, 40, 40, 1), "BG in the middle of a glide did not start from what was shown (%s)", colorText());
  runTo(t0 + 250 + 501);
  CHECK(rgbDark() && backgroundActive(nowMs), "BG 0 0 0 is not a dark rest (%s)", colorText());
  takeLines();

  section("BG 0 0 0: a dark rest, yet a spell fades into it after 2 s");
  t0 = nowMs;
  quiet("LIGHT\n");
  runTo(t0 + 1990);
  CHECK(colorIs(170, 0, 255), "LIGHT not at full at 1.99 s (%s)", colorText());
  runTo(t0 + 2401);
  CHECK(colorIs(85, 0, 127, 2), "LIGHT not half way into the dark at 2.4 s (%s)", colorText());
  runTo(t0 + 2801);
  CHECK(rgbDark() && panelIs(SYM_ZIGZAG), "LIGHT not faded into the dark rest at 2.8 s, the zigzag kept");
  quiet("OFF\n");
  CHECK(panelBlank(), "OFF after 2 s did not end the spell at once");

  section("BG active: a spell at full for 2 s, then 0.8 s into the background; the matrix keeps the spell");
  quiet("BG 0 100 200\n");
  run(600);
  t0 = nowMs;
  quiet("LIGHT\n");
  CHECK(colorIs(170, 0, 255), "LIGHT not at full at once (%s)", colorText());
  runTo(t0 + 1990);
  CHECK(colorIs(170, 0, 255), "LIGHT not at full at 1.99 s (%s)", colorText());
  runTo(t0 + 2401);
  CHECK(colorIs(85, 39, 207, 2), "LIGHT not half way into the background at 2.4 s (%s)", colorText());
  runTo(t0 + 2801);
  CHECK(colorIs(0, 80, 160), "LIGHT not faded into the background at 2.8 s (%s)", colorText());
  runTo(t0 + 3500);
  CHECK(colorIs(0, 80, 160) && panelIs(SYM_ZIGZAG) && fx == FX_LIGHT, "the background or the zigzag lost at 3.5 s (%s)", colorText());
  quiet("OFF NOW\n");
  quiet("BG 0 100 200\n");
  t0 = nowMs;
  quiet("FIRE\n");
  int fireLow = 255, fireHigh = 0;
  for (unsigned long at = 10; at < 1990; at++) {
    runTo(t0 + at);
    fireLow = shownRgb[0] < fireLow ? shownRgb[0] : fireLow;
    fireHigh = shownRgb[0] > fireHigh ? shownRgb[0] : fireHigh;
  }
  CHECK(fireLow >= 150 && fireHigh >= 240 && shownRgb[2] == 0, "FIRE does not flicker at full for 2 s (red %d-%d)", fireLow, fireHigh);
  runTo(t0 + 2801);
  CHECK(colorIs(0, 80, 160) && (panelIs(SYM_FLAME) || panelIs(SYM_FLAME2)), "FIRE not faded into the background at 2.8 s (%s)", colorText());
  quiet("OFF NOW\n");

  section("BG active: an OFF in the first 2 s is kept until 2 s, then the colour fades 0.8 s into the background");
  quiet("SHOW SHIELD\nBG 0 100 200\n");
  t0 = nowMs;
  quiet("LIGHT\n");
  runTo(t0 + 500);
  CHECK(answer("OFF") == "Spell cast: OFF", "OFF not answered at once");
  runTo(t0 + 1990);
  CHECK(panelIs(SYM_ZIGZAG) && colorIs(170, 0, 255), "LIGHT ended before 2 s (%s)", colorText());
  runTo(t0 + 2002);
  CHECK(panelIs(SYM_CIRCLE) && fx == FX_NONE, "the deferred OFF did not end the spell at 2 s");
  CHECK(colorIs(170, 0, 255, 2), "the colour jumped at 2 s (%s)", colorText());
  runTo(t0 + 2401);
  CHECK(colorIs(85, 39, 207, 2), "not half way into the background at 2.4 s (%s)", colorText());
  runTo(t0 + 2801);
  CHECK(colorIs(0, 80, 160) && panelIs(SYM_CIRCLE), "not in the background at 2.8 s (%s)", colorText());
  quiet("SHOW NONE\n");

  section("BG active: OFF after 2 s ends the spell at once");
  quiet("BG 0 100 200\n");
  t0 = nowMs;
  quiet("HEAL\n");
  runTo(t0 + 2500);
  quiet("OFF\n");
  CHECK(fx == FX_NONE && panelBlank(), "OFF at 2.5 s did not end HEAL at once");
  runTo(t0 + 2500 + 801);
  CHECK(colorIs(0, 80, 160), "not in the background 0.8 s after OFF (%s)", colorText());

  section("BG active: HEAL fades in from the glow into the blue, never through dark (LEVITATE too)");
  quiet("BG 200 120 60\n");
  run(600);
  CHECK(colorIs(160, 96, 48), "the rest is not 80%% of BG 200 120 60 (%s)", colorText());
  for (const char* heal : {"HEAL\n", "LEVITATE\n"}) {
    t0 = nowMs;
    quiet(heal);                                   // started at t0; the last loop ran at t0 + 2
    CHECK(colorIs(160, 96, 48, 1), "%.*s cut the glow at its start (%s)", (int)strlen(heal) - 1, heal, colorText());
    bool between = true, halfWayIn = false;
    for (unsigned long at = 3; at <= 800; at++) {  // every frame between the glow and the blue: no black notch
      runTo(t0 + at + 1);
      if (shownRgb[0] < 60 || shownRgb[0] > 160 || shownRgb[1] < 96 || shownRgb[1] > 160 || shownRgb[2] < 48) between = false;
      if (at == 400) halfWayIn = colorIs(110, 127, 151, 1);
    }
    CHECK(between, "%.*s left the line from the glow to the blue (%s)", (int)strlen(heal) - 1, heal, colorText());
    CHECK(halfWayIn, "%.*s not half way from the glow to the blue at 0.4 s", (int)strlen(heal) - 1, heal);
    CHECK(colorIs(60, 160, 255), "%.*s not light blue at 0.8 s (%s)", (int)strlen(heal) - 1, heal, colorText());
    runTo(t0 + 1001);
    CHECK(fx == FX_HEAL && panelIs(SYM_ARROW), "%.*s: the arrow not in place at 1 s", (int)strlen(heal) - 1, heal);
    runTo(t0 + 2401);
    CHECK(colorIs(109, 128, 151, 2), "%.*s not half way back into the glow at 2.4 s (%s)", (int)strlen(heal) - 1, heal, colorText());
    runTo(t0 + 2801);
    CHECK(colorIs(160, 96, 48), "%.*s not back in the glow at 2.8 s (%s)", (int)strlen(heal) - 1, heal, colorText());
    quiet("OFF NOW\nBG 200 120 60\n");
  }
  quiet("BG 0 100 200\n");
  run(600);

  section("BG active: SHOW during a spell takes the matrix at once; the RGB holds 2 s, then fades 0.8 s");
  quiet("BG 0 100 200\n");
  t0 = nowMs;
  quiet("LIGHT\n");
  runTo(t0 + 500);
  quiet("SHOW HEAL\n");
  CHECK(panelIs(SYM_ARROW), "SHOW did not take the matrix at once");
  runTo(t0 + 1990);
  CHECK(colorIs(170, 0, 255), "the afterglow not at full at 1.99 s (%s)", colorText());
  runTo(t0 + 2401);
  CHECK(colorIs(85, 39, 207, 2), "the afterglow not half way at 2.4 s (%s)", colorText());
  runTo(t0 + 2801);
  CHECK(colorIs(0, 80, 160) && panelIs(SYM_ARROW), "the afterglow not in the background at 2.8 s (%s)", colorText());
  quiet("SHOW NONE\n");

  section("BG active: HIT flashes red and returns to the background, not to dark");
  quiet("BG 0 100 200\n");
  t0 = nowMs;
  quiet("HIT\n");
  runTo(t0 + 61);
  CHECK(colorIs(255, 0, 0), "HIT not a red flash (%s)", colorText());
  runTo(t0 + 161);
  CHECK(colorIs(0, 80, 160), "between the flashes not the background (%s)", colorText());
  runTo(t0 + 281);
  CHECK(colorIs(255, 0, 0), "HIT's second flash missing (%s)", colorText());
  runTo(t0 + 401);
  CHECK(colorIs(0, 80, 160), "after the flashes not the background (%s)", colorText());
  runTo(t0 + 600);
  CHECK(colorIs(0, 80, 160) && fx == FX_NONE, "after HIT not the background (%s)", colorText());

  section("BG active: OPEN holds gold 2 s, fades 1 s into the background");
  quiet("BG 0 100 200\n");
  t0 = nowMs;
  quiet("OPEN\n");
  runTo(t0 + 1900);
  CHECK(colorIs(255, 190, 90), "OPEN not gold at 1.9 s (%s)", colorText());
  runTo(t0 + 2501);
  CHECK(colorIs(127, 134, 125, 2), "OPEN not half way into the background at 2.5 s (%s)", colorText());
  runTo(t0 + 3001);
  CHECK(colorIs(0, 80, 160) && fx == FX_NONE, "after OPEN not the background (%s)", colorText());

  section("BG active: WIN's last second fades into the background (and clears the matrix)");
  quiet("SHOW FIRE\nBG 0 100 200\n");
  t0 = nowMs;
  quiet("WIN\n");
  runTo(t0 + 3000);
  quiet("BG 0 100 200\n");                         // the game keeps the background alive
  runTo(t0 + 4900);
  CHECK(!colorIs(0, 80, 160, 10), "WIN's colour wheel already the background at 4.9 s (%s)", colorText());
  runTo(t0 + 6001);
  CHECK(colorIs(0, 80, 160) && fx == FX_NONE && panelBlank(), "after WIN not the background and a clear matrix (%s)", colorText());

  section("BG active: OFF NOW ends at once and fades 0.8 s into the background");
  quiet("SHOW SHIELD\nBG 0 100 200\n");
  t0 = nowMs;
  quiet("LIGHT\n");
  runTo(t0 + 500);
  quiet("OFF NOW\n");
  CHECK(fx == FX_NONE && panelIs(SYM_CIRCLE), "OFF NOW did not end LIGHT at once");
  CHECK(colorIs(170, 0, 255, 2), "OFF NOW cut the colour instead of fading (%s)", colorText());
  runTo(t0 + 500 + 401);
  CHECK(colorIs(85, 39, 207, 2), "not half way 0.4 s after OFF NOW (%s)", colorText());
  runTo(t0 + 500 + 801);
  CHECK(colorIs(0, 80, 160), "not in the background 0.8 s after OFF NOW (%s)", colorText());
  quiet("WIN\n");
  run(700);
  quiet("OFF\n");
  CHECK(fx == FX_NONE && panelIs(SYM_CIRCLE), "OFF did not end WIN at once (back to the SHOW symbol)");
  run(801);
  CHECK(colorIs(0, 80, 160), "WIN ended by OFF does not fade into the background (%s)", colorText());

  section("BG changes nothing else: a running spell, the code's cycle, KEY lines");
  quiet("BG 0 100 200\n");
  t0 = nowMs;
  quiet("FIRE\n");
  runTo(t0 + 1000);
  CHECK(answer("BG 200 100 0") == "Spell cast: BG 200 100 0", "BG not answered during FIRE");
  runTo(t0 + 1500);
  CHECK(fx == FX_FIRE && shownRgb[0] >= 150 && shownRgb[2] == 0, "BG disturbed FIRE (%s)", colorText());
  quiet("OFF NOW\n");
  t0 = nowMs;
  quiet("SHOW CODE 4721\n");
  runTo(t0 + 1000);
  quiet("BG 0 100 200\n");
  CHECK(charAt(t0, 1100) == '7' && charAt(t0, 1900) == '2', "BG restarted the code's cycle");
  press('5');
  lines = takeLines();
  CHECK(lines.size() == 1 && lines[0] == "KEY 5", "KEY lines with the background on: %zu lines", lines.size());
  quiet("SHOW NONE\n");

  section("BG: wrong forms are unknown and change nothing (not even the 5 s)");
  quiet("BG 200 100 0\n");
  t0 = nowMs;
  run(600);
  runTo(t0 + 4000);
  const char* wrong[] = {"BG", "BG 1 2", "BG 1 2 3 4", "BG 256 0 0", "BG -1 0 0", "BG 1,2,3", "BG 1.5 2 3", "BG 12A 3 4",
                         "BG 1 2 3X", "BGX 1 2 3", "BG 1000 0 0", "BG +1 2 3"};
  lines.clear();
  for (const char* w : wrong) {                    // one at a time (at 9600 baud a line takes 10 ms or more)
    send(w);
    send("\n");
    run(2);
    for (auto& line : takeLines()) lines.push_back(line);
  }
  bool wrongOk = lines.size() == 12;
  for (size_t i = 0; wrongOk && i < 12; i++) wrongOk = lines[i] == std::string("Unknown command: ") + wrong[i];
  CHECK(wrongOk, "wrong BG forms not refused (%zu lines, first '%s')", lines.size(), lines.empty() ? "" : lines[0].c_str());
  CHECK(colorIs(160, 80, 0), "a wrong BG changed the colour (%s)", colorText());
  runTo(t0 + 4990);
  CHECK(colorIs(160, 80, 0), "the background ended before 5 s (%s)", colorText());
  runTo(t0 + 5001);
  CHECK(rgbDark() && !backgroundActive(nowMs), "a wrong BG kept the background alive past 5 s (%s)", colorText());

  section("5 s after the last BG: as before, a dark rest and the 7 s hold");
  t0 = nowMs;
  quiet("LIGHT\n");
  runTo(t0 + 500);
  quiet("OFF\n");
  runTo(t0 + 6950);
  CHECK(colorIs(170, 0, 255) && panelIs(SYM_ZIGZAG), "the 7 s hold is gone after the background ended (%s)", colorText());
  runTo(t0 + 7050);
  CHECK(allDark() && panelBlank(), "not dark after the 7 s hold");
  quiet("HIT\n");
  run(500);
  CHECK(allDark(), "after HIT not dark without background");

  section("a spell already past 2 s when the background comes fades into it over 0.8 s (no jump)");
  t0 = nowMs;
  quiet("LIGHT\n");
  runTo(t0 + 3000);
  CHECK(!backgroundActive(nowMs) && colorIs(170, 0, 255), "LIGHT not at full before the background (%s)", colorText());
  quiet("BG 0 100 200\n");
  CHECK(colorIs(170, 0, 255, 2), "the colour jumped when the background came (%s)", colorText());
  runTo(t0 + 3401);
  CHECK(shownRgb[0] > 60 && shownRgb[0] < 110 && shownRgb[2] > 120, "not half way 0.4 s after the background came (%s)", colorText());
  runTo(t0 + 3801);
  CHECK(colorIs(0, 80, 160) && panelIs(SYM_ZIGZAG), "not in the background 0.8 s after it came (%s)", colorText());
  quiet("OFF\n");
  CHECK(fx == FX_NONE && panelBlank(), "OFF (spell older than 2 s, background active) did not end LIGHT at once");

  section("BG active: TEST keeps its full 4 s previews");
  quiet("BG 0 100 200\nTEST\n");
  run(3500);
  CHECK(fx == FX_FIRE && shownRgb[0] >= 150 && shownRgb[2] == 0, "TEST's FIRE faded into the background (%s)", colorText());
  quiet("OFF NOW\n");
  run(801);
  CHECK(colorIs(0, 80, 160) && testStep < 0, "OFF NOW did not end TEST into the background (%s)", colorText());

  section("a spell that faded into the background stays gone when the background ends (no jump back to full)");
  quiet("BG 0 100 200\n");
  t0 = nowMs;
  quiet("LIGHT\n");
  runTo(t0 + 2801);
  CHECK(colorIs(0, 80, 160), "LIGHT not faded into the background (%s)", colorText());
  runTo(t0 + 5100);
  CHECK(!backgroundActive(nowMs) && rgbDark() && panelIs(SYM_ZIGZAG), "the faded LIGHT came back when the background ended (%s)", colorText());
  quiet("OFF\n");
  CHECK(fx == FX_NONE && panelBlank(), "OFF did not end the faded spell at once");
  quiet("BG 0 100 200\n");
  t0 = nowMs;
  quiet("LIGHT\n");
  runTo(t0 + 500);
  quiet("SHOW SHIELD\n");
  runTo(t0 + 5100);
  CHECK(!backgroundActive(nowMs) && rgbDark() && panelIs(SYM_CIRCLE), "the faded afterglow came back when the background ended (%s)", colorText());
  quiet("SHOW NONE\n");
  t0 = nowMs;
  quiet("FIRE\n");
  runTo(t0 + 500);
  quiet("OFF\n");
  runTo(t0 + 6950);
  CHECK(red() > 0 && (panelIs(SYM_FLAME) || panelIs(SYM_FLAME2)), "a new spell after the background ended lost its 7 s hold");
  quiet("OFF NOW\n");

  section("BG lapses during a spell's fade: the fade runs on into the dark, the colour never comes back at full");
  unsigned long b0 = nowMs;
  quiet("BG 200 120 60\n");                        // the last BG: the background lapses at b0 + 5 s
  runTo(b0 + 2600);
  t0 = nowMs;
  quiet("LIGHT\n");                                // its fade begins at t0 + 2 s; the background lapses at t0 + 2.4 s
  runTo(t0 + 2400);
  CHECK(backgroundActive(nowMs - 1) && colorIs(165, 47, 151, 2), "LIGHT's fade into the glow not half way at 2.4 s (%s)", colorText());
  runTo(t0 + 2401);
  CHECK(!backgroundActive(nowMs) && colorIs(85, 0, 128, 2), "the lapse snapped LIGHT's colour (%s, want it fading on into the dark)", colorText());
  bool fadingOn = true;
  int before[3] = {shownRgb[0], shownRgb[1], shownRgb[2]};
  for (unsigned long at = 2401; at <= 2800; at++) {
    runTo(t0 + at + 1);
    for (int i = 0; i < 3; i++) { if (shownRgb[i] > before[i]) fadingOn = false; before[i] = shownRgb[i]; }
  }
  CHECK(fadingOn, "LIGHT's colour rose again after the lapse");
  CHECK(rgbDark() && panelIs(SYM_ZIGZAG) && fx == FX_LIGHT, "LIGHT not faded into the dark at 2.8 s, the zigzag kept (%s)", colorText());
  runTo(t0 + 4500);
  CHECK(rgbDark() && panelIs(SYM_ZIGZAG), "LIGHT's colour came back after the lapse (%s)", colorText());
  quiet("BG 200 120 60\n");                        // the background comes back: the glow glides in, not the spell
  bool glowOnly = true;
  for (unsigned long at = 4503; at <= 5000; at++) {
    runTo(t0 + at + 1);
    if (shownRgb[0] > 160 || shownRgb[1] > 96 || shownRgb[2] > 48) glowOnly = false;
  }
  CHECK(glowOnly && colorIs(160, 96, 48), "the background's return brought LIGHT's colour back (%s)", colorText());
  quiet("OFF\n");
  CHECK(fx == FX_NONE && panelBlank(), "OFF did not end the faded LIGHT at once");

  section("BG lapses during the fade of a spell's afterglow (SHOW took the matrix): it fades on into the dark");
  b0 = nowMs;
  quiet("BG 200 120 60\n");
  runTo(b0 + 2600);
  t0 = nowMs;
  quiet("LIGHT\n");
  runTo(t0 + 100);
  quiet("SHOW SHIELD\n");
  runTo(t0 + 2401);
  CHECK(!backgroundActive(nowMs) && colorIs(85, 0, 128, 2) && panelIs(SYM_CIRCLE), "the lapse snapped the afterglow (%s)", colorText());
  runTo(t0 + 2801);
  CHECK(rgbDark() && panelIs(SYM_CIRCLE), "the afterglow not faded into the dark at 2.8 s (%s)", colorText());
  runTo(t0 + 6500);
  CHECK(rgbDark() && panelIs(SYM_CIRCLE), "the afterglow came back after the lapse (%s)", colorText());
  quiet("SHOW NONE\n");

  section("BG lapses after a spell's fade began: OFF ends it at once (the 7 s hold is for spells that never faded)");
  b0 = nowMs;
  quiet("BG 200 120 60\n");
  runTo(b0 + 2600);
  t0 = nowMs;
  quiet("FIRE\n");
  runTo(t0 + 2500);
  CHECK(!backgroundActive(nowMs) && fx == FX_FIRE, "the background did not lapse during FIRE's fade");
  CHECK(answer("OFF") == "Spell cast: OFF", "OFF not answered at once");
  CHECK(fx == FX_NONE && panelBlank() && rgbDark(), "OFF after the lapse held the fading FIRE (%s)", colorText());

  section("BG lapses before a spell's fade begins: the spell keeps its colour and the 7 s hold, as without background");
  b0 = nowMs;
  quiet("BG 200 120 60\n");
  runTo(b0 + 4000);
  t0 = nowMs;
  quiet("LIGHT\n");                                // the background lapses at t0 + 1 s, before the fade at 2 s
  runTo(t0 + 1500);
  CHECK(!backgroundActive(nowMs) && colorIs(170, 0, 255), "LIGHT lost its colour when the background lapsed before its fade (%s)", colorText());
  quiet("OFF\n");
  runTo(t0 + 6950);
  CHECK(colorIs(170, 0, 255) && panelIs(SYM_ZIGZAG), "LIGHT lost its 7 s hold (%s)", colorText());
  runTo(t0 + 7050);
  CHECK(allDark() && panelBlank(), "not dark after LIGHT's 7 s hold");

  section("never blocks: BG 4 times a second plus 4 other commands a second for 20 s, at 9600 baud");
  uartAt9600 = true;
  run(1000);
  takeLines();
  const char* others[] = {"FIRE", "OFF", "SHIELD", "SHOW FIRE", "LIGHT", "OFF NOW", "HEAL", "HIT", "ZIGZAG", "SHOW CODE 1_3_",
                          "LEVITATE", "OPEN", "SHOW BAR 4", "OFF", "WIN", "SHOW NONE"};
  std::vector<std::string> want;
  unsigned long start = nowMs;
  bool lit = true;
  for (int i = 0; i < 160; i++) {
    runTo(start + (unsigned long)i * 125);
    char line[24];
    if (i % 2 == 0) {
      int r = (i * 37) % 256, g = (i * 91 + 40) % 256, b = 255 - (i * 13) % 256;
      snprintf(line, sizeof line, "BG %03d %d %d", r, g, b);           // leading zeros: the answer drops them
      char normal[24];
      snprintf(normal, sizeof normal, "BG %d %d %d", r, g, b);
      want.push_back(std::string("Spell cast: ") + normal);
    } else {
      snprintf(line, sizeof line, "%s", others[(i / 2) % 16]);
      want.push_back(std::string("Spell cast: ") + line);
    }
    send(line);
    send("\n");
    if (i > 8 && !backgroundActive(nowMs)) lit = false;
  }
  run(1500);
  lines = takeLines();
  bool inOrder = lines.size() == want.size();
  for (size_t i = 0; inOrder && i < want.size(); i++) inOrder = lines[i] == want[i];
  CHECK(inOrder, "%zu of %zu answers, in order: %s", lines.size(), want.size(), inOrder ? "yes" : "no");
  CHECK(lit, "the background went out while BG came 4 times a second");
  CHECK(worstMicrosPerLoop <= 100, "a loop waited %lu us", worstMicrosPerLoop);
  uartAt9600 = false;
  quiet("OFF NOW\nSHOW NONE\n");

  section("standalone (no game since reset): keys test the box, nothing is sent");
  setup();                                     // the reset button
  hostSeen = false; fx = FX_NONE; pinned = SYM_NONE; testStep = -1; bgSeen = false; code[0] = 0; pinnedBar = -1;
  run(1000);
  tx.clear();
  press('1');
  CHECK(fx == FX_FIRE && red() > 0 && (panelIs(SYM_FLAME) || panelIs(SYM_FLAME2)), "key 1 did not play FIRE");
  press('4'); run(1000);
  CHECK(blue() > 0 && panelIs(SYM_ARROW), "key 4 did not play HEAL");
  press('0');
  CHECK(allDark(), "key 0 did not switch off");
  press('D');
  bool seen[9] = {false};
  for (int i = 0; i < 23500; i++) { run(1); seen[fx] = true; }
  CHECK(seen[FX_FIRE] && seen[FX_SHIELD] && seen[FX_LIGHT] && seen[FX_HEAL] && seen[FX_HIT] && seen[FX_WIN], "D did not play every effect");
  CHECK(allDark() && testStep < 0, "self-test did not end dark");
  CHECK(tx.empty(), "standalone keys printed '%s'", tx.c_str());

  section("TEST over serial (4 s per spell), OFF NOW ends it");
  send("TEST\n"); run(1500);
  CHECK(fx == FX_FIRE, "TEST not on its 1st effect at 1.5 s (fx %d)", fx);
  run(3000);
  CHECK(fx == FX_SHIELD, "TEST not on its 2nd effect at 4.5 s (fx %d)", fx);
  send("OFF NOW\n"); run(50);
  CHECK(allDark() && testStep < 0, "OFF NOW did not stop TEST");
  run(3000);
  CHECK(allDark(), "TEST came back after OFF NOW");
  takeLines();

  section("only the box's parts are driven: RGB on 44-46, the matrix, the keypad rows; never 0/1 (USB) or 10/13");
  bool onlyParts = true;
  for (int pin = 0; pin < 70; pin++) {
    bool part = pin == PIN_RGB_RED || pin == PIN_RGB_GREEN || pin == PIN_RGB_BLUE || pin == PIN_MATRIX_DIN ||
                pin == PIN_MATRIX_CS || pin == PIN_MATRIX_CLK;
    for (int r = 0; r < 4; r++) part = part || pin == KEYPAD_ROW_PINS[r];
    if (everOutput[pin] && !part) { onlyParts = false; printf("  pin %d driven\n", pin); }
    if (everAnalog[pin] && pin != PIN_RGB_RED && pin != PIN_RGB_GREEN && pin != PIN_RGB_BLUE) { onlyParts = false; printf("  PWM on pin %d\n", pin); }
  }
  CHECK(onlyParts, "a pin outside the box's parts was driven");
  CHECK(!everOutput[0] && !everOutput[1] && !everOutput[10] && !everOutput[13], "pins 0, 1, 10 or 13 driven");

  section("timing: never waits");
  CHECK(delayCalls == 0, "delay() called %ld times", delayCalls);
  CHECK(worstMicrosPerLoop <= 100, "a loop waited %lu us", worstMicrosPerLoop);

  printf("\n%s: %d of %d checks passed\n", failures ? "FAILED" : "OK", checks - failures, checks);
  return failures ? 1 : 0;
}
