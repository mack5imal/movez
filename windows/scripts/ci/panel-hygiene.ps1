# The workflow's panel-hygiene step: runs `Movez.exe --panel-hygiene`, which puts a target window
# (a second Movez.exe process) in front and shows the heads-up, micro-break and toast panels, and a
# toast over a shown break overlay, checking after each that the foreground window did not change,
# that the panel is still non-activating and placed where the Mac places it, and that a real click
# on its button reaches the button without activating the panel. It prints the harness's report;
# the step fails unless the harness exits 0. Runs on the x64 job only: a process on windows-11-arm
# cannot take the foreground.
$ErrorActionPreference = 'Stop'

New-Item -ItemType Directory -Force -Path build/windows-results/hygiene | Out-Null
$results = (Resolve-Path build/windows-results/hygiene).Path
$log = Join-Path $results 'panel-hygiene.log'
$err = Join-Path $results 'panel-hygiene.err'
$report = Join-Path $results 'panel-hygiene.txt'
$targetLog = Join-Path $results 'panel-target.log'
if (Test-Path $targetLog) { Remove-Item $targetLog }

$exe = 'windows/src/Movez.App/bin/Release/net10.0-windows/Movez.exe'
# The target the harness types at: a second Movez.exe that records every key it receives. The step
# starts it, so app code never starts a process.
$target = Start-Process -FilePath $exe -ArgumentList '--hygiene-target', '--out', "`"$targetLog`"" -PassThru
$p = Start-Process -FilePath $exe -ArgumentList '--panel-hygiene', '--out', "`"$report`"", '--target-log', "`"$targetLog`"" -PassThru -NoNewWindow `
  -RedirectStandardOutput $log -RedirectStandardError $err
# Reading the handle now keeps ExitCode readable once the process has exited.
$null = $p.Handle
if (-not $p.WaitForExit(180000)) {
  $p.Kill($true)
  throw 'panel-hygiene: the harness did not finish within three minutes'
}
if (-not $target.HasExited) { Stop-Process -Id $target.Id -Force -ErrorAction SilentlyContinue }

Write-Host 'panel-hygiene: Movez.exe --panel-hygiene'
Get-Content $log
if ((Get-Item $err).Length -gt 0) { Get-Content $err }
Write-Host "panel-hygiene: the target's own record ($targetLog)"
if (Test-Path $targetLog) { Get-Content $targetLog } else { Write-Host '(none)' }

if ($p.ExitCode -ne 0) { throw "panel-hygiene: the harness exited $($p.ExitCode)" }
if (-not (Select-String -Path $log -Pattern '^panel hygiene ok$' -Quiet)) { throw 'panel-hygiene: the log does not say "panel hygiene ok"' }
Write-Host 'panel-hygiene: pass'
