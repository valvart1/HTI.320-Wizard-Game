namespace WandBridge
{
    internal static class HelpText
    {
        public const string Text = @"WandBridge - Kinect v2 wand tracking and spell recognition for the wizard game.

Reads the Kinect (or a recording), finds the player, estimates where the wand points, recognizes
spell gestures and sends JSON messages over UDP to Unity (format: kinect/PROTOCOL.md).

USAGE
  WandBridge [command] [arguments] [options]        no command = run

COMMANDS
  run [options]
      Live Kinect -> Unity. This is what the game uses.
        --host H            Unity's IP address or host name (default 127.0.0.1 = this PC)
        --port P            UDP port Unity listens on (default 5065)
        --left-handed       the wand is held in the left hand (default: right)
        --templates FILE    gesture templates made by 'train' (default: templates\gestures.txt
                            next to WandBridge.exe, else the built-in ones)
        --classifier C      what names the movements (kinect/ml/README.md):
                            'combined' (default): the templates, and a small trained model may
                              veto a spell when it thinks the movement is no spell
                            'templates': the templates alone
                            'ml': the small neural network trained on the real strokes alone
        --model FILE        the model file for 'combined' (default: models\veto.txt next to
                            WandBridge.exe) or 'ml' (default: models\gesture-mlp.txt)
        --swipe-from-rest   a fast swipe up from the hanging arm that ends above the head counts
                            as levitate (default: off, because raising the arm also looks like
                            a swipe up; other movements from the hanging arm stay quiet)
        --ir-tip            take the wand's direction from the reflective tape at the tip of the
                            real wand, seen by the Kinect's infrared camera; back to the arm's
                            direction while the tape is not seen (see INFRARED TIP below)
        --ir-record         look for the tape and record each frame's tip exactly as --ir-tip does,
                            but let the wand follow the arm as without infrared (poses and spells
                            are those without infrared); for collecting data. Not with --ir-tip.
        --wand-length M     with --ir-tip or --ir-record: the wand's length from the hand to the
                            tape, in meters (0.2-0.8; default: measured while playing, starting at
                            0.37); over 0.40 it also widens the search for the tape around the hand
        --aim A             the game's pointer, the ""screen"" field of the wand messages (see WAND
                            POINTING below): 'box' (default) = the wand tip in a box in front of the
                            shoulders, as always; 'pointing' = where the wand points on the TV, from
                            the calibration file. The spells are exactly the same with both.
                            Without --ir-tip/--ir-record, 'pointing' looks for the tape as --ir-record
                            does (the tips aim the pointer only, the wand follows the arm)
        --pointing FILE     the calibration made by calibrate-pointing or the game's attunement
                            (default C:\kinect\pointing\pointing.txt); implies --aim pointing. A
                            missing or bad file: one warning, then the box pointer until an attunement
        --attune-port P     with --aim pointing: the game's attunement commands arrive on UDP port P
                            (default 5066; 0 = no attunement); see ATTUNEMENT below
        --attune-reply-port P   where the attunement's states go (default 5067)
        --attune-dir DIR    the attunement's files (default as calibrate-pointing's --dir)
        --screen-inches N   the TV's diagonal for the attunement (default: the --pointing file's, else 65)
        --demo-aimer        no Kinect: a synthetic player points around the screen, after a few
                            seconds at the title's bottom-left option, then at the attunement's
                            crystals (for videos and tests; also runs on a Mac under Mono)
        --demo-corner-at S  with --demo-aimer: the seconds before it points at the option (default 6)
        --demo-error F      with --demo-aimer: its aiming errors x F (default 1, an ideal player: about
                            3 cm; 3: about as real players, 7-8 cm, sometimes 4-5 rounds)
        --record FILE       also save the raw session as a recording (FILE must not exist yet);
                            with --ir-tip or --ir-record each frame's tip is saved too. Ends with
                            the [summary] line (see SUMMARY LINE)
        --meta ""k=v;k=v""    with --record: extra ""# k=v"" metadata lines in the recording, e.g.
                            --meta ""person=p01;take=circle;gesture=circle;hand=right"" (see below)
        --seconds N         stop by itself after N seconds, counted once the Kinect is open (and the
                            infrared check passed), not from the program start (default: until Ctrl+C)
        --stop-file FILE    also stop (as with Ctrl+C) once FILE is made or touched: for scripts
                            (under Mono a TERM signal kills the bridge without its clean end)
        --verbose           print every message sent, except the 30-per-second wand messages
        --verbose-wand      like --verbose, and print the wand messages too
        --skip-mic-check    do not check the Kinect microphone's audio enhancements (see below)

  record FILE [options]
      Record raw Kinect frames to FILE (format: kinect/RECORDING.md) for training and tests.
      The recognizer runs along and prints the spells it sees, so you get feedback while recording.
      Nothing is sent to Unity. Stop with Ctrl+C or --seconds; every frame is saved immediately.
      At the end it says in how many frames a player was tracked, and warns if nobody was.
      A recording that got no frames at all is deleted again.
        --label NAME        the gesture you perform (one word, e.g. circle or swipe_up). Default:
                            the --meta gesture= value, else from the file name: circle_01.rec ->
                            circle, swipe_up_2.rec -> swipe_up
        --meta ""k=v;k=v""    extra ""# k=v"" metadata lines: items split at ';', each at its first
                            '=', trimmed; keys of letters, digits, _ - . (not label, created,
                            source, tool, ir_tip, ir_mode, wand_length); a hand= item must agree
                            with --left-handed; no line breaks or tabs
        --seconds N, --left-handed, --templates FILE, --classifier C, --model FILE,
        --swipe-from-rest, --verbose, --verbose-wand, --skip-mic-check    as for run
        --ir-tip, --ir-record, --wand-length M   as for run; the tips are saved with the frames
      Its last line is the [summary] line (see SUMMARY LINE).
      Tip: stand in front of the sensor before it starts (finding the player takes 0.5 s),
      perform the gesture 5-10 times and keep the wand still for a moment before and after
      each one. For a new gesture, bring the arm back slowly (see train).

  replay FILE [options]
      The same pipeline as run, but the frames come from a recording, in real time (status
      messages say sensor ""replay""). Lets you test Unity without a Kinect.
        --speed X           playback speed (default 1; 0.5 = half speed, 2 = double). The stall
                            and player timeouts below scale with it, so a replay behaves the
                            same at any speed.
        --loop              start again at the end (until Ctrl+C or --seconds)
        --ir-tip            the wand's direction from the tips recorded with the frames (a
                            recording made with --ir-tip or --ir-record; an error for one without)
        --aim A, --pointing FILE   as for run; the recorded tips aim the pointer (also without
                            --ir-tip, which lets them steer the wand too); without tips the pointer
                            follows the arm
        --host, --port, --left-handed, --templates, --classifier, --model, --seconds,
        --swipe-from-rest, --verbose, --verbose-wand   as for run
      Long sensor stalls in the recording are shortened to 2 s (of recorded time).
      A recording with ""# hand=left"" is replayed left-handed automatically.

  train OUT_TEMPLATES REC_FILES... [--no-defaults] [--left-handed]
      Make gesture templates from recordings. Each recording is run through the same player
      selection and wand estimation as live and cut into movements. For the built-in gestures
      only the movements that look like the gesture become templates (raising the arm before
      it and lowering it after are left out); for a new gesture every complete movement does.
      The gesture comes from the recording's ""# label="" line (written by 'record';
      label=circle_01 also counts as circle), else from the file name (circle_01.rec -> circle,
      swipe_up_03.rec -> swipe_up, wave_1.rec -> wave).
      New names become new gestures (their spell name = the gesture name).
      Writes OUT_TEMPLATES (text) with the built-in templates plus the new ones. Stops at the
      first recording it cannot read, and then writes nothing.
        --no-defaults       leave out the built-in templates (only the recorded ones)
        --left-handed       treat all recordings as left-handed (""# hand=left"" also does this)

  eval REC_FILES... [--templates FILE] [--classifier C] [--model FILE] [--left-handed] [--swipe-from-rest]
                    [--ir-tip]
      Offline check for tuning: runs each recording through the full pipeline (as fast as
      possible, with the same templates or model as run) and prints every event the game would get,
      with the classifier's scores, then
      whether the recording gave only its labeled spell. Exit code 3 if any did not. A file
      that cannot be read is reported, counts as a mismatch, and eval goes on with the next.
      --ir-tip uses the tips recorded with the frames, as replay does (a recording without
      them counts as unreadable).

  segments REC_FILES... --out FILE [--templates FILE] [--classifier C] [--model FILE] [--left-handed]
           [--swipe-from-rest] [--ir-tip]
      For building datasets (kinect/ml): runs each recording through the same player selection,
      wand estimation and recognizer as train and eval, and writes EVERY movement the gesture
      segmenter found to FILE, one JSON object per line: its wand frames (time, tip, direction,
      speed, tracked), how the segmenter ended it (completed, too_long, lost_tracking), whether
      it was quiet (rest_pose: started with the arm hanging; follow_through: less than 1 s after
      a cast; return: going back the way the previous cast went), what the game got (spell,
      cast_fail or nothing) and whether that came from joining it with the pieces before it.
      Fields: kinect/ml/data/README.md. --ir-tip uses the tips recorded with the frames, as
      replay does (a recording without them stops it with an error).

  synth OUT_FILE GESTURE [--seed N] [--repeat K]
      Write a SYNTHETIC recording: a person standing 2 m from the sensor performs GESTURE
      (thrust, circle, zigzag or swipe_up) K times (default 3), with pauses in between. The
      movement is random but realistic and the same for the same seed (default 1). Use it with
      replay, eval or train to test everything without a Kinect.

  calibrate-pointing [options]
      The wand pointing calibration (see WAND POINTING): a full-screen window on the TV shows
      dots, one at a time; point the real wand (tape at its tip) at each one until it is full.
      A round is 13 dots (about 45 s); a dot whose tape was hidden most of the time is shown
      again at the end. After each round all rounds so far are fitted, the result is shown and
      the calibration is saved (the file there before the session is kept as FILE.bak). Then:
      ENTER = another round (it asks to stand somewhere else, e.g. 1.5 m or 3 m from the TV),
      T = test mode (a cursor where the wand points and a target to hold it on; ESC = back),
      ESC = finish. Keys also work in the console window; Alt+F4 and Ctrl+C finish too.
        --out FILE          where the calibration goes (default C:\kinect\pointing\pointing.txt)
        --dir DIR           the session folder (default C:\kinect\class\recordings\pointing-YYYYMMDD);
                            the files go to DIR\PERSON\calib-HHmmss.rec (every frame with its tip),
                            .samples.tsv (the dots' frames), .dots.tsv (one row per dot), .pointing.txt
        --person ID         the person (default: the next free pNN in DIR)
        --screen-inches N   the TV's diagonal (default 65)
        --left-handed       the wand is in the left hand
        --display N         the window on display N (1 = the first in the list it prints; default:
                            the primary display)
        --no-test           no test mode
        --auto              no keys needed: each round starts when the player has stood in front of the
                            Kinect for 2 s, the grip changes from round to round, and it finishes by
                            itself once the calibration is good (8 cm across the rounds) or after 5 rounds
        --wand-length M, --skip-mic-check   as for run
      Exit code 0 when a calibration was saved, 1 when none was, 4 when the infrared image could
      not be opened (as with --ir-record).

  pointing-fit SAMPLES_TSV... --out FILE [--predictions PRED_TSV] [--screen-inches N]
      Fit the pointing again from saved samples files (any number of people and sessions, wildcards
      allowed) and save the calibration to FILE (an existing one is kept as FILE.bak). Prints the
      table of the aim models. --predictions also writes every sample with every model's (u, v)
      and the chosen model (for kinect/ml/pointing). --screen-inches: default the samples' own
      ""# screen_inches="", else 65.

  listen [--port P] [--seconds N]
      Debugging stand-in for Unity: prints every UDP message that arrives on port P
      (default 5065) and, at the end, counts by type and gaps in ""seq"". Do not run it while
      Unity is using the same port.

  help, --help, -h
      This text.

CONSOLE OUTPUT
  Once per second a status line: bridge time, sensor (ok / unavailable / replay), frames per
  second, the player's tracking id, whether the wand hand is tracked, and the last event.
  Events (cast_start, spell, cast_fail, player and sensor changes) also get a line each.
  In a console window the status line updates in place; when the output goes to a file or a
  pipe, every status is a plain line.

INFRARED TIP (--ir-tip)
  The real wand has reflective tape at its tip. In the Kinect's infrared image the tape is brighter
  than anything else near the hand (it saturates the sensor), so with --ir-tip the bridge looks for
  it near the wand hand in every frame and points the wand from the hand toward it. When the tape
  appears, the wand turns to it slowly (at most 60 degrees a second, and only while the hand is
  still), then follows it. While the tape is not seen (the tip pointing straight at the sensor or
  hidden behind the hand), the wand keeps the tape's last direction relative to the arm for 1 s,
  then turns slowly back to the arm's direction. So the tape coming and going never looks like a
  stroke. A spot more than 110 degrees from the arm's direction is ignored. The tip sent to Unity
  stays 0.25 m from the hand along that direction, as without --ir-tip, so the spell templates
  still fit. Glints of glasses near the head, other bright spots in the room and stuck sensor
  pixels (learned while running) are ignored. Every 5 s a line like
    ir tip: seen 55% (5 s), wand length 0.37 m, stuck pixels 1
  says in how many of the player's frames the tape was seen, the wand length in use (measured from
  how far the tape gets from the hand, unless --wand-length fixes it) and the stuck pixels.
  run --ir-tip --record saves each frame's tip, so replay, eval and segments with --ir-tip give the
  same wand as the live run. Wrap the tape all round the last 5-10 cm of the wand and over its end.
  Without --ir-tip nothing changes.
  --ir-record (run, record) looks for the tape and saves the tips the same way, but the tips do not
  steer the wand: poses and spells are exactly those without infrared. The recording says
  ""# ir_mode=record"" (--ir-tip: ""# ir_mode=steer""); replay, eval and segments with --ir-tip let
  the recorded tips steer in both cases, so one take gives both versions.
  Before anything is recorded, run and record check that the infrared image arrives. If it cannot
  be opened, or frames come without it (45 in a row), they stop with exit code 4 and write nothing,
  so a script can repeat the take without infrared. No frame at all in the first 10 s is not blamed
  on the infrared image (the command goes on as usual).

WAND POINTING (--aim pointing, calibrate-pointing)
  Normally the game's pointer (""screen"") is the wand tip's place in a fixed box in front of the
  shoulders, not where the wand points. With --aim pointing it is where the real wand points on
  the TV: the ray through the tape at the wand's tip (seen by the infrared camera) and the hand,
  head or elbow, met with the TV, whose place the calibration found. While the tape is not seen,
  the last tape-to-arm offset is held for 0.6 s and then blends into the forearm's direction, so
  the pointer never jumps. The aim model (hand-tape, eye-tape, elbow-tape or forearm) is the one
  that fitted the calibration's dots best. Only ""screen"" changes; ""pos"", ""dir"", ""tracked"",
  ""speed"" and every spell are exactly those of --aim box. Every 5 s a line like
    aim: tape 81% hold 7% arm 12% (5 s)
  says where the pointer came from. If the infrared image cannot be opened, run --aim pointing
  goes on with the pointer from the arm (never exit code 4 for that).
  Calibrate once per setup (Kinect and TV in place) with calibrate-pointing; more rounds at
  other distances make it better for everyone.

ATTUNEMENT (run --aim pointing)
  The game can calibrate the pointing itself: the option in its title's bottom-left corner (or its C key)
  sends ""start"" to UDP port 5066, and the bridge runs the same rounds as calibrate-pointing --auto (9
  crystals a round, three rounds at least: the way you play, the arm stretched out, a step to the left;
  then a step to the right if needed; finished at 16 cm or after 4 rounds) with
  the run's own frames. After every round the calibration is saved to --pointing FILE (the file before
  is kept as .bak) and the pointer uses it at once; the files go where calibrate-pointing puts them.
  While it runs no spells are sent. Without a usable --pointing file the infrared stays on, so the
  first attunement can make one. Messages: kinect/PROTOCOL.md ""Attunement"".

SUMMARY LINE (record, run --record)
  The last line, on every way out (also after Ctrl+C, --seconds, exit code 4 or no frames):
    [summary] frames=1032 player_frames=1001 tape_seen=702 tape_looked=954 wand_length=0.37 spells=5 fizzles=1 file=C:\rec\circle.rec
  frames = frames saved in the file; player_frames = frames with the player's body; tape_looked =
  player frames in which the infrared detector looked for the tape, tape_seen = of those, the ones
  where it found it (both 0 without infrared); wand_length = the wand length in meters at the end
  (0 if unknown); spells = spell events, fizzles = cast_fail events; file = the recording as given,
  or - when no file was kept. file is always last: everything after ""file="" is the path.

KINECT MICROPHONE CHECK (run and record)
  On Windows 11 the Kinect stalls and resets every 10-15 s while Windows' audio enhancements are
  on for its microphone (""Microphone Array (Xbox NUI Sensor)""), and Windows Update can turn them
  back on. So before opening the Kinect, run and record check that setting and turn the
  enhancements off if they are on. If that fails (it may need administrator rights), they print a
  warning that says how to fix it by hand (kinect/KINECT-WIN11-NOTES.md) and start anyway.

WHAT IS SENT (details in kinect/PROTOCOL.md)
  wand        every frame while a player is present (~30 per second)
  player      when a player appears or leaves (also when the sensor stops delivering frames)
  cast_start  a gesture started; always followed by exactly one spell or cast_fail
              (a movement less than 1 s after the previous cast, one that goes back the
              way the previous cast went within 3 s (e.g. pulling the wand back after a
              thrust), or one that starts with the arm hanging, i.e. raising the wand into
              position, is only announced if it is a spell, together with the spell)
  spell       a gesture was recognized (thrust=bolt, circle=shield, zigzag=lightning,
              swipe_up=levitate). A movement that is no spell is also tried joined with
              the movements right before it (less than 0.4 s apart), so a zigzag drawn
              with a short stop at each corner still counts.
  cast_fail   the gesture was not recognized, or tracking was lost during it
  status      once per second, always
  The sensor counts as unavailable after 1 s without frames (0.2 s when the Kinect itself
  reports that it is unavailable). A player who disappears for less than 0.5 s is kept, and
  nobody else can take over meanwhile. A new player must stand 0.8-3.5 m from the sensor, at
  most 1 m to the side, with the body size of a real person, for 0.5 s (this keeps out the
  Kinect's phantom bodies). A player who is out of the play area (farther than 3.8 m, or more
  than 1.3 m to the side) for more than 1.5 s loses the wand, so someone else can take over.

EXAMPLES
  WandBridge                                          live, to Unity on this PC
  WandBridge run --host 192.168.1.20 --verbose        live, to Unity on another PC
  WandBridge run --ir-tip                             live, wand direction from the infrared tape
  WandBridge run --ir-tip --record recordings\session_ir.rec
  WandBridge replay recordings\session_ir.rec --ir-tip
  WandBridge record recordings\circle_01.rec --seconds 30
  WandBridge record p01\thrust-hip.rec --seconds 35 --ir-record --skip-mic-check --label thrust
             --meta ""person=p01;take=thrust-hip;gesture=thrust;variant=hip;hand=right;session=class-20261127""
  WandBridge synth recordings\synth_circle.rec circle --seed 7 --repeat 5
  WandBridge replay recordings\synth_circle.rec --loop --verbose
  WandBridge train templates.txt recordings\circle_01.rec recordings\zigzag_01.rec
  WandBridge eval recordings\*.rec --templates templates.txt
  WandBridge eval recordings\*.rec --classifier templates the templates without the veto
  WandBridge eval recordings\*.rec --classifier ml        the trained model instead of templates
  WandBridge segments recordings\*.rec --out strokes.jsonl
  WandBridge listen --seconds 10                      (in a 2nd window, then replay something)
  WandBridge calibrate-pointing                       the pointing calibration on the TV
  WandBridge run --aim pointing                       the pointer = where the wand points
  WandBridge run --aim pointing --pointing D:\cal\pointing.txt --record play.rec
  WandBridge run --aim pointing --demo-aimer          no Kinect: the demo player (a video of the attunement)
  WandBridge pointing-fit C:\kinect\class\recordings\pointing-20261129\p*\*.samples.tsv --out pointing.txt

EXIT CODES
  0 ok, 1 error (file, sensor, network), 2 bad command line, 3 eval found a mismatch,
  4 run/record with --ir-tip or --ir-record, calibrate-pointing: the infrared image could not be
  opened or does not arrive; nothing was recorded (repeat without infrared).
  calibrate-pointing: 0 = a calibration was saved, 1 = none was.
";
    }
}
