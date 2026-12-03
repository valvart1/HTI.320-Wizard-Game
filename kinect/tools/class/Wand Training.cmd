@echo off
rem Wand Training: the class wand-training window (C:\kinect\class\class-gui.ps1).
rem Double-click this file on the desktop. The window shows today's people and starts the guided console
rem (C:\kinect\class\class-training.ps1) for each recording; "Wand Training (text).cmd" is the text menu alone.
rem Its own PowerShell console stays hidden;
rem conhost keeps that console a classic window, which -WindowStyle Hidden can hide (a Windows Terminal tab could not).
setlocal
set "PS1=C:\kinect\class\class-gui.ps1"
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
  start "Wand Training" "%SystemRoot%\System32\conhost.exe" "%PSEXE%" -NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File "%PS1%"
) else (
  start "Wand Training" "%PSEXE%" -NoProfile -ExecutionPolicy Bypass -STA -WindowStyle Hidden -File "%PS1%"
)
exit /b 0
