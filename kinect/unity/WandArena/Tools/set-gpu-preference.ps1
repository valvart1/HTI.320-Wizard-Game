# Tells Windows to run WandArena.exe on the high-performance (NVIDIA) GPU of an Optimus laptop.
# Run once per user account on the machine that shows the game; Tools/capture-arena.ps1 does the same.
# Usage: powershell -ExecutionPolicy Bypass -File set-gpu-preference.ps1 [-Exe C:\path\WandArena.exe]
param([string]$Exe = 'C:\Users\Magnus\Desktop\wizard_game\builds\WandArena\WandArena.exe')
$key = 'HKCU:\Software\Microsoft\DirectX\UserGpuPreferences'
if (-not (Test-Path $key)) { New-Item -Path $key -Force | Out-Null }
Set-ItemProperty -Path $key -Name $Exe -Value 'GpuPreference=2;'
"GPU preference set for $Exe (2 = high performance). Check Player.log: '[WandArena] Started: ... GPU NVIDIA ...'"
