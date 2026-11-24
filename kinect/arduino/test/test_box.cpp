// Host test for wizard_box.ino: runs the real sketch against a simulated Mega.
// The mock decodes the MAX7219 bit stream, simulates the keypad matrix, and records tones and serial traffic.
// Build and run: kinect/arduino/test/run-tests.sh
#include "Arduino.h"

#include <cstdio>
#include <deque>
#include <string>
#include <vector>

// ------------------------------------------------------------------ simulated board

static unsigned long nowMs = 0;
static uint8_t pinLevel[70];
static uint8_t pinModeOf[70];
static int pwm[70];
static long delayCalls = 0;
static unsigned long microsThisLoop = 0, worstMicrosPerLoop = 0;

struct ToneCall { unsigned long at; unsigned hz; unsigned long ms; };
static std::vector<ToneCall> tones;
static unsigned long toneEnd = 0;   // ms when the current tone stops; 0 = silent
static bool toneOn = false;
static unsigned toneHz = 0;

static std::deque<char> rx;
static std::string tx;

// MAX7219
static uint16_t shiftReg = 0;
static uint8_t maxRegs[16];
static int maxWrites = 0;

// keypad: which key is held (row, col) or -1
static int heldRow = -1, heldCol = -1;

void pinMode(uint8_t pin, uint8_t mode) { pinModeOf[pin] = mode; if (mode != OUTPUT) pinLevel[pin] = mode == INPUT_PULLUP; }

void digitalWrite(uint8_t pin, uint8_t value) {
  uint8_t old = pinLevel[pin];
  pinLevel[pin] = value ? 1 : 0;
  pwm[pin] = value ? 255 : 0;
  if (pin == 27 && !old && value && !pinLevel[25]) shiftReg = (uint16_t)((shiftReg << 1) | pinLevel[23]);  // CLK rise
  if (pin == 25 && !old && value) {                                                                          // CS rise
    maxRegs[(shiftReg >> 8) & 0x0F] = shiftReg & 0xFF;
    maxWrites++;
  }
}

int digitalRead(uint8_t pin) {
  const uint8_t rows[4] = {22, 24, 26, 28}, cols[4] = {30, 32, 34, 36};
  for (int c = 0; c < 4; c++) {
    if (pin != cols[c]) continue;
    if (heldCol == c && pinModeOf[rows[heldRow]] == OUTPUT && pinLevel[rows[heldRow]] == LOW) return LOW;
    return HIGH;   // pulled up
  }
  return pinLevel[pin];
}

void analogWrite(uint8_t pin, int value) { pwm[pin] = value; pinLevel[pin] = value > 0; }
void tone(uint8_t, unsigned int hz, unsigned long ms) {
  tones.push_back({nowMs, hz, ms});
  toneOn = true;
  toneHz = hz;
  toneEnd = ms ? nowMs + ms : 0;
}
void noTone(uint8_t) { toneOn = false; toneEnd = 0; }
unsigned long millis() { return nowMs; }
void delayMicroseconds(unsigned int us) { microsThisLoop += us; }
void delay(unsigned long) { delayCalls++; }

MockSerial Serial;
void MockSerial::begin(long) {}
int MockSerial::available() { return (int)rx.size(); }
int MockSerial::read() { if (rx.empty()) return -1; char c = rx.front(); rx.pop_front(); return (uint8_t)c; }
int MockSerial::availableForWrite() { return 63; }
size_t MockSerial::write(uint8_t c) { tx.push_back((char)c); return 1; }

// ------------------------------------------------------------------ the sketch itself

#include "../wizard_box/wizard_box.ino"

// ------------------------------------------------------------------ test helpers

static int failures = 0, checks = 0;
#define CHECK(cond, ...) do { checks++; if (!(cond)) { failures++; printf("  FAIL line %d: ", __LINE__); printf(__VA_ARGS__); printf("\n"); } } while (0)

static bool soundingNow() {
  if (toneOn && toneEnd && nowMs >= toneEnd) toneOn = false;
  return toneOn;
}

static void run(unsigned long ms) {   // one loop() per simulated millisecond
  for (unsigned long i = 0; i < ms; i++) {
    microsThisLoop = 0;
    loop();
    if (microsThisLoop > worstMicrosPerLoop) worstMicrosPerLoop = microsThisLoop;
    nowMs++;
  }
}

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

// The picture on the panel, undoing nothing: MATRIX_ROTATION is 0, so register n = row n-1.
static void panel(uint8_t out[8]) { for (int r = 0; r < 8; r++) out[r] = maxRegs[r + 1]; }
static bool panelIs(Symbol s) {
  uint8_t p[8];
  panel(p);
  for (int r = 0; r < 8; r++) if (p[r] != SYMBOLS[s][r]) return false;
  return true;
}
static bool panelBlank() { uint8_t p[8]; panel(p); for (int r = 0; r < 8; r++) if (p[r]) return false; return true; }
static bool ledsAre(int red, int blue, int yellow) { return pinLevel[5] == red && pinLevel[8] == blue && pinLevel[10] == yellow; }
static bool rgbDark() { return pwm[2] == 0 && pwm[3] == 0 && pwm[4] == 0; }
static bool allDark() { return ledsAre(0, 0, 0) && rgbDark() && !soundingNow(); }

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
  if (nowMs < start + ms) run(start + ms - nowMs);
  return panelChar();
}

static void press(char key, unsigned long holdMs = 80) {
  for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) if (KEYMAP[r][c] == key) { heldRow = r; heldCol = c; }
  run(holdMs);
  heldRow = heldCol = -1;
  run(60);
}

static void section(const char* name) { printf("- %s\n", name); }

// ------------------------------------------------------------------ tests

int main() {
  setup();

  section("power-up: silent on serial, sweep ends dark, matrix initialised");
  run(2200);   // the game waits 2.2 s after opening the port
  CHECK(tx.empty(), "printed %zu bytes before any command (would spoil the game's probe)", tx.size());
  CHECK(maxRegs[0x0C] == 1 && maxRegs[0x09] == 0 && maxRegs[0x0B] == 7 && maxRegs[0x0F] == 0, "MAX7219 not set up");
  CHECK(maxRegs[0x0A] == MATRIX_BRIGHTNESS, "brightness %d", maxRegs[0x0A]);
  CHECK(allDark() && panelBlank(), "not dark after the boot sweep");

  section("the game's probe: OFF -> 'Spell cast: OFF' as the very first line");
  send("OFF\n");
  run(2);
  auto lines = takeLines();
  CHECK(lines.size() == 1 && lines[0] == "Spell cast: OFF", "got '%s'", lines.empty() ? "(nothing)" : lines[0].c_str());

  section("FIRE / SHIELD / LIGHT: LED, RGB, tone and rune as today");
  struct { const char* cmd; int r, b, y; unsigned hz; unsigned long ms; Symbol sym; } spells[] = {
    {"FIRE\n", 1, 0, 0, 220, 400, SYM_FLAME}, {"SHIELD\n", 0, 1, 0, 523, 800, SYM_CIRCLE}, {"LIGHT\n", 0, 0, 1, 880, 500, SYM_ZIGZAG}};
  for (auto& s : spells) {
    tones.clear();
    send(s.cmd);
    run(5);
    lines = takeLines();
    std::string want = std::string("Spell cast: ") + std::string(s.cmd, strlen(s.cmd) - 1);
    CHECK(lines.size() == 1 && lines[0] == want, "%s answered '%s'", want.c_str(), lines.empty() ? "" : lines[0].c_str());
    CHECK(ledsAre(s.r, s.b, s.y), "%s LEDs wrong", s.cmd);
    CHECK(!rgbDark(), "%s RGB dark", s.cmd);
    CHECK(tones.size() == 1 && tones[0].hz == s.hz && tones[0].ms == s.ms && tones[0].at <= nowMs - 4,
          "%s tone wrong (%zu calls, first %u Hz)", s.cmd, tones.size(), tones.empty() ? 0 : tones[0].hz);
    CHECK(panelIs(s.sym), "%s rune not on the matrix", s.cmd);
    run(3000);
    CHECK(ledsAre(s.r, s.b, s.y), "%s LED did not stay on until the next command", s.cmd);
  }
  CHECK(ledsAre(0, 0, 1), "LIGHT should still be on");
  send("OFF\n");
  run(2);
  takeLines();
  CHECK(allDark() && panelBlank(), "OFF did not darken everything");

  section("FIRE flickers: the flame changes frame and the red level moves");
  send("FIRE\n");
  int frames = 0, levels = 0, lastLevel = -1;
  bool lastWasFlame = true;
  for (int i = 0; i < 1000; i++) {
    run(1);
    bool flame = panelIs(SYM_FLAME);
    if (flame != lastWasFlame) { frames++; lastWasFlame = flame; }
    if (pwm[2] != lastLevel) { levels++; lastLevel = pwm[2]; }
  }
  CHECK(frames >= 4, "flame frame changed only %d times in 1 s", frames);
  CHECK(levels >= 5, "red level changed only %d times in 1 s", levels);
  send("OFF\n"); run(2); takeLines();

  section("HEAL (Levitation): rising tone, light blue fades in, arrow rises into place, stays on");
  tones.clear();
  send("heal\r\n");   // lower case and CR LF, as a Serial Monitor sends
  run(3);
  lines = takeLines();
  CHECK(lines.size() == 1 && lines[0] == "Spell cast: HEAL", "HEAL answered '%s'", lines.empty() ? "" : lines[0].c_str());
  run(950);
  bool rising = tones.size() >= 10;
  for (size_t i = 1; i < tones.size(); i++) if (tones[i].hz <= tones[i - 1].hz) rising = false;
  CHECK(rising, "HEAL tone not a rising glide (%zu steps)", tones.size());
  CHECK(!tones.empty() && tones.front().hz == 440 && tones.back().hz >= 1250, "glide range %u..%u Hz",
        tones.empty() ? 0 : tones.front().hz, tones.empty() ? 0 : tones.back().hz);
  CHECK(!soundingNow(), "HEAL tone longer than 1 s");
  CHECK(pwm[4] > pwm[3] && pwm[3] > pwm[2] && pwm[2] > 0, "HEAL not light blue (r%d g%d b%d)", pwm[2], pwm[3], pwm[4]);
  CHECK(panelIs(SYM_ARROW), "arrow not in place after 1 s");
  CHECK(ledsAre(0, 0, 0), "HEAL lit a spell LED");
  run(4000);
  CHECK(pwm[4] > 0, "HEAL light went out by itself");
  send("OFF\n"); run(2); takeLines();

  section("SHIELD is silver-white on the RGB LED (Shield), the blue LED as today");
  send("SHIELD\n");
  run(1100);
  takeLines();
  // the colour before the LED's gamma and balance (RGB_BALANCE makes it look white on the real part)
  CHECK(shownRgb[0] > 100 && shownRgb[1] > 100 && shownRgb[2] > 100 && shownRgb[2] >= shownRgb[1] && shownRgb[1] >= shownRgb[0],
        "SHIELD not silver-white (r%d g%d b%d)", shownRgb[0], shownRgb[1], shownRgb[2]);
  CHECK(ledsAre(0, 1, 0), "SHIELD should light the blue LED");
  send("OFF\n"); run(2); takeLines();

  section("OPEN (the right code): check mark drawn in, warm flash, rising chime, then rest without the code");
  send("SHOW CODE 4721\n");
  run(5);
  takeLines();
  tones.clear();
  send("OPEN\n");
  run(3);
  lines = takeLines();
  CHECK(lines.size() == 1 && lines[0] == "Spell cast: OPEN", "OPEN answered '%s'", lines.empty() ? "" : lines[0].c_str());
  run(100);
  CHECK(ledsAre(1, 1, 1), "OPEN should blink all three LEDs at first");
  run(300);
  CHECK(panelIs(SYM_CHECK), "the check mark not drawn in after 0.4 s");
  CHECK(ledsAre(0, 0, 0), "the LEDs should be off again after 0.3 s");
  CHECK(pwm[2] > pwm[3] && pwm[3] > pwm[4] && pwm[2] > 100, "OPEN not warm gold (r%d g%d b%d)", pwm[2], pwm[3], pwm[4]);
  CHECK(tones.size() == 2 && tones[1].hz > tones[0].hz, "OPEN chime: %zu notes", tones.size());
  run(900);
  CHECK(allDark() && panelBlank(), "after OPEN the box should rest dark, the code cleared");
  send("SHOW SHIELD\n"); run(3); send("OPEN\n"); run(1300); takeLines();
  CHECK(panelIs(SYM_CIRCLE) || !panelBlank(), "OPEN should keep a SHOW symbol (only the code is cleared)");
  send("SHOW NONE\n"); send("OFF\n"); run(5); takeLines();

  section("WIN: at most 3 s, every part takes part, ends dark");
  tones.clear();
  send("WIN\n");
  bool sawRed = false, sawBlue = false, sawYellow = false, sawRgbChange = false, sawSun = false, sawRing = false;
  int firstRgb = -1;
  unsigned long darkAt = 0;
  for (int i = 0; i < 3500; i++) {
    run(1);
    sawRed |= pinLevel[5]; sawBlue |= pinLevel[8]; sawYellow |= pinLevel[10];
    int rgb = pwm[2] * 65536 + pwm[3] * 256 + pwm[4];
    if (firstRgb < 0) firstRgb = rgb; else if (rgb != firstRgb) sawRgbChange = true;
    sawSun |= panelIs(SYM_SUN);
    sawRing |= panelIs(SYM_RING2) || panelIs(SYM_RING3);
    if (!darkAt && i > 100 && allDark() && panelBlank()) darkAt = i;
  }
  CHECK(sawRed && sawBlue && sawYellow, "WIN chase missed an LED");
  CHECK(sawRgbChange && sawSun && sawRing, "WIN show incomplete (rgb %d sun %d ring %d)", sawRgbChange, sawSun, sawRing);
  CHECK(darkAt > 2500 && darkAt <= 3001, "WIN went dark at %lu ms (want <= 3000)", darkAt);
  CHECK(tones.size() == 6, "WIN tune has %zu notes", tones.size());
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
  send("OFF\n"); run(5);
  CHECK(panelIs(SYM_CIRCLE) && ledsAre(0, 0, 0), "OFF did not return to the SHOW symbol");
  send("HIT\n"); run(60);
  uint8_t p[8]; panel(p);
  CHECK(p[0] == 0xFF && pwm[2] > 0 && pwm[3] == 0, "HIT not a full red flash");
  run(450);
  CHECK(panelIs(SYM_CIRCLE) && rgbDark() && !soundingNow(), "after HIT the box did not return to rest");
  send("SHOW NONE\n"); run(5);
  CHECK(panelBlank(), "SHOW NONE did not clear");
  send("SHOW HEAL\nWIN\n"); run(3100);
  CHECK(panelBlank(), "WIN should clear the SHOW symbol at the end");
  takeLines();

  section("LIGHT is violet on the RGB LED (Disintegration), the yellow LED as today");
  send("LIGHT\n"); run(5); takeLines();
  CHECK(ledsAre(0, 0, 1) && pwm[2] > 0 && pwm[4] > pwm[2] && pwm[3] == 0, "LIGHT not violet (r%d g%d b%d)", pwm[2], pwm[3], pwm[4]);
  send("OFF\n"); run(2); takeLines();

  section("SHOW CODE: the four digits cycle, steady; dark between them and in the pause");
  unsigned long t0 = nowMs;
  send("SHOW CODE 4721\n");
  run(2);
  lines = takeLines();
  CHECK(lines.size() == 1 && lines[0] == "Spell cast: SHOW CODE 4721", "SHOW CODE answered '%s'", lines.empty() ? "" : lines[0].c_str());
  std::string cycle;
  for (unsigned long at : {300UL, 700UL, 1100UL, 1500UL, 1900UL, 2300UL, 2700UL, 3300UL, 3700UL, 4300UL}) cycle += charAt(t0, at);
  CHECK(cycle == "4 7 2 1  4", "the code cycles as '%s' (want '4 7 2 1  4': 0.6 s each, 0.2 s dark, 1.0 s pause)", cycle.c_str());
  charAt(t0, 4300);
  CHECK(maxRegs[0x0A] == MATRIX_BRIGHTNESS, "the code should not breathe (brightness %d)", maxRegs[0x0A]);
  CHECK(ledsAre(0, 0, 0) && rgbDark() && !soundingNow(), "SHOW CODE lit or sounded something");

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

  section("SHOW CODE: wrong forms are unknown and change nothing");
  send("SHOW CODE 47\nSHOW CODE 4x21\nSHOW CODE 4021\nSHOW CODE 47211\nSHOW CODE\n");
  run(5);
  lines = takeLines();
  CHECK(lines.size() == 5 && lines[0] == "Unknown command: SHOW CODE 47" && lines[1] == "Unknown command: SHOW CODE 4X21" &&
        lines[2] == "Unknown command: SHOW CODE 4021" && lines[3] == "Unknown command: SHOW CODE 47211" &&
        lines[4] == "Unknown command: SHOW CODE", "wrong SHOW CODE answers wrong (%zu lines, first '%s')", lines.size(), lines.empty() ? "" : lines[0].c_str());
  CHECK(charAt(t0, 8000 + 100) == '_', "a wrong SHOW CODE changed the display");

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
  send("SHOW CODE 4721\nWIN\n"); run(3100); takeLines();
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
  send("FOO\nSHOW BANANA\nFIRE NOW\n");
  run(5);
  lines = takeLines();
  CHECK(lines.size() == 3 && lines[0] == "Unknown command: FOO" && lines[1] == "Unknown command: SHOW BANANA" &&
        lines[2] == "Unknown command: FIRE NOW", "unknown replies wrong (%zu lines)", lines.size());
  CHECK(ledsAre(1, 0, 0), "an unknown command changed the LEDs");
  send("THIS LINE IS FAR TOO LONG FOR THE BOX TO READ\n");
  run(5);
  lines = takeLines();
  CHECK(lines.size() == 1 && lines[0].rfind("Unknown command:", 0) == 0, "long line answered '%s'", lines.empty() ? "" : lines[0].c_str());
  send("  shield  \n");
  run(5);
  lines = takeLines();
  CHECK(lines.size() == 1 && lines[0] == "Spell cast: SHIELD", "spaces not trimmed: '%s'", lines.empty() ? "" : lines[0].c_str());

  section("a burst of 8 commands (the game's limit per second) gets 8 answers");
  send("FIRE\nSHIELD\nLIGHT\nOFF\nFIRE\nSHIELD\nLIGHT\nOFF\n");
  run(20);
  lines = takeLines();
  CHECK(lines.size() == 8, "%zu answers", lines.size());
  CHECK(allDark(), "last command was OFF");

  section("keypad with the game connected: reports keys, changes nothing");
  const char* keys = "123A456B789C*0#D";
  for (const char* k = keys; *k; k++) press(*k);
  lines = takeLines();
  CHECK(lines.size() == 16, "%zu key lines for 16 presses", lines.size());
  bool keysOk = lines.size() == 16;
  for (size_t i = 0; keysOk && i < 16; i++) keysOk = lines[i] == std::string("KEY ") + keys[i];
  CHECK(keysOk, "key lines wrong, first '%s'", lines.empty() ? "" : lines[0].c_str());
  CHECK(ledsAre(0, 0, 0) && rgbDark(), "a key started an effect while the game is connected");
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

  section("standalone (no game since reset): keys test the box, nothing is sent");
  setup();                                     // the reset button
  hostSeen = false; fx = FX_NONE; pinned = SYM_NONE; testStep = -1;
  run(1000);
  tx.clear();
  press('1');
  CHECK(ledsAre(1, 0, 0) && panelIs(SYM_FLAME) | panelIs(SYM_FLAME2), "key 1 did not play FIRE");
  press('4'); run(1000);
  CHECK(pwm[3] > 0 && panelIs(SYM_ARROW), "key 4 did not play HEAL");
  press('0');
  CHECK(allDark(), "key 0 did not switch off");
  press('D');
  bool seen[8] = {false};
  for (int i = 0; i < 9500; i++) { run(1); seen[fx] = true; }
  CHECK(seen[FX_FIRE] && seen[FX_SHIELD] && seen[FX_LIGHT] && seen[FX_HEAL] && seen[FX_HIT] && seen[FX_WIN], "D did not play every effect");
  CHECK(allDark() && testStep < 0, "self-test did not end dark");
  CHECK(tx.empty(), "standalone keys printed '%s'", tx.c_str());

  section("TEST over serial, and any command ends it");
  send("TEST\n"); run(1500);
  CHECK(fx == FX_SHIELD, "TEST not on its 2nd effect at 1.5 s (fx %d)", fx);
  send("OFF\n"); run(50);
  CHECK(allDark() && testStep < 0, "OFF did not stop TEST");
  run(3000);
  CHECK(allDark(), "TEST came back after OFF");
  takeLines();

  section("timing: never waits");
  CHECK(delayCalls == 0, "delay() called %ld times", delayCalls);
  CHECK(worstMicrosPerLoop <= 100, "a loop waited %lu us", worstMicrosPerLoop);

  printf("\n%s: %d of %d checks passed\n", failures ? "FAILED" : "OK", checks - failures, checks);
  return failures ? 1 : 0;
}
