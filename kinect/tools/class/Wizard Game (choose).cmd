@echo off
rem The NEW Wizard Game (builds\WandArena-next) after two questions: the game (the whole story with the short dragon
rem fight of 7 spells or the classic long fight of 16) and the wand tracking (arm only, the tape tip steers the wand,
rem or wand pointing: the pointer goes where the wand points). The play is recorded.
rem For a shortcut put the choices after it:  "Wizard Game (choose).cmd" short point
rem Words: short classic, then arm tip point. Wand pointing needs "Calibrate Wand Pointing.cmd" once (offered if not).
rem "Start Wizard Game.cmd" next to this file is not changed.
powershell -NoProfile -ExecutionPolicy Bypass -File "%~dp0game-options.ps1" %*
if errorlevel 1 pause
exit /b 0
