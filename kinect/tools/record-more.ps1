# Guided Kinect recording session 2 (more data). Runs in its own visible console on the Kinect laptop.
# Uses a renamed copy of the bridge (C:\kinect\recorder\KinectRecorder.exe) so tools that stop
# "WandBridge" processes cannot interrupt a take.
# Output: C:\kinect\recordings\real\<name>_<time>.rec  (labels come from the file name prefix)
$host.UI.RawUI.WindowTitle = 'Kinect recording (session 2)'
$rec = 'C:\kinect\recorder\KinectRecorder.exe'
$outDir = 'C:\kinect\recordings\real'
New-Item -ItemType Directory -Force $outDir | Out-Null
$stamp = Get-Date -Format 'HHmmss'
$steps = @(
    @{ Name = 'empty';    Secs = 15; Delay = 8; Text = 'Press ENTER, then WALK OUT of the Kinect''s view. Recording starts after 8 s, with nobody in front.' },
    @{ Name = 'raise';    Secs = 45; Delay = 0; Text = 'ARM RAISES x8: let your arm hang, then raise the hand to in front of your chest (ready position). Lower it again. Slow and natural.' },
    @{ Name = 'thrust';   Secs = 55; Delay = 0; Text = 'THRUST x10: wand in front of the chest, quick stab toward the screen. Hold still ~2 s between each.' },
    @{ Name = 'circle';   Secs = 60; Delay = 0; Text = 'CIRCLE x10: one full circle in the air facing the screen (~40 cm). Vary direction and size a little. Hold still ~2 s between each.' },
    @{ Name = 'zigzag';   Secs = 60; Delay = 0; Text = 'ZIGZAG x10: left-right-left-right going DOWN, no pauses at the corners. Hold still ~2 s between each.' },
    @{ Name = 'swipe_up'; Secs = 55; Delay = 0; Text = 'SWIPE UP x10: from in front of the chest, one quick sweep upward (~40 cm). Hold still ~2 s between each.' },
    @{ Name = 'idle';     Secs = 30; Delay = 0; Text = 'NO SPELLS: move naturally - talk, gesture, scratch your head, step a little, lower and raise the arm.' }
)
$n = 0
foreach ($s in $steps) {
    $n++
    Clear-Host
    Write-Host ''
    Write-Host "  KINECT RECORDING (session 2)  -  step $n of $($steps.Count)" -ForegroundColor Cyan
    Write-Host ''
    Write-Host "  $($s.Text)" -ForegroundColor Yellow
    Write-Host ''
    Write-Host "  Recording lasts $($s.Secs) seconds. Use your RIGHT hand. Stand about 2 m from the Kinect." -ForegroundColor Gray
    Write-Host ''
    $answer = Read-Host '  Press ENTER when ready (type s + ENTER to skip)'
    if ($answer -eq 's') { continue }
    if ($s.Delay -gt 0) {
        for ($i = $s.Delay; $i -gt 3; $i--) { Write-Host "  starting in $i s - leave the view now" -ForegroundColor White; Start-Sleep 1 }
    }
    foreach ($c in 3, 2, 1) { Write-Host "  $c..." -ForegroundColor White; [console]::Beep(800, 150); Start-Sleep -Milliseconds 850 }
    [console]::Beep(1200, 300)
    Write-Host '  RECORDING - go!' -ForegroundColor Green
    $file = Join-Path $outDir "$($s.Name)_$stamp.rec"
    & $rec record $file --label $s.Name --seconds $s.Secs --skip-mic-check 2>$null
    if ($LASTEXITCODE -eq 2) { & $rec record $file --label $s.Name --seconds $s.Secs }   # older build without --skip-mic-check
    [console]::Beep(600, 400)
    Write-Host "  Saved $file" -ForegroundColor Green
    Start-Sleep 2
}
Clear-Host
Write-Host ''
Write-Host '  ALL DONE - thank you! Tell Claude the recording is finished.' -ForegroundColor Green
Write-Host ''
Get-ChildItem $outDir -Filter "*_$stamp.rec" | ForEach-Object { "  {0,-28} {1,8:N0} KB" -f $_.Name, ($_.Length / 1KB) }
Write-Host ''
Read-Host '  Press ENTER to close this window'
