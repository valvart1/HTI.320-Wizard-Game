# Checks the class kit's laptop scripts before they are used (run by kinect/tools/class-deploy.sh over ssh).
#   *.ps1  parsed with the PowerShell parser of the PowerShell running this script (on the laptop: Windows
#          PowerShell 5.1, the one the scripts run with), and checked for non-ASCII bytes: Windows PowerShell
#          reads a script without a BOM as ANSI, so an en dash or a curly quote can turn into a quote character
#          and break the script, while the parser below (which reads the file as UTF-8) would not notice.
#   *.cmd  checked for non-ASCII bytes and for lines without CRLF (cmd.exe misreads LF-only batch files).
# Usage: powershell -NoProfile -ExecutionPolicy Bypass -File class-parsecheck.ps1 [-Folder DIR] [-Files "a.ps1;b.cmd"]
#   -Folder  every *.ps1 and *.cmd in DIR (default: this script's folder)
#   -Files   extra files, separated by ';' (wildcards allowed)
# Prints one line per file and ends with "PARSE=OK <n> files" or "PARSE=FAIL <bad> of <n> files" (exit code 0 / 1).
param(
    [string]$Folder = '',
    [string]$Files = ''
)
$ErrorActionPreference = 'Stop'

$paths = New-Object System.Collections.Generic.List[string]
if ($Folder -eq '' -and $Files -eq '') { $Folder = $PSScriptRoot }
if ($Folder -ne '') {
    if (-not (Test-Path -LiteralPath $Folder -PathType Container)) {
        Write-Output "  no such folder: $Folder"
        Write-Output 'PARSE=FAIL folder missing'
        exit 1
    }
    Get-ChildItem -LiteralPath $Folder -File | Where-Object { $_.Extension -eq '.ps1' -or $_.Extension -eq '.cmd' } |
        Sort-Object Name | ForEach-Object { $paths.Add($_.FullName) }
}
foreach ($item in ($Files -split ';')) {
    $item = $item.Trim()
    if ($item -eq '') { continue }
    $found = @(Get-ChildItem -Path $item -File -ErrorAction SilentlyContinue)
    if ($found.Count -eq 0) { Write-Output "  MISSING $item"; $paths.Add($item); continue }
    foreach ($f in $found) { if (-not $paths.Contains($f.FullName)) { $paths.Add($f.FullName) } }
}

# The line numbers (1-based) of the first few lines that contain a byte above 127, and how many lines do.
function Get-NonAsciiLines([byte[]]$bytes) {
    $lines = New-Object System.Collections.Generic.List[int]
    $line = 1
    $marked = 0
    foreach ($b in $bytes) {
        if ($b -eq 10) { $line++; continue }
        if ($b -gt 127 -and $marked -ne $line) { $lines.Add($line); $marked = $line }
    }
    return , $lines
}

$bad = 0
$checked = 0
foreach ($path in $paths) {
    $checked++
    $name = Split-Path -Leaf $path
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { Write-Output "  ERROR $name : file not found"; $bad++; continue }
    $problems = New-Object System.Collections.Generic.List[string]
    $bytes = [System.IO.File]::ReadAllBytes($path)

    # a UTF-8 BOM is fine for PowerShell (it then reads UTF-8), but the files must stay ASCII anyway
    $start = 0
    if ($bytes.Length -ge 3 -and $bytes[0] -eq 0xEF -and $bytes[1] -eq 0xBB -and $bytes[2] -eq 0xBF) { $start = 3 }
    $body = if ($start -gt 0) { $bytes[$start..($bytes.Length - 1)] } else { $bytes }
    $nonAscii = Get-NonAsciiLines $body
    if ($nonAscii.Count -gt 0) {
        $first = ($nonAscii | Select-Object -First 5) -join ', '
        $problems.Add("non-ASCII characters on $($nonAscii.Count) line(s): $first")
    }

    if ($path -like '*.cmd') {
        $lf = 0; $crlf = 0
        for ($i = 0; $i -lt $bytes.Length; $i++) {
            if ($bytes[$i] -eq 10) { $lf++; if ($i -gt 0 -and $bytes[$i - 1] -eq 13) { $crlf++ } }
        }
        if ($lf -gt $crlf) { $problems.Add("$($lf - $crlf) line(s) end in LF only (cmd.exe needs CRLF)") }
    }
    else {
        $tokens = $null
        $errors = $null
        [void][System.Management.Automation.Language.Parser]::ParseFile($path, [ref]$tokens, [ref]$errors)
        foreach ($e in $errors) {
            $problems.Add(("line {0}, column {1}: {2}" -f $e.Extent.StartLineNumber, $e.Extent.StartColumnNumber, $e.Message))
        }
    }

    $lineCount = 0
    foreach ($b in $bytes) { if ($b -eq 10) { $lineCount++ } }
    if ($problems.Count -eq 0) {
        Write-Output ("  ok    {0} ({1} lines)" -f $name, $lineCount)
    }
    else {
        $bad++
        Write-Output ("  ERROR {0}:" -f $name)
        $problems | Select-Object -First 15 | ForEach-Object { Write-Output "          $_" }
        if ($problems.Count -gt 15) { Write-Output "          ... and $($problems.Count - 15) more" }
    }
}

if ($checked -eq 0) { Write-Output 'PARSE=FAIL no files to check'; exit 1 }
if ($bad -eq 0) { Write-Output "PARSE=OK $checked files (PowerShell $($PSVersionTable.PSVersion))"; exit 0 }
Write-Output "PARSE=FAIL $bad of $checked files (PowerShell $($PSVersionTable.PSVersion))"
exit 1
