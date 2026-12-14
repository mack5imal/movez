import Foundation
@testable import movez

/// A `SchedulerHarness` that writes down everything it does: each event at the millisecond it was
/// sent, each effect the scheduler returned for it, and each transition it logged. The Windows
/// port replays the events and must produce the same effects, transitions and final snapshot.
///
/// The run helpers mirror the harness's own (`run(seconds:inputAge:)`, `run(until:)`) but send
/// through `send(_:)`, so every tick they make is in the record.
final class TimelineRecorder {
    let harness: SchedulerHarness
    let dump: ReferenceDump
    private let initialConfig: SchedulerConfig
    private let hoursLabel: String
    private let startedAt: Date
    private var events: [(ms: Int64, event: ReferenceJSON)] = []
    private var effects: [ReferenceJSON] = []
    private var transitions: [ReferenceJSON] = []
    private var lastLog: [Transition]

    init(
        config: SchedulerConfig = SchedulerConfig(),
        hours: WorkingHours = .alwaysOn,
        hoursLabel: String = "alwaysOn",
        startAt: Date? = nil
    ) {
        harness = SchedulerHarness(config: config, workingHours: hours, startAt: startAt)
        dump = ReferenceDump(dateStyle: .sinceAnchor(SchedulerHarness.mondayMorning))
        initialConfig = harness.scheduler.config
        self.hoursLabel = hoursLabel
        startedAt = harness.now
        lastLog = harness.snapshot.transitions.transitions
    }

    var now: Date { harness.now }
    var state: SchedulerState { harness.state }
    var snapshot: SchedulerSnapshot { harness.snapshot }

    private var nowMs: Int64 { Int64((harness.now.timeIntervalSince(SchedulerHarness.mondayMorning) * 1000).rounded()) }

    // MARK: - Driving

    @discardableResult
    func send(_ event: SchedulerEvent) -> [SchedulerEffect] {
        let at = nowMs
        events.append((at, dump.json(event)))
        let produced = harness.send(event)
        for effect in produced {
            effects.append(.object([("atMs", .number(String(at))), ("effect", dump.json(effect))]))
        }
        recordTransitions()
        return produced
    }

    /// Moves the clock without telling the scheduler, as a sleeping machine or a gap between polls
    /// does.
    func advance(_ seconds: TimeInterval) { harness.clock.advance(seconds) }

    /// Advances in 2 s ticks, optionally reporting continuous typing to each tick.
    func run(seconds: TimeInterval, inputAge: Int? = nil) {
        var elapsed: TimeInterval = 0
        while elapsed < seconds {
            advance(SchedulerHarness.tickSeconds)
            elapsed += SchedulerHarness.tickSeconds
            if let inputAge { send(.input(lastEventAgeSeconds: inputAge)) }
            send(.tick)
        }
    }

    /// Advances in 2 s ticks until `predicate` holds or the budget runs out.
    func run(until predicate: (SchedulerState) -> Bool, limit: TimeInterval = 4 * 3600) {
        var elapsed: TimeInterval = 0
        while elapsed < limit, !predicate(harness.state) {
            advance(SchedulerHarness.tickSeconds)
            elapsed += SchedulerHarness.tickSeconds
            send(.tick)
        }
    }

    /// One poll in the order `SignalAggregator.poll()` sends it, then the tick.
    func poll(idle: Int) {
        send(.input(lastEventAgeSeconds: idle))
        send(.idle(seconds: idle))
        send(.tick)
    }

    /// Two-second polls while the idle age climbs with the clock, as an empty desk reads.
    @discardableResult
    func stayAway(for seconds: TimeInterval, idleFrom start: Int = 0) -> Int {
        var idle = start
        var elapsed: TimeInterval = 0
        while elapsed < seconds {
            advance(SchedulerHarness.tickSeconds)
            elapsed += SchedulerHarness.tickSeconds
            idle += Int(SchedulerHarness.tickSeconds)
            poll(idle: idle)
        }
        return idle
    }

    // MARK: - Recording

    /// The transitions the last event appended. The log is a ring of twenty, so the new ones are
    /// what follows the longest overlap between the old log's tail and the new log's head.
    private func recordTransitions() {
        let current = harness.snapshot.transitions.transitions
        var fresh = current
        for drop in 0...lastLog.count {
            let kept = Array(lastLog.dropFirst(drop))
            if Array(current.prefix(kept.count)) == kept {
                fresh = Array(current.dropFirst(kept.count))
                break
            }
        }
        for transition in fresh {
            transitions.append(.object([
                ("atMs", dump.json(transition.at)),
                ("from", .string(transition.from.name)),
                ("to", .string(transition.to.name)),
                ("reason", .string(transition.reason))
            ]))
        }
        lastLog = current
    }

    /// The scenario as the fixture stores it.
    func scenario(named name: String) -> ReferenceJSON {
        .object([
            ("name", .string(name)),
            ("startAtMs", dump.json(startedAt)),
            ("hours", .string(hoursLabel)),
            ("config", dump.json(initialConfig)),
            ("events", .array(compressedEvents())),
            ("effects", .array(effects)),
            ("transitions", .array(transitions)),
            ("finalSnapshot", dump.json(harness.snapshot))
        ])
    }

    /// The events sent at one instant, and their text, which is what makes two groups the same.
    private struct EventGroup {
        var ms: Int64
        var events: [ReferenceJSON]
        var key: String
    }

    /// Events grouped by instant, and runs of identical groups at a steady interval folded into
    /// one `{atMs, everyMs, times, events}` entry: a fifty-minute bout is 1,500 ticks.
    private func compressedEvents() -> [ReferenceJSON] {
        var groups: [EventGroup] = []
        for (ms, event) in events {
            if let last = groups.last, last.ms == ms {
                groups[groups.count - 1].events.append(event)
                groups[groups.count - 1].key += "|" + event.compactText
            } else {
                groups.append(EventGroup(ms: ms, events: [event], key: event.compactText))
            }
        }

        var output: [ReferenceJSON] = []
        var index = 0
        while index < groups.count {
            var times = 1
            if index + 1 < groups.count, groups[index + 1].key == groups[index].key {
                let every = groups[index + 1].ms - groups[index].ms
                while index + times < groups.count,
                      groups[index + times].key == groups[index].key,
                      groups[index + times].ms - groups[index + times - 1].ms == every {
                    times += 1
                }
                if times > 1 {
                    output.append(.object([
                        ("atMs", .number(String(groups[index].ms))),
                        ("everyMs", .number(String(every))),
                        ("times", .number(String(times))),
                        ("events", .array(groups[index].events))
                    ]))
                    index += times
                    continue
                }
            }
            for event in groups[index].events {
                output.append(.object([("atMs", .number(String(groups[index].ms))), ("event", event)]))
            }
            index += 1
        }
        return output
    }
}
