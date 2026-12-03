# Starts Microsoft's Kinect Configuration Verifier, waits for its checks, then screenshots the desktop.
param([int]$WaitSec = 60)
$exe = Join-Path $env:KINECTSDK20_DIR 'Tools\ConfigurationVerifier\KinectV2ConfigurationVerifier.exe'
if (-not (Test-Path $exe)) { $exe = 'C:\Program Files\Microsoft SDKs\Kinect\v2.0_1409\Tools\ConfigurationVerifier\KinectV2ConfigurationVerifier.exe' }
Get-Process KinectV2ConfigurationVerifier -ErrorAction SilentlyContinue | Stop-Process -Force
$p = Start-Process $exe -WorkingDirectory (Split-Path $exe) -PassThru -WindowStyle Maximized
Start-Sleep $WaitSec
& 'C:\kinect\tools\screenshot.ps1' -Path 'C:\kinect\tmp\verifier.png'
"verifier still running: $(-not $p.HasExited)"
