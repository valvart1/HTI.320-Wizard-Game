const int yellowLED = 10;
const int redLED = 5;
const int blueLED = 8;

const int buzzer = 13;

void setup() {
  pinMode(yellowLED, OUTPUT);
  pinMode(redLED, OUTPUT);
  pinMode(blueLED, OUTPUT);
  pinMode(buzzer, OUTPUT);

  Serial.begin(9600);
  Serial.setTimeout(50);  
}

void loop() {
  if (Serial.available() > 0) {
    String spell = Serial.readStringUntil('\n');
    spell.trim();
    spell.toUpperCase();

    // Turn everything off first
    digitalWrite(yellowLED, LOW);
    digitalWrite(redLED, LOW);
    digitalWrite(blueLED, LOW);
    noTone(buzzer);

    if (spell == "LIGHT") {
      digitalWrite(yellowLED, HIGH);
      delay(600);
      tone(buzzer, 880, 500);
    }
    else if (spell == "FIRE") {
      digitalWrite(redLED, HIGH);
      delay(600);
      tone(buzzer, 220, 400);
    }
    else if (spell == "SHIELD") {
      digitalWrite(blueLED, HIGH);
      delay(600);
      tone(buzzer, 523, 800);
    }
    else if (spell == "OFF") {
      // Everything is already off
    }

    Serial.print("Spell cast: ");
    Serial.println(spell);
  }
}
