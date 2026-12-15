# The workflow's smoke step: the whole tray app, end to end, against a scratch data folder.
#
# 1. `Movez.exe --smoke --data-dir <dir>` launches the real shell on a 30x clock, accepts the health
#    and safety notice, forces a full break through the debug injector, lets the overlay run it to
#    the end and quits once the state is saved.
# 2. `Movez.exe --smoke-relaunch --data-dir <dir>` launches again in the same folder, checks the
#    break's history record and the resumed scheduler state, and waits as the running app.
# 3. An ordinary `Movez.exe --data-dir <dir>` is started while it waits: it must find the folder
#    claimed, ask the running one to open its flyout and exit at once, without a tray icon of its own.
#
# The step starts every process, so app code never starts one. The step log is
# windows-results/smoke/smoke.log; the step fails unless each half exits 0, the second instance
# exits 0 within 20 seconds, and the log lists every step.
$ErrorActionPreference = 'Stop'

New-Item -ItemType Directory -Force -Path build/windows-results/smoke | Out-Null
$results = (Resolve-Path build/windows-results/smoke).Path
$log = Join-Path $results 'smoke.log'
if (Test-Path $log) { Remove-Item $log }
$data = Join-Path $env:RUNNER_TEMP ('movez-smoke-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Force -Path $data | Out-Null

$exe = 'windows/src/Movez.App/bin/Release/net10.0-windows/Movez.exe'

function Start-Movez([string[]] $arguments, [string] $name) {
  $out = Join-Path $results "$name.out"
  $err = Join-Path $results "$name.err"
  $p = Start-Process -FilePath $exe -ArgumentList $arguments -PassThru -NoNewWindow `
    -RedirectStandardOutput $out -RedirectStandardError $err
  # Reading the handle now keeps ExitCode readable once the process has exited.
  $null = $p.Handle
  return $p
}

function Wait-Movez($p, [int] $milliseconds, [string] $what) {
  if (-not $p.WaitForExit($milliseconds)) {
    $p.Kill($true)
    throw "smoke: $what did not finish in time"
  }
  return $p.ExitCode
}

function Show-Output([string] $name) {
  foreach ($suffix in 'out', 'err') {
    $file = Join-Path $results "$name.$suffix"
    if ((Test-Path $file) -and (Get-Item $file).Length -gt 0) { Get-Content $file }
  }
}

$quotedData = "`"$data`""
$quotedLog = "`"$log`""

Write-Host "smoke: session in $data"
$session = Start-Movez @('--smoke', '--data-dir', $quotedData, '--out', $quotedLog) 'session'
$sessionExit = Wait-Movez $session 300000 'the session'
Show-Output 'session'
if ($sessionExit -ne 0) { throw "smoke: the session exited $sessionExit" }

Write-Host 'smoke: relaunch'
$relaunch = Start-Movez @('--smoke-relaunch', '--data-dir', $quotedData, '--out', $quotedLog) 'relaunch'
$deadline = (Get-Date).AddSeconds(120)
while (-not (Select-String -Path $log -Pattern '^smoke: waiting for a second instance$' -Quiet)) {
  if ($relaunch.HasExited) {
    Show-Output 'relaunch'
    throw "smoke: the relaunch exited $($relaunch.ExitCode) before it was ready for a second instance"
  }
  if ((Get-Date) -gt $deadline) {
    $relaunch.Kill($true)
    throw 'smoke: the relaunch was not ready for a second instance within two minutes'
  }
  Start-Sleep -Milliseconds 250
}

Write-Host 'smoke: second instance'
$second = Start-Movez @('--data-dir', $quotedData) 'second'
$secondExit = Wait-Movez $second 20000 'the second instance'
Show-Output 'second'
$relaunchExit = Wait-Movez $relaunch 60000 'the relaunch'
Show-Output 'relaunch'
# Written once the relaunch has let go of the log. The second instance's own line says it handed
# over rather than starting; it exits before making a tray icon.
$handedOver = Select-String -Path (Join-Path $results 'second.out') -Pattern 'already running' -Quiet
Add-Content -Path $log -Value "smoke: second instance exited $secondExit, handed over to the running app: $(if ($handedOver) { 'yes' } else { 'no' })"

Write-Host "smoke: step log ($log)"
Get-Content $log

if ($secondExit -ne 0) { throw "smoke: the second instance exited $secondExit" }
if ($relaunchExit -ne 0) { throw "smoke: the relaunch exited $relaunchExit" }
foreach ($line in '^smoke: notice accepted', '^smoke: break forced', '^smoke: break completed: done',
                  '^smoke: relaunch found the history record', '^smoke: relaunch resumed the snapshot',
                  '^smoke: second instance asked this one to open its flyout: flyout opened yes',
                  '^smoke: second instance exited 0, handed over to the running app: yes') {
  if (-not (Select-String -Path $log -Pattern $line -Quiet)) { throw "smoke: the log has no line matching $line" }
}
Write-Host 'smoke: pass'
