// Runs the real wizard box sketch (kinect/arduino/wizard_box/wizard_box.ino) on this computer in real time, for the
// fake box (fake-box.py --engine sketch). INTEGRATOR tool; it uses HARDWARE's mock core header unchanged
// (kinect/arduino/test/Arduino.h) and implements it like test/test_box.cpp, but against the clock:
//   Serial   stdin = the bytes the game sends, stdout = the board's replies (fake-box.py relays both to its terminal)
//   keypad   the file descriptor given as argv[1]: one character per key press ('4', '*', 'A' ...); each is held
//            80 ms, then released for 60 ms
//   outputs  what the LEDs, the RGB LED and the 8x8 matrix show goes to stderr as "box ..." lines when it changes
// Build: c++ -std=c++14 -I kinect/arduino/test -DWIZARD_BOX_INO='"/abs/path/wizard_box.ino"' sketch-host.cpp
#include "Arduino.h"

#include <cerrno>
#include <cstdio>
#include <deque>
#include <fcntl.h>
#include <string>
#include <sys/time.h>
#include <unistd.h>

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
static unsigned long toneHz = 0, toneUntil = 0, lastToneAt = 0;
static bool toneOn = false;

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
  if (pin == 27 && !old && value && !pinLevel[25]) shiftReg = (uint16_t)((shiftReg << 1) | pinLevel[23]);  // CLK rise
  if (pin == 25 && !old && value) maxRegs[(shiftReg >> 8) & 0x0F] = shiftReg & 0xFF;                       // CS rise
}

int digitalRead(uint8_t pin) {
  const uint8_t rows[4] = {22, 24, 26, 28}, cols[4] = {30, 32, 34, 36};
  for (int c = 0; c < 4; c++) {
    if (pin != cols[c]) continue;
    if (heldRow >= 0 && heldCol == c && pinModeOf[rows[heldRow]] == OUTPUT && pinLevel[rows[heldRow]] == LOW) return LOW;
    return HIGH;   // pulled up
  }
  return pinLevel[pin];
}

void analogWrite(uint8_t pin, int value) { pwm[pin] = value; pinLevel[pin] = value > 0; }
void tone(uint8_t, unsigned int hz, unsigned long ms) {
  unsigned long now = millis();
  if (!toneOn || now - lastToneAt > 60) fprintf(stderr, "box sound %u Hz\n", hz);   // a new sound, not a glide's step
  toneOn = true;
  toneHz = hz;
  toneUntil = ms ? now + ms : 0;
  lastToneAt = now;
}
void noTone(uint8_t) { toneOn = false; }
void delayMicroseconds(unsigned int) {}
void delay(unsigned long) { delayCalls++; }

MockSerial Serial;
void MockSerial::begin(long) {}
int MockSerial::available() { return (int)rx.size(); }
int MockSerial::read() { if (rx.empty()) return -1; char c = rx.front(); rx.pop_front(); return (uint8_t)c; }
int MockSerial::availableForWrite() { return 63; }
size_t MockSerial::write(uint8_t c) { tx.push_back((char)c); return 1; }

// ------------------------------------------------------------------ the sketch itself

#include WIZARD_BOX_INO

// ------------------------------------------------------------------ what the box shows

static std::string matrixName() {
  uint8_t rows[8];
  bool blank = true;
  for (int r = 0; r < 8; r++) { rows[r] = maxRegs[r + 1]; if (rows[r]) blank = false; }
  if (blank) return "blank";
  static const char* names[] = {"none", "flame", "flame", "circle", "zigzag", "arrow", "sun", "ring", "ring", "ring", "ring", "full"};
  for (int s = 0; s < (int)SYM_COUNT; s++) {
    bool same = true;
    for (int r = 0; r < 8 && same; r++) same = rows[r] == pgm_read_byte(&SYMBOLS[s][r]);
    if (same) return s < 12 ? names[s] : "symbol" + std::to_string(s);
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

static std::string rgbName() {
  int r = pwm[2], g = pwm[3], b = pwm[4];
  int top = r > g ? (r > b ? r : b) : (g > b ? g : b);
  if (top < 8) return "off";
  auto on = [top](int v) { return v * 3 >= top; };   // a channel counts if it is at least a third of the brightest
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
  std::string shown;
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
      char leds[4] = {pinLevel[5] ? 'r' : '-', pinLevel[8] ? 'b' : '-', pinLevel[10] ? 'y' : '-', 0};
      std::string state = "matrix=" + matrixName() + " leds=" + leds + " rgb=" + rgbName();
      if (state != shown) {
        fprintf(stderr, "box %s\n", state.c_str());
        shown = state;
      }
    }
    if (delayCalls) { fprintf(stderr, "box ERROR: the sketch called delay()\n"); delayCalls = 0; }
    usleep(500);
  }
  return 0;
}
