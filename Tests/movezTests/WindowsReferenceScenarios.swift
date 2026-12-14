import Foundation
@testable import movez

/// One recorded scheduler timeline: where it starts, what it is configured with, and the events
/// that drive it. `drive` may only reach the scheduler through the recorder, so everything that
/// moved it is in the fixture.
struct TimelineScenario {
    let name: String
    var config = SchedulerConfig()
    var hours: WorkingHours = .alwaysOn
    var hoursLabel = "alwaysOn"
    var startAt: Date?
    let drive: (TimelineRecorder) -> Void

    func record() -> ReferenceJSON {
        let recorder = TimelineRecorder(config: config, hours: hours, hoursLabel: hoursLabel, startAt: startAt)
        drive(recorder)
        return recorder.scenario(named: name)
    }
}

/// The scenarios, grouped by the part of the scheduler they exercise. Many are the existing
/// scheduler tests' set-ups, replayed here so their every step is written down; the names say
/// what each one shows.
enum TimelineScenarios {
    static let minute: TimeInterval = 60
    static let hour: TimeInterval = 3600

    static var all: [TimelineScenario] {
        coreCycle + micro + idle + sleepAndLock + suppression + pauseAndHours + settingsAndModes + invariants
    }

    static func pausing() -> SchedulerConfig {
        var config = SchedulerConfig()
        config.awayBehaviour = .pause
        return config
    }

    static func noMicro() -> SchedulerConfig {
        var config = SchedulerConfig()
        config.microEnabled = false
        return config
    }

    static func day(_ offset: Int, plus seconds: TimeInterval = 0) -> Date? {
        Calendar.current.date(byAdding: .day, value: offset, to: SchedulerHarness.mondayMorning)?
            .addingTimeInterval(seconds)
    }

    static func isAway(_ state: SchedulerState) -> Bool { state.name == "away" }

    /// Sits through a bout to the heads-up, the way a user who stops typing at the due time does.
    static func toHeadsUp(_ rec: TimelineRecorder) {
        rec.run(until: { $0.isPendingFull }, limit: 2 * hour)
        rec.send(.input(lastEventAgeSeconds: 12))
    }

    static func toFullBreak(_ rec: TimelineRecorder) {
        toHeadsUp(rec)
        rec.run(until: { $0.isFullBreak }, limit: 5 * minute)
    }

    // MARK: - The core cycle

    static var coreCycle: [TimelineScenario] {
        [
            TimelineScenario(name: "plain-interval-heads-up-break-done") { rec in
                toFullBreak(rec)
                rec.advance(325)
                rec.send(.breakEnded(completedBlocks: 5, totalBlocks: 5, elapsed: 325))
                rec.run(seconds: 20)
            },
            TimelineScenario(name: "pending-break-waits-for-typing-then-caps") { rec in
                rec.run(until: { $0.isPendingFull }, limit: 2 * hour)
                rec.run(seconds: 70, inputAge: 0)
                rec.run(until: { $0.isFullBreak }, limit: 5 * minute)
                rec.advance(325)
                rec.send(.breakEnded(completedBlocks: 5, totalBlocks: 5, elapsed: 325))
            },
            TimelineScenario(name: "heads-up-skip") { rec in
                toHeadsUp(rec)
                rec.send(.userSkip)
                rec.advance(4)
                rec.send(.userSkip)
                rec.run(seconds: 60)
            },
            TimelineScenario(name: "heads-up-snooze-until-none-left") { rec in
                toHeadsUp(rec)
                rec.send(.userSnooze)
                rec.run(until: { $0.isHeadsUp }, limit: 10 * minute)
                rec.send(.userSnooze)
                rec.run(until: { $0.isHeadsUp }, limit: 10 * minute)
                rec.send(.userSnooze)
                rec.run(until: { $0.isFullBreak }, limit: 10 * minute)
                rec.advance(200)
                rec.send(.breakEnded(completedBlocks: 3, totalBlocks: 5, elapsed: 200))
            },
            TimelineScenario(name: "heads-up-start-now") { rec in
                toHeadsUp(rec)
                rec.advance(10)
                rec.send(.userStartNow)
                rec.advance(325)
                rec.send(.breakEnded(completedBlocks: 5, totalBlocks: 5, elapsed: 325))
            },
            TimelineScenario(name: "break-skipped-from-the-overlay") { rec in
                toFullBreak(rec)
                rec.advance(70)
                rec.send(.userSkip)
                rec.run(seconds: 10)
            },
            TimelineScenario(name: "break-ended-short-of-the-completion-rule") { rec in
                toFullBreak(rec)
                rec.advance(40)
                rec.send(.breakEnded(completedBlocks: 1, totalBlocks: 5, elapsed: 40))
                rec.run(seconds: 10)
            },
            TimelineScenario(name: "overlay-pause-expired-is-a-snooze") { rec in
                toFullBreak(rec)
                rec.advance(120)
                rec.send(.overlayPauseExpired)
                rec.run(until: { $0.isHeadsUp }, limit: 10 * minute)
            },
            TimelineScenario(name: "take-a-break-now-from-the-menu") { rec in
                rec.run(seconds: 20 * minute)
                rec.send(.userTakeBreakNow)
                rec.advance(325)
                rec.send(.breakEnded(completedBlocks: 5, totalBlocks: 5, elapsed: 325))
                rec.run(seconds: 10)
            },
            TimelineScenario(name: "debug-make-due-in-thirty-seconds") { rec in
                rec.run(seconds: 5 * minute)
                rec.send(.userMakeDueIn(seconds: 30))
                rec.run(until: { $0.isHeadsUp }, limit: 5 * minute)
            }
        ]
    }

    // MARK: - Micro-breaks

    static var micro: [TimelineScenario] {
        [
            TimelineScenario(name: "micro-break-counts-in-runs-and-ends") { rec in
                rec.run(until: { $0.isMicroCountIn }, limit: 40 * minute)
                rec.run(until: { $0.isMicroRunning }, limit: minute)
                rec.run(until: { $0.isSitting }, limit: 2 * minute)
                rec.run(seconds: 10)
            },
            TimelineScenario(name: "micro-break-snoozed-once-then-skipped") { rec in
                rec.run(until: { $0.isMicroCountIn }, limit: 40 * minute)
                rec.send(.userMicroSnooze)
                rec.run(until: { $0.isMicroCountIn }, limit: 10 * minute)
                rec.send(.userMicroSnooze)
                rec.run(seconds: 10)
            },
            TimelineScenario(name: "micro-break-started-now-and-ended-by-the-panel") { rec in
                rec.run(until: { $0.isMicroCountIn }, limit: 40 * minute)
                rec.advance(6)
                rec.send(.userMicroStartNow)
                rec.advance(65)
                rec.send(.microEnded)
                rec.run(seconds: 10)
            },
            TimelineScenario(name: "micro-break-skipped-past-half") { rec in
                rec.run(until: { $0.isMicroRunning }, limit: 40 * minute)
                rec.advance(40)
                rec.send(.userMicroSkip)
                rec.run(seconds: 10)
            },
            TimelineScenario(name: "micro-breaks-on-the-eighty-five-minute-preset",
                             config: SchedulerConfig.from(preset: .eightyFiveFive)) { rec in
                rec.run(until: { $0.isMicroCountIn }, limit: 40 * minute)
                rec.send(.userMicroStartNow)
                rec.advance(70)
                rec.send(.microEnded)
                rec.run(until: { $0.isMicroCountIn }, limit: 40 * minute)
                rec.run(until: { $0.isSitting }, limit: 3 * minute)
                rec.run(until: { $0.isPendingFull }, limit: hour)
            },
            TimelineScenario(name: "micro-break-dropped-too-close-to-the-full-break",
                             config: SchedulerConfig.from(preset: .custom, customSitMinutes: 45)) { rec in
                rec.send(.settingsChanged({
                    var config = SchedulerConfig.from(preset: .custom, customSitMinutes: 35)
                    config.workingHours = .alwaysOn
                    config.microEnabled = true
                    return config
                }()))
                rec.run(until: { $0.isPendingFull }, limit: hour)
            },
            TimelineScenario(name: "micro-break-due-during-heads-up-is-dropped") { rec in
                rec.run(seconds: 25 * minute)
                rec.send(.userMakeDueIn(seconds: 4 * 60))
                rec.run(until: { $0.isPendingFull }, limit: 10 * minute)
                rec.send(.input(lastEventAgeSeconds: 12))
                rec.run(until: { $0.isFullBreak }, limit: 5 * minute)
                rec.advance(325)
                rec.send(.breakEnded(completedBlocks: 5, totalBlocks: 5, elapsed: 325))
            }
        ]
    }

    // MARK: - Idle away and return

    static var idle: [TimelineScenario] {
        [
            TimelineScenario(name: "idle-reset-at-the-threshold") { rec in
                rec.run(seconds: 10 * minute)
                rec.advance(180)
                rec.send(.idle(seconds: 180))
                rec.advance(30)
                rec.send(.input(lastEventAgeSeconds: 0))
                rec.run(seconds: 20)
            },
            TimelineScenario(name: "idle-reset-one-tick-under-the-threshold") { rec in
                rec.run(seconds: 10 * minute)
                rec.advance(178)
                rec.send(.idle(seconds: 178))
                rec.send(.input(lastEventAgeSeconds: 0))
                rec.run(seconds: 20)
            },
            TimelineScenario(name: "idle-reset-one-tick-past-the-threshold") { rec in
                rec.run(seconds: 10 * minute)
                rec.advance(182)
                rec.send(.idle(seconds: 182))
                rec.advance(30)
                rec.send(.input(lastEventAgeSeconds: 0))
                rec.run(seconds: 20)
            },
            TimelineScenario(name: "idle-reset-polled-through-the-threshold") { rec in
                rec.run(seconds: 10 * minute)
                rec.stayAway(for: 184)
                rec.poll(idle: 0)
                rec.run(seconds: 20)
            },
            TimelineScenario(name: "idle-pause-at-the-threshold", config: pausing()) { rec in
                rec.run(seconds: 10 * minute)
                rec.advance(180)
                rec.send(.idle(seconds: 180))
                rec.advance(30)
                rec.send(.input(lastEventAgeSeconds: 0))
                rec.run(seconds: 20)
            },
            TimelineScenario(name: "idle-pause-one-tick-past-the-threshold", config: pausing()) { rec in
                rec.run(seconds: 10 * minute)
                rec.advance(182)
                rec.send(.idle(seconds: 182))
                rec.advance(30)
                rec.send(.input(lastEventAgeSeconds: 0))
                rec.run(seconds: 20)
            },
            TimelineScenario(name: "idle-pause-polled-through-the-threshold", config: pausing()) { rec in
                rec.run(seconds: 10 * minute)
                rec.stayAway(for: 7 * minute)
                rec.poll(idle: 0)
                rec.run(seconds: 20)
            },
            TimelineScenario(name: "idle-reset-reversed-by-i-was-sitting") { rec in
                rec.run(seconds: 10 * minute)
                rec.advance(7 * minute)
                rec.send(.idle(seconds: 7 * 60))
                rec.send(.input(lastEventAgeSeconds: 0))
                rec.advance(3)
                rec.send(.toastReverse(.wasSitting))
                rec.run(seconds: 20)
            },
            TimelineScenario(name: "idle-pause-reversed-by-i-was-sitting", config: pausing()) { rec in
                rec.run(seconds: 10 * minute)
                rec.advance(7 * minute)
                rec.send(.idle(seconds: 7 * 60))
                rec.send(.input(lastEventAgeSeconds: 0))
                rec.advance(3)
                rec.send(.toastReverse(.wasSitting))
                rec.run(seconds: 20)
            },
            TimelineScenario(name: "idle-reversal-expires-with-the-toast") { rec in
                rec.run(seconds: 10 * minute)
                rec.advance(7 * minute)
                rec.send(.idle(seconds: 7 * 60))
                rec.send(.input(lastEventAgeSeconds: 0))
                rec.run(seconds: 20)
                rec.send(.toastReverse(.wasSitting))
            },
            TimelineScenario(name: "idle-standby-after-a-whole-interval", config: pausing()) { rec in
                rec.run(seconds: 10 * minute)
                rec.advance(70 * minute)
                rec.send(.idle(seconds: 70 * 60))
                rec.send(.input(lastEventAgeSeconds: 0))
                rec.run(seconds: 20)
            },
            TimelineScenario(name: "idle-during-heads-up-dismisses-it") { rec in
                toHeadsUp(rec)
                rec.advance(4 * minute)
                rec.send(.idle(seconds: 4 * 60))
                rec.send(.input(lastEventAgeSeconds: 0))
                rec.run(seconds: 20)
            }
        ]
    }
}
