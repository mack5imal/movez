#!/usr/bin/env bash
# Installs the .NET 10 SDK into $HOME/.dotnet, where every other script in windows/scripts looks for
# it. It needs no sudo and leaves the system's own dotnet (if any) alone, so the Mac app's toolchain
# is never touched. Running it again is cheap: it stops as soon as a 10.x SDK is already there.
set -euo pipefail

DOTNET_ROOT="$HOME/.dotnet"
DOTNET="$DOTNET_ROOT/dotnet"

if [ -x "$DOTNET" ] && "$DOTNET" --list-sdks 2>/dev/null | grep -q '^10\.'; then
  echo "dotnet: a 10.x SDK is already installed in $DOTNET_ROOT"
  "$DOTNET" --list-sdks | grep '^10\.'
  exit 0
fi

work="$(mktemp -d)"
trap 'rm -rf "$work"' EXIT

curl -fsSL https://dot.net/v1/dotnet-install.sh -o "$work/dotnet-install.sh"
bash "$work/dotnet-install.sh" --channel 10.0 --install-dir "$DOTNET_ROOT" --no-path

"$DOTNET" --list-sdks | grep '^10\.'
