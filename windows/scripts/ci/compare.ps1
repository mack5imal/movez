# The workflow's compare step (S5): holds every surface the Mac rendered against the Windows render
# of the same name with windows/tools/Movez.Compare, which writes report.json, sheet.png and a
# heatmap per surface into build/compare/ for upload. It fails when any surface is missing, differs
# in size or scores under the bar; the step is allowed to fail so the rest of the run still reports.
$ErrorActionPreference = 'Stop'

$compare = 'windows/tools/Movez.Compare/bin/Release/net10.0/Movez.Compare.dll'
if (-not (Test-Path $compare)) { throw "compare: $compare is missing (did the build fail?)" }
if (-not (Test-Path 'mac-snapshots')) { throw 'compare: the mac-snapshots artifact was not downloaded' }
if (-not (Test-Path 'win-snapshots')) { New-Item -ItemType Directory -Force -Path 'win-snapshots' | Out-Null }

dotnet $compare --mac mac-snapshots --win win-snapshots --out build/compare
$code = $LASTEXITCODE
if ($code -ne 0) { throw "compare: Movez.Compare exited $code" }
