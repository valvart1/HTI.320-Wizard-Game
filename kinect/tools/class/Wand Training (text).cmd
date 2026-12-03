@echo off
rem Wand Training (text): the guided recording console for the class (C:\kinect\class\class-training.ps1),
rem the text menu without the window ("Wand Training.cmd" opens the window).
rem Double-click this file on the desktop. It opens the console in a classic console window (conhost),
rem where the console can use a big font; without conhost.exe it opens in the default terminal.
setlocal
set "PS1=C:\kinect\class\class-training.ps1"
if not exist "%PS1%" (
  echo.
  echo   Wand Training is not installed on this computer: %PS1% is missing.
  echo.
  pause
  exit /b 1
)
set "PSEXE=%SystemRoot%\System32\WindowsPowerShell\v1.0\powershell.exe"
if not exist "%PSEXE%" set "PSEXE=powershell.exe"
if exist "%SystemRoot%\System32\conhost.exe" (
  start "Wand Training" "%SystemRoot%\System32\conhost.exe" "%PSEXE%" -NoProfile -ExecutionPolicy Bypass -File "%PS1%"
) else (
  start "Wand Training" "%PSEXE%" -NoProfile -ExecutionPolicy Bypass -File "%PS1%"
)
exit /b 0
