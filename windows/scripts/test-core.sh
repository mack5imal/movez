#!/usr/bin/env bash
# Runs the platform-neutral core tests, the ones that hold the port to the Swift reference, on
# this machine. The WPF tests need Windows and run only in CI, so this names the core test project
# rather than the solution.
#
# Usage: bash windows/scripts/test-core.sh [xunit-filter]
#   e.g. bash windows/scripts/test-core.sh 'FullyQualifiedName~LibraryTests'
set -uo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
dotnet="$HOME/.dotnet/dotnet"
[ -x "$dotnet" ] || dotnet=dotnet

cd "$root"
"$dotnet" test windows/tests/Movez.Core.Tests -c Release -nologo \
  --logger "console;verbosity=normal" ${1:+--filter "$1"}
