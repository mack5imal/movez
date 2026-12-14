#!/usr/bin/env bash
# Publishes Movez.exe for x64 and Arm64 PCs as self-contained single files under windows/dist/, then
# checks each one is a real Windows GUI exe for its architecture.
#
# ReadyToRun cannot target Windows from a Mac and WPF does not support trimming, so both are off;
# the native WPF DLLs are packed inside the exe so the result really is one file.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
dotnet="$HOME/.dotnet/dotnet"
[ -x "$dotnet" ] || dotnet=dotnet
python=python3
command -v "$python" >/dev/null 2>&1 || python=python

cd "$root"
for arch in x64 arm64; do
  rid="win-$arch"
  rm -rf "windows/dist/$rid"
  "$dotnet" publish windows/src/Movez.App -c Release -r "$rid" --self-contained -nologo \
    -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true \
    -p:PublishReadyToRun=false -p:PublishTrimmed=false \
    -o "windows/dist/$rid"
done

for arch in x64 arm64; do
  "$python" -I windows/scripts/check-pe.py "windows/dist/win-$arch/Movez.exe" "$arch"
done
