@echo off
rem Calibrate Wand Pointing: finds where the TV is, so that with wand tracking 3 in "Wizard Game (choose).cmd" the
rem pointer goes where the real wand points. A full-screen window on the TV shows dots one at a time: stand about 2 m
rem from the TV, point the wand at each dot and hold it still. After a round: ENTER = another round from another
rem distance, T = test mode, ESC = finish. A running game and bridge are closed first.
rem It runs builds\WandBridge-ir\WandBridge.exe calibrate-pointing --out C:\kinect\pointing\pointing.txt
rem --dir C:\kinect\class\recordings\pointing-YYYYMMDD (game-options.ps1 -Calibrate). On an error this window stays open.
setlocal
if not exist "%~dp0game-options.ps1" (
  echo.
  echo   The game chooser is not installed in this folder: game-options.ps1 is missing.
  echo   Install it with kinect/tools/class-game.sh on the Mac.
  echo.
  pause
  exit /b 1
)
set "PSEXE=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
if not exist "%PSEXE%" set "PSEXE=powershell.exe"
"%PSEXE%" -NoProfile -ExecutionPolicy Bypass -File "%~dp0game-options.ps1" -Calibrate %*
if errorlevel 1 pause
exit /b 0
