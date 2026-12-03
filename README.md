# The Spell of the Crystals

A wizard game played with a real wand in front of a Kinect v2 (course HTI.320, Software Prototyping, 2026).
The player draws spells in the air, points the wand at the screen to aim them, and a small Arduino box on the
table lights up with every spell. The story: the crystals have lost their magic, and a dragon stands in the way.

There are four spells, one per gesture:

| Gesture | Spell |
|---|---|
| thrust | Ignira (fire) |
| circle | Fendoz (shield) |
| zigzag | Dissolvo (breaks barriers) |
| swipe up | Elevoza (lifts things) |

## How it works

```
Kinect v2 ──► WandBridge.exe ──UDP (JSON)──► Unity game ──USB serial──► Arduino box
              finds the player                 the story, the level,      RGB light, 8x8 matrix,
              tracks the arm and the wand's     the dragon fight            keypad
              reflective tip, recognizes spells
```

- **WandBridge** (C#, .NET Framework 4.8) does all the Kinect work: it picks the player, recognizes the spells from
  the arm's movement, and works out where the wand points on the screen from the infrared tape on its tip.
- **The game** (Unity 6, URP) only reads the bridge's messages. Without a Kinect it falls back to the mouse and the
  number keys.
- **Wand attunement**: a short calibration in the title menu (or the C key) that teaches the game where the wand
  points.
- **The box** (Arduino Mega) shows the spells and the dragon's health, and its keypad opens the code door.

## What is where

Everything is under [`kinect/`](kinect/):

| Folder | What it is |
|---|---|
| [`kinect/unity/WandArena`](kinect/unity/WandArena) | the Unity game (the scene `Assets/Quest/Scenes/Quest.unity`) |
| [`kinect/unity/KinectWand`](kinect/unity/KinectWand) | the game's receiver for the bridge's messages (copied into the Unity project) |
| [`kinect/src`](kinect/src) | WandBridge and its libraries: player tracking, spell recognition, wand pointing; with tests |
| [`kinect/arduino`](kinect/arduino) | the box's sketch (`wizard_box/wizard_box.ino`) and its tests |
| [`kinect/ml`](kinect/ml) | how the spell recognizer was trained and evaluated (Python) |
| [`kinect/tools`](kinect/tools) | the launcher and the scripts that build and install the game on the Kinect laptop |

Start with [`kinect/README.md`](kinect/README.md) (how the pieces fit, how to play and build),
[`kinect/PROTOCOL.md`](kinect/PROTOCOL.md) (the messages between the bridge and the game) and
[`kinect/unity/WandArena/QUEST-README.md`](kinect/unity/WandArena/QUEST-README.md) (the game itself).

## Playing it

On the Kinect laptop, double-click **Start Wizard Game (wand pointing).cmd** on the desktop. It starts the bridge
and the game. Stand about 2 m from the Kinect, attune the wand once in the title menu (bottom-left corner), then draw
a circle to start the story.

## Branches

- `main`: the game (this).
- `old-main`: the hardware team's earlier box sketches (`WizardBox/`, `WIzard_game_LED_BUZZ/`) and the wiring
  diagram, as `main` was until 3 Dec 2026. The box sketch the game uses now is `kinect/arduino/wizard_box`.
- `wizard-game`: the branch the game was developed on.
