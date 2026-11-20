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

![Wiring](wiring.png)
