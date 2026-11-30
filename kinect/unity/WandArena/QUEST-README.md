# The Spell of the Crystals

**The names** (29 Nov 2026; until then the game was called Wizard Quest). The player sees **The Spell of the
Crystals**, and the four spells are **Ignira**, **Elevoza**, **Dissolvo** and **Fendoz**: the title screen's carved
letters, the HUD's cards and hints, the window's title on Windows (no recorded line says a spell's or the game's name).
Everything else keeps the old names: the code (`QuestSpell.Ignite`, `.Levitation`, `.Disintegration`, `.Shield`), the
`[Quest] spell Ignite on Lantern ...` log lines that the tools and the reference logs read, the box's commands (`FIRE`,
`SHIELD`, `LIGHT`, `HEAL`), the files (`Assets/Quest`, `WandArena.exe`, the `builds` folders, `Player.log` under
`KinectWand\Wand Arena`), the editor menu **Wizard Quest** and the launcher **Start Wizard Game**. So where this README
quotes a log line, a test or a file, it says Ignite where the player reads Ignira.

The crystal in the temple has lost its magic. The wizard walks in (the camera glides by itself), gets past the
obstacles with the wand's spells and wakes the crystal with light. The player plays with a (paper) wand in front
of the Kinect. WandBridge recognizes four gestures, and the quest gives each one a story name.

The quest is the first scene of the WandArena player (`WandArena.exe`). The arena from [`README.md`](README.md)
is still in the same exe as a practice room: press **F2** to switch. The gameplay plan is in
[`kinect/QUEST-PLAN.md`](../../QUEST-PLAN.md) and the full build spec in [`QUEST-SPEC.md`](QUEST-SPEC.md).

**The dragon storyline** ([`QUEST-SPEC-ACTS-2-3.md`](QUEST-SPEC-ACTS-2-3.md)). Step 0 (21 Nov) reopened the contract
once: a stage table (`Scripts/Contract/QuestStageRows.cs`) with all 14 stages and three lengths, the new events, grey
boxes of the new rooms, targets and stations, and a grey-box dragon. **Build 1** (21 Nov) added the lengths, the end
screen and the new log lines, the code door with the box's keypad, and the young dragon in the corridor, with the real
dragon model (`Assets/Quest/Art/Dragon`). **Build 2** (21 Nov) makes medium the complete storyline: the sanctum's new
ending (the vision, the stair door), the climb with the room swap, the gate key, the night yard with the big dragon
and its five phases (fire, armour, dive, rage, portcullis), the cave's final crystal and the dawn. The game is shown to the
whole class (one player plays while everyone watches), so it plays only the complete story: **full** is the default
(22 Nov 2026). Short and medium stay as test modes (`-quest-length`, F3); the box's keypad no longer picks a length:

| Length | Plays (Build 2) |
|---|---|
| **full** (the default) | medium for now: its Shades come in Build 3 (the log says once `... Shades not built (Build 3)`) |
| **medium** (testing: `Tools/b2-runs.sh`; its Act I part is gate step 6) | the whole storyline, thirteen stages: Act I's six (the dark hall, whose lantern shows a code on a new door; the code door; the chasm; the barrier; the young dragon, Fendoz x 2; the sanctum's crystal, which now opens the stair instead of ending the game), Act II's gate key, Act III's dragon fight (five phases; 7 spells with the default plan, `-quest-fight classic` for the long fight's 16: [Changing the fight](#changing-the-fight)) and the final crystal, then the dawn and the end screen. About 6-7 minutes |
| **short** (a hidden test mode) | Act I's four stages alone, kept in the game for tests (not in `Tools/b2-runs.sh`'s `all` since 23 Nov 2026; gate step 6 moved to the medium runs' Act I), under the rules below |

**The player does it** (a team decision of 21 Nov 2026, in every length): nothing completes an action for the player.
No step solves itself (the old 105 s / 52 s / 30 s "solves itself" is gone, and so is "any gesture counts"), the code
door never opens by itself, the plank and the key never place themselves and are never pulled toward their slot, and
the run's time budget only writes a line for the operator. The help that stays is guidance: the hints, the gesture's
icon, the pulsing target, slower attacks after a miss, and at the top the whole screen as aim with near misses
counting. When a player is truly stuck, the operator presses **Enter** on the computer (it skips to the next step;
N does the same). The code can always be typed on the computer's keyboard too.

The first `[Quest] length ...` line of a log says which length ran.

**One gesture, one spell** (decision 48, 23 Nov 2026: players found it confusing that one gesture did two things).
Each of the bridge's four gestures casts one story spell, everywhere:

| Gesture (fake key) | Spell | Used for |
|---|---|---|
| `thrust` (1) | **Ignira** (code: Ignite), light | the lantern, the sanctum's crystal, the final crystal, the diving dragon's eyes (and the Shades in full) |
| `circle` (2) | **Fendoz** (code: Shield) | the young dragon's fireballs, the dragon's breaths and fire slashes (the rage's too) |
| `zigzag` (3) | **Dissolvo** (code: Disintegration), break | the barrier, the armour plates, and **the chain that holds the portcullis**: it breaks and the portcullis crashes down on the dragon |
| `swipe_up` (4) | **Elevoza** (code: Levitation), lift | the chasm's plank, the gate key (off its hook) |

Restoration is gone: both crystals wake to Ignira's light. A wrong gesture's hint names the spell it cast ("That was
Fendoz."). The title's rune circle is still drawn with a circle, but it is no spell. The spells are code-owned
(`QuestStageRows.Spells()`, written into `QuestSpells.asset` by every scene build); a table in which two spells share
a gesture logs `[Quest] spell table: two spells share the gesture <g>` at the start of a run.

**The title screen** (22 Nov 2026; `QuestDirector.Title.cs`). Every start and every restart (after the end screen, and
after 45 s with nobody there) shows the title first: the camera high in the night sky above the castle, swaying very
gently, the title music looping. A player who steps onto the mark (present and tracked for 1 s) gets the rune circle,
the Keeper's greeting ("A wizard, at last. Step into the circle, and let us begin.") and the title's prompt to draw the
circle; leaving for 3 s resets it. The quest's HUD is off during the title. **Drawing a circle** with the wand starts the
quest (the operator's **Enter** starts it at any time, even with nobody there): first **the prologue**, about 33 s: the
Keeper tells the backstory in five beats (the castle glowing gold, the crystal, the dragon crossing the moon, darkness and
embers, "Now only you can bring the light home"), the camera gliding slowly toward the castle; then the camera dives into
the castle in 3.2 s, the music fades, the screen goes black, and the quest starts as before (the dark hall, the start
fade, the lantern). During the prologue (from the start on, the 1.4 s burst included) gestures do nothing: a
recognized one, the circle too, is only logged as a `[Title] ... ignored` line, so the class sees the whole story. Only the operator's **Enter**
skips it, on to the dive. The log has `[Title] shown`, `[Title]
player ready`, `[Title] start (circle)`, `[Title] prologue start`, `[Title] prologue beat 1..5`, `[Title] prologue end`
and `[Title] ended` (never `[Quest]` lines, so gate step 6 is not touched). `-quest-no-title` skips the title,
`-quest-no-prologue` only the prologue; a level without its title pose starts at the lantern.

**The Keeper** (phase 3, 23 Nov 2026; `QuestNarrator`, `QuestDirector.Keeper.cs`): the old ghostly Keeper of the Light
narrates with ten recorded lines (`Assets/Quest/Audio/Keeper/KeeperLines.txt`; only these ten exist), with subtitles at
the bottom of the screen (IM Fell English, on a soft dark band). The game waits for him, so nothing is rushed: the far
wall in the sanctum opens only after his line on the vision, the dragon lands in the yard only after "This is where I
fell...", the final crystal goes live after his line in the cave, and the end screen comes after his farewell at the
dawn. **Enter** skips the line he is speaking (and with it the wait). The log has `[Narrator] say <key> (<s> s)` and
`[Narrator] done <key>` (`(skipped)` after Enter). Short has none of the holds. `-quest-no-narrator` (tests) skips every
line at once; with `-arena-mute` he is silent but the timing stays.

![The entrance hall after Ignira](Screenshots/quest/05-after-Lantern.jpg)

A full playthrough, from the dark hall to the victory, with the game's sound (71 s, 1920x1080, 60 fps):
[`Videos/wizard-quest-playthrough.mp4`](Videos/wizard-quest-playthrough.mp4). How it was made: [Recording a video](#recording-a-video).

The first version and the game after the art pass and the two polish rounds of 20 Nov, per station:
[hall](Screenshots/quest/compare-1-hall.jpg), [chasm](Screenshots/quest/compare-2-chasm.jpg),
[barrier](Screenshots/quest/compare-3-barrier.jpg), [sanctum](Screenshots/quest/compare-4-sanctum.jpg).
What the second polish round alone changed (round 1 left, round 2 right):
[hall](Screenshots/quest/round2-1-hall.jpg), [chasm](Screenshots/quest/round2-2-chasm.jpg),
[barrier](Screenshots/quest/round2-3-barrier.jpg), [sanctum](Screenshots/quest/round2-4-sanctum.jpg).

## How to play

1. Double-click **Start Wizard Game** in `wizard_game\` on the laptop. It starts WandBridge (the Kinect
   recognizer, with `--swipe-from-rest`) and then the game, full screen at 1280x720, with the wizard box
   (`-quest-box wizard -quest-keypad on`: its RGB LED, its 8x8 matrix and its keypad; see [The Arduino](#the-arduino)).
   On a PC where the game has never run, Windows asks once whether WandArena may use the network (a
   "Windows Security" prompt). With the bridge on the same PC both answers work, but do answer it: the prompt
   lies on top of the game and takes the mouse.
2. The title shows the castle from the sky. Step onto the mark (about 2 m in front of the Kinect) and draw a circle
   with the wand when the rune circle and the prompt appear (the operator's Enter does the same). The Keeper then
   tells the story (the prologue, about 33 s; gestures do nothing meanwhile, the operator's Enter skips it), the
   camera dives into the castle and the quest begins. In the quest, stay about 2 m in front of the Kinect with the wand. The status chip at the bottom left is hidden
   while all is well; it appears by itself when something is wrong (no bridge, the sensor lost, no player) and always
   with **F1**, where it says `Bridge: connected` and `Player: yes · tracked`. If nobody stands in front of the Kinect, a message in the
   lower third of the screen says so ("Step in front of the Kinect"); "Raise your wand hand" and "Kinect not
   found" work the same way. The message lies below the things to aim at, so it never covers the target.
   Without a Kinect the mouse and the keys 1-4 take over after 6 s (see Keys).
3. The **pointer ring** shows where the game thinks the wand points. Move your hand until the ring is on the
   target. The target glows when it is aimed at; the gesture's icon floats beside it. With the bridge's wand pointing
   (`--aim pointing`, since 29 Nov 2026: wand tracking 3 of "Wizard Game (choose).cmd", after its calibration,
   [`kinect/CLASS-TRAINING.md`](../../CLASS-TRAINING.md#wand-pointing)) the ring goes where the real wand points at
   the TV; the game is the same (it reads the same `screen` field of the `wand` message).
4. Draw the gesture shown on the card at the top of the screen. The right spell on the right target solves
   the obstacle, and the camera then moves on by itself. The next obstacle's card comes up as soon as the camera
   starts walking, and a spell recognized in the last 1.5 s of the walk counts on arrival.

| # | Obstacle | Target | Story spell | Gesture | Arduino |
|---|---|---|---|---|---|
| 1 | The entrance hall is dark | the lantern | **Ignira** | `thrust`: thrust the wand forward | `FIRE` (red) |
| 2 | A 4 m chasm, a plank lies beside it | the plank | **Elevoza** | `swipe_up`: sweep the wand upward | `SHIELD` (blue); the wizard box `HEAL` (its rising arrow) |
| 3 | A wall of magic closes the corridor | the barrier | **Dissolvo** | `zigzag`: draw a zigzag downward | `LIGHT` (yellow) |
| 4 | The dull crystal in the sanctum | the crystal | **Ignira** ("Wake the crystal with light") | `thrust`: thrust the wand forward | `FIRE` x 6, pulsing (the wizard box: `FIRE`, then `OFF`) |

- **At the chasm** Elevoza lifts the plank. After that, the plank follows the wand: move the hand right and up
  to carry it over the gap, onto the glowing outline. A ring on the screen marks the drop zone; when the plank is
  inside it the ring lights up, the outline flashes with a ting, the plank settles into its slot (a quarter second
  in the ring, then a short glide: the player brought it there; nothing pulls it in from outside), and the view
  crosses the bridge.
- **The victory** holds for 14 s ("A new quest begins in N s"). Then the title shows again for the next player.
- **The end screen** (every length) adds the run's numbers under the title: "First-try spells 6 of 6" (a step solved
  by the first cast judged on it; a helped step is not a first try) and "Ward hits 0 · Time 1:12" (short shows only
  the time). The log's `[Quest] result length=medium time=71.5 steps=6 asked=6 firstTry=6 ...` line holds them all.

### What medium adds: the whole storyline (Builds 1 and 2)

| # | Stage | What the player does | Arduino (`-quest-box wizard`) |
|---|---|---|---|
| 1 | The dark hall | as today; while the lantern lights up, four numerals burn into the new door at the hall's end ("The light finds a code on the door."), and the camera walks up to it | `SHOW CODE ____` when the code shows |
| 2 | **The code door** (`CodeDoor`) | no spell: step to the box at the side of the play area, type the four digits on its keypad (or on the computer's keyboard), step back onto the mark. A digit fills the next slot on the HUD, `*` (Backspace on the keyboard) clears, the code is checked on the 4th digit. Right: the door grinds open and the walk to the chasm starts; the chasm's plank goes live only once the player has been back and tracked for 1 s. Wrong: "Not the code. Look at the door again" | `HIT` (wrong), `OPEN` (right; its `OFF` 3 s later), `SHOW CODE dddd` (help, 0.5 s after the `HIT`) |
| 3, 4 | The chasm, the barrier | as today; the chasm is reached through the open door, and the camera stops just past the barrier | as today |
| 5 | **The young dragon** (`CorridorDragon`) | rubble falls from a breach in the corridor's vault and a young dragon drops onto the heap below it. It spits fireballs: at each wind-up ("Fire! Draw a circle") cast **Fendoz** (the circle; no aiming). The right result turns the fireball back at once (a silver-white disc of runes, a chime); an unanswered one bursts on the ward (a gold crackle, a thud: a ward hit, no harm). Two reflections and it flees up the shaft. The first fireball of a run, and every one after a miss, comes slower (4.5 s instead of 3.0) | `SHOW SHIELD` when it lands, `SHIELD` per reflection, `HIT` per ward hit |
| 6 | **The sanctum's crystal** | **Ignira** (thrust: "Wake the crystal with light"), with more help in medium (Hint and the whole screen as aim after 1 miss; by time 10 / 22 s). Then the new ending: 4 s into its light a beam strikes the round panel in the far wall and a vision forms there (the dragon's cave, the final crystal), the wall under it grinds open on a stair at 9 s ("The Ascent"), and the camera climbs (15 s; the rooms behind swap on the landing, unseen) | `SHOW FIRE`; `FIRE` (basic: `FIRE` x 6) |
| 7 | **The gate key** (`GateKey`) | at the top of the stair an iron gate; its key hangs on a hook 3.2 m up ("Lift the key off its hook and unlock the gate"). **Elevoza** (swipe up) on the key lifts it off the hook: it floats down; carry it into the ring on the lock (like the plank). The key turns, the gate opens on the moonlit yard ("The Dragon") | `SHOW HEAL`; `HEAL` at the catch and when the key turns (basic: `SHIELD`) |
| 8 | **Fire** (`DragonFire`), 2 hits (classic 3) | in the night yard the dragon drops out of the dark (14 m of wings), lands 12.5 m ahead and roars. The fight begins: THE DRAGON's health bar (top left) and YOUR WARD (top right) come up. It rears and inhales (the throat glows): cast **Fendoz** and its fire turns back into its throat; it chokes, then breathes again; after its last breath turned back it is stunned. Unanswered, the flames curl round the ward (a ward hit: the ward loses a quarter) and it breathes again after 2.5 s. Its first breath comes slow (2.4 s inhale) | `SHOW SHIELD`; `SHIELD`; `HIT` per ward hit |
| 9 | **Armour** (`DragonArmour`), 1 plate (classic: 3 plates and 2 slashes) | the violet plates on its chest flare: **Dissolvo** (zigzag) at the chest shatters them (the demo's one plate step: all of them at once; classic: a group per plate step). In classic, between the plates it rears and raises a wing (fire runs along it, its hand glows white-hot) and slashes: a crescent of fire flies at the player: **Fendoz** throws it back (it splashes off the armour). After the last plates it shrieks and takes to the air | `SHOW LIGHT` / `SHOW SHIELD` by step; `LIGHT`, `SHIELD` |
| 10 | **Dive** (`DragonDive`), 1 hit (classic 2) | it circles high over the yard ("When it dives, thrust light into its eyes"), banks, and dives at the player: **Ignira** (thrust) at the diving dragon flares in its eyes; the phase's last flare and it crash-lands in the yard, its left wing torn: it limps from now on (with more dives an earlier flare blinds it: it climbs and dives again). Missed, it rakes the ward as it pulls up about 8 m away (a ward hit) and dives again; a circle raises a brief shield that cannot stop it | `SHOW FIRE`; `FIRE` |
| 11 | **Rage** (`DragonRage`), 2 hits (classic 5) | wounded, it rises in fury and attacks twice (classic: five times), faster each time: the demo's fire slash (it rears and raises a burning wing; **Fendoz** throws the crescent back onto its chest), then a dive (a leap from the ground); classic's breaths, slashes and dives in an order shuffled per run, the last always a dive. Read the wind-up (the rearing head and glowing throat, the raised burning wing, the leap) and answer: **Fendoz** for fire, **Ignira** for a dive. The last flare blinds it: it veers into the gatehouse and crashes while the camera turns to it | `SHOW SHIELD` / `SHOW FIRE` by step |
| 12 | **Portcullis** (`DragonPortcullis`) | it lies pinned under the raised portcullis, heaving, embers building in its throat ("Break the chain before it rises"): **Dissolvo** (zigzag) on the chain that holds the portcullis breaks it ("Break the chain that holds the portcullis"), and the portcullis crashes down on its shoulders. Its health bar empties; it dies ("It is over."); no blood. The camera walks up to the cave | `SHOW LIGHT`; `LIGHT`; `OFF` (+ `SHOW NONE`) at its death |
| 13 | **The final crystal** (`FinalCrystal`) | in the cave the huge dark crystal: **Ignira** (thrust: "Wake the final crystal"). The aim counts anywhere and a near miss counts from the first cast. It cracks open, its light rises through the roof, and dawn breaks ("The light is free."); 6 s later the end screen | `SHOW FIRE`; `FIRE` (basic: `FIRE` x 6); `WIN` at the dawn (basic: `FIRE SHIELD LIGHT` twice, then `OFF`) |

The circle is always Fendoz (one gesture, one spell): at a stage that needs another spell it is a wrong spell, and
its fizzle hint names it ("That was Fendoz."). Between the boss's phases it reacts for 3.5 s (the arm
rests; the next phase's card is already up, and a spell cast then is kept). **The fight** (phase 3; spec 5.4a) comes
from its plan ([Changing the fight](#changing-the-fight)): the default, the class demo's, asks 7 spells since 29 Nov
2026 (the act-3 run of the autopilot: 80 s from the yard to the end screen, the fight itself 63 s from the landing to
the death; 10 spells and 91 s from 25 Nov); `-quest-fight classic` plays the long fight of 22-24 Nov, 16
spells in about 2 minutes for the autopilot (122 s), 2.5-3.5 for a new player. Every attack that lands costs a quarter of
the player's ward; at 0 the ward breaks, the player is knocked back and the current phase starts again (the dragon's
health of that phase back, the plates mended): never game over. The operator's Enter skips the whole current phase. The dragon waits while the player is away:
no attack begins, and one in flight fades before the ward. A gesture still under way holds an attack short of the
ward for up to 2.5 s. No part of the dragon comes nearer than 7 m to the camera, and its fire never passes the ward.

**The code door** runs its help on its own clock from the moment the code shows: after 2 wrong codes or 40 s the box
shows the code too and the card says so. The door **never opens by itself**: it waits for the code. **Without a
usable keypad** (the default `-quest-keypad off`, a `basic` box, no board, or the board unplugged during the stage)
the card says "Type the code on the keyboard": the digits 0-9 on the computer's top row or numpad type it, Backspace
clears (`[Quest] keyboard 4 (4___)`, then `[Quest] code door opens (keyboard)`). The keyboard works with a keypad too.
The operator's Enter opens the door at once (`code door opens (skip)`). While the code door runs, the 45 s "nobody
there" restart is off; it starts again from zero when the door opens. A door left alone (nobody in front of the Kinect
and no key from the box or the keyboard for 120 s) starts the quest over (`[Quest] nobody at the code door for 120 s:
starting over`). A box plugged back in takes the keypad again and shows the code again (`[Quest] code door: the box is
back`); after any reconnect the game sends the box its current `SHOW` again (`[Quest] arduino: the box is connected,
SHOW ... again`).

### When something goes wrong

A miss costs nothing. Nothing goes to the Arduino, and the HUD gives a hint for 4 s.

| What happened | What the game does |
|---|---|
| The right spell, but the ring was not on the target | fizzle, hint "Put the ring on the lantern, then thrust the wand forward"; the aim assist grows (x1.6 per miss) |
| Another spell | fizzle, hint "That was Fendoz. Put the ring on the lantern, ..." (a circle at the lantern: the hint names the spell the gesture cast) |
| A gesture the recognizer did not know (twice in a row) | "Hold the wand still at your chest, then thrust the wand forward". It is reported only once the wand has rested for 0.5 s (at most 2 s), so a zigzag drawn with short stops is not cut off |
| 20 s at an obstacle without success (Act I; the new stages 10 s or 1 miss) | the hints take turns (how to aim, how to start a gesture), the gesture's icon shows and the target pulses; attacks come slower |
| 45 s (Act I; the new stages 22 s or 2 misses) | the highest help: the whole screen counts as aimed, and a failed gesture whose closest match is the right one counts ("The temple lends you its magic") |
| Still stuck after that | nothing solves itself (the player does it): the hints keep turning. The operator can press **Enter** to skip the step; it counts as skipped on the end screen |
| Carrying the plank (or the key) takes long | from 4 s (the key: 3 s) the drop zone grows; the player still brings it in (it is never pulled in and never places itself) |
| Nobody in front of the Kinect for 45 s (after the lantern) | the quest starts over for the next player |

The help timers only run while someone stands in front of the Kinect. The help times and miss counts are the stage
rows' (`Scripts/Contract/QuestStageRows.cs`); a level's time below 0 never comes. A new step inside a stage starts one
level below where the last ended, and a gesture that needed the whole screen earlier in the run starts at the hints.

The pointer is latched when a gesture starts, so the end of a swipe or zigzag does not move it off the target.
Being on the target in the last 0.8 s also counts.

## Keys

| Key | What it does |
|---|---|
| **1 2 3 4**, **0** | fake mode only: cast thrust (Ignira), circle (Fendoz), zigzag (Dissolvo), swipe up (Elevoza); 0 = an unrecognized gesture. The mouse is the wand. Fake mode is on when no WandBridge is heard, and also when the bridge runs without a Kinect (see below). With a working Kinect, start the game with `-quest-ignore-bridge` to play from the keyboard |
| **R** | restart the quest now (to the title) |
| **Enter** (Return or the numpad's Enter) | at the title: start the quest at once, player or not (`[Title] start (operator)`); during the prologue: on to the dive (the prologue's only skip: gestures are ignored there). While the Keeper speaks at a hold: skip his line. In the quest the operator's skip: on to the next step as if the right spell had hit (`[Quest] skip <stage> <phase> (operator)`). At the code door it opens the door; in an attack it answers the attack in flight; in a carry it snaps the plank or the key into place; in a reaction, the sanctum's ending or the dawn it moves on at once. A skipped step counts as skipped on the end screen. **N** does the same (kept for the test tools) |
| **0-9**, **Backspace** | at the code door: type the code on the computer's keyboard (top row or numpad; Backspace clears), with or without the box. There the digits go to the code, not to fake mode's gestures |
| **F3** | testing: the length of the next run, short, medium, full in turn (shown for 2 s; short is a hidden test mode). R starts that run at once. The class demo plays full, the default |
| **M** | mute or unmute the music, the title's and the quest's (kept over restarts; the presenter's panel shows it) |
| **C** | at the title: the wand attunement (wand pointing's calibration, with wand tracking 3) starts at once, the backup of resting the pointer on the bottom-left option; while it runs C stops it (the rounds so far stay saved) and Enter is its "next" |
| **F2** | switch between the quest and the practice arena |
| **H** | hide or show the HUD |
| **F1** | the wand debug view; the status chip then also shows the render frame rate and lost messages; and the presenter's panel, top right (`QuestPresenterOverlay`): bridge, player present / tracked, box, frames per second, the phase, music on / off |
| **[** and **]** | darker or brighter (exposure) |
| hold **Esc** | quit |

**The box's keypad** (`wizard_box.ino`, with `-quest-keypad on`): the digits and `*` type the code at the code door
(`#` only hints "No # needed"). Everywhere else **#** twice within 2 s restarts (like R); `**` no longer skips (players
touch the box: the operator's skip is Enter on the computer); **A** / **B** / **C** no longer pick a length (the demo
plays the full version; they are logged `ignored`), and **D** does nothing. Keys pressed in the 3-4 s after a restart are lost. In fake
mode the number keys cast everywhere but at the code door, where they type the code.

Fake mode turns on by itself when no WandBridge is heard. It needs no Kinect, so you can play the whole quest on
any PC: open the project, or start `WandArena.exe` without the bridge.

**The launcher without a Kinect.** The launcher always starts WandBridge. If the Kinect is unplugged, the
bridge runs and reports `sensor: unavailable`; the game shows "Kinect not found" and, after 6 s of that, hands
the wand to the mouse and the keys 1-4 (`QuestNoKinect`; `Player.log` says `[Quest] no Kinect ... the mouse and
keys 1-4 play`, and the key line appears at the bottom of the screen). Plug the Kinect in and the wand plays
again within a second or two (`[Quest] the Kinect is back`). So the game can be shown on the laptop without
the sensor and without closing the bridge's window. As in every fake mode, a player counts as present: left
alone, the help timers run up to the highest help, but nothing solves itself: press Enter to move on, R to start over.

## The Arduino

The scene's `ArduinoLink` has **Follow Wand Input** off: the quest decides. Only a successful spell on the right
target sends its command (`QuestArduino`), and `OFF` follows 3 s later. Every command is logged as
`[Quest] arduino <command>`, connected or not, and never more than 8 in a second. The commands per stage are in the
storyline's table above: the key sends Elevoza's command at the catch and when it turns (the wizard box `HEAL`,
the basic box `SHIELD`); the dragon's death sends `OFF` (and
`SHOW NONE`); the dawn sends `WIN` (with `basic`: `FIRE`, `SHIELD`, `LIGHT` twice round, 0.2 s apart, then `OFF`).

Which sketch the board runs is a switch, `-quest-box basic|wizard` (default `basic`, today's LED-and-buzzer sketch:
only `FIRE`, `SHIELD`, `LIGHT`, `OFF`, exactly as below). With `wizard` (`kinect/arduino/wizard_box/wizard_box.ino`) the
box also gets `SHOW <spell>` when a stage goes live, `HEAL` for Elevoza (the matrix's rising arrow; `SHOW HEAL`
when the chasm or the key goes live), `OPEN` for the right code, `HIT` for a ward hit
and a wrong code, `SHOW CODE ____` / `SHOW CODE dddd` at the code door, `SHOW NONE` when a stage's display ends, and a
success's `OFF` comes after 1 s. The right code's `OPEN` gets its `OFF` 3 s later, and the opening door's `SHOW NONE`
waits for it too, so the box's 3 s gold `OPEN` plays out; the help's `SHOW CODE dddd` comes 0.5 s after the wrong
code's `HIT`, so its red double flash (0.45 s) is not cut; the title's end sends `OFF` and `SHOW NONE` (a `WIN` cut
short by the operator's Enter never clears the circle rune itself). With `-quest-box-health` every hit in the dragon
fight shows its rune for 1 s, then `SHOW BAR n` with the health of that moment (sent even when the bar did not
change: the box's `SHOW BAR` ends the rune; the LED's glow goes on). The game never sends `OFF NOW` (older sketches
answer `Unknown command`). Whether the code door listens to the keypad is `-quest-keypad on|off|sim` (default
`off`; the autopilot uses `sim`, its own injected keys). **The laptop's launchers pass `-quest-box wizard
-quest-keypad on -quest-box-health`** (since 23 Nov 2026: the class demo uses the wizard box; the board must run
`wizard_box.ino`; the project root's `Start Wizard Game.cmd` and the `start-next.cmd` that `Tools/deploy-laptop.sh`
writes say the same). The
spells' commands (decision 48): Ignira `FIRE`, Fendoz `SHIELD`, Dissolvo `LIGHT`, Elevoza `HEAL` on the
wizard box and `SHIELD` on the basic one (its blue is then shared with Fendoz). On the basic box the crystals'
Ignira pulses `FIRE` six times, spread over the crystal's effect (the sanctum's about 1 s apart, the final
crystal's about 0.5 s apart), and short's victory sends it once more. A restart and quitting send `OFF`. If no Arduino is plugged
in, the game logs `[ArduinoLink] no Arduino found` and retries every 3 s, so you can plug it in while the game runs.

The board's own lines come back too (`QUEST-SPEC-ACTS-2-3.md` 8.6): with `wizard_box.ino` every keypad key sends
`KEY <k>`, which `ArduinoLink` raises on the main thread as `LineReceived` (`[ArduinoLink] <- KEY 4` in the log) for
the code door's `QuestKeypad`; its `OFF` probe skips such lines. Which port: on Windows every COM port is tried, on
the Mac only USB serial ports (`/dev/cu.usbmodem*`, `/dev/cu.usbserial*`, `/dev/cu.wchusbserial*`), never a terminal
or a Bluetooth port. `-arduino-port <name|auto|none>` overrides it (`none`: no port at all). A command dropped
because 8 are waiting is logged (`[ArduinoLink] dropped <command>`). On the Mac, `Tools/fake-box/` stands in for
the box ([its README](Tools/fake-box/README.md)); the hardware team's sketch change for the code door (`SHOW CODE`,
the violet `LIGHT`) is proposed in `kinect/arduino/wizard_box/PROPOSED-show-code.patch`.

### The ambient light (`BG r g b`)

With `-quest-box wizard` the box's RGB LED rests in the colour of what the projector shows, like a TV backlight, and
a spell's colour fades back into it (on by default; `-quest-box-ambient off` turns it off, `-quest-box-ambient log`
logs every `BG`). Never with the basic box.

- **The colour** (`QuestBoxAmbient`, added at the start by `QuestArduino`): every 0.25 s the finished frame is copied
  on the GPU, shrunk to 320 x 180 with one small blit, averaged down to 40 x 22 by its mips and read back
  asynchronously (the game never waits for the GPU; nothing is allocated per sample). The top 4 of the 22 rows (18 %:
  the HUD's objective card and the boss's bars) are left out, since their orange, violet or blue is not the scene's;
  which rows are the top follows `QuestRecorder`'s flip rule (`SystemInfo.graphicsUVStartsAtTop`). Each pixel weighs
  (0.1 + luma) x (0.05 + saturation)^3: coloured light counts (torchlight, the crystal's teal, the dragon's fire, the
  dawn), grey and white almost not (snow, clouds, stone, the flame's white core, the white rune circle), so the fire's
  orange is not washed out to white, and black not at all. The weighted mean's hue is brightened until its
  largest channel is 255, times the screen's brightness clamp(mean luma x 3, 0.30, 1) (a dark night is a dim glow, the
  dawn bright), smoothed with a time constant of 0.5 s; gamma values 0-255. A black screen (the restart's fade) is
  `BG 0 0 0`. A medium run's `BG` lines (24 Nov): the title moonlit blue (`BG 166 189 255`), Act I's torchlight
  amber (hue 24-27), the crystal teal (hue 145-181), the yard in the dive blue (hue 231), the dragon's breath flashes
  warm orange (hue 12-18, saturation 0.27-0.36, e.g. `BG 214 160 138`; the first weight, (0.1 + luma) x
  (0.3 + saturation), made them a near-white pink), the dawn gold (hue 36). Between the breaths, where the camera looks
  at the dragon on the ground, the braziers and the lit floor keep the colour a dim warm brown (hue 0-10, saturation
  about 0.25); a breath makes it brighter and more orange. The magic barrier now reads rose (hue 357) rather than
  violet: its torches outweigh it.
- **Sending** (`QuestArduino`, `QuestBoxOutbox`): `BG` is the lowest priority. Only the latest waits; it goes only
  when no other command waits, at most 4 a second, and never counts against the commands' own 8 a second, so it
  never delays or displaces one. It goes when the colour changed by at least 10 on some channel since the last `BG`,
  and the last colour is repeated every 2 s without one (the box forgets its background 5 s after the last `BG`).
- **The box** answers `Spell cast: BG r g b`. A sketch without `BG` answers `Unknown command: BG ...`: the game then
  sends no more `BG` for the rest of the session and logs `[Quest] box ambient off: the sketch does not know BG` once.
- **The log**: `[Quest] box ambient on: ...` at the start, then the first `BG` and one line every 10 s,
  `[Quest] box ambient: BG 40 60 120, 37 sent` (with `(no board)` when no board is connected, and what a sample cost the
  main thread). `BG` lines are not logged as `[Quest] arduino BG ...`; with a board, `ArduinoLink`'s own traffic log
  still shows each one (`[ArduinoLink] -> BG ...`).

## Changing the quest

The scene is generated by editor scripts, never edited by hand, like the arena's. After changing code, rebuild on the Mac
with:

```bash
cd kinect/unity/WandArena
Tools/quest-check.sh me --all --method QuestBuild.SceneOnly   # compile + build the scene in a private copy (safe)
ssh kinect-laptop "Stop-Process -Name WandArena -ErrorAction SilentlyContinue"   # the running game locks the exe
Tools/push-arena.sh --method QuestBuild.Scene                 # the real project: scene + player
Tools/pull-arena.sh                                           # bring the generated files (.meta, scene, assets) back
```

In the Unity editor the same steps are under the menu **Wizard Quest** (Build Scene, Build Scene + Windows
Player, Check Shaders, Gameplay Self Test).

| To change | Edit |
|---|---|
| **Which gesture casts which spell**, the spell names, Arduino commands, colour | `Scripts/Contract/QuestStageRows.cs` (`Spells()`). Since 23 Nov 2026 the spells are code-owned: every scene build writes them into `Assets/Quest/Settings/QuestSpells.asset` (an edit in the Inspector is overwritten), and the self test compares the two. One gesture, one spell (decision 48): no two entries may share a gesture (a run logs `[Quest] spell table: two spells share the gesture <g>`). Nothing else names a gesture |
| **The stages**: their order per length, targets' words, objectives, help times and misses, success times, Arduino pulses, attack timing, the dragon's key times, the carries' help, the Shield's gesture | `Scripts/Contract/QuestStageRows.cs` (the stage and enemy rows; after step 0 the one contract file the INTEGRATOR may change). Every scene build writes them into `QuestSpells.asset`, and the self test fails if the asset differs: tune there and rebuild |
| **The dragon fight**: its phases' attacks and their order, a phase on or off, the rests, the rage's pace, the health weights, the dives' variants | `Scripts/Contract/QuestFightPlan.cs` (the presets `Demo()` and `Classic()`), or at run time `-quest-fight <spec>`: [Changing the fight](#changing-the-fight) |
| A new gesture (e.g. a sideways swipe) | record and train it first (`kinect/ml/README.md`), then put its name in the table |
| Where rooms, targets, camera stations, torches and braziers stand | `Editor/Level/QuestLevelLayout.cs` (every position is written there once) |
| The temple's meshes, props and materials | `Editor/Level/QuestLevelMeshes*.cs` (one file per room, plus `.Props`), `QuestMeshKit.cs` (stones, runes, ropes), `QuestLevelMaterials.cs`, `QuestLevelBuilder*.cs`; the stone shader `Shaders/Level/QuestSurface.shader` |
| Lights, fog, light shafts, dust, colour grading | `Editor/Level/QuestLevelLighting*.cs` (every light and haze card), `QuestLevelLightGrade.cs` (the four grade volumes), `Scripts/Level/QuestLightGrade.cs` (blends them at runtime) |
| Shadows and depth | Only the moon casts real shadows. The darkening where things meet (a jar on the floor, a pillar on its plinth, mortar joints) is **ambient occlusion**: `Editor/Level/QuestLevelRenderer.cs` makes the quest's own URP renderer with it (`Intensity`, `Radius` at the top of the file; the arena keeps its renderer). The lantern's pillar shadows and the dark under its plinth are painted cards: `PillarShadow` / `GroundShadow` in `QuestLevelLighting.Parts.cs`, shader `Shaders/Level/QuestLightShadow.shader`. Blobs under loose props: `Blob` in `QuestLevelBuilder.Parts.cs` |
| The rules, timings | the fields of `QuestDirector`, `QuestAim`, `PlankController` (`Scripts/Gameplay`), set in `Editor/Gameplay/QuestGameplayBuilder.cs`; the help times are the stage rows' (above) |
| Camera moves | `QuestLevelLayout.PathSeconds` and the station poses in `QuestLevelLayout.cs` (the waypoints in `QuestLevelBuilder.Stations`); `QuestCameraMover` for the curve. A station's picture must keep its target clear of the HUD card: the barrier is looked at from the cave's far ledge (`BarrierStationZ`) for that reason |
| How a target shows that the wand points at it | `Scripts/Fx/QuestTargetGlow.cs` (a rim on the lantern and the plank; `targetStrength`, `targetRimPower`), `_Highlight` in `Shaders/Fx/QuestBarrier.shader`, `_Wake` in `Shaders/Fx/QuestCrystal.shader` (set by `QuestCrystalFx`) |
| HUD | `Editor/Gameplay/QuestHudBuilder.cs` (layout), `Scripts/Gameplay/QuestHud.cs` (behaviour), icons `Editor/Gameplay/QuestGestureIcons.cs`; its look (frames, medallion, serif) `Editor/Fx/QuestHudSkin.cs` and `Scripts/Fx/QuestHudSkinTint.cs` |
| Effects, sounds, the wand | `Scripts/Fx/Quest*Fx.cs`, `QuestSynth.cs` (the sounds are synthesised in code, except the dragons': designed WAVs in `Audio/Dragon/Resources/QuestDragon/`, imported by `Editor/Fx/QuestAudioImport.cs`, loaded by `QuestSynth.Dragon.cs`; a missing file falls back to the synthesis, so a WAV can be swapped by name), shaders in `Shaders/Fx`, wired in `Editor/Fx/QuestFxBuilder.cs`; the wand model `Editor/Fx/QuestWandModel.cs` |

How the parts talk: the gameplay (`QuestDirector`) is the only script that listens to WandInput's cast events. It
raises `QuestEvents` (`StageChanged`, `SpellSucceeded`, `SpellFizzled`, `PlankGrabbed`, ...), and the effects,
sounds and HUD listen to those. Every event writes a `[Quest] ...` line to `Player.log`. `QuestLevel` is
the directory of the level (stations, targets, lights) that everyone reads. Details: `QUEST-SPEC.md` sections 6
and 7.

### Changing the fight

The dragon fight is planned in **one place**, `Scripts/Contract/QuestFightPlan.cs` (since 25 Nov 2026). For each of the
five phases the plan lists its attacks in order as letters, whether it plays, its rest between attacks, the rage's
pace and shuffle, its planned time and a health weight per kind of attack; then the dragon's reaction between two yard
phases and the dives' variants. `QuestStageRows.FightRows` builds the five fight rows from it (the attacks' own timing
and the texts stay in `QuestStageRows.FightRow`), and the dragon's health is normalised so that the steps of the
phases a run plays take all of it. Everything else follows the rows: the HUD (the step counts, "Phase i of N", the
notches), the box's health bar, the autopilot, the log lines, the dragon's moves and the tests.

| Preset | Fire | Armour | Dive | Rage | Portcullis | Spells | The act-3 autopilot run |
|---|---|---|---|---|---|---|---|
| `demo` (the default; since 29 Nov 2026) | `bb` | `p` | `d` | `sd` (the slash, then the leap: a shuffle keeps the last last) | `c` | 7 | 80 s |
| `classic` (the long fight of 22-24 Nov) | `bbb` | `pspsp` | `dd` | `bsdbd`, shuffled | `c` | 16 | 122 s |

The letters: `b` a breath (Fendoz), `s` a fire slash (Fendoz), `p` a plate (Dissolvo on the chest), `d` a dive
(Ignira), `c` the chain (Dissolvo). The demo's dives: A in the dive phase (B on a retry), C as the rage's leap
(`variants=ab/cda`); classic's A, B, D, C in turn (`variants=abdc`).

**Without a rebuild: the switch.** `-quest-fight demo|classic|<spec>`. On the laptop, add it to the `WandArena.exe`
line of `Start Wizard Game.cmd` (or of a copy of it), e.g. `-quest-fight classic` for the long fight. The plan in force
is logged once at boot (no line in short, which has no fight):

```
[Quest] fight plan: demo (demo,fire=bb,armour=p,dive=d,rage=sd,portcullis=c,variants=ab/cda) steps 7 health 1.00/0.77/0.64/0.47/0.25
```

The demo of 25-28 Nov (10 spells: the armour a plate, a slash and a plate, the rage a breath, a slash and a dive) is
still one switch away: `-quest-fight demo+armour=psp+rage=bsd` (logged as `custom`).

A bad spec never stops the game: one warning (`[Quest] fight spec 'fire=x' refused (fire: 'x' is not a move of the fire
(b, s)): the demo plan instead`), then the default plan.

**The spec**: items separated by commas, no spaces (letters, digits and `, . : = _ + / -` only; the launcher is a cmd
line). In PowerShell quote it (`-quest-fight 'demo,rage=off'`): unquoted, PowerShell hands `demo,rage=off` to the game
as two arguments, and the game would play the plain demo. Or write `+` for the commas, which needs no quotes anywhere
(`-quest-fight demo+rage=off`); the boot line always writes commas.
- a preset first, optional (`demo` when none): its knobs, and the phases the spec does not name;
- `fire=`, `armour=` (or `armor=`), `dive=`, `rage=`, `portcullis=`: the phase's letters in order, or `off`. The rage
  shuffles its order once per run, its last attack kept last; `rage=sbd.fixed` plays the order as written;
- `fire.rest=`, `armour.rest=`: seconds between attacks (0.5-10); `rage.pace=a` or `a:b`: each rage attack takes a
  times the one before, never less than b (0.65 <= b <= a <= 1); `react=`: the dragon's reaction between two yard
  phases (2-10 s);
- `variants=`: the dives' variants (`a`-`d`, `QuestDragonFlight.DiveVariants`) in turn: one list for both dive phases
  with one count for the run (`abdc`), or two, the dive phase's and the rage's, each counting from its own start
  (`ab/cda`).

Examples: `classic` · `demo,rage=off` · `demo,armour=off,dive=off` · `fire=b,armour=off,dive=d,rage=off` ·
`demo,dive=off,rage=bs.fixed` · `demo,rage=bsdbd,rage.pace=0.9:0.7,variants=abdc`. A changed phase's planned time
(the run budget's, which only logs) follows its steps. The plan is named by its content: `demo`, `classic`, or
`custom`.

**The rules** (`QuestFightPlan.Problems`; a refused spec names the rule it broke):

| Phase | May be | Why |
|---|---|---|
| fire | always on; 1-8 of `b` `s` | the arrival is the fire's (the landing, the Keeper's recorded "Raise your shield", the music's Land, the room switch, the first step); the yard has only the mouth's target for it |
| armour | off, or 1-8 of `p` `s` `b`, the first and the last a plate, at most 4 plates | each plate step shatters a group of the model's 4-8 plates; the last plays "its last plates shatter" |
| dive | off, or 1-8 of `d` | the phase has only the head's target; its last flare ends the phase |
| rage | off, or 1-8 of `b` `s` `d`; with a dive, the last is a dive; shuffled, at least one order with no attack twice in a row and no dive first | the last dive veers into the gatehouse; the shuffle's rules |
| portcullis | always on; exactly `c` | the kill: its death, the walks to the cave, the Finale, the box's `OFF` |
| variants | each list 1-8 letters with an `a` | a dive that starts from the circle always takes A, the only one on the circle |

Only those knobs: the dive's and the rage's rests and the other phases' pace time flight paths, and the self test's 7 m
rule samples only the paths the presets' numbers give. Change them in code (a preset), where the self test samples
whatever the rows say. Other kinds of attack per phase, more than 4 plates, or the fire or the portcullis off need new
targets and code, not a spec.

**How each phase ends** follows the NEXT phase the run plays (`QuestFightPlan.ExitBefore`, `Scripts/Gameplay/QuestDragon.Exit.cs`),
so any of the armour, the dive and the rage can be switched off and the dragon still gets where the next phase needs it:

| The next phase | Ended on the ground | Ended in the air |
|---|---|---|
| the armour or the rage | stunned (`stun`) | the crash-landing in the yard (`crash-land`) |
| the dive | hit, shriek, take-off onto its circle (`take-off`) | (it circles on) |
| the portcullis | hit, shriek, take-off, a 4.5 m rise, then the veer into the gatehouse (`take-off-veer`, about 7 s; the walk to the gatehouse waits for the crash, at most 12 s) | the blinded veer into the gatehouse (`veer`) |

Each phase end is logged once: `[Quest] dragon: DragonDive ends (next DragonRage): crash-land`.

**In code: the presets.** Edit `Demo()` or `Classic()` in `QuestFightPlan.cs` (the letters, rests, the rage's pace,
the planned times, the weights, the variants), or add one (`Preset()` and `PresetNames`); `DefaultPreset` names the
default. Then rebuild the scene (`QuestBuild.SceneOnly`): the scene build writes the default plan's rows into
`QuestSpells.asset` (its `fightPlan` and `diveOrder` say which plan they are), and the self test fails on an asset that
does not hold the default plan. A player built from an older asset still plays the plan in force: at boot the director
compares the asset's fight with the plan's (`QuestStageRows.HoldsFight`: the spec, the lists and the five rows field by
field, so a weight or a rest edited in code counts too) and rebuilds the fight rows on the run's own copy when they
differ. The tests need no edit for a change of the demo: the self test and `Tools/b2-check.py` take the demo's counts,
health and transitions from the plan (b2-check from the logged plan line). Only `classic` is frozen: it must stay the
long fight of 22-24 Nov (the self test holds its rows field by field, and b2-check its spec and health).

**Check it**:
- the boot line in `Player.log`;
- `Tools/mac-check.sh <copy> --all --method QuestBuild.SceneOnly --method QuestGameplaySelfTest.Run`: the plan's rules
  for both presets and a dozen custom plans (a step per letter, the health summing to 1, the health at each phase's
  start, the run lists, each phase's end, the rage's orders, the dives' variants), classic against the 22-24 Nov rows
  field by field, refused specs, and the 7 m rule and the castle's clearance on every path a plan can fly (every dive
  variant to every other, the veer at every pace, the rise and veer from every stand mark);
- `Tools/b2-runs.sh <copy> --build fight`: seven act-3 runs, one per kind of plan (below), and
  `Tools/b2-runs.sh <copy> --fight <spec> medium` for the four medium runs with a spec of your own. `Tools/b2-check.py`
  takes every count, sequence and health value from the logged plan (a log from before the plan checks as classic);
  `python3 Tools/b2-check.py --selftest` checks its own plan reading.

**Where `classic` differs from the long fight before 25 Nov** (its rows are the same, field by field):
1. The operator's Enter while the dragon stands in the rage's last step: it now reels and shrieks (not when it is
   already crouching to take off), takes off, rises and veers into the gatehouse, about 7 s; before, it skimmed across
   the yard in about 2 s. Its shriek is the armour's: the higher roar with the screech. A player's answer always ends
   the classic rage with its dive, in the air.
2. The rage's order line (and the new plan line) follow the run being played; after F3 and a restart the old line
   could name the previous run's length.
3. New lines: the plan line at boot and `dragon: <Stage> ends (next <Stage>): <move>`. The gate's `compare-act1.py`
   ignores the kind `fight`; the `dragon:` lines come after Act I.
4. After 64 random tries that all break the rage's rules, its order is one of the valid ones (never reached with
   classic's attacks).
5. The walk's cap of 12 s from the exit's start applies only to case 1; every other walk keeps 8 s from its first poll.
6. After the dive phase's last flare, the card "When it dives, thrust light into its eyes" no longer comes back while
   the dragon falls into its crash-landing (no dive of that phase is coming).
7. Whether a fight card asks the player to aim follows the step's kind: a breath or a slash needs no aiming, a plate
   aims at the chest, a dive at the head. Before, it came from the yard's targets as they were built, so the armour's
   slash cards and the rage's cards could ask for the wrong aim.

### Where things are

```
Assets/Quest/
  Scripts/Contract/   QuestEvents, QuestLevel, QuestTarget, QuestSpellTable, QuestTypes, QuestNames (shared types),
                      QuestStageRows (the code defaults of the stage table), QuestFightPlan (the dragon fight's plan:
                      the one place to change the fight), QuestDragonModel (a dragon model's
                      sockets, plates and Animator; the grey box and the real one under each dragon wrapper)
  Scripts/Gameplay/   QuestDirector (rules), QuestAim, PlankController, QuestCameraMover, QuestHud, QuestArduino,
                      QuestAutopilot, QuestCommandLine, QuestKeys, QuestSceneSwitch (F2), QuestQuitAfter,
                      QuestTestNetwork (test runs listen on 127.0.0.1 only),
                      QuestNoKinect (mouse and keys while the bridge has no Kinect),
                      QuestRun (the length across restarts), QuestRunStats (the end screen's numbers),
                      QuestKeypad (the code door: KEY lines, the computer's keyboard, its own clock, the operator keys),
                      QuestDirector.Flow (Build 2: the ending, the reactions, the dawn, -quest-start-act, the climb's
                      room swap), QuestDirector.Help (the help ladder up to AimAnywhere, the operator's Enter),
                      QuestDragon (+ .Boss, QuestDragonFlight: both dragons' moves, attacks and windows; the big one's
                      landing, breath, plates, circling, dive, crash and death; + .Fight: health, ward, the rage's
                      order; + .Exit: each phase's end move by the next phase played; + .Look: the view follows the flying
                      boss up and sideways while the camera stands; + .Heave: the pinned boss heaves against the
                      grate, the slam, the death's jerk), QuestAutopilot.Fake (-quest-autopilot-fake)
  Scripts/Fx/         one script per effect (Ignite, Levitation, Barrier, Crystal, Travel, TargetGlow, ...),
                      QuestCodeDoorFx (the numerals, the door), QuestDragonFx (+ .Boss: the dragon's fire, the
                      Shield's disc, ward hits, rubble, the plates, the dive's flare, the crash), QuestVisionFx (the
                      sanctum's vision), QuestStairDoorFx, QuestGateFx, QuestPortcullisFx, QuestDawnFx (the final
                      crystal and the dawn), QuestAudio + QuestSynth (+ .Story, .Dragon, .World: the new sounds),
                      QuestWorldAudio, QuestYardPrewarm, QuestLighting (ambient/fog blend, the yard's moon, the far
                      clip), QuestFxDemo (+ .Story, .Dragon: effects reels), QuestFxWorldDemo (-quest-fx-world),
                      QuestCameraSpringGuard (+ Mid, Late: sub-steps the arena's camera springs for frames over
                      20 ms, until the arena takes PROPOSED-arena-camera-substep.patch), QuestCameraProbe (the
                      camera test switches)
  Scripts/Level/      QuestBillboards, QuestSway (banners, chains), QuestLightGrade (+ .Act3: grade blend),
                      QuestLevelTour (+ .Act3, .RenderCheck: a developer's tour of the stations, the render checks),
                      QuestSkyDome (the open yard's sky follows the camera), QuestAscentLayer (the shaft's light layer
                      for the wand and the rig between the stair door and the gate)
  Editor/Contract/    QuestSceneBuilder (the scene frame; .ArenaPost: keeps the arena's post profiles when the build
                      only gave them new IDs), QuestBuild (build methods), QuestBuildMac (Mac player),
                      QuestGreybox (+ .Storyline: the new stages' grey boxes; + .Dragon: the grey-box dragon), QuestShaderCheck
  Editor/Fx/          ... and QuestDragonCheck (the dragon's contract: clips, sockets, plates, budgets, the 7 m rule),
                      QuestVisionBake (renders the cave once into the sanctum's vision), QuestFxBuilder.Dragon/.World,
                      QuestDragonImport (Dragon.fbx's and its textures' import settings, an AssetPostprocessor),
                      QuestDragonAssets (the dragon's URP materials and AC_Dragon), QuestFxBuilder.Story,
                      QuestStoryTextures + QuestStoryMeshes (the Shield's disc, the ward crackle, the numerals)
  Editor/Level/       the temple: QuestLevelBuilder* (rooms; .Story: the hall's door, the corridor's breach,
                      the young dragon's anchors; .Act2/.Act3: the stair, the gate chamber, the yard, the cave;
                      .Vista: the open yard's ruin, the drop, the peaks and the cloud sea),
                      QuestLevelMeshes* (.HallDoor, .Breach, .Stairs, .Gate, .Yard, .Cave, .Vista) + QuestMeshKit (meshes),
                      QuestLevelLighting* + QuestLevelLightGrade + QuestLevelLightAssets (light and air),
                      QuestLevelRenderer (the quest's URP renderer: the arena's plus ambient occlusion),
                      QuestLightLayersBuild (light layers on before every player build)
  Editor/Gameplay|Fx/ each part's scene builder and asset generators (Fx: also the wand and the HUD skin)
  Shaders/Level/      Quest/Surface (stone, wood, rock), QuestLightHaze, QuestLightRays, QuestLightCaustics,
                      QuestLightShadow (painted shadows)
  Shaders/Fx/         Quest/Barrier, Quest/Crystal, Quest/Ghost, Quest/GhostMask, Quest/GroundGlow,
                      Quest/Fireball, Quest/Numeral (URP HLSL)
  Audio/Dragon/       the dragons' designed sounds (Resources/QuestDragon/*.wav, 27; sources in CREDITS.md)
  Art/Dragon/         Dragon.fbx, its textures and Dragon.clips.json (ART's, made by kinect/art/dragon;
                      only their import settings are the game's)
  Animation/Fx/       AC_Dragon.controller                                               (generated)
  Settings/           QuestSpells.asset (the spell and stage table), QuestLighting.lighting,
                      Level/ (grades, QuestRenderer.asset), Greybox/ (the grey-box dragon's controller,
                      clips and materials)                                                 (generated)
  Scenes/Quest.unity                                                                     (generated)
  Materials|Meshes|Textures/...                                                          (generated, + 4 Poly Haven sets)
  CREDITS.md          the Poly Haven textures used by the quest
```

## Player switches

All the arena's `-arena-*` switches keep working (`-arena-mute`, `-arena-volume 0`, `-arena-fps-log`,
`-arena-quit-after <s>`, `-arena-no-hud`, `-arena-quality <n>`, ...). The quest adds:

| Switch | Effect |
|---|---|
| `-quest-autopilot` | the game plays itself and quits 6 s after the victory. It plays the title too (unless `-quest-no-title`): it waits for the title's ready, stands 1.5 s, then draws the circle (the stuck player's gesture fails and the operator's Enter starts it); its lines there are `[Title] AUTOPILOT ...` |
| `-quest-no-title` | no title screen: the quest starts at the lantern as before the title existed (the tests' switch) |
| `-quest-no-prologue` | testing: the circle at the title goes straight to the dive (no prologue) |
| `-quest-no-narrator` | testing: the Keeper is silent: each line is logged as said and skipped at once, so the prologue's beats and his holds pass at once |
| `-quest-title-demo [loop/operator/leave/noprologue]` | TITLE FX's look development of the title (`QuestTitleFxDemo`): it plays the title's beats by itself, the prologue included, then quits; the director does nothing (no camera, no event, no circle, no Enter, no dive). `loop` starts over instead of quitting, `operator` starts as the operator's Enter would (nobody ready), `leave` has the player step away for 3 s and come back, `noprologue` dives right after the burst. The title's music plays as in the game; `QuestMusic` stays off |
| `-quest-title-demo-shots <dir>` | with `-quest-title-demo`: save a still of every state into that folder, at 1280x720 (with `-quest-title-demo`, `-quest-autopilot-shots <dir>` works too) |
| `-quest-title-demo-pose x,y,z,yaw,pitch` | with `-quest-title-demo`: look development: lay the title out for this camera pose instead of the level's title pose |
| `-quest-attune-fake [all\|quick\|round\|ends]` | the wand attunement's look without a bridge (`QuestAttuneDemoFx`): scripted states, then quits; `-quest-attune-fake-shots <dir>` saves stills. `-quest-attune-port N` / `-quest-attune-reply-port N`: the attunement's UDP ports (default 5066 / 5067) |
| `-quest-no-music` | the quest's music (`QuestMusic`, after the title) off, for comparisons; the title's own music still plays. `-arena-mute` turns all of it off |
| `-quest-recorded-steps` | testing: the recorded footsteps (CC0, `Audio/Steps/Resources/QuestSteps/`) instead of the synthesised ones (`QuestSynth.Steps.cs`); a missing file falls back to the synthesis |
| `-quest-autopilot-delay <s>` | pause at each station before the autopilot aims (default 3) |
| `-quest-autopilot-mistakes` | first a wrong spell at the lantern, a cast beside the barrier and two unknown gestures at the crystal; in medium also a wrong code, the first fireball and the first breath let through, a zigzag at the young dragon, a thrust beside the diving dragon |
| `-quest-autopilot-trouble` | Kinect trouble on the way: the player leaves while carrying the plank (and the key), a lost result, a sensor stall; in medium also keys typed during the walk and round trips at the code door, a held and a kept Shield, a circle in the dive and a kept thrust |
| `-quest-autopilot-stuck` | a player who cannot do the gestures: the help times are cut to a fifth, every help level shows (by time and by misses), nothing solves itself, and 15 s (x 0.2 = 3 s) after a step's highest help the autopilot presses Enter as an operator would (`AUTOPILOT stuck: ... Enter as the operator`) |
| `-quest-autopilot-fake` | the autopilot plays **fake mode** as a tester without a Kinect would: a virtual mouse is the wand and the keys 1-4 cast (1 thrust, 2 circle, 3 zigzag, 4 swipe up); with `-quest-keypad off` it types the code on the keyboard at once (`Tools/b2-runs.sh ... medium-fake`). It plays the plain run |
| `-quest-autopilot-loop` | do not quit after the victory: restart and play again |
| `-quest-autopilot-shots <dir>` | save a screenshot of every beat into that folder |
| `-quest-victory-seconds <s>` | how long the victory holds before the restart (default 14) |
| `-quest-fx-demo [stage]` | the effects reel without gameplay (stage 0..3; 4 the code door, 5 the young dragon; 8, 9, 10, 11 the big dragon from its fire, armour, dive or portcullis phase). `-quest-fx-demo-shots <dir>` saves a picture per beat, then quits; `-quest-fx-demo-burst` adds shots in the fast beats; `-quest-fx-demo-until fire\|armour\|dive` ends the dragon's reel after that phase |
| `-quest-fx-world <ending/gate/yard/all>` | the world's effects reel without gameplay: `ending` the sanctum's new ending (the crystal, the vision, the stair door and its torches, the climb with the room swap), `gate` the key (the chain, the float down, the carry, the lock, the gate opening on the yard), `yard` the portcullis on the pinned dragon, the walk to the cave, the final crystal and the dawn; `all` the three. `-quest-fx-world-shots <dir>` saves a picture of every beat, then quits |
| `-quest-level-tour [s]` | the camera visits every station in each lighting state and saves a picture of each (`-quest-level-tour-only a,b` picks views, e.g. `hall-door,corridor` for Build 1's, `stair,gate,yard,gatehouse,cave,dawn` for Build 2's; `-quest-level-tour-dir <name>` the folder). Build 1 added the door, the corridor's breach and the young dragon's views and the render checks (short must show nothing of the breach through the patch); Build 2 the stair, the gate chamber, the yard and its dragon shots, the gatehouse, the cave and the dawn, and the render check of the room swap on the landing |
| `-quest-level-tour-stay` | with `-quest-level-tour`: do not quit at the end; the left and right arrow keys change the view. `-quest-check-mode none\|rooms\|moon` diagnoses the climb's room-swap check (only that part switched for the second picture) |
| `-quest-ignore-bridge` | listen on a private port: a running WandBridge is not heard, so fake mode (mouse and keys) works without stopping it |
| `-quest-loopback` | listen on 127.0.0.1 only, so Windows Firewall never asks about this exe (`QuestTestNetwork`). The autopilot and `-quest-ignore-bridge` imply it; `Tools/quest-smoke` adds it. The game as the launcher starts it listens on every interface, as before |
| `-quest-record <dir>` | record a video: every frame as a JPG and the sound as `audio.wav` into that folder (`QuestRecorder`, see [Recording a video](#recording-a-video)) |
| `-quest-record-fps <n>` | the recorded video's frame rate (default 60). The game runs at it: keep it at 30 or more, so the recorded play is the log run's (see [Recording a video](#recording-a-video)) |
| `-quest-fps-cap <n>` | testing: run at n frames a second (`QuestCameraProbe`, like a slow computer) |
| `-quest-hitch <s,s,...>` | testing: one long frame at each of those seconds (`-quest-hitch-ms <ms>`, default 500) |
| `-quest-camera-kicks [s]` | testing: the camera's kicks (fizzle, barrier, portcullis, lightning, Ignite) every s seconds from 5 s |
| `-quest-camera-log <file.csv>` | testing: every frame's camera shake (ShakePivot's pitch, yaw, roll), field of view and the wand's recoil, and whether the guard worked; `[CameraProbe]` summaries every 10 s |
| `-quest-no-camera-guard` | testing: the arena's camera springs as they are, without `QuestCameraSpringGuard` |
| `-quest-length <short/medium/full>` | the run's length (the stage lists of the stage table). Default `full` (the class demo plays only the complete story; full plays as medium until the Shades exist and logs `Shades not built` once); `medium` (the whole storyline, thirteen stages) and `short` (Act I's four stages alone, a hidden test mode) are test modes. F3 changes it for the next run (the keypad's A/B/C no longer do). Logged as `[Quest] length <name> (<n> stage(s): ...)` |
| `-quest-box <basic/wizard>` | which sketch the board runs (see [The Arduino](#the-arduino)). Default `basic`; the laptop's launcher passes `wizard` (with `-quest-keypad on`) |
| `-quest-keypad <on/off/sim>` | whether the code door listens to the box's keypad. Default `off` (the code is typed on the computer's keyboard: "Type the code on the keyboard"); `on` needs `-quest-box wizard` and a connected board; `sim` takes only the autopilot's keys (the autopilot's default unless the switch is given). The keyboard works in every mode |
| `-quest-code <dddd>` | testing: the code (four digits 1-9) instead of a random one |
| `-quest-shield <circle/swipe_side>` | testing: the Shield's gesture for this run (the switch to the sideways swipe is one field, `QuestStageRows.ShieldGesture`); with `swipe_side` the circle casts nothing in the quest (the title's rune circle still starts it) |
| `-quest-budget <off/over>` | testing: `off` = no time budget for the run; `over` = the budget's line for the operator (`[Quest] budget behind ...`) at the first stage after the barrier. The budget only logs: nothing in the game changes |
| `-quest-start-act <2/3>` | testing: start at Act II (the sanctum's far wall open, the climb ahead, then the gate key) or Act III (the gate open; the walk into the yard, then the dragon). The run plays only that act's stages and the ones after it; short ignores it |
| `-quest-dragon placeholder` | testing: the grey-box dragon (dark, with glowing eyes) instead of `Dragon.fbx` |
| `-quest-fight <demo/classic/spec>` | the dragon fight's plan (default `demo`, 7 spells since 29 Nov 2026; `classic` the long fight of 22-24 Nov, 16 spells; or a spec such as `demo,rage=off`): [Changing the fight](#changing-the-fight). Logged at boot as `[Quest] fight plan: ...`; a bad spec logs one warning and plays the default |
| `-quest-rage-order b,s,d` | testing: the rage's attacks in this order (b breath, s slash, d dive; as many as the plan's rage: 3 with the demo, 5 with classic; the last should be a dive) instead of the run's shuffle. `-quest-fight demo,rage=sbd.fixed` fixes an order for any plan |
| `-quest-box-ambient <on/off/log>` | with `-quest-box wizard`: the box's RGB LED rests in the screen's colour (`BG r g b`, see [The ambient light](#the-ambient-light-bg-r-g-b)). Default `on`; `off` sends no `BG`; `log` logs every `BG` (else the first and one line every 10 s) |
| `-quest-box-health` | with `-quest-box wizard`: the dragon's health on the box's matrix during the fight (`SHOW BAR n`); every hit shows its rune 1 s, then the bar of that moment. The laptop's launchers pass it; the team's sketch knows `SHOW BAR` (an older one answers `Unknown command`) |
| `-quest-dragon-orbit cx,cy,cz,r,dx,dy,dz` | testing: the boss's circle (8 points round the centre, radius r) and its dive start instead of the level's anchors, to try one before LEVEL builds it (the self test's `QUEST_DRAGON_ORBIT` takes the same numbers); `-quest-dragon-look-side <deg>` how far the view may turn sideways after the flying boss; `-quest-dragon-debug` logs where the boss and the camera chain are, four times a second |
| `-quest-flow-test <s>` | testing: the operator's Enter is pressed whenever the title, a step, the code door, a carry, a wait, the ending, a reaction or the dawn has lasted that long: a run walks through every phase without casts |
| `-arduino-port <name/auto/none>` | the board's serial port (`ArduinoLink`): `auto` (default) tries every COM port on Windows and only USB serial ports on the Mac; a name (`COM3`, `/dev/cu.usbmodem1101`, the fake box's link) uses that one; `none` opens no port |

## Automatic tests

**The autopilot** is a stand-in WandBridge inside the game. It sends real protocol datagrams
([`PROTOCOL.md`](../../PROTOCOL.md)) to the game's own receiver on a private port (the first free one from UDP 5066). Everything then behaves
as with the Kinect (WandInput events, the wand, the ribbon, the HUD), and a WandBridge that is running is
not heard. Follow the `[Quest]` lines in `Player.log` (the title before the quest logs `[Title]` lines). A short run logs `stage Lantern, spell Ignite on
Lantern, camera 0 -> 1, ..., VICTORY, camera arrived 4, AUTOPILOT DONE` in about 65 s after the title (about 2 minutes
with the title, the prologue and the dive, which take about 48 s); a full run (the default; it plays as medium) plays
the whole storyline (thirteen `stage` lines, `act 1` ... `act 3 ended`, `VICTORY`, the `result` line) in about 5½
minutes, the title included.

From the Mac (each prints the `[Quest]` lines and copies screenshots and `Player.log` to
`Screenshots/capture/quest-<tag>/`):

```bash
Tools/capture-quest.sh run1                                    # autopilot, full screen 1280x720, a shot per beat
Tools/capture-quest.sh mistakes -- -PlayerArgs "-quest-autopilot -quest-autopilot-mistakes -arena-mute"
Tools/capture-quest.sh fps -- -NoShots -PlayerArgs "-quest-autopilot -arena-volume 0"   # clean fps numbers
Tools/capture-quest.sh --fake keys                             # fake mode: mouse + keys like a tester (adds -quest-ignore-bridge if the bridge runs)
Tools/capture-quest.sh --fake nokinect -- -NoKinect            # the same through the running bridge, which must have no Kinect
```

A capture waits up to 900 s (a full autopilot run takes about 5½ minutes with the title, the trouble run about 7½). With a board connected (`[ArduinoLink] connected
to ...` in the log) it also fails unless every `[Quest] arduino X` line has its `[ArduinoLink] <- Spell cast: X`, in
the same order (`== ARDUINO: ...`; `KEY` lines are skipped, a `dropped` line explains a gap; the same rule as
`Tools/b2-check.py` on the Mac's fake-box runs).

The `--fake` run (`Tools/fake-quest.ps1`, `-quest-length medium -quest-keypad off -quest-no-title`: no title, since it
would wait for a circle or Enter, and the reloads after F2 and R start at the lantern too) points the mouse at the
lantern and presses 2 (the circle: Fendoz, the wrong spell; the hint says "That was Fendoz."), 0 twice, 1 beside the
lantern and 1 on it (Ignira), types the code the log shows on the keyboard at the code door, then Enter at the chasm
(the operator's skip; a second Enter snaps the carried plank into place, since it never places itself), F2 to the
arena and back, and R. It checks that each expected `[Quest]` line appears (its medium version of 23 Nov is untested
until the laptop runs it; its second part, keys from the chasm to the gate and then `-quest-start-act 3`, spec 8.7, is
not written yet). With `-NoKinect` the game keeps listening to the running WandBridge, and the
run first waits for `[Quest] no Kinect`: the test for a launcher start on a laptop whose Kinect is unplugged.

`Tools/quest-check.sh` and `Tools/quest-smoke.sh` compile and run the project in private copies on the
laptop, one Unity at a time (`QUEST-SPEC.md` section 9).

**On the Mac** (Unity 6000.3.28f1 only; `QUEST-SPEC-ACTS-2-3.md` section 10). The same checks run in private copies on
the Mac, and a macOS player stands in for the laptop's (everything but the Kinect, the box, the MX150's frame rate and
the D3D11 shader compile):

```bash
Tools/mac-setup.sh                      # the receiver scripts and their GUIDs (--import the first time)
Tools/mac-check.sh me --all --method QuestBuild.SceneOnly --method QuestGameplaySelfTest.Run   # compile, scene, self test
Tools/mac-check.sh fx --own --method QuestBuild.SceneOnly --method QuestShaderCheck.Run        # one builder's folders only
Tools/mac-run.sh real --scene --window -- -quest-autopilot -quest-length medium   # scene + Mac player, a 960x540 window
Tools/b2-runs.sh real --out /tmp/act1-new medium               # the four medium runs (windowed); b2-check runs gate 6
Tools/reference/compare-act1.py --dir /tmp/act1-new --strict   # gate step 6 alone: their Act I part (Tools/reference/README.md)
Tools/b1-runs.sh <builder|real> [--build] [short|medium|fakebox|<run>...]   # Build 1's runs of 12.2, pass/fail per run
python3 -I Tools/fake-box/fake-box.py --code 4721 &            # a fake wizard box on a pseudo-terminal (no board)
Tools/mac-run.sh real --fake-box -- -quest-autopilot -quest-length medium -quest-box wizard -quest-keypad on -quest-code 4721
Tools/deploy-laptop.sh [--copy <builder>] [--live] [--start] [--dry-run]   # a Mac-built Windows player to the laptop
```

`Tools/b1-runs.sh` runs short (gate step 6 against the reference logs), medium up to the sanctum (plain, mistakes,
trouble, stuck with `-quest-budget off`), medium with no keypad, and medium with the fake box (it types the code; a
second run pulls its cable mid-stage), checks each log with `Tools/b1-check.py` and prints a table.
`Tools/deploy-laptop.sh` copies a Windows player built on the Mac to `wizard_game\builds\WandArena-next` on the
laptop (the launcher's `builds\WandArena` only with `--live`), keeps the old folder as `.bak`, and refuses when
`mac-setup.sh --check` (the scenes' script GUIDs) fails or the laptop's copy of that player is running.

**Gate step 6** ("Act I is unchanged") compares since 23 Nov 2026 **the Act I part of the four medium runs** (their
`[Quest]` lines from the start to `[Quest] act 1 ended`) with `Tools/reference/act1-medium/`, recorded on 24 Nov 2026
after decision 48 with the substitution check (`act1-medium-v0/` holds the runs before it, `act1-medium-decision-48.txt` the decision's exact
line changes); `compare-act1.py` checks that every `[Quest]` line of a reference's Act I appears in the new run's, in
order, and with `--strict` nothing else (the storyline's new kinds of line are ignored). `Tools/reference/act1/`
keeps short's reference logs from before decision 48. The procedure: [its README](Tools/reference/README.md).

### Build 2 on the Mac: the runs under "the player does it"

`Tools/b2-runs.sh` runs the automatic runs of the spec's 12.2 for Build 2 with a Mac player and checks each log with
`Tools/b2-check.py` (pass/fail per run, then one summary table in `<out>/summary.txt`):

```bash
Tools/mac-setup.sh                                             # KinectWand synced, the scenes' script GUIDs
Tools/mac-check.sh integrator --all --method QuestBuild.SceneOnly --method QuestGameplaySelfTest.Run \
    --method QuestBuildMac.CheckScenes --method QuestDragonCheck.RunSelfTest   # compile, scene, self test, dragon
Tools/b2-runs.sh real --build                                  # every run below but short's (about 85 minutes, windowed 960x540)
Tools/b2-runs.sh <builder> --build medium fakebox              # a builder's copy: some runs or groups
Tools/b2-runs.sh <builder> --build fight                       # the fight plan's seven act-3 runs (about 15 minutes)
Tools/b2-runs.sh <builder> --fight classic medium              # any runs with -quest-fight <spec> (b2-check reads the plan)
Tools/b2-runs.sh <builder> --built medium-plain                # while stages are missing: check only the built ones
python3 Tools/b2-check.py medium-plain <dir>/medium-plain.log --timed <dir>/medium-plain.timed.log --code 4721
Tools/mac-video.sh real -- -quest-autopilot                    # a video of a run (see Recording a video)
Tools/mac-meta-copy.sh <builder> [--apply]                     # new files' .meta from a private copy, before the real build
```

A file nobody has imported in the real project yet has no `.meta`; the real build would give it a new random GUID.
`Tools/mac-meta-copy.sh` lists (and with `--apply` copies) the `.meta` of every such source file and folder under
`Assets/Quest` from a private copy that has compiled everyone's files, so the GUIDs stay the ones the copies use; it
never overwrites a `.meta` (generated assets get theirs from the real build; `--all-assets` copies those too).
The first scene build also names rendering layer 1 **Ascent** in `ProjectSettings/TagManager.asset` (the stair and
the gate chamber, `QuestLevelBuilder.Act2.cs`; logged `[QuestLevel] rendering layer 1 is now named Ascent`). Commit
that file with the rest: URP lights only surfaces that share a named layer with them, so without it the four torches
of rooms 4-5 light nothing in the player.

| Run of `b2-runs.sh` | Switches | Passes when |
|---|---|---|
| short-plain, -mistakes, -trouble, -stuck | `-quest-length short` (+ the autopilot's variant), a 960x540 window | a hidden test mode since 23 Nov 2026: only by name or as the group `short`, not in `all`; no code door or dragon line, nothing solved by itself; no gate step 6 (it moved to the medium runs) |
| medium-plain | `-quest-code 4721` | gate step 6: its Act I part against `Tools/reference/act1-medium/plain.log` (the same for mistakes, trouble and stuck; recorded on 24 Nov 2026; `skip` in a copy without that folder); the thirteen stages in order; `act 1`, `act 1 ended`, `act 2`, `rooms act 2`, `act 3`, `act 3 ended`; the code typed (keypad sim); each stage's beats (the young dragon's two reflections, the key carried and placed, the arrival, then the fight as its logged plan says: with the default demo two breaths turned back, one plate (all of them shatter), one dive and the crash-landing, the rage's two attacks (a slash, then a leap) and the crash into the gatehouse; the health at each phase's start within 0.01 of the plan line's, each phase's end line and move, the bars' `[Boss] health` / `[Boss] ward` lines, the portcullis and the death, the dawn about 6 s before `VICTORY`); one `VICTORY`; `result ... steps=15 asked=15 firstTry=15 wardHits=0 code=right keypad=sim` (24 with classic: 8 + the plan's steps); the Arduino at most 8 commands a second |
| medium-mistakes | `-quest-autopilot-mistakes` | a wrong code and `keypad * (____)`; a ward hit from the first fireball and from the fire's first attack; a zigzag in the young dragon's window; a thrust beside the diving dragon (`fizzle OffTarget`), its rake on the ward and its pull-up, then the thrust into its eyes; a circle at the rage's first leaping dive (`fizzle WrongSpell (circle) at DragonRage`), then the thrust |
| medium-trouble | `-quest-autopilot-trouble` | keys typed during the walk, round trips with no restart, the code's help 40 s after the code; a held and a kept Shield; the player gone during the key's carry (the key waits); a lost result at the armour; the armour's slash let through until the ward breaks (`[Boss] ward 0.00`, the knockback, `DragonArmour starts again from step 1 of 5` with classic; the plates mended), then the armour played (only when the plan's armour has a slash: since 29 Nov the demo's has none, so `--fight classic medium-trouble` runs the knockback); a circle in the dive, then a kept thrust (with the dive phase on); a sensor stall |
| medium-stuck | `-quest-autopilot-stuck -quest-budget off` | help by time and by misses; two wrong codes and the code's help; every stuck step ends with `skip <stage> <phase> (operator)` after its highest help (`AUTOPILOT stuck: ... at help AimAnywhere ...: Enter as the operator`; in the long fight one Enter skips the whole boss phase); nothing solves itself; `skipped` counted |
| medium-budget | `-quest-budget over` | a `[Quest] budget ...` line for the operator, and nothing else changes (both fireballs, `asked=12 skipped=0`) |
| medium-nokeypad | `-quest-keypad off` | `code door: keypad none`; the door stays shut 30 s past the code; then `keyboard 4 (4___)` ... `code door opens (keyboard)` |
| medium-fake | `-quest-autopilot-fake -quest-keypad off` | fake mode as a tester plays it (a virtual mouse, the keys 1-4): `AUTOPILOT fake mode`, `Fake input ON`, all thirteen stages, the code typed on the keyboard at once, no fizzle at the code door (its digits are not gestures), `code=keyboard keypad=none skipped=0` |
| medium-stuck-nokeypad | `-quest-autopilot-stuck -quest-budget off -quest-keypad off` | as medium-stuck, with the two wrong codes typed on the keyboard (`AUTOPILOT stuck: keypad none: two wrong codes on the keyboard, ...`), the code's help, then `skip CodeDoor Code (operator)`; `code=skip wrongCodes=2 keypad=none` |
| medium-unplug | `-quest-box wizard -quest-keypad on`, the fake box pulled 2 s after `SHOW CODE ____` and plugged back 6 s later | `lost the Arduino`; the door stays shut; `code door: the box is back`, `arduino: the box is connected, SHOW CODE ____ again`; then the keyboard opens it |
| medium-fakebox | the same, the fake box types the code and presses `**` at the chasm (after the chasm's `SHOW HEAL`) | the probe; real `KEY 4/7/2/1` lines; every `[Quest] arduino X` answered `Spell cast: X` in order (`HEAL`, `WIN`, `HIT`, `SHOW ...` too); the box's `**` skips nothing; `keypad=box arduino=connected`; Levitation sends `HEAL` (and `SHOW HEAL` when the chasm and the key go live), the crystals `SHOW FIRE` / `FIRE`, the portcullis `SHOW LIGHT` / `LIGHT` |
| full-plain | `-quest-length full` | as medium-plain, and `Shades not built (Build 3)` once |
| act2, act3 | `-quest-start-act 2` / `3` | the jump, `act 2` / `act 3` (act 3 also `rooms act 2`), then GateKey / the yard first and the rest to the dawn (act3 with the demo: `steps=8`) |
| act3-classic | `-quest-start-act 3 -quest-fight classic` | the logged plan is classic; today's long fight through the plan: 3 breaths, 3 plates and 2 slashes, 2 dives, a rage of 5 ending in a dive, health 0.43 when the rage begins, the ends stun, take-off, crash-land, veer; `steps=17` |
| act3-norage | `... -quest-fight demo,rage=off` | no rage stage and no rage order line; the dive veers into the gatehouse (`DragonDive ends (next DragonPortcullis): veer`); health 1.00/0.71/0.54/0.32 |
| act3-noarmourdive | `... -quest-fight demo,armour=off,dive=off` | stunned after the fire, then "it rises in fury"; the rage's leap is the run's first dive (4.5 s); health 1.00/0.68/0.35 |
| act3-minimal | `... -quest-fight fire=b,armour=off,dive=d,rage=d` | every phase one step; the fire ends in the take-off (hit, shriek, take-off), the dive's one flare in the crash-landing, the rage's one leap veers into the gatehouse (`rage order: Dive`, one `step DragonRage 1/1`); health 1.00/0.82/0.56/0.38; `steps=5` |
| act3-groundveer | `... -quest-fight demo,dive=off,rage=sbbs.fixed` | `rage order: Swipe, Breath, Breath, Swipe`, played as written (a shuffle could only give b, s, b, s), no dive at all; the rage ends on the ground: hit, shriek, take-off, rise and veer (`take-off-veer`), the walk held under 12 s, pinned only after its crash |
| act3-armourlast | `... -quest-fight demo,dive=off,rage=off` | the armour's last plates, then the take-off, rise and veer into the gatehouse |
| act3-firelast | `... -quest-fight demo,armour=off,dive=off,rage=off` | the shortest plan: the fire's two breaths, then the take-off, rise and veer; health 1.00/0.52 |
| tour | `-quest-level-tour 3` (windowed) | every view saved with its fps, every render check OK; the pictures in `<out>/tour/` |
| selftest | (editor) | `QuestGameplaySelfTest.Run` (0 failed) and `QuestDragonCheck.RunSelfTest` (Dragon.fbx and the grey-box dragon) |

Every medium run also checks that nothing completed an action for the player: no `solved by itself`, no
`any gesture`, the door never `opens (itself)` or `(no keypad)`, no carry placing itself, no `quick rules`, no
`keypad **: skip`, `autoSolved=0`. And every run checks **one gesture, one spell** (decision 48): each `[Quest] spell <S>
on <T> (<g>, ...)` line has its spell's one gesture (Ignite thrust, Levitation swipe_up, Disintegration zigzag,
Shield circle), no `spell Restoration` and no `spell table: two spells share the gesture`, so a stale
`QuestSpells.asset` fails even though the autopilot plays it to the end; the basic box's runs also check Levitation's
`SHIELD` and the crystals' six `FIRE` pulses. `--batch` runs without a window (quicker; gate step 6 and the tour need the window).

#### Results of Build 2's runs (22 Nov 2026, after the polish; on the Mac, the laptop was offline)

Everyone's files after the polish round (LEVEL: the yard looks 12 degrees right onto the great range and a seen moon,
a lit cave with the dragon's ember bed and hoard, a gold dawn, the brass gate key, the passage torch; GAMEPLAY: the
crash held on a still camera, the dive head-on, the pinned dragon heaving against the grate, clearer captions and end
screen, the box's replug, the abandoned code door; FX: the ward crackle clear of the middle, the lantern's light on the
code door, the vision larger, dust and stones at the crash and the portcullis, the death's last gout and fading glow,
ember eyes and a cool rim light; the camera springs' guard), merged in the **real project**: `Tools/mac-meta-copy.sh`
(`QuestDragon.Heave.cs`, `QuestSceneBuilder.ArenaPost.cs`), `Tools/mac-setup.sh` (GUID check OK), the scene build with a
graphics device (the vision's picture rendered, `QuestVisionBake`), the Windows player (`QuestBuild.Scene`, 277 MB,
0 warnings) and the macOS player (`QuestBuildMac.BuildMac`, 295 MB); `Tools/mac-check.sh integrator --all` 0 errors;
`QuestGameplaySelfTest` 439 passed, 0 failed; `QuestBuildMac.CheckScenes` 0 missing scripts; `QuestDragonCheck` passes
(Dragon.fbx and the grey box). Unity 6000.3.28f1. **Every run passed** (`Tools/b2-runs.sh real`, all 19, on the final
players):

| Run | Result |
|---|---|
| short-plain, -mistakes, -trouble (window) | PASS: gate step 6 `--strict`, the same `[Quest]` lines as before the storyline (`act1-v0`) |
| short-stuck (window) | PASS against the re-recorded reference (four operator skips after AimAnywhere) |
| medium-plain, -mistakes, -trouble, -stuck (batch) | PASS (46 / 48 / 54 / 53 checks): the twelve stages to `VICTORY`; stuck: twelve operator skips after AimAnywhere and the code door's, `autoSolved=0` |
| medium-budget, -nokeypad, -fake | PASS (44 / 47 / 48) |
| medium-stuck-nokeypad (new) | PASS (57): two wrong codes typed on the keyboard, the code's help, the operator's Enter, `code=skip wrongCodes=2 keypad=none` |
| medium-fakebox, medium-unplug (now with the replug) | PASS (50 / 47): the box pulled and plugged back: `code door: the box is back`, the box shows the code again, the keyboard opens the door |
| full-plain, act2, act3 | PASS (42 / 33 / 33) |
| tour (window) | PASS (11): every view saved, all 11 render checks OK |
| selftest | PASS: 439 passed, 0 failed; QuestDragonCheck OK |

A 15 fps run (`-quest-fps-cap 15`, medium mistakes) plays exactly the same stages, casts, misses and ward hits as at
60 fps (see [Recording a video](#recording-a-video)).

#### The 7-spell demo (29 Nov 2026, on the Mac)

The team asked for a fight of "like 6-7 spells": `QuestFightPlan.Demo()` is now 7 (fire `bb`, armour `p`, dive `d`, rage
`sd`, the chain `c`; the same weights per kind, so the health at the phases' starts is 1.00/0.77/0.64/0.47/0.25), with
`classic` unchanged (16). A one-plate armour had never been played: the plate step shatters every plate at once
(`its last plates shatter; it shrieks and takes to the air`), and the run's first slash now comes in the rage, at the
Hint speed (`dragon wind-up 1.8 s: it raises a wing to slash (Hint speed)`). In the private copy `point48`
(`Tools/mac-check.sh point48 --fresh --all`, Unity 6000.3.28f1): the scene build, `QuestGameplaySelfTest` 847 passed,
0 failed, `QuestBuildMac.CheckScenes` and `QuestDragonCheck` OK; `python3 Tools/b2-check.py --selftest` PASS. Then
`Tools/b2-runs.sh point48 --build medium-plain act3 medium-trouble medium-mistakes fight` (windowed): **all 11 PASS**
(medium-plain 98 checks, act3 83, medium-trouble 106, medium-mistakes 101, the seven fight runs 58-88). The times
(the plain autopilot unless named; the fight from the landing to the death; 10 spells = the runs of 25 Nov):

| Run | The fight, 7 spells | 10 spells | The whole run (result `time=`) |
|---|---|---|---|
| medium-plain | 63 s | 75 s | 210 s (221 s); 4 min 33 s from the title to `VICTORY` (4 min 44 s) |
| medium-mistakes | 91 s | 104 s | 271 s (285 s) |
| medium-trouble | 78 s | 118 s | 310 s (350 s): the demo's armour has no slash any more, so no ward breaks |
| act3 | 63 s | 75 s | 80 s (91 s); classic 122 s as before |

Health at the phases' starts in the fight group: norage 1.00/0.71/0.54/0.32, noarmourdive 1.00/0.68/0.35,
groundveer 1.00/0.79/0.66/0.23, armourlast 1.00/0.63/0.41, firelast 1.00/0.52, minimal 1.00/0.82/0.56/0.38.

#### The fight cut, and its plan (25 Nov 2026, on the Mac)

For the class demo the fight was cut from 16 spells to 10 (fire 2, armour a plate, a slash and a plate, dive 1, rage 3,
the portcullis) and made modular: one plan (`Scripts/Contract/QuestFightPlan.cs`), presets `demo` (the default) and
`classic` (the long fight, row for row), and `-quest-fight` to pick one or a custom spec on the laptop without a
rebuild ([Changing the fight](#changing-the-fight)). Each phase's end now follows the next phase played, so the armour,
the dive and the rage can be switched off (a new take-off, rise and veer into the gatehouse from the ground). The
act-3 run of the plain autopilot (`-quest-start-act 3`, to the end screen): 91 s with the demo, 122 s with classic,
as before the cut. `Tools/b2-check.py` derives every count from the logged plan; the kept logs of 24 Nov (no plan line)
re-check as classic: all 15 PASS. New runs: `Tools/b2-runs.sh <copy> fight` (seven act-3 runs, one per kind of plan).

#### Phase 3, the long dragon fight (23 Nov 2026, on the Mac)

The fight of spec 5.4a in a private copy (`Tools/mac-check.sh fight --all`; the real project's files): the scene build,
`QuestGameplaySelfTest` 546 passed, 0 failed (the long fight's own checks in `QuestGameplaySelfTest.Fight.cs`, the 7 m
rule on its new paths in `.Dragon.cs`), `QuestDragonCheck` OK; `Tools/b2-runs.sh fight --batch` with the updated
`Tools/b2-check.py`: act3 PASS (52 checks), medium-plain (66), -mistakes (69), -trouble (75: the ward broken by four
fire slashes, the knockback, the armour again from step 1), -stuck (71: one operator's Enter per boss phase),
medium-fake (68), full-plain (62), medium-budget: all PASS on the final player (the short runs and the fake box were
not rerun: the fight is not in short). The fight
from `stage DragonFire` to its death: 1:50 for the plain autopilot (fire 19.6 s, armour 19.4, dive 13.7, rage 24.8,
portcullis 5.4, with the breathers), 2:20 with the mistakes run's three misses, 2:34 with the trouble run's knockback.
`result ... steps=24 asked=24 firstTry=24` in medium-plain. Videos (960 x 540, with sound; kept with the phase's notes):
the plain fight from the title (about 3.5 minutes) and the trouble variant with the knockback.

Two integration fixes of this merge (in other owners' files, for them to review):
- `Editor/Fx/QuestVisionBake.cs`: the vision's render met URP 17.3's editor validation, which turns `_EMISSION` off on
  a URP/Lit material whose GI flags are `None`; the build then saved `Assets/Arena/Materials/M_Coals.mat` and
  `M_QFinalCrystal.mat` without it, so in the real players the braziers' coals and the final crystal's core did not
  glow (the private copies build without a graphics device and never showed it). The bake now puts back every
  material's keywords after its render ("[QuestVisionBake] put back the keywords ..."). M_Coals.mat is unchanged again.
- `Scripts/Gameplay/QuestAutopilot.cs`: the stand-in bridge's pose speed is smoothed on the clock, not per pose.

Videos made with `Tools/mac-video.sh` (960 x 540, 60 fps, with sound; kept with the build's notes, not in the
repository): a whole medium run (the twelve stages to the end screen, about 200 s) and the fight alone
(`-quest-start-act 3`, about 90 s). The team's video is to be recorded on the laptop at 1920 x 1080.

**For the commit.** The real project's build changes these files on its own; commit them with the rest:
`ProjectSettings/TagManager.asset` (rendering layer 1 named `Ascent`, see above), `Assets/Arena/Settings/ArenaURP.asset`
(`m_SupportsLightLayers: 1`, set by `QuestLevelRenderer` for the same layer), `ProjectSettings/GraphicsSettings.asset`
(linear light intensity and colour temperature on) and `ProjectSettings/QualitySettings.asset` (anti-aliasing 4, no LOD
cross-fade): URP writes the last two to match the pipeline asset whenever the editor runs with a graphics device.
**Do not commit** the ten `Assets/Arena/Settings/Post/*.asset`: their diff is only new random sub-asset IDs (the same
profiles; earlier quest builds rebuilt them through `ArenaSceneBuilder.Post`). Put them back first
(`git checkout -- kinect/unity/WandArena/Assets/Arena/Settings/Post`); the quest build now keeps a profile as it is
when only its IDs would change (`QuestSceneBuilder.ArenaPost.cs`, logged "the arena's post profiles: 10 of 10 rebuilt
with only new IDs, kept as they were"), so they stay clean afterwards. `PROPOSED-arena-camera-substep.patch` (in this
folder) is a proposal for the arena owner, not applied: it sub-steps the arena's camera springs and the wand's recoil
(`CameraFeedback`, `WandRig`); once it is in, delete the three `Scripts/Fx/QuestCameraSpringGuard*.cs` files.

Not tested on the Mac (the laptop's, deferred): the frame rate on the MX150 (with `-arena-fps-log` and
`-quest-camera-log`), the Kinect, the box on a COM port, the D3D11 shader compile, `quest-check.sh`, `fake-quest.ps1` (its
Enter change, its `-quest-no-title` and the missing medium part), the capture's Arduino order check, the launcher.

### Build 1 on the Mac: the runs, the fake box

(Build 1's own runs, `Tools/b1-runs.sh` and `Tools/b1-check.py`, check Build 1's rules: the door opening by itself,
the young dragon driven off at 52 s. Since "the player does it" those checks fail on purpose; `Tools/b2-runs.sh`
replaces them.)

The whole of Build 1's checks on the real project, in this order (about 30 minutes, nothing else running in Unity
meanwhile: two Unity processes at once have crashed the shader compiler):

```bash
Tools/mac-setup.sh                                             # KinectWand synced, the scenes' script GUIDs
Tools/mac-check.sh integrator --all --method QuestBuild.SceneOnly --method QuestGameplaySelfTest.Run \
    --method QuestBuildMac.CheckScenes --method QuestDragonCheck.RunSelfTest   # compile, scene, self test, dragon
Tools/mac-run.sh real --scene -- -quest-autopilot              # the real project's scene + Mac player, one medium run
Tools/b1-runs.sh real                                          # the 11 runs below, a pass/fail table
Tools/mac-run.sh real --window --seconds 300 -- -quest-level-tour 4 -quest-level-tour-dir b1 -arena-no-hud \
    -quest-level-tour-only hall-door,corridor                  # Build 1's tour views and render checks
```

| Run of `b1-runs.sh` | Switches | Passes when |
|---|---|---|
| short-plain, -mistakes, -trouble, -stuck | `-quest-length short` (+ the autopilot's variant), a 960x540 window | gate step 6 (`compare-act1.py --strict` against `Tools/reference/act1`), no code door and no dragon line, `result length=short` |
| medium-plain | `-quest-code 4721` | the six stages in order; `code 4721`, `keypad 4 (4___)` ... `code right`, `code door opens (keypad)`; the dragon's states, `step CorridorDragon 1/2` and `2/2`, two `spell Shield on Fireball`, two `attack Fireball answered`; a `done` line per stage; `result ... steps=6 asked=6 firstTry=6 wardHits=0 code=right keypad=sim` |
| medium-mistakes | `-quest-autopilot-mistakes` | a wrong code, `keypad * (____)`, the right code; the first fireball unanswered (`ward hit Fireball (1)`), a zigzag in the second's window, then two reflections; wrongCodes and wardHits counted |
| medium-trouble | `-quest-autopilot-trouble` | two keys typed during the walk; round trips and 50 s away with no restart; the code's help 40 s after the code; a held fireball and a kept circle, both reflected |
| medium-stuck | `-quest-autopilot-stuck -quest-budget off` | two wrong codes, the code's help, the door opens by itself; the young dragon's stage ends by itself (52 s x 0.2); every stage helped |
| medium-nokeypad | `-quest-keypad off` | `code door: keypad none`, `code door opens (no keypad)` 8 s after the code, no keypad line |
| medium-fakebox | `-quest-box wizard -quest-keypad on`, the fake box | the probe connects; real `KEY 4`, `7`, `2`, `1` lines fill the code; `SHOW CODE ____` answered; every `[Quest] arduino X` answered `Spell cast: X` in order; `result ... keypad=box arduino=connected` |
| medium-unplug | the same; the fake box pulled 2 s after `SHOW CODE ____` | `lost the Arduino`, then `code door opens (no keypad)` 8 s later |

`Tools/b1-check.py <run> <Player.log> [--timed ...] [--box ...] [--code dddd]` re-checks a kept log. The fake box
alone ([its README](Tools/fake-box/README.md)): `python3 -I Tools/fake-box/fake-box.py --code 4721 &`, then
`Tools/mac-run.sh real --fake-box -- -quest-autopilot -quest-box wizard -quest-keypad on -quest-code 4721` (the box
types the code after `SHOW CODE ____`; `--unplug-after 2` pulls its cable instead; `--script "..."` types anything).
`Tools/fake-box/fake-box.py --engine sketch` runs the real
`wizard_box.ino` instead of its model.

**Results of Build 1 (21 Nov, the Mac; the laptop was offline).** All 11 runs of `b1-runs.sh real` pass on the final
build: short plain / mistakes / trouble / stuck meet gate step 6 (23/23, 27/27, 28/28 and 36/37 reference lines in
order, the one missing being the optional `camera arrived 4` race; no extra line of an old kind); medium plain 93 s, mistakes 128 s, trouble 173 s, stuck 142 s, no keypad (the
door opens 8.0 s after the code), the fake box (real `KEY` lines, 24 of 25 commands answered in order, the last one
in flight at quit) and the unplug (the door opens 8.0 s after the board drops). Batch runs of medium with
`-quest-dragon placeholder`, `-quest-shield swipe_side` (`spell Shield on Fireball (swipe_side, ...)`) and
`-quest-budget over` (`step CorridorDragon 1/1`, `asked=5 skipped=1`), full, and with no switch (medium) all reach
`AUTOPILOT DONE`. The self test passes 303 checks; `QuestDragonCheck` passes on Dragon.fbx (the young dragon at 0.35,
nearest 6.61 m) and on the grey-box dragon (0.31); the tour's render checks show nothing of the breach in short.
Still to do on the laptop: the frame rate on the MX150 (the young dragon: 16,910 triangles, 59 bones), the Kinect,
the box on COM3, `fake-quest`, `quest-check.sh --all` with the D3D11 shader check, and playing it once.

The Windows player is built on the Mac too: `-executeMethod QuestBuild.Scene` on the real project writes
`<repo>/builds/WandArena/WandArena.exe` (git-ignored), and `Tools/deploy-laptop.sh` copies it to the laptop's
`builds\WandArena-next` (never over the launcher's `builds\WandArena` without `--live`).

**What the game's own screenshots cannot show** is anything Windows draws over the game. A firewall prompt for
a private test copy of the player once stayed on the laptop's screen for hours and swallowed the mouse, while
every in-game screenshot looked fine. Two things keep that from happening again: test runs listen on 127.0.0.1
only (no prompt, see `-quest-loopback`), and `Tools/desktop-check.ps1` asks Windows which window owns 15 points
of the screen. `capture-quest` and `quest-smoke` run it after the game and fail on a system prompt
(`!! DESKTOP: ...`); the `--fake` run checks, before it moves the mouse, that the game really is what the screen
shows.

### Results (2026-11-20, after polish round 2; the laptop: i5-8250U, NVIDIA MX150)

On the final build unless noted, full screen 1280x720, WandBridge running (without a Kinect, see the last
point).

- Autopilot with mistakes: the full sequence of `[Quest]` lines up to `AUTOPILOT DONE` in 80 s, no exception
  in `Player.log`, no system prompt left on the screen (`== DESKTOP: OK`). The screenshots are in
  [`Screenshots/quest/`](Screenshots/quest/): `NN-*.jpg` (that run), `compare-*.jpg` (the first version and
  now), `round2-*.jpg` (before and after this round) and the logs in `Screenshots/quest/logs/`.
- Autopilot with Kinect trouble (the player leaves while carrying the plank, a lost result, a 3 s sensor
  stall): played through to `AUTOPILOT DONE` (`logs/autopilot-trouble-Player.log`). This run was on the
  round's second build; the builds after it changed the chasm's meshes and lights and `QuestNoKinect` only.
  `trouble-player-gone.jpg` shows where the "Step in front of the Kinect" message now lies: in the lower
  third, clear of the plank's slot.
- Fake mode through the running bridge (`fake-*.jpg`, `logs/fake-mode-*`, `--fake ... -- -NoKinect`): 0
  problems. The game heard the bridge report no Kinect, handed the wand to the mouse and keys after 6 s, and
  again at once after F2 and after R. The wrong spell, two unrecognized gestures and the cast beside the
  lantern each fizzled with their hint; with the mouse on the lantern, key 1 ignited it.
- Frame rate, autopilot without screenshots: **avg 153.2 fps, 1 % low 109.4 fps, slowest frame 13.4 ms**
  (61 s). Per 5 s window (avg / 1 % low): hall 160 / 96, walk to the chasm 136 / 99, chasm 156 / 127 and
  152 / 109, bridge 153 / 119, barrier 134 / 114 and 122 / 108, corridor 129 / 106, sanctum 182 / 142,
  181 / 140 and 174 / 132, victory 157 / 117. Round 2 costs about 0.7 ms a frame in all (170.9 fps avg,
  122.4 fps 1 % low before it). It added the ambient occlusion pass, the painted shadows, a finer cave and
  a longer view down the corridor from the barrier's new station; what each costs was not measured
  separately. The level: 129 mesh renderers, 225 000 triangles, 28 point lights (hall 6, chasm 9,
  corridor 5, sanctum 8), the moon the only shadow caster.
- The Kinect was **not plugged in** for any of this (Windows lists the sensor as not present; the bridge
  reports `sensor: unavailable`, fps 0, once a second: `logs/bridge-status.txt` from round 1). So the 50 fps
  budget is confirmed only without the sensor: the Kinect's own GPU load and the bridge's 30 fps under
  full-screen load are still to be checked. With the sensor plugged in, run
  `Tools/capture-quest.sh fps -- -NoShots -PlayerArgs "-quest-autopilot -arena-volume 0"` and read
  `Kinect 30 fps` on the status chip (press F1 to show it) while playing. The margin to the budget is 3 x, and normal play is capped
  at 60 fps. If the Kinect does slow down, the first thing to try is switching the ambient occlusion off
  (`Intensity = 0` in `QuestLevelRenderer.cs`, then rebuild): it is the one full-screen pass this round added.

What round 2 changed, by station (`round2-*.jpg`):

- **Everywhere**: ambient occlusion, so props, pillars and stones sit on the floor instead of floating on it.
- **Hall**: a moon-blue fill from the entrance comes up with the fire; the pillars throw painted shadows away
  from the lantern.
- **Chasm**: bedded rock on the cave's walls, broken needles instead of cones in the pit, a ruined kerb with
  fallen stones, the remains of a wall beside the portal, one rope of the old bridge with hanging boards
  across the right bay, a cold back light against the warm braziers, a dark patch under each brazier.
- **Barrier**: looked at from the cave's far ledge (7.8 m instead of 5.5 m), so the whole arch and its ring of
  runes are below the HUD card; the wall no longer washes out to white when aimed at.
- **Sanctum**: the floor candles stand at the foot of the dais (the frame's edge cut them before), the niche
  crystals are thicker shards on a faint cold glow, the countdown sits under the victory subtitle.

## Recording a video

A screen recording on the laptop shows Windows' "Activate Windows" mark over the game, so the game records
itself: `-quest-record <folder>` (`QuestRecorder`) saves every frame, HUD included, as `frame_000001.jpg`, ...,
`frames.txt` (when each frame was shown), `audio.wav` (what the AudioListener hears, in sync from the first
frame) and `events.txt` (the `[Quest]` lines on the video's clock). The game runs in real time at
`-quest-record-fps` (default 60): `Time.captureFramerate` cannot slow the quest down, since the quest times
everything with `Time.unscaledTime`. The frames are read back from the GPU asynchronously and encoded on
low-priority threads (about 85 ms of CPU a frame on the laptop, 35 MB of JPGs per second of video). At
1920x1080 the MX150 renders a little under 60 fps at the barrier (about 57; it holds 60 everywhere else, and the
1280x720 game easily), which `frames.txt` shows as gaps.

The playthrough video was recorded on the laptop, in the desktop session (`C:\kinect\tools\run-in-desktop.ps1`),
with no other `WandArena.exe` running:

```
WandArena.exe -screen-fullscreen 1 -screen-width 1920 -screen-height 1080 -quest-autopilot -quest-autopilot-delay 3.5
    -quest-autopilot-loop -quest-victory-seconds 10 -arena-quit-after 78 -quest-record C:\kinect\tmp\rec\frames
```

`-quest-autopilot-delay 3.5` leaves time to read each card; `-quest-autopilot-loop` and `-arena-quit-after` keep
the game going through the victory's countdown and the restart fade (the autopilot alone quits 6 s after the
victory), and the video ends with that fade (`[Quest] restart` in `events.txt` + 0.8 s). On the Mac, in the
copied folder:

```bash
awk '{ if (NR > 1) printf "duration %.6f\n", $2 - t; print "file " $1; t = $2 }' frames.txt > frames.ffconcat
ffmpeg -f concat -i frames.ffconcat -i audio.wav -t 70.7 -fps_mode cfr -r 60 \
  -vf "scale=in_range=full:out_range=tv:out_color_matrix=bt709,format=yuv420p" -c:v libx264 -preset slow -crf 18 \
  -colorspace bt709 -color_primaries bt709 -color_trc bt709 -c:a aac -b:a 192k -movflags +faststart playthrough.mp4
```

This repeats a frame where the game was late. In the playthrough video those 72 slots (1.7 %, nearly all at
the barrier) were instead filled with a time-weighted blend of the frames before and after, and the sound was
raised by 1.4 dB to a -1 dB peak (-22 LUFS).

**On the Mac in one step:** `Tools/mac-video.sh <builder|real> [--out file.mp4] [--fps 60] [--mute | --loud] [--]
[player arguments]` runs a windowed Mac player (960 x 540; default `-quest-autopilot`) with `-quest-record` and
`-quest-record-fps 60`, puts the frames and the sound into an H.264 MP4 the same way, and makes a contact sheet
(`<file>-sheet.jpg`: a frame every 5 s with its time and the stage then) and keeps the run's `[Quest]` lines
(`<file>-events.txt`) and `Player.log` beside it. Examples: `Tools/mac-video.sh real --out /tmp/medium.mp4` (a whole
medium run), `Tools/mac-video.sh real --out /tmp/fight.mp4 -- -quest-autopilot -quest-start-act 3` (the dragon fight).
The recording is what the AudioListener hears after the master volume, so the game plays quietly while it records
(`-arena-volume 0.05`) and the MP4's sound is raised by 24 dB to the game's own level (tested: -27 dB mean, -2.6 dB
peak); `--loud` plays and records at the game's volume, `--mute` records no sound. The run gets `-arena-quality 0`
(the best level, no automatic ladder, which would step the picture down every 10 s below 40 fps).

**Record at 30 fps or more (60 is the default).** The game runs at the recording's frame rate. The arena's camera
springs stay steady at any rate: `QuestCameraSpringGuard` sub-steps any frame longer than 20 ms until the arena takes
`PROPOSED-arena-camera-substep.patch` (before it, a 15 fps recording tumbled or went black after the first fizzle;
`CameraFeedback`'s single Euler step per frame is unstable over 34.3 ms). The floor of 30 is for the play itself: the
stand-in bridge sends at most one wand pose a frame (30 a second at 30 fps and more), so under 30 fps the autopilot's
casts land on other frames and the recorded play may differ from the log run it should show (a 15 fps recording of
Build 1's mistakes run missed twice where its log run hit, and its run budget then cut stages short). Since Build 2 the
budget only logs and the autopilot smooths its pose speed on the clock, not per pose: a medium mistakes run at 15 fps
(`-quest-fps-cap 15`) now plays exactly the same stages, casts, misses and ward hits as at 60 fps. The floor stays as
a margin (one run checked).
60 fps is the default because a video under about 24 fps also looks choppy. `mac-video.sh` refuses `--fps` under 30
(`--any-fps` overrides it) and counts the frames that took longer than 34.3 ms (a smoothness count: a warning when 5 or
more come in a row, where the video stutters).

## Troubleshooting

| Problem | Fix |
|---|---|
| Status chip `Bridge: not connected (fake input)` (it appears by itself on a bad status) | WandBridge is not running: start the launcher again (it only starts what is missing) |
| `Sensor: unavailable · Kinect 0 fps`, "Kinect not found" | the Kinect is unplugged or its power supply is off; plug it in, the bridge picks it up. Until then the mouse and the keys 1-4 play (after 6 s) |
| `Player: no` | step into view, about 2 m from the sensor; nobody for 45 s restarts the quest |
| The ring never reaches the target | the aim box follows your hand, not the wand tip: move the whole arm. After a miss the assist grows |
| A gesture is never recognized | hold the wand still in front of your chest for a moment, then draw the gesture in one go, with the whole arm. Training more examples: `kinect/ml/README.md` |
| The Arduino LEDs do nothing | `Player.log` says `[ArduinoLink] no Arduino found`: plug it in (COM3), the game retries every 3 s. Fizzles never light it |
| A "Windows Security" box lies over the game, the picture is dimmed, the mouse does nothing in fake mode | Windows Firewall asks about a new `WandArena.exe`. Answer it at the laptop (Cancel is enough when the bridge runs on the same PC). `Tools/desktop-check.ps1` reports it |
| Keys 1-4 do nothing | WandBridge is running with a working Kinect, so fake mode is off: start `WandArena.exe -quest-ignore-bridge`, or close the bridge's window. (With the Kinect unplugged the keys work by themselves after 6 s) |
| `push-arena.sh` / build fails with "file in use" | the game is running and locks `WandArena.exe`: `Stop-Process -Name WandArena`, never the bridge |
| `quest-check` waits for the Unity lock | another Unity run holds it; only one Unity runs on the laptop at a time (8 GB RAM). A lock file left by a dead process is free |
| A setting in `QuestSpells.asset` came back | `push-arena.sh` copies the Mac's copy over the laptop's: after editing it in Unity on the laptop, run `pull-arena.sh` first |
| Something looks wrong | `Player.log` is in `%USERPROFILE%\AppData\LocalLow\KinectWand\Wand Arena\`; every quest event is a `[Quest]` line |

## Credits

The temple, the wand, the effects, the HUD and the sounds are generated by code, except the dragons' sounds: they are
designed from public-domain (US National Park Service, US Fish and Wildlife Service) and CC0 recordings, each source
listed with its URL in [`CREDITS.md`](CREDITS.md) ("The dragons' sounds"). Four Poly Haven CC0 texture
sets (Rock Face 03, Wood Planks, Worn Rock Natural 01, Plastered Stone Wall) are listed with their URLs in
[`Assets/Quest/CREDITS.md`](Assets/Quest/CREDITS.md). Everything the quest reuses from the arena (among it the
gothic statue, the crate and the vase models) is credited in [`CREDITS.md`](CREDITS.md).
