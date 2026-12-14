# The workflow's render step: proves the published single-file exe draws in Manrope, then renders
# every built surface offscreen into win-snapshots/ for the comparison with the Mac's snapshots.
#
# The font check runs from the published exe because the fonts are pack resources inside it, and a
# broken reference falls back to another font without any error; the test host cannot see that.
# Movez.exe is a GUI exe, so Start-Process waits for it and collects what it prints.
$ErrorActionPreference = 'Stop'

$exe = 'windows/dist/win-x64/Movez.exe'
if (-not (Test-Path $exe)) {
  Write-Host 'render: the published exe is missing (did publish fail?); using the build output'
  $exe = 'windows/src/Movez.App/bin/Release/net10.0-windows/Movez.exe'
}
Write-Host "render: using $exe"

New-Item -ItemType Directory -Force -Path build/windows-results | Out-Null
$results = (Resolve-Path build/windows-results).Path
$snapshots = Join-Path (Get-Location).Path 'win-snapshots'
New-Item -ItemType Directory -Force -Path $snapshots | Out-Null

$font = Start-Process -FilePath $exe -ArgumentList '--font-check', '--out', "`"$results`"" -Wait -PassThru -NoNewWindow `
  -RedirectStandardOutput "$results\font-check.log" -RedirectStandardError "$results\font-check.err"
Get-Content "$results\font-check.log"
Get-Content "$results\font-check.err"
$fontExit = $font.ExitCode

$render = Start-Process -FilePath $exe -ArgumentList '--snapshot', 'all', '--out', "`"$snapshots`"" -Wait -PassThru -NoNewWindow `
  -RedirectStandardOutput "$results\render.log" -RedirectStandardError "$results\render.err"
Get-Content "$results\render.log"
Get-Content "$results\render.err"

if ($render.ExitCode -ne 0) { throw "render: --snapshot all exited $($render.ExitCode)" }
if (-not (Test-Path "$snapshots\gallery.png")) { throw 'render: no gallery.png was written' }
if ($fontExit -ne 0) { throw "render: --font-check exited $fontExit" }
Write-Host "render: $((Get-ChildItem $snapshots -Filter *.png).Count) surfaces rendered"
