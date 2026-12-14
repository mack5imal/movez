import Foundation
@testable import movez

extension TimelineScenarios {
    // MARK: - Sleep, lock and wake

    static var sleepAndLock: [TimelineScenario] {
        [
            TimelineScenario(name: "sleep-ten-minutes-resets", config: SchedulerConfig()) { rec in
                rec.run(seconds: 10 * minute)
                rec.send(.sleep)
                rec.advance(10 * minute)
                rec.send(.wake(gapSeconds: 600))
                rec.run(seconds: 70)
            },
            TimelineScenario(name: "sleep-ten-minutes-pauses", config: pausing()) { rec in
                rec.run(seconds: 10 * minute)
                rec.send(.sleep)
                rec.advance(10 * minute)
                rec.send(.wake(gapSeconds: 600))
                rec.run(seconds: 70)
            },
            TimelineScenario(name: "sleep-inside-a-break-short-gap-resumes-it") { rec in
                toHeadsUp(rec)
                rec.send(.userStartNow)
                rec.advance(60)
                rec.send(.sleep)
                rec.advance(120)
                rec.send(.wake(gapSeconds: 120))
                rec.run(seconds: 70)
                rec.advance(265)
                rec.send(.breakEnded(completedBlocks: 5, totalBlocks: 5, elapsed: 325))
            },
            TimelineScenario(name: "sleep-across-a-break-ends-it-by-the-completion-rule") { rec in
                toHeadsUp(rec)
                rec.send(.userStartNow)
                rec.advance(3 * minute)
                rec.send(.sleep)
                rec.advance(20 * minute)
                rec.send(.wake(gapSeconds: 1200))
                rec.run(until: { $0.isSitting }, limit: 5 * minute)
                rec.run(seconds: 10)
            },
            TimelineScenario(name: "sleep-five-hours-is-standby") { rec in
                toHeadsUp(rec)
                rec.advance(4)
                rec.send(.userSkip)
                rec.send(.sleep)
                rec.advance(5 * hour)
                rec.send(.wake(gapSeconds: 5 * 3600))
                rec.run(seconds: 70)
            },
            TimelineScenario(name: "sleep-a-later-wake-cannot-shrink-the-absence") { rec in
                rec.run(seconds: 10 * minute)
                rec.send(.sleep)
                rec.advance(20 * minute)
                rec.send(.wake(gapSeconds: 1200))
                rec.advance(2)
                rec.send(.unlock(gapSeconds: 2))
                rec.poll(idle: 0)
                rec.run(seconds: 70)
            },
            TimelineScenario(name: "unreported-sleep-found-by-a-tick-gap") { rec in
                rec.run(seconds: 10 * minute)
                rec.advance(15 * minute)
                rec.send(.gapDetected(seconds: 900))
                rec.run(seconds: 70)
            },
            TimelineScenario(name: "unreported-short-gap-changes-nothing") { rec in
                rec.run(seconds: 10 * minute)
                rec.advance(30)
                rec.send(.gapDetected(seconds: 30))
                rec.run(seconds: 70)
            },
            TimelineScenario(name: "lock-ten-seconds-is-a-no-op") { rec in
                rec.run(seconds: 10 * minute)
                rec.send(.lock)
                rec.advance(10)
                rec.send(.unlock(gapSeconds: 10))
                rec.run(seconds: 70)
            },
            TimelineScenario(name: "lock-ten-minutes-then-unlock") { rec in
                rec.run(seconds: 10 * minute)
                rec.send(.lock)
                rec.advance(10 * minute)
                rec.send(.unlock(gapSeconds: 600))
                rec.poll(idle: 0)
                rec.run(seconds: 70)
            },
            TimelineScenario(name: "lock-during-a-snooze-keeps-the-snooze") { rec in
                toHeadsUp(rec)
                rec.send(.userSnooze)
                rec.run(seconds: minute)
                rec.send(.lock)
                rec.advance(20)
                rec.send(.unlock(gapSeconds: 20))
                rec.run(until: { $0.isHeadsUp }, limit: 10 * minute)
            }
        ]
    }

    // MARK: - Calls, screen sharing and fullscreen

    static var suppression: [TimelineScenario] {
        let call = SignalSnapshot(microphoneActive: true)
        let share = SignalSnapshot(screenCaptureActive: true)
        let fullscreen = SignalSnapshot(fullscreenActive: true)
        return [
            TimelineScenario(name: "call-defers-a-due-break-and-releases-it") { rec in
                rec.run(seconds: 50 * minute)
                rec.send(.signals(call))
                rec.run(seconds: 45 * minute)
                rec.send(.signals(.quiet))
                rec.run(seconds: 130)
                rec.send(.input(lastEventAgeSeconds: 12))
                rec.run(seconds: 20)
            },
            TimelineScenario(name: "call-back-inside-the-grace-suppresses-again", config: noMicro()) { rec in
                rec.run(seconds: 50 * minute)
                rec.send(.signals(call))
                rec.run(seconds: 7 * minute)
                rec.send(.signals(.quiet))
                rec.run(seconds: 60)
                rec.send(.signals(call))
                rec.run(seconds: 3 * minute)
                rec.send(.signals(.quiet))
                rec.run(seconds: 130)
            },
            TimelineScenario(name: "screen-share-defers-a-due-break") { rec in
                rec.run(seconds: 52 * minute)
                rec.send(.signals(share))
                rec.run(seconds: 10 * minute)
                rec.send(.signals(.quiet))
                rec.run(until: { $0.isHeadsUp }, limit: 10 * minute)
            },
            TimelineScenario(name: "fullscreen-defers-a-due-break") { rec in
                rec.run(seconds: 54 * minute)
                rec.send(.signals(fullscreen))
                rec.run(seconds: 5 * minute)
                rec.send(.signals(.quiet))
                rec.run(until: { $0.isHeadsUp }, limit: 10 * minute)
            },
            // The exceptions list is applied inside the fullscreen reading, before the scheduler
            // (`SignalAggregator`): an excepted app arrives as a quiet reading, so the break due
            // under it is served on time. Once the break is on screen, a non-excepted fullscreen
            // app does not interrupt it either.
            TimelineScenario(name: "fullscreen-exception-reads-quiet-and-the-break-is-served") { rec in
                rec.run(seconds: 54 * minute)
                rec.send(.signals(.quiet))
                toFullBreak(rec)
                rec.send(.signals(fullscreen))
                rec.advance(325)
                rec.send(.breakEnded(completedBlocks: 5, totalBlocks: 5, elapsed: 325))
                rec.send(.signals(.quiet))
                rec.run(seconds: 10)
            },
            TimelineScenario(name: "call-swallows-a-micro-break") { rec in
                rec.run(seconds: 29 * minute)
                rec.send(.signals(call))
                rec.run(seconds: 5 * minute)
                rec.send(.signals(.quiet))
                rec.run(seconds: 3 * minute)
            }
        ]
    }

    // MARK: - Pause and working hours

    static var pauseAndHours: [TimelineScenario] {
        [
            TimelineScenario(name: "pause-for-extend-and-run-out") { rec in
                rec.run(seconds: 35 * minute)
                rec.send(.userPause(seconds: 30 * 60))
                rec.send(.userExtendPause(seconds: 15 * 60))
                rec.run(until: { $0.isSitting }, limit: hour)
                rec.run(seconds: 10)
            },
            TimelineScenario(name: "pause-resumed-by-hand-and-by-a-break") { rec in
                rec.run(seconds: 20 * minute)
                rec.send(.userPause(seconds: 2 * 3600))
                rec.advance(minute)
                rec.send(.userResume)
                rec.send(.userPause(seconds: 2 * 3600))
                rec.send(.userTakeBreakNow)
                rec.advance(325)
                rec.send(.breakEnded(completedBlocks: 5, totalBlocks: 5, elapsed: 325))
            },
            TimelineScenario(name: "focus-filter-pauses-and-lifts-only-its-own") { rec in
                rec.run(seconds: 20 * minute)
                rec.send(.focusFilter(paused: true))
                rec.send(.focusFilter(paused: false))
                rec.send(.userPause(seconds: 3600))
                rec.send(.focusFilter(paused: false))
                rec.run(seconds: 10)
            },
            TimelineScenario(name: "rest-of-day-pause-runs-across-the-end-of-hours",
                             hours: .standard, hoursLabel: "standard", startAt: day(0, plus: 8 * hour)) { rec in
                rec.run(seconds: 10)
                rec.send(.userPause(seconds: nil))
                rec.run(seconds: hour + 2 * minute)
                rec.advance(14 * hour + 56 * minute)
                rec.send(.tick)
                rec.run(seconds: 3 * minute)
            },
            TimelineScenario(name: "working-hours-end-mid-bout",
                             hours: .standard, hoursLabel: "standard", startAt: day(0, plus: 8 * hour + 40 * minute)) { rec in
                rec.run(seconds: 25 * minute)
            },
            TimelineScenario(name: "working-hours-start-opens-a-fresh-interval",
                             hours: .standard, hoursLabel: "standard", startAt: day(6, plus: 23 * hour)) { rec in
                rec.run(seconds: 10)
                rec.advance(90 * minute)
                rec.send(.tick)
                rec.run(seconds: 10)
            },
            TimelineScenario(name: "saturday-ad-hoc-session-started-and-ended",
                             hours: .standard, hoursLabel: "standard", startAt: day(5, plus: 101 * minute)) { rec in
                rec.run(seconds: 10)
                rec.send(.userStartSession)
                rec.run(seconds: 5 * minute)
                rec.send(.userEndSession)
                rec.run(seconds: 10)
            },
            TimelineScenario(name: "ad-hoc-session-ends-at-midnight",
                             hours: .standard, hoursLabel: "standard", startAt: day(5, plus: 13 * hour)) { rec in
                rec.run(seconds: 10)
                rec.send(.userStartSession)
                rec.advance(3 * hour)
                rec.send(.tick)
                rec.run(seconds: 10)
            },
            TimelineScenario(name: "local-midnight-rolls-the-day", startAt: day(0, plus: 13 * hour + 30 * minute)) { rec in
                toHeadsUp(rec)
                rec.advance(4)
                rec.send(.userSkip)
                rec.run(seconds: 45 * minute)
            }
        ]
    }
}
