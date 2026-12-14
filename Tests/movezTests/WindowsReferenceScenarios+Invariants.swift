import Foundation
@testable import movez

extension TimelineScenarios {
    /// A preset's config with the harness's always-on hours, so a settings change in a scenario
    /// changes only what it names.
    static func preset(_ preset: PresetId, minutes: Int? = nil, behaviour: AwayBehaviour = .reset) -> SchedulerConfig {
        var config = SchedulerConfig.from(preset: preset, customSitMinutes: minutes)
        config.workingHours = .alwaysOn
        config.awayBehaviour = behaviour
        return config
    }

    // MARK: - Settings and modes

    static var settingsAndModes: [TimelineScenario] {
        [
            // DECISIONS 72: a longer interval moves the due time by the difference, so the time
            // already sat still counts.
            TimelineScenario(name: "settings-preset-changed-mid-countdown") { rec in
                rec.run(seconds: 20 * minute)
                rec.send(.settingsChanged(preset(.eightyFiveFive)))
                rec.run(seconds: 10 * minute)
                rec.send(.settingsChanged(preset(.twentyFiveFive)))
                rec.run(until: { $0.isPendingFull }, limit: hour)
            },
            TimelineScenario(name: "settings-changed-after-a-skip-keeps-the-fresh-interval") { rec in
                toHeadsUp(rec)
                rec.advance(4)
                rec.send(.userSkip)
                rec.run(seconds: 5 * minute)
                rec.send(.settingsChanged(preset(.fiftyFiveFive, behaviour: .pause)))
                rec.run(seconds: 10)
            },
            TimelineScenario(name: "settings-micro-breaks-turned-off-and-on") { rec in
                rec.run(seconds: 10 * minute)
                var off = preset(.fiftyFiveFive)
                off.microEnabled = false
                rec.send(.settingsChanged(off))
                rec.run(seconds: 5 * minute)
                rec.send(.settingsChanged(preset(.fiftyFiveFive)))
                rec.run(until: { $0.isMicroCountIn }, limit: hour)
            },
            // A mode switch reaches the scheduler only as the next break's length: the break on
            // screen runs on, and the next one is planned at the new mode's length.
            TimelineScenario(name: "mode-switch-with-a-break-on-screen") { rec in
                toFullBreak(rec)
                rec.advance(30)
                rec.send(.breakLength(seconds: 600))
                rec.advance(295)
                rec.send(.breakEnded(completedBlocks: 5, totalBlocks: 5, elapsed: 325))
                rec.run(until: { $0.isPendingFull }, limit: hour)
                rec.run(until: { $0.isFullBreak }, limit: 5 * minute)
                rec.advance(240)
                rec.send(.breakEnded(completedBlocks: 2, totalBlocks: 6, elapsed: 240))
            }
        ]
    }

    // MARK: - Defer, never reset

    static var invariants: [TimelineScenario] {
        let call = SignalSnapshot(microphoneActive: true)
        return [
            // Snooze, skip, a call and a lock each move due times only; the bout start stays.
            TimelineScenario(name: "defer-never-reset-snooze-skip-call-lock-keep-the-bout") { rec in
                toHeadsUp(rec)
                rec.send(.userSnooze)
                rec.run(until: { $0.isHeadsUp }, limit: 10 * minute)
                rec.advance(4)
                rec.send(.userSkip)
                rec.run(seconds: 5 * minute)
                rec.send(.signals(call))
                rec.run(seconds: 5 * minute)
                rec.send(.signals(.quiet))
                rec.run(seconds: 130)
                rec.send(.lock)
                rec.advance(30)
                rec.send(.unlock(gapSeconds: 30))
                rec.run(seconds: 70)
            },
            TimelineScenario(name: "defer-never-reset-a-reset-absence-spends-the-deferral", config: noMicro()) { rec in
                rec.run(seconds: 50 * minute)
                rec.send(.signals(call))
                rec.run(seconds: 7 * minute)
                rec.send(.signals(.quiet))
                rec.run(seconds: 30)
                rec.send(.sleep)
                rec.advance(20 * minute)
                rec.send(.wake(gapSeconds: 20 * 60))
                rec.run(seconds: 70)
                rec.run(until: { $0.isPendingFull }, limit: hour)
                rec.send(.input(lastEventAgeSeconds: 12))
            },
            TimelineScenario(name: "defer-never-reset-a-polled-absence-is-handled-once") { rec in
                rec.run(seconds: 10 * minute)
                let idle = rec.stayAway(for: 10 * minute)
                rec.poll(idle: idle + 2)
                rec.poll(idle: 0)
                rec.run(seconds: 30, inputAge: 0)
            },
            TimelineScenario(name: "defer-never-reset-sleep-in-a-break-is-not-also-an-absence", config: pausing()) { rec in
                toHeadsUp(rec)
                rec.send(.userStartNow)
                rec.advance(4 * minute)
                rec.send(.sleep)
                rec.advance(30 * minute)
                rec.send(.wake(gapSeconds: 30 * 60))
                rec.run(seconds: 70)
            }
        ]
    }
}
