#!/bin/bash
# Build/test kinect/src on the Kinect laptop (this Mac has no .NET SDK).
# Usage:  kinect/tools/remote-build.sh <workspace> <dotnet arguments...>
#   <workspace>  your own scratch folder name on the laptop (C:\kinect\build\<workspace>); use a
#                different one per parallel worker so builds never collide.
# Example: kinect/tools/remote-build.sh gestures test Wand.Gestures.Tests
# The whole kinect/src folder is copied fresh each time (stale files never linger), then
# "dotnet <arguments>" runs inside C:\kinect\build\<workspace>\src. Exit code = dotnet's.
set -euo pipefail
kinect_dir="$(cd "$(dirname "$0")/.." && pwd)"
ws="$1"; shift
remote="C:/kinect/build/$ws"
ssh -o BatchMode=yes kinect-laptop "if (Test-Path '$remote/src') { Remove-Item -Recurse -Force '$remote/src' }; New-Item -ItemType Directory -Force '$remote' | Out-Null"
scp -q -r -o BatchMode=yes "$kinect_dir/src" "kinect-laptop:$remote/"
ssh -o BatchMode=yes kinect-laptop "Set-Location '$remote/src'; \$env:DOTNET_NOLOGO='1'; \$env:DOTNET_CLI_TELEMETRY_OPTOUT='1'; & 'C:/Program Files/dotnet/dotnet.exe' $*; exit \$LASTEXITCODE" 2>&1 | tr -d '\r'
exit "${PIPESTATUS[0]}"
