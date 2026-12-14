#!/usr/bin/env bash
# Builds the whole Windows solution, the WPF projects included, with warnings as errors. It runs on
# the Mac as well as on Windows; the exit code is dotnet's own.
set -uo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
dotnet="$HOME/.dotnet/dotnet"
[ -x "$dotnet" ] || dotnet=dotnet

cd "$root"
"$dotnet" build windows/Movez.sln -c Release -warnaserror -nologo
