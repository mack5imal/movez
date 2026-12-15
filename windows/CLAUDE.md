# windows/CLAUDE.md

Guidance for the Windows app. The root `CLAUDE.md` loads alongside this file: its first half (sources
of truth, DECISIONS, parity, conventions) binds this app too, and its second half describes the Mac
app this one ports.

## Status

In progress. The stack is C# on .NET 10 with WPF (DECISIONS 90), built, tested and published from
the Mac with the .NET 10 SDK in `$HOME/.dotnet`; only the WPF tests and the app itself need Windows.
Every Swift test has its C# port (`parity/swift-test-map.json`), the shared fixtures pass, and the
whole app runs end to end in Windows CI. What CI cannot prove (a real call, two monitors, display
scaling, SmartScreen and the rest) is the numbered list in `TEST-CHECKLIST.md`, whose first section,
Known defects, lists every CI check that is still red, with its run.

```
windows/Movez.sln
windows/src/Movez.Core/          net10.0: everything platform-neutral, folders mirroring Sources/movez/
windows/src/Movez.App/           net10.0-windows WPF shell, assembly Movez, produces Movez.exe
windows/tests/Movez.Core.Tests/  net10.0 xUnit, runs on the Mac
windows/tests/Movez.App.Tests/   net10.0-windows xUnit, builds on the Mac, runs only on Windows
windows/tools/Movez.Compare/     net10.0 console: S5's screen comparer (SSIM against the Mac's snapshots)
windows/scripts/                 every command below
windows/parity/                  swift-test-map.json and the text calibration record
windows/TEST-CHECKLIST.md        known defects, how to run the exe, and the checks only a person can do
```

Both libraries and `HEALTH_AND_SAFETY.md` are embedded into `Movez.Core` from the repo root and
read through `MovezResources` (the port of `MovezBundle`). WPF cannot draw variable fonts, so the
App's build cuts static Manrope 400–800 instances into `src/Movez.App/obj/fonts/`; they are never
committed. `Movez.ico` is drawn by `scripts/gen-icon.py`.

## Commands

```sh
bash windows/scripts/install-dotnet.sh   # .NET 10 SDK into $HOME/.dotnet (no sudo; skips if present)
bash windows/scripts/build.sh            # build the whole solution, warnings as errors
bash windows/scripts/test-core.sh        # run Movez.Core.Tests on this machine
bash windows/scripts/publish.sh          # self-contained single-file Movez.exe for win-x64 and win-arm64 in windows/dist/, then check-pe.py on each
bash windows/scripts/gen-fonts.sh        # cut the Manrope instances (the build runs it when they are missing or stale)
python3 -I windows/scripts/check-pe.py <exe> <x64|arm64>       # machine, GUI subsystem, version resource
python3 -I windows/scripts/check-test-map.py [--only A.swift]  # every Swift test mapped to its C# port
python3 -I windows/scripts/check-reason-strings.py               # transition reasons byte-identical to the Mac's
python3 -I windows/scripts/check-handover.py                     # TEST-CHECKLIST.md, the Windows-only DECISIONS and this guide's Commands are in shape
python3 -I windows/scripts/gen-icon.py windows/src/Movez.App/Movez.ico
python3 -I -m unittest discover -s windows/scripts/tests       # the scripts' own tests
bash windows/scripts/ci-wait.sh          # push a snapshot of the working tree to the CI branch, wait for Windows CI, results in build/windows-ci/latest/
bash windows/scripts/tests/test_ci_wait.sh   # ci-wait.sh's own tests (dry run and guards; pushes nothing)
dotnet windows/tools/Movez.Compare/bin/Release/net10.0/Movez.Compare.dll --mac <dir> --win <dir> --out <dir>   # S5's comparison, after build.sh
python -I windows/scripts/ssim_reference.py [--check | --pair a.png b.png]   # scikit-image's SSIM for the comparer's test pairs (needs numpy + scikit-image; a 3.12 venv works)
```

Windows CI (`.github/workflows/windows.yml`) runs only on pushes to `ci/**`, which `ci-wait.sh` makes
without touching HEAD, the index or any local branch. It exits 0 when `restore`, `build`,
`core-tests` and `app-tests-build` pass on `windows-2025` and `build` and `core-tests` on
`windows-11-arm`; every other step's outcome is in `build/windows-ci/latest/summary.json`. Each of
the later steps (`render`, `compare`, `overlay-hygiene`, `panel-hygiene`, `signals`, `smoke`) is a
script in `windows/scripts/ci/<step>.ps1`; a step whose script is missing is skipped.
The `render` step (`scripts/ci/render.ps1`) runs `Movez.exe --font-check` from the published exe
and `Movez.exe --snapshot all --out win-snapshots`, uploaded as the `win-snapshots` artifact beside
the Mac's `mac-snapshots`; every one of the 66 surfaces has its WPF view.
The `compare` step (`scripts/ci/compare.ps1`) runs `Movez.Compare` on the two folders and uploads
`report.json`, `sheet.png` and `heatmaps/` as the `compare` artifact; it prints
`compare: <pass>/66 pass, <missing> missing` and fails unless all 66 are present, the Mac's size and
at SSIM ≥ the bar in `Movez.Core/Imaging/Ssim.cs` (S5 defines the metric exactly; never change it
or the bar). The `windows` job waits for `mac-snapshots` for that reason. Snapshots paint their
tokens in Generic RGB, the space the Mac's snapshots are stored in (DECISIONS 101); text calibration
is recorded in `parity/calibration.md`.
The `signals` step (`scripts/ci/signals.ps1`) runs `Movez.App.Tests.Signals`, which write fake
consent-store records only under `HKCU\Software\Movez.Tests` and start a renamed fake recorder, and
prints their narration and `Movez.exe --probe-signals`. The signal decisions live in
`Movez.Core/Signals` and run on the Mac; `Movez.App/Signals` only asks Windows (DECISIONS 108–112).
The `overlay-hygiene` and `panel-hygiene` steps (`scripts/ci/overlay-hygiene.ps1`,
`scripts/ci/panel-hygiene.ps1`) run `Movez.exe --overlay-hygiene` and `--panel-hygiene`, which type
and click at a window in a second process (`Movez.exe --hygiene-target`) behind the overlay and the
panels; their reports are in `windows-results/hygiene/`. The overlay's placement and the panels' are
the core's `OverlayPlacement` and `PanelPlacement`, tested on the Mac; the windows, the focus path
and the keyboard hook are in `Movez.App/Overlay`, `Movez.App/Panels` and `Movez.App/Desktop`
(DECISIONS 113–115).
The `smoke` step (`scripts/ci/smoke.ps1`) runs the tray app end to end in a scratch data folder:
`Movez.exe --smoke --data-dir <dir>` accepts the notice, forces a break through the debug injector
and lets the overlay finish it on a 30x clock; `--smoke-relaunch` checks the history record and the
resumed state, then an ordinary `Movez.exe --data-dir <dir>` must hand over to it and exit. The step
log is `windows-results/smoke/smoke.log` (DECISIONS 116–120: tray and flyout, launch at login,
single instance, chimes, smoke). The app's startup is `Movez.App/AppShell.cs`, the port of
`AppDelegate`.
`Movez.exe --ci-probe` records the runner's desktop in `ci-probe.json`: on `windows-2025` it is
WinSta0, interactive, one 1024x768 screen at 96 DPI, a probe window does take the foreground,
classic Notepad is present and the render tier is 2.

Two fixtures are written by the Mac's tests for this port (root `CLAUDE.md`, Parity):
`scheduler-timelines.json` is replayed by `TimelineReplayTests` and `screen-states.json` by
`ScreenStateReplayTests`. `bash windows/scripts/test-core.sh "Category=Fixture"` runs the fixture
suites and prints a line for each (golden picks, strength picks, timelines, `screen states: 66`).
A CI check that stays red after two fix-and-rerun iterations goes under Known defects in
`TEST-CHECKLIST.md` with its run URL, failing output and what was tried; a Mac-runnable check
(build, core tests, fixtures, the test map) never does.

The drawn controls in `Movez.App/DesignSystem` name themselves to UI Automation and take Tab, Space
and Enter only inside Settings, the notice and the flyout (`KeyboardAccess`, DECISIONS 121); a new
control built on `PressableCapsule` gets both for free. A coordinator tick must stay under 64 KB of
allocation (`TickAllocationTests`), since it runs every 2 s all day.

Run a single test, or a class, by passing an xUnit filter to `test-core.sh`:

```sh
bash windows/scripts/test-core.sh 'FullyQualifiedName~LibraryTests'
bash windows/scripts/test-core.sh 'FullyQualifiedName=Movez.Core.Tests.LibraryTests.testEveryMovementSaysWhatItRequires'
```

Never run `dotnet test` on the whole solution on the Mac: the WPF test project cannot run there.
Every script finds the SDK at `$HOME/.dotnet/dotnet`.

## The goal: the same app, exactly

The Windows app serves the same movements, at the same moments, for the same reasons as the Mac
app. "Exactly" is checked by the shared fixtures, not judged by eye: for the same library, settings,
history, day and seed, the Windows builders must produce the same ids in the same order as
`Tests/movezTests/Fixtures/movement-picks-golden.json` records. When they disagree, the port is
wrong. The fixtures are read from their Mac location and never written from here.

That rules out "equivalent" rewrites of the deterministic core. Port these faithfully, keeping
their names so each Swift file maps to its port:

- **Randomness**: `SplitMix64` in `Sources/movez/Routine/SeededRandom.swift`: `next`,
  `unitInterval`, `weightedIndex`, the hand-written `shuffled`, and `seed(day:index:)`, which is
  FNV-1a over the day key's UTF-8 bytes and then the index. Use unsigned 64-bit arithmetic that
  wraps the way Swift's `&*` and `&+` do, never the platform's own random or shuffle.
- **Day keys**: `DayKey.key(for:calendar:)` (`yyyy-MM-dd` in the user's local calendar). Days,
  recency and "served today" are all calendar days in local time, never 24-hour windows.
- **Building**: `RoutineBuilder`, `MicroBreakBuilder`, `Substitutions`, `FamilyIndex`, `Recency`
  (Movement mode's penalty is 5 and Strength mode's 2; DECISIONS 89), and everything in
  `Sources/movez/Strength/`. Port how contexts are put together as well:
  `AppCoordinator.routineContext(at:breakIndex:)` and the micro-break seed
  (`1_000 + microEmphasisIndex`).
- **Order and arithmetic**: walk the library in file order, apply filters in the Swift order, use
  IEEE doubles and sum weights in the same order. Where Swift sorts, use a stable sort and port the
  comparator with its tie-break.
- **History rules**: recency scores from completions, the difficulty-3 unlock (five completions of a
  difficulty-2 peer), and what counts as served today.
- **Scheduling**: the whole of `Sources/movez/Scheduler/`, as a pure state machine with an injected
  clock, every event and effect, and the same `SchedulerConfig` values. Keep the transition reason
  strings identical, so logs from the two apps can be compared line by line.

## Building it in order

1. Load and validate both libraries from the repo root, and port `LibraryTests`.
2. Port the randomness and the builders. Then port `GoldenContexts` from
   `Tests/movezTests/MovementPicksGoldenTests.swift` and make the golden picks fixture pass in
   full. Do the same for `strength-simulation-picks.json` (`StrengthSimulationPicksTests`).
3. Port the scheduler and `SchedulerHarness` (a manual clock anchored at Monday 2026-09-07 09:00,
   2 s ticks), then the scheduler test suites scenario by scenario.
4. Then the coordinator, history, persistence and settings, then the signals, then the UI.

Don't start the UI until steps 2 and 3 pass: everything on screen depends on them.

## Mapping the platform

These are starting points to check, not decisions. Each mechanism chosen gets a "(Windows only)"
DECISIONS entry.

| Mac | Windows starting point |
|---|---|
| Menu-bar icon and dropdown | Notification-area (tray) icon with a flyout |
| Full-break overlay on every display, keyboard focus held while it's up, display kept awake | Topmost borderless window per monitor; `SetThreadExecutionState(ES_DISPLAY_REQUIRED)` |
| Heads-up, micro-break and toast panels that never take focus | `WS_EX_NOACTIVATE` tool windows |
| Idle time | `GetLastInputInfo` |
| Sleep, wake, lock, unlock | `WM_POWERBROADCAST`, `WTSRegisterSessionNotification` |
| Microphone in use | The privacy consent store's per-app usage records, a heuristic as on the Mac |
| Screen capture (no public API) | A heuristic again, with its own Windows signatures file: `capture-signatures.json` lists macOS processes |
| Fullscreen app | `SHQueryUserNotificationState` |
| Focus filter (DECISIONS 86) | Windows Do Not Disturb or Focus, if an API exposes it |
| Launch at login | A `Run` registry value, or a startup task if packaged |
| Application Support, UserDefaults | `%APPDATA%\Movez` |

Some Mac code exists only to work around macOS: activating through Launch Services, AppKit's limits
on borderless panels, the parked window behind offscreen snapshots. Port what those workarounds
protect, such as "the overlay never leaks keystrokes" or "a panel never steals focus", not the
workarounds themselves.

## UI

`design_handoff_movez_ui/` is the visual spec for both apps. Use the Manrope fonts and the chimes
from `Sources/movez/Resources/` (`Fonts/`, `Chimes/`), referenced from there at build time like the
libraries, not copied. Render every surface offscreen from fixtures matching the Mac
`SnapshotFixtures`, so a Windows screen can be held next to its Mac snapshot in `build/snapshots/`.

## Testing conventions

- Tests never read or write the user's real `%APPDATA%` data or settings; pass explicit stores.
- Prefer replaying time on a manual clock over reaching into state, as the Mac tests do.
- The shared fixtures are compared against, never re-recorded from here.
