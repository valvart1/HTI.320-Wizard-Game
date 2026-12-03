// Runs the real wizard box sketch (kinect/arduino/wizard_box/wizard_box.ino) on this computer in real time, for the
// fake box (fake-box.py --engine sketch). INTEGRATOR tool; it uses HARDWARE's mock core header unchanged
// (kinect/arduino/test/Arduino.h) and implements it like test/test_box.cpp, but against the clock:
//   Serial   stdin = the bytes the game sends, stdout = the board's replies (fake-box.py relays both to its terminal)
//   keypad   the file descriptor given as argv[1]: one character per key press ('4', '*', 'A' ...); each is held
//            80 ms, then released for 60 ms
//   outputs  to stderr, checked every 20 ms:
//              "box matrix=<picture>"                       when the 8x8 matrix changes
//              "box rgb <r> <g> <b> <name> duty <r> <g> <b>"  when the RGB LED changes: the sketch's colour (0-255,
//                                                           before the LED's gamma and balance, comparable with the
//                                                           screen and the game's BG) and the PWM duty on its pins
//              "box ERROR: ..."                             the sketch called delay()
// The pins are the sketch's own constants (the mock is defined after the sketch), so the wiring can change freely.
// Build: c++ -std=c++14 -I kinect/arduino/test -DWIZARD_BOX_INO='"/abs/path/wizard_box.ino"' sketch-host.cpp
#include "Arduino.h"

#include <cerrno>
#include <cstdio>
#include <deque>
#include <fcntl.h>
#include <string>
#include <sys/time.h>
#include <unistd.h>

// ------------------------------------------------------------------ the sketch itself

#include WIZARD_BOX_INO

// ------------------------------------------------------------------ the simulated Mega, on the real clock

static struct timeval startTime;
static uint8_t pinLevel[70];
static uint8_t pinModeOf[70];
static int pwm[70];
static long delayCalls = 0;

static std::deque<char> rx;
static std::string tx;

static uint16_t shiftReg = 0;
static uint8_t maxRegs[16];

static int heldRow = -1, heldCol = -1;

unsigned long millis() {
  struct timeval now;
  gettimeofday(&now, nullptr);
  return (unsigned long)((now.tv_sec - startTime.tv_sec) * 1000L + (now.tv_usec - startTime.tv_usec) / 1000L);
}

void pinMode(uint8_t pin, uint8_t mode) { pinModeOf[pin] = mode; if (mode != OUTPUT) pinLevel[pin] = mode == INPUT_PULLUP; }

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

void analogWrite(uint8_t pin, int value) { pwm[pin] = value; pinLevel[pin] = value > 0; }
void delayMicroseconds(unsigned int) {}
void delay(unsigned long) { delayCalls++; }

MockSerial Serial;
void MockSerial::begin(long) {}
int MockSerial::available() { return (int)rx.size(); }
int MockSerial::read() { if (rx.empty()) return -1; char c = rx.front(); rx.pop_front(); return (uint8_t)c; }
int MockSerial::availableForWrite() { return 63; }
size_t MockSerial::write(uint8_t c) { tx.push_back((char)c); return 1; }

// ------------------------------------------------------------------ what the box shows

static std::string matrixName() {
  uint8_t rows[8];
  bool blank = true;
  for (int r = 0; r < 8; r++) { rows[r] = maxRegs[r + 1]; if (rows[r]) blank = false; }
  if (blank) return "blank";
  static const char* names[] = {"none", "flame", "flame", "circle", "zigzag", "arrow", "sun", "ring", "ring", "ring", "ring",
                                "full", "check"};
  const int named = (int)(sizeof names / sizeof names[0]);
  for (int s = 0; s < (int)SYM_COUNT; s++) {
    bool same = true;
    for (int r = 0; r < 8 && same; r++) same = rows[r] == pgm_read_byte(&SYMBOLS[s][r]);
    if (same) return s < named ? names[s] : "symbol" + std::to_string(s);
  }
  for (int g = 0; g < 16; g++) {
    bool same = rows[7] == 0;
    for (int r = 0; r < 7 && same; r++) same = rows[r] == (uint8_t)(pgm_read_byte(&KEY_GLYPHS[g][r]) << 2);
    if (same) return std::string("glyph ") + KEY_GLYPH_ORDER[g];
  }
  char hex[40];
  snprintf(hex, sizeof hex, "%02x%02x%02x%02x%02x%02x%02x%02x", rows[0], rows[1], rows[2], rows[3], rows[4], rows[5], rows[6], rows[7]);
  return std::string("dots ") + hex;
}

// A rough name for a colour, for reading the log: the channels at least a third of the brightest one.
static const char* colorName(int r, int g, int b) {
  int top = r > g ? (r > b ? r : b) : (g > b ? g : b);
  if (top < 8) return "off";
  auto on = [top](int v) { return v * 3 >= top; };
  bool R = on(r), G = on(g), B = on(b);
  if (R && G && B) return "white";
  if (R && B) return "violet";
  if (R && G) return r >= g ? "orange" : "yellow";
  if (G && B) return "cyan";
  if (R) return "red";
  if (G) return "green";
  return "blue";
}

int main(int argc, char** argv) {
  gettimeofday(&startTime, nullptr);
  fcntl(0, F_SETFL, fcntl(0, F_GETFL) | O_NONBLOCK);
  int keyFd = argc > 1 ? atoi(argv[1]) : -1;
  bool keypadPipe = keyFd >= 0 && fcntl(keyFd, F_GETFL) != -1;
  if (keypadPipe) fcntl(keyFd, F_SETFL, fcntl(keyFd, F_GETFL) | O_NONBLOCK);
  setvbuf(stderr, nullptr, _IOLBF, 0);

  setup();
  std::deque<char> keys;
  unsigned long keyEnd = 0, keyFree = 0, nextReport = 0;
  std::string shownMatrix, shownColor;
  for (;;) {
    char buffer[256];
    ssize_t n = read(0, buffer, sizeof buffer);
    if (n == 0) break;                                   // the fake box closed our Serial: power off
    for (ssize_t i = 0; i < n; i++) rx.push_back(buffer[i]);
    if (keypadPipe) {
      ssize_t k = read(keyFd, buffer, sizeof buffer);
      for (ssize_t i = 0; i < k; i++) keys.push_back(buffer[i]);
    }

    unsigned long now = millis();
    if (heldRow >= 0 && now >= keyEnd) { heldRow = heldCol = -1; keyFree = now + 60; }
    if (heldRow < 0 && !keys.empty() && now >= keyFree) {
      char key = keys.front();
      keys.pop_front();
      for (int r = 0; r < 4; r++) for (int c = 0; c < 4; c++) if (KEYMAP[r][c] == key) { heldRow = r; heldCol = c; }
      keyEnd = now + 80;
    }

    loop();

    if (!tx.empty()) {
      ssize_t w = write(1, tx.data(), tx.size());
      if (w > 0) tx.erase(0, (size_t)w);
    }
    if (now >= nextReport) {
      nextReport = now + 20;
      std::string matrix = matrixName();
      if (matrix != shownMatrix) {
        fprintf(stderr, "box matrix=%s\n", matrix.c_str());
        shownMatrix = matrix;
      }
      int r = shownRgb[0] < 0 ? 0 : shownRgb[0], g = shownRgb[1] < 0 ? 0 : shownRgb[1], b = shownRgb[2] < 0 ? 0 : shownRgb[2];
      char color[96];
      snprintf(color, sizeof color, "box rgb %d %d %d %s duty %d %d %d", r, g, b, colorName(r, g, b),
               pwm[PIN_RGB_RED], pwm[PIN_RGB_GREEN], pwm[PIN_RGB_BLUE]);
      if (shownColor != color) {
        fprintf(stderr, "%s\n", color);
        shownColor = color;
      }
    }
    if (delayCalls) { fprintf(stderr, "box ERROR: the sketch called delay()\n"); delayCalls = 0; }
    usleep(500);
  }
  return 0;
}
