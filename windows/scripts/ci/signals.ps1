# The workflow's signals step: runs the Windows signal readers' tests (Movez.App.Tests.Signals)
# against the real registry, process table and window messages, prints their narration (the fake
# microphone record and fake recorder deferring a due break, then the break playing once each
# clears), then runs `Movez.exe --probe-signals` so the step log shows what every reader sees on
# the runner. The tests write only under HKCU\Software\Movez.Tests and delete it afterwards.
$ErrorActionPreference = 'Stop'

New-Item -ItemType Directory -Force -Path build/windows-results/signals | Out-Null
$results = (Resolve-Path build/windows-results/signals).Path
$narration = Join-Path $results 'signals-narration.log'
if (Test-Path $narration) { Remove-Item $narration }
$env:MOVEZ_SIGNALS_LOG = $narration

dotnet test windows/tests/Movez.App.Tests -c Release --no-build `
  --filter 'FullyQualifiedName~Movez.App.Tests.Signals' `
  --logger 'trx;LogFileName=signals.trx' --logger 'console;verbosity=normal' `
  --results-directory build/windows-results/trx
$testExit = $LASTEXITCODE

Write-Host 'signals: narration'
if (Test-Path $narration) { Get-Content $narration } else { Write-Host 'signals: the tests wrote no narration' }

$exe = 'windows/src/Movez.App/bin/Release/net10.0-windows/Movez.exe'
$probe = Start-Process -FilePath $exe -ArgumentList '--probe-signals' -Wait -PassThru -NoNewWindow `
  -RedirectStandardOutput "$results\probe-signals.log" -RedirectStandardError "$results\probe-signals.err"
Write-Host 'signals: Movez.exe --probe-signals'
Get-Content "$results\probe-signals.log"
Get-Content "$results\probe-signals.err"

if ($testExit -ne 0) { throw "signals: the signal tests failed (dotnet test exited $testExit)" }
if ($probe.ExitCode -ne 0) { throw "signals: --probe-signals exited $($probe.ExitCode)" }
if (-not (Select-String -Path "$results\probe-signals.log" -Pattern '^probe ok' -Quiet)) { throw 'signals: the probe never printed "probe ok"' }
Write-Host 'signals: pass'
