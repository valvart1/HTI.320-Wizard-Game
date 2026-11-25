// A tiny stand-in for the Arduino core, so wizard_box.ino can be compiled and tested on a PC.
// Only what the sketch uses (no tone(): the box has no buzzer). The test (test_box.cpp) implements these functions
// and drives time; Tools/fake-box/sketch-host.cpp implements them against the real clock.
#pragma once
#include <cctype>
#include <cstdint>
#include <cstdlib>
#include <cstring>

#define PROGMEM
#define HIGH 1
#define LOW 0
#define INPUT 0
#define OUTPUT 1
#define INPUT_PULLUP 2

template <typename T> inline uint8_t pgm_read_byte(const T* address) { return *(const uint8_t*)address; }

void pinMode(uint8_t pin, uint8_t mode);
void digitalWrite(uint8_t pin, uint8_t value);
int digitalRead(uint8_t pin);
void analogWrite(uint8_t pin, int value);
unsigned long millis();
void delayMicroseconds(unsigned int us);
void delay(unsigned long ms);   // the sketch must never call it: the test fails if it does

struct MockSerial {
  void begin(long baud);
  int available();
  int read();
  int availableForWrite();
  size_t write(uint8_t c);
};
extern MockSerial Serial;
