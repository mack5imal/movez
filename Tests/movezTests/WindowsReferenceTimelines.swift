import Foundation
import XCTest
@testable import movez

/// Writes or checks one of the Windows reference fixtures (DECISIONS 91).
///
/// Recording follows `MovementPicksGoldenTests`: `TEST_RUNNER_MOVEZ_RECORD_WINDOWS=1` writes the
/// fixture and fails, so a recording run can never pass for a checking one. Without it, a fresh
/// recording is compared with the committed file byte for byte, so the fixture cannot drift from
/// what the Mac app does without a test failing.
enum ReferenceFixture {
    static let directory = URL(fileURLWithPath: #filePath)
        .deletingLastPathComponent()
        .appendingPathComponent("Fixtures", isDirectory: true)

    static var isRecording: Bool {
        ProcessInfo.processInfo.environment["MOVEZ_RECORD_WINDOWS"] == "1"
    }

    static func check(_ json: ReferenceJSON, named name: String, file: StaticString = #filePath, line: UInt = #line) throws {
        let url = directory.appendingPathComponent(name)
        let text = json.prettyText
        if isRecording {
            try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true)
            try Data(text.utf8).write(to: url, options: .atomic)
            return XCTFail("\(name) recorded; run again without TEST_RUNNER_MOVEZ_RECORD_WINDOWS to check it",
                           file: file, line: line)
        }
        let recorded = try String(contentsOf: url, encoding: .utf8)
        guard recorded != text else { return }
        let old = recorded.components(separatedBy: "\n")
        let new = text.components(separatedBy: "\n")
        let index = zip(old, new).enumerated().first { $0.element.0 != $0.element.1 }?.offset ?? min(old.count, new.count)
        let was = index < old.count ? old[index] : "<end of file>"
        let now = index < new.count ? new[index] : "<end of file>"
        XCTFail("""
            \(name) no longer matches the Mac app at line \(index + 1):
              recorded: \(was)
              now:      \(now)
            A deliberate change re-records it with TEST_RUNNER_MOVEZ_RECORD_WINDOWS=1 and says so in DECISIONS.
            """, file: file, line: line)
    }

    /// The process time zone the fixtures are recorded in. The scheme sets `TZ=UTC` for tests,
    /// because the fixtures hold wall-clock dates built with `Calendar.current` and must read the
    /// same on any Mac; the Windows tests replay them in UTC too.
    static let timeZone = "UTC"
}

/// Step-by-step scheduler timelines for the Windows port to replay (DECISIONS 91). Each scenario
/// is driven through `SchedulerHarness` and records its events, the effects each returned, the
/// transitions logged and the final snapshot, in `Fixtures/scheduler-timelines.json`.
final class WindowsReferenceTimelines: XCTestCase {
    static let fixtureName = "scheduler-timelines.json"

    func testSchedulerTimelinesMatchTheRecordedFixture() throws {
        XCTAssertEqual(TimeZone.current.secondsFromGMT(for: SchedulerHarness.mondayMorning), 0,
                       "the test scheme runs in \(ReferenceFixture.timeZone); see project.yml")
        let scenarios = TimelineScenarios.all
        XCTAssertGreaterThanOrEqual(scenarios.count, 40)
        XCTAssertEqual(Set(scenarios.map(\.name)).count, scenarios.count, "scenario names must be unique")

        let fixture: ReferenceJSON = .object([
            ("format", Self.format),
            ("scenarios", .array(scenarios.map { $0.record() }))
        ])
        try ReferenceFixture.check(fixture, named: Self.fixtureName)
    }

    /// Each scenario's recorded transitions are the ones the scheduler's own log kept, so the
    /// ring-buffer diff in `TimelineRecorder` misses nothing.
    func testTheRecordedTransitionsEndWithTheSnapshotsOwnLog() {
        for scenario in TimelineScenarios.all {
            let recorder = TimelineRecorder(config: scenario.config, hours: scenario.hours,
                                            hoursLabel: scenario.hoursLabel, startAt: scenario.startAt)
            scenario.drive(recorder)
            guard case .object(let fields) = recorder.scenario(named: scenario.name),
                  case .array(let recorded)? = fields.first(where: { $0.key == "transitions" })?.value else {
                return XCTFail("\(scenario.name): no transitions array")
            }
            let log = recorder.snapshot.transitions.transitions
            XCTAssertGreaterThanOrEqual(recorded.count, log.count, scenario.name)
            let tail = recorded.suffix(log.count).map(\.compactText)
            let expected = log.map { transition in
                ReferenceJSON.object([
                    ("atMs", recorder.dump.json(transition.at)),
                    ("from", .string(transition.from.name)),
                    ("to", .string(transition.to.name)),
                    ("reason", .string(transition.reason))
                ]).compactText
            }
            XCTAssertEqual(Array(tail), expected, scenario.name)
        }
    }

    static var format: ReferenceJSON {
        .object([
            ("fixture", .string("Scheduler timelines recorded by the Mac app (DECISIONS 91); Windows replays them")),
            ("record", .string("TEST_RUNNER_MOVEZ_RECORD_WINDOWS=1 xcodebuild … test -only-testing:movezTests/WindowsReferenceTimelines")),
            ("anchor", .string("Monday 2026-09-07 09:00 local time, the SchedulerHarness clock's start; every atMs counts from it")),
            ("timeZone", .string(ReferenceFixture.timeZone)),
            ("tickMs", .number("2000")),
            ("scenario", .string("{name, startAtMs, hours, config, events, effects, transitions, finalSnapshot}")),
            ("hours", .string("the WorkingHours the harness was given: alwaysOn or standard; config.workingHours holds it too")),
            ("events", .string("in order; {atMs, event} is one event sent at atMs; {atMs, everyMs, times, events} sends "
                + "the events in order at atMs, atMs + everyMs, … times times. The clock is set to atMs before each send")),
            ("effects", .string("{atMs, effect} for every effect the scheduler returned, in order")),
            ("transitions", .string("{atMs, from, to, reason} for every transition logged, in order; from and to are state names")),
            ("finalSnapshot", .string("the SchedulerSnapshot after the last event")),
            ("encoding", ReferenceDump.formatDescription)
        ])
    }
}
