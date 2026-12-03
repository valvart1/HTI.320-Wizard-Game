# Guided Kinect recording session (runs in its own visible console on the Kinect laptop).
# Records raw Kinect data for tuning: empty room, natural movement, and each spell.
# Output: C:\kinect\recordings\real\<name>_<time>.rec  (labels come from the file name prefix)
$host.UI.RawUI.WindowTitle = 'Kinect recording'
$bridge = 'C:\Users\Magnus\Desktop\wizard_game\builds\WandBridge\WandBridge.exe'
$outDir = 'C:\kinect\recordings\real'
New-Item -ItemType Directory -Force $outDir | Out-Null
$stamp = Get-Date -Format 'HHmmss'
$steps = @(
    @{ Name = 'empty';    Secs = 15; Text = 'STEP OUT of the Kinect''s view. Nobody in front of it. (empty room)' },
    @{ Name = 'idle';     Secs = 30; Text = 'Stand 2 m in front. Move NATURALLY, NO spells: talk, lower and raise your arm, scratch your head, turn a bit.' },
    @{ Name = 'thrust';   Secs = 30; Text = 'THRUST x6: quick stab toward the screen. Hold still ~2 s between each.' },
    @{ Name = 'circle';   Secs = 35; Text = 'CIRCLE x6: one full circle in the air, facing the screen (~40 cm). Hold still ~2 s between each.' },
    @{ Name = 'zigzag';   Secs = 35; Text = 'ZIGZAG x6: left-right-left-right going DOWN, no pauses at the corners. Hold still ~2 s between each.' },
    @{ Name = 'swipe_up'; Secs = 30; Text = 'SWIPE UP x6: one quick sweep upward (~40 cm). Hold still ~2 s between each.' }
)
$n = 0
foreach ($s in $steps) {
    $n++
    Clear-Host
    Write-Host ''
    Write-Host "  KINECT RECORDING  -  step $n of $($steps.Count)" -ForegroundColor Cyan
    Write-Host ''
    Write-Host "  $($s.Text)" -ForegroundColor Yellow
    Write-Host ''
    Write-Host "  Recording lasts $($s.Secs) seconds. Use your RIGHT hand." -ForegroundColor Gray
    Write-Host ''
    $answer = Read-Host '  Press ENTER when you are in position (type s + ENTER to skip)'
    if ($answer -eq 's') { continue }
    foreach ($c in 3, 2, 1) { Write-Host "  $c..." -ForegroundColor White; [console]::Beep(800, 150); Start-Sleep -Milliseconds 850 }
    [console]::Beep(1200, 300)
    Write-Host '  RECORDING - go!' -ForegroundColor Green
    $file = Join-Path $outDir "$($s.Name)_$stamp.rec"
    & $bridge record $file --label $s.Name --seconds $s.Secs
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
