#!/usr/bin/env bash
# Cuts the five static Manrope weights WPF needs from the Mac's variable Manrope[wght].ttf.
#
# WPF cannot draw variable fonts: given the variable file it renders every weight from the default
# ExtraLight outlines and fakes bold, so the Windows screens would never match the Mac. The static
# instances are build outputs under the App's obj/ (Movez.App.csproj runs this before each build
# when they are missing or stale) and are never committed, so the Mac font stays the only source.
set -euo pipefail

root="$(cd "$(dirname "${BASH_SOURCE[0]}")/../.." && pwd)"
source_font="$root/Sources/movez/Resources/Fonts/Manrope[wght].ttf"
out="$root/windows/src/Movez.App/obj/fonts"
venv="$root/windows/.venv"

# Under Git Bash on Windows (CI) the paths above are MSYS paths such as /d/a/movez, which the
# native Windows Python cannot open, so they are handed to it in Windows form instead.
if command -v cygpath >/dev/null 2>&1; then
  source_font="$(cygpath -m "$source_font")"
  out="$(cygpath -m "$out")"
fi

# The venv keeps fontTools out of the system Python. Windows CI runners name the interpreter
# `python` and put venv executables under Scripts/ rather than bin/.
python=python3
command -v "$python" >/dev/null 2>&1 || python=python
if [ ! -d "$venv" ]; then
  "$python" -m venv "$venv"
fi
if [ -x "$venv/bin/python" ]; then
  venv_python="$venv/bin/python"
else
  venv_python="$venv/Scripts/python.exe"
fi
# fontTools is pinned to one exact version because its output is embedded in Movez.exe, so an
# unreviewed release must never reach the build. A venv holding any other version is reinstalled.
fonttools_version=4.69.1
if ! "$venv_python" -c "import fontTools, sys; sys.exit(fontTools.version != '$fonttools_version')" >/dev/null 2>&1; then
  "$venv_python" -m pip install --quiet --disable-pip-version-check "fonttools==$fonttools_version"
fi

mkdir -p "$out"
for pair in 400:Regular 500:Medium 600:SemiBold 700:Bold 800:ExtraBold; do
  weight="${pair%%:*}"
  name="${pair##*:}"
  "$venv_python" -m fontTools.varLib.instancer "$source_font" "wght=$weight" \
    --update-name-table --quiet -o "$out/Manrope-$name.ttf"
done
echo "gen-fonts: wrote Manrope 400-800 to $out"
