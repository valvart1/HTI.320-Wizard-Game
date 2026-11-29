@echo off
rem The NEW Wizard Game (builds\WandArena-next) after two questions: the game (the whole story with the short or
rem the classic dragon fight, or a short Act I test) and the wand tracking (arm only, or the tape tip steers).
rem The play is recorded. For a shortcut put the choices after it:  "Wizard Game (choose).cmd" story tip
rem Words: story classic short, then arm tip. "Start Wizard Game.cmd" next to this file is not changed.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0game-options.ps1" %*
if errorlevel 1 pause
exit /b 0
