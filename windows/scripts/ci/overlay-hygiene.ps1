# The workflow's overlay-hygiene step: runs `Movez.exe --overlay-hygiene`, which puts a target
# window (a second Movez.exe process that records every key it receives) in front, shows the break
# overlay on every display, types 20 keys with SendInput and checks that the target received none,
# that an overlay window is on top of every display, and that dismissing the break removes the
# keyboard hook and clears the display-awake request. It prints the harness's report; the step
# fails unless the harness exits 0 and reports `target received 0 keys`. Runs on the x64 job only:
# a process on windows-11-arm cannot take the foreground.
$ErrorActionPreference = 'Stop'

New-Item -ItemType Directory -Force -Path build/windows-results/hygiene | Out-Null
$results = (Resolve-Path build/windows-results/hygiene).Path
$log = Join-Path $results 'overlay-hygiene.log'
$err = Join-Path $results 'overlay-hygiene.err'
$report = Join-Path $results 'overlay-hygiene.txt'
$targetLog = Join-Path $results 'overlay-target.log'
if (Test-Path $targetLog) { Remove-Item $targetLog }

$exe = 'windows/src/Movez.App/bin/Release/net10.0-windows/Movez.exe'
# The target the harness types at: a second Movez.exe that records every key it receives. The step
# starts it, so app code never starts a process.
$target = Start-Process -FilePath $exe -ArgumentList '--hygiene-target', '--out', "`"$targetLog`"" -PassThru
$p = Start-Process -FilePath $exe -ArgumentList '--overlay-hygiene', '--out', "`"$report`"", '--target-log', "`"$targetLog`"" -PassThru -NoNewWindow `
  -RedirectStandardOutput $log -RedirectStandardError $err
# Reading the handle now keeps ExitCode readable once the process has exited.
$null = $p.Handle
# Every wait inside the harness is bounded; this bounds the whole run as well.
if (-not $p.WaitForExit(180000)) {
  $p.Kill($true)
  throw 'overlay-hygiene: the harness did not finish within three minutes'
}
if (-not $target.HasExited) { Stop-Process -Id $target.Id -Force -ErrorAction SilentlyContinue }

Write-Host 'overlay-hygiene: Movez.exe --overlay-hygiene'
Get-Content $log
if ((Get-Item $err).Length -gt 0) { Get-Content $err }
Write-Host "overlay-hygiene: the target's own record ($targetLog)"
if (Test-Path $targetLog) { Get-Content $targetLog } else { Write-Host '(none)' }

if ($p.ExitCode -ne 0) { throw "overlay-hygiene: the harness exited $($p.ExitCode)" }
if (-not (Select-String -Path $log -Pattern '^target received 0 keys$' -Quiet)) { throw 'overlay-hygiene: the log does not say "target received 0 keys"' }
if (-not (Select-String -Path $log -Pattern '^overlay became foreground: (yes|no)$' -Quiet)) { throw 'overlay-hygiene: the log does not say whether the overlay became foreground' }
Write-Host 'overlay-hygiene: pass'
