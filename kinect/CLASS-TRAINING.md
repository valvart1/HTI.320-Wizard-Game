# Wand training in class

**What this session is for.** The game recognises the four spells from the Kinect's view of the player. So far
it has learned from very few people. Today as many different people as possible record short guided takes with
the real wand, so that the gesture detection can be retrained on many styles. The Kinect also records where it sees
the reflective tape at the wand's tip. Later that could steer the wand directly. Nobody's name is recorded: people
are numbered p01, p02, p03 and so on.

## Setup (whoever runs the laptop)

1. The laptop is on, logged in, and on Wi-Fi. The Kinect is plugged in (USB and power) and its light is on.
2. Close the game and its bridge window if they are open.
3. Double-click **Wand Training** on the desktop. A window opens with today's people and the training buttons.
4. At the start of the session, press **Tape check (30 s)** (with the wand) and then **Empty room (15 s)** (nobody in view;
   you get 8 s to walk out).
5. For each person: choose **New person** (or someone recorded earlier today), their **hand**, and **Wand with tip** or
   **No wand (hand only)** (use No wand when the wand does not work today: the same movements with the empty hand). Then press
   **Full training set** (7 takes, about 6 minutes), **The 4 spells only**, or one take. Each recording runs in a big console
   window: follow it there. When it closes, the window shows the person in the table and keeps them selected.

If the window does not work, **Wand Training (text)** on the desktop is the same console with a text menu: **1** tape check,
**2** empty room, **3** next person, **4** practice, **5** session table, **6** one take, **W** wand / no wand.

Before each take: **ENTER** starts it (3 beeps, then go), **s** skips it, **r** redoes the previous take, and **q** stops (back to the window or the menu).
After each take the console shows how much of the time the person was seen, how often the tape was seen, and which
spells were recognised. If the person was seen less than half the time, redo the take.

## How to hold the wand

- Hold it **below the tape**. Your hand must not cover the taped end.
- Stand about **2 m** in front of the Kinect, facing it. Stay near the middle, with nobody else between you and the Kinect.
- Keep anything shiny away from the wand hand: watches, rings, bracelets, a phone in that hand.

## The takes

| Take | What to do (about 6 times each, holding still for 2 s in between) |
|---|---|
| raise | wand down by your side, raise it to the ready position in front of your chest, lower it again |
| thrust-chest | THRUST = Ignira: from the ready position, one quick stab toward the screen |
| thrust-hip | THRUST from the hip: wand down by your side, one movement up and toward the screen |
| circle | CIRCLE = Fendoz: one full circle facing the screen, about 40 cm wide, in both directions |
| zigzag | ZIGZAG = Dissolvo: left-right-left-right going down, without stopping at the corners |
| swipe_up | SWIPE UP = Elevoza: one quick sweep upward, sometimes from the chest, sometimes from the wand by your side |
| idle | NO SPELLS: talk, gesture, scratch your head, step a little, lower and raise the wand |

## Practice mode

**Practice in the game** opens the game in the practice arena, where you cast as much as you like. This is
recorded too. It only records the tip; **Practice (tip steers the wand)** lets the tip steer the wand instead (in the text
menu: 4, then **y**). To stop, hold
**Esc** in the game, or click on the console and press ENTER.

## Playing the game with choices

In `wizard_game` on the laptop's desktop, next to "Start Wizard Game.cmd" (which still works as always), there is
**"Wizard Game (choose).cmd"**. Double-click it and answer two questions (Enter picks 1):

| Question | 1 (default) | 2 | 3 |
|---|---|---|---|
| Game | the whole story, short dragon fight (7 spells) | the whole story, classic long fight (16 spells) | |
| Wand tracking | arm only: the arm steers the wand, the tape is recorded | tip tracking: the tape at the tip steers the wand | wand pointing: the arm casts the spells, the pointer goes where the wand points ([Wand pointing](#wand-pointing)) |

It always starts the new game (`builds\WandArena-next`) and records the play to
`C:\kinect\class\recordings\class-YYYYMMDD\games\game-HHmmss.rec`. Before starting, it closes a running game and
bridge. If a training recording (Wand Training) is running, it asks first.

- **No infrared** ("NO INFRARED ... starting it again as ARM ONLY"): the game goes on with the arm steering. Nothing to
  do. With wand pointing the bridge carries on by itself without the infrared: the pointer then follows the forearm.
- **Wand pointing without a calibration**: it says so and offers it first (1 = calibrate now, then play; 2 = play with
  arm only). The calibration is the same as "Calibrate Wand Pointing.cmd" (below).
- **"The new bridge is not installed"**: it uses the usual bridge (arm only, not recorded). Run `kinect/tools/class-game.sh` on the Mac.
- **"The new game is not installed"**: use "Start Wizard Game.cmd", or run `kinect/tools/class-game.sh --player` on the Mac.
- **Keep the black window open** while playing: when the game is closed (hold Esc), it ends the recording and closes by itself.
- **Shortcut without questions**: `"Wizard Game (choose).cmd" short point` (words: `short` or `classic`, then `arm`,
  `tip` or `point`).

Mac setup, after `class-deploy.sh` has installed the recorder: `kinect/tools/class-game.sh [--player] [--wait] [--dry-run]`.
It installs the chooser and "Calibrate Wand Pointing.cmd"; `--player` also copies the newest Windows player to
`builds\WandArena-next`.

## Wand pointing

With wand tracking **3** the pointer on the TV goes where the real wand points, at any distance and from anywhere in
front of the TV: the bridge combines the tape at the wand's tip with the body the Kinect sees. The spells are still
recognised from the arm, exactly as with tracking 1. While the tape is hidden for a moment the pointer holds, then
follows the forearm. It needs a short calibration once per setup (again whenever the Kinect or the TV has moved):

1. Double-click **"Calibrate Wand Pointing.cmd"** in `wizard_game`. It shows the TV size it will use (65 inches at
   first): to change it, press a key within 8 s and type the size in inches (the diagonal); it is remembered. Otherwise
   it goes on by itself. It closes a running game, and a full-screen window opens on the TV.
2. Stand about **2 m** from the TV, facing it, the wand in your right hand, held below the tape. **No keys are needed:**
   the round starts by itself a few seconds after the Kinect sees you.
3. Dots appear one at a time. **Point the wand at each dot and hold it still** while the dot fills (13 dots, under a
   minute). A dot where the tape was hidden is asked again at the end.
4. After each round the window shows how far off the pointer is (in cm on the TV) and saves the calibration
   (`C:\kinect\pointing\pointing.txt`; the previous one is kept as `.bak`). Then the next round starts by itself and asks
   for another grip (the way you play, arm stretched out, wand near the body, a step closer, a step back): in play the
   grip changes from spell to spell, and a calibration over several grips holds best. It finishes by itself once the
   calibration is good enough (usually after 2-3 rounds, at most 5). **ESC** stops at any time; the rounds so far stay
   saved.
5. Start "Wizard Game (choose).cmd" and choose wand tracking **3**.

Each calibration session is recorded under `C:\kinect\class\recordings\pointing-YYYYMMDD\` (people numbered p01, p02,
..., no names), so that it can be refitted later. If the black window stays open with a message, no calibration was
saved: read the message (for example no infrared, or the tape was not seen) and try again. The tape tips under
"If something goes wrong" apply here too.

## If something goes wrong

- **Nobody tracked** (seen 0 % or very little): stand about 2 m away, facing the Kinect, with nobody else in view. Check
  that the Kinect light is on. Then redo the take with **r**.
- **NO KINECT PICTURES** on the live line, or after a take "the Kinect sent pictures for only ... (it stalled)": the
  take is not usable. Wait a few seconds and redo it with **r**. If it keeps happening, check the Kinect's USB and power
  cables and its light, and tell the person with the Mac (`class-deploy.sh --smoke-only` also switches off the Windows
  microphone enhancements that make the Kinect stall).
- **Tape not seen**: check that the tape is clean, wrapped all round the last 5-10 cm, and has the cap on the end. Keep your
  fingers off it, point the taped end more toward the Kinect, and take shiny things off. If the top line says
  **INFRARED OFF**, the session goes on without the tip. To try the infrared again, close Wand Training and open it again.
- **The console window closes**: nothing is lost, and the numbering continues. To finish the same person, choose them in
  the window and press Full training set (it offers only the missing takes); in the text menu choose **C**, or 3 and type
  their number (3 = p03).
- **"The console window closed straight away"** in the window: use **Wand Training (text)** for the rest of the session.
- **The game does not reach the arena**: click on the game window and press **F2**. If the game does not start at all,
  skip the practice, because the guided takes matter more.

## For the person with the Mac

- `kinect/tools/class-deploy.sh --wait` sets up the laptop once it is online: it builds, installs, and runs a 5-second
  test recording. The last line says `RESULT: OK` or what is wrong.
- `kinect/tools/class-pull.sh` copies today's recordings to `kinect/recordings/class/YYYYMMDD/` (not in git) and prints
  the session table.
- `kinect/tools/class-eval.sh` compares spell detection with and without the tip on today's takes. Use it to decide
  whether the tip should steer the wand. Options: one person (`p03`), or `--date YYYYMMDD`.
- If `class-deploy.sh` reports that nobody is logged in at the laptop's screen, log in there and run it again with `--smoke-only`.
