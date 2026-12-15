# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

Movez schedules movement breaks through the working day and plays a routine generated from a
174-movement library. One public repository holds two implementations of the same product:

- **Mac** (Swift, at the repository root): the shipped app and the **reference implementation**.
- **Windows** (`windows/`, in progress): a port that must behave *exactly* like the Mac app, down to
  serving the same movements for the same day and seed. Read `windows/CLAUDE.md` before working
  there.

The first half of this file applies to both apps. The second half is the Mac app's own guide,
which Windows work also reads to learn what it is porting.

# Shared by both apps

## Sources of truth

Behaviour and visuals are specified by the root documents, in this precedence order:
`product-brief-v1.md`, `scheduler-research-v1.md`, `movement-library-v4.json`,
`design_handoff_movez_ui/`. Strength mode adds `strength-library-v1.json`. Both libraries are read
straight from the repo root by each app's build; never copy one into an app's source tree or
hard-code a movement.

`docs/DECISIONS.md` is the numbered log of where the implementation departs from or resolves those
documents, and there is one log for both apps. Read it before changing behaviour, and add an entry
when you make a new such decision. An entry applies to both apps unless its title says
"(Mac only)" or "(Windows only)", which is reserved for platform mechanics (window levels, focus,
signal sources), never for what the user is served or when.

## Parity

The Mac app defines correct behaviour. A behaviour change is made in Swift first, recorded in
DECISIONS, and then ported. Until Windows has caught up, a behaviour change notes in its DECISIONS
entry that the port is pending.

Four fixtures pin behaviour for both apps, and only the Mac app records them:

- `Tests/movezTests/Fixtures/movement-picks-golden.json`: Movement mode's picks for 520 full-break
  and 336 micro-break contexts (`MovementPicksGoldenTests`). It is re-recorded only for a deliberate
  change to Movement mode, with a DECISIONS entry saying so (88 and 89 are the two so far).
- `Tests/movezTests/Fixtures/strength-simulation-picks.json`: Strength mode's simulated picks,
  rewritten by `make simulate`.
- `Tests/movezTests/Fixtures/scheduler-timelines.json`: 63 scheduler scenarios, each with its
  events, effects, transitions and final snapshot (`WindowsReferenceTimelines`, DECISIONS 91).
- `Tests/movezTests/Fixtures/screen-states.json`: the size and exact state behind all 66 snapshot
  surfaces (`WindowsReferenceScreenStates`, DECISIONS 91).

The last two are written only with `TEST_RUNNER_MOVEZ_RECORD_WINDOWS=1`; every other test run
compares a fresh recording with them and fails on any difference, so a behaviour or UI change
re-records the one it moves in the same change. The tests run with `TZ=UTC` (set in `project.yml`)
so both read the same on every Mac.

When the Windows app disagrees with a fixture, the Windows app is wrong.

## Repository

```
*.md, *.json, design_handoff_movez_ui/   sources of truth, shared
docs/                                    DECISIONS.md and other records, shared
HEALTH_AND_SAFETY.md                     the notice both apps show before first use
Sources/, Tests/, project.yml, Makefile  the Mac app
scripts/                                 Mac tooling and the Python strength simulation
windows/                                 the Windows app: its guide is windows/CLAUDE.md, and
                                         windows/TEST-CHECKLIST.md is what CI cannot prove
.github/workflows/windows.yml            Windows CI, run only on ci/** pushes from windows/scripts/ci-wait.sh
```

The repository is public: every push to `main` publishes. Before any push, run
`grep -n "\[REVIEW\]" HEALTH_AND_SAFETY.md`; if anything is found, stop and tell the owner.

## Conventions

- Commit subjects use `feat:` / `fix:` / `docs:` prefixes, lower-case, describing behaviour. When a
  change touches only one app, say which in the subject ("fix: the windows tray icon …").
- Commit messages and PR bodies carry no `Claude-Session` trailers.
- Comments explain *why*, in full sentences, matching the existing doc comments.

# The Mac app

A macOS 14+ menu-bar agent (`LSUIElement`, unsandboxed, no network). Swift 5 language mode, SwiftUI
+ AppKit, no third-party dependencies. Needs `brew install xcodegen swiftlint`.

## Commands

```sh
make build          # xcodegen generate, then Debug build into build/DerivedData
make test           # full XCTest suite; filtered summary on stdout, full log in build/test.log
make lint           # swiftlint --strict (warnings fail)
make snapshots      # render every UI surface to build/snapshots/*.png, fails if any is missing
make hygiene        # overlay window-hygiene check; must launch via `open` (see README)
make panel-hygiene  # floating panels must never take focus; run straight from the binary
make run            # open the Debug app
make simulate       # rerun the strength simulation; rewrites docs/strength-simulation.md and its picks fixture
make simulate-check # check the simulation still matches the Swift builders (about a minute)
```

Run a single test class or method (run `make gen` first if `project.yml` or the file list changed):

```sh
xcodebuild -project movez.xcodeproj -scheme movez -configuration Debug \
  -destination 'platform=macOS' -derivedDataPath build/DerivedData \
  test -only-testing:movezTests/SchedulerCoreTests/testSomething
```

Don't pass `-quiet` to `xcodebuild test`: it hides the "Executed N tests" summary. An environment
variable reaches XCTest only with the `TEST_RUNNER_` prefix, e.g. `TEST_RUNNER_MOVEZ_RECORD_GOLDEN=1`.

`project.yml` is the source of truth for the Xcode project. The generated `movez.xcodeproj` is
committed, so regenerate it (`make gen`, which `build`/`test` already do) after adding, moving or
removing files and commit the result. Bundled resource folders (Fonts, Chimes) are declared
`type: folder` so their structure survives.

Headless modes of the binary (`build/DerivedData/Build/Products/Debug/movez.app/Contents/MacOS/movez`):
`--smoke`, `--snapshot <surface|all|list> --out <dir>`, `--probe-signals`, `--overlay-hygiene`,
`--panel-hygiene` (parsed in `App/LaunchArguments.swift`).

## Architecture

**Pure scheduler, impure coordinator.** `Scheduler/` is a value-type state machine:
`Scheduler.handle(_ event:, now:) -> [SchedulerEffect]` is total, has no timers, and never calls
`Date()`. Everything time-dependent goes through the injected `Clock` (`SystemClock` supports a
debug time scale; tests use `ManualClock`). The event handlers are split across the
`Scheduler+*.swift` extensions (actions, idle, sleep, pause, hours, suppression).
`SchedulerSnapshot` is the whole persisted state; `StatePersistence` writes it so a relaunch resumes.

**`AppCoordinator`** (`App/`, `@MainActor`) is the only thing that connects the scheduler to the
world. It owns the clock and sends `.tick` every 2 s, feeds signal readings in as events, applies
each returned effect (building the routine for a break, writing history, persisting the snapshot)
and publishes the view state every surface binds to. The split is deliberate: the scheduler decides
*when*, and never knows what a movement is; the coordinator knows movements and history and never
decides when a break happens. The coordinator hands effects on to UI through `EffectSink`s (overlay,
panels, menu bar, chimes), so it never touches AppKit itself; tests use `RecordingEffectSink`.

**Signals** (`Signals/`): idle, microphone, screen capture, fullscreen and power, each behind a
protocol in `SignalSources.swift`; the test fakes are in `Tests/movezTests/FakeSignalSources.swift`, and
the debug panel's injectors (`SignalInjector`, `SignalHold`) in `Signals/SignalInjector.swift`. `SignalAggregator` polls them
and stops entirely while paused or off hours (`Scheduler.pollingRequired`). Screen-capture
detection is a heuristic driven by `Resources/capture-signatures.json`. Debug injections go through
`SignalOverrides`, which holds a value in front of the real source; a one-shot injection is undone
by the next poll.

**Routines** (`Library/` → `Routine/`): `LibraryLoader` decodes and validates the JSON into
`MovementLibrary`; `RoutineBuilder` and `MicroBreakBuilder` generate from it with `SeededRandom`,
using `RoutineContext` (what was served today, recency, equipment, settings). `RoutineValidator`, which
checks the shape of the result, lives in the test target: only tests call it.

**Modes** (`Modes/`, `Strength/`): a mode is a row in a table (DECISIONS 54). `BreakMode` is the enum,
`ModeDefinition` gives each mode its names, glyphs and settings group, and `ModeBuilderTable.standard`
in `Modes/ModeBuilder.swift` maps each mode id to its `ModeBreakBuilding` (`MovementModeBuilder` in
`Routine/`, `StrengthModeBuilder` in `Strength/`), which also brings that mode's library. A new mode
(the planned "100s" rep mode and physical therapy mode) is wired there: a `BreakMode` case, a
`ModeDefinition`, and a builder registered in `ModeBuilderTable.standard`. There is no separate
"library kind" hook; it was removed as unused. Code that tells modes apart lives only in `Modes/`,
which `ModeExtensibilityTests` enforces by grepping the rest of `Sources/`. Strength's builders are
mirrored in `scripts/simulate_strength.py`; change the two together and run `make simulate-check`.

**UI** (`UI/`): `DesignSystem/` (tokens, Manrope text styles, controls) plus the surfaces
(full-break `Overlay/`, heads-up/micro/toast `Panels/`, `MenuBar/`, `Settings/`), each with a view
model that is unit-tested. `UI/Debug/SnapshotRenderer` + `SnapshotFixtures` render every surface
offscreen from frozen fixtures; that is how a UI change is reviewed. Add a new surface to the
fixtures so `make snapshots` covers it.

## Testing conventions

- Scheduler tests drive `SchedulerHarness` (`Tests/movezTests/SchedulerTestSupport.swift`): a
  `ManualClock` anchored at Monday 2026-09-07 09:00, 2 s ticks, always-on working hours unless a
  test passes `.standard`. Whole days replay in milliseconds, so prefer simulating time over
  shortcuts into state.
- Coordinator-level tests (`CoordinatorTestSupport.swift`) inject stores and a `RecordingEffectSink`; assert effect order with
  `order(of:)`, since persist and menu-refresh effects interleave everywhere.
- The app detects an XCTest host (`AppDelegate.isHostingTests`) and doesn't start the real
  coordinator. Tests must never read or write the user's real Application Support data or
  `UserDefaults`; pass explicit stores and `ScratchDefaults.make()`. Never create a named suite
  (`UserDefaults(suiteName: "movez.tests…")`): each one leaves a plist in ~/Library/Preferences.

## Mac conventions

- Everything that touches state or UI is `@MainActor`; strict concurrency is `targeted`.
