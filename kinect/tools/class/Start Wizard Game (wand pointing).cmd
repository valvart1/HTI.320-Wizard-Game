@echo off
rem The NEW Wizard Game with no questions: the whole story with the short dragon fight (7 spells) and wand pointing
rem (the pointer goes where the wand points; the attunement is in the title, bottom left, or the C key). The same as
rem "Wizard Game (choose).cmd" short point. Put it on the Desktop: it starts the game in the wizard_game folder there.
powershell -NoProfile -ExecutionPolicy Bypass -File "%USERPROFILE%\Desktop\wizard_game\game-options.ps1" short point
if errorlevel 1 pause
exit /b 0
