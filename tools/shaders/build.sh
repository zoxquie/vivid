#!/usr/bin/env bash
# Rebuilds assets/shaders.bin. Needs Windows (or Wine) and Microsoft's d3dcompiler_47.dll next to the tool:
#   D3DCOMPILER=/path/to/d3dcompiler_47.dll bash tools/shaders/build.sh
set -euo pipefail
cd "$(dirname "$0")/../.."
REF=${REF:-/usr/lib/mono/4.8-api}
CSC=${CSC:-"dotnet $( (ls -d /usr/lib/dotnet/sdk/*/Roslyn/bincore/csc.dll 2>/dev/null || true) | sort -V | tail -1)"}
T=$(mktemp -d); trap 'rm -rf "$T"' EXIT
$CSC -nologo -noconfig -nostdlib -langversion:latest -platform:x64 -target:exe -out:"$T/Compile.exe" -r:$REF/mscorlib.dll -r:$REF/System.dll -r:$REF/System.Core.dll tools/shaders/Compile.cs
cp "$D3DCOMPILER" "$T/d3dcompiler_47.dll"
RUN=""; [ "$(uname -s)" = Linux ] && RUN=wine
WINEDLLOVERRIDES="d3dcompiler_47=n" $RUN "$T/Compile.exe" assets/shaders/backdrops.hlsl assets/shaders.bin
