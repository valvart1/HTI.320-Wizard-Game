# Runs a program inside the logged-in user's desktop session (where the Kinect service lives)
# from an SSH session, waits for it, prints its output and exit code.
# Usage: run-in-desktop.ps1 -Exe C:\path\app.exe [-Arguments "a b"] [-TimeoutSec 120]
param(
    [Parameter(Mandatory = $true)][string]$Exe,
    [string]$Arguments = '',
    [int]$TimeoutSec = 120
)
$id = [guid]::NewGuid().ToString('N').Substring(0, 8)
$name = "KinectDesk-$id"
$out = "C:\kinect\tmp\desk-$id.log"
$action = New-ScheduledTaskAction -Execute 'cmd.exe' -Argument "/c `"`"$Exe`" $Arguments > `"$out`" 2>&1`""
$principal = New-ScheduledTaskPrincipal -UserId "$env:USERDOMAIN\$env:USERNAME" -LogonType Interactive -RunLevel Limited
# Task Scheduler refuses to start tasks on battery by default; the laptop must work unplugged too.
$settings = New-ScheduledTaskSettingsSet -AllowStartIfOnBatteries -DontStopIfGoingOnBatteries -ExecutionTimeLimit (New-TimeSpan -Hours 2)
Register-ScheduledTask -TaskName $name -Action $action -Principal $principal -Settings $settings -Force | Out-Null
Start-ScheduledTask -TaskName $name
$deadline = (Get-Date).AddSeconds($TimeoutSec)
do {
    Start-Sleep -Milliseconds 500
    $code = (Get-ScheduledTaskInfo -TaskName $name).LastTaskResult
} while (($code -eq 267009 -or $code -eq 267011) -and (Get-Date) -lt $deadline)   # 0x41301 running, 0x41303 not yet run
if ($code -eq 267009 -or $code -eq 267011) { Stop-ScheduledTask -TaskName $name; "TIMEOUT after $TimeoutSec s" }
if (Test-Path $out) { Get-Content $out; Remove-Item $out }
"exit code: $code"
Unregister-ScheduledTask -TaskName $name -Confirm:$false
