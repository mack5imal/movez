using System.Globalization;
using System.Text.Json;
using Movez.Core.Scheduler;
using Movez.Core.Tests.Parity;
using Movez.Core.Tests.Routine;

namespace Movez.Core.Tests.Scheduler;

/// <summary>
/// Replays the scheduler timelines the Mac app recorded (<c>WindowsReferenceTimelines</c>,
/// DECISIONS 91): every scenario's events are sent to the C# scheduler at the recorded instants,
/// and the effects it returns, the transitions it logs and its final snapshot must be the ones
/// in <c>Tests/movezTests/Fixtures/scheduler-timelines.json</c>, value for value.
/// </summary>
/// <remarks>
/// The fixture was recorded with the process in UTC, so the replay runs the scheduler's calendar
/// in UTC too, whatever this machine's zone. It is read from where the Mac app keeps it and never
/// written from here: when the two disagree, the port is wrong.
/// </remarks>
[Trait("Category", "Fixture")]
public sealed class TimelineReplayTests
{
    public static string FixturePath => Path.Combine(
        RoutineTestSupport.RepoRoot, "Tests", "movezTests", "Fixtures", "scheduler-timelines.json");

    /// <summary>The recorder's anchor, Monday 2026-09-07 09:00 in the fixture's zone (UTC); every atMs counts from it.</summary>
    public static readonly DateTimeOffset Anchor = new(2026, 9, 7, 9, 0, 0, TimeSpan.Zero);

    [Fact]
    public void testSchedulerTimelinesMatchTheRecordedFixture()
    {
        var fixture = LoadFixture();
        Assert.Equal("UTC", fixture["format"]?["timeZone"]?.Text);
        var scenarios = fixture["scenarios"]!.Items;
        Assert.True(scenarios.Count >= 40, $"only {scenarios.Count} scenarios");
        var names = scenarios.Select(scenario => scenario["name"]!.Text).ToList();
        Assert.True(names.Distinct().Count() == names.Count, "scenario names must be unique");

        foreach (var scenario in scenarios)
        {
            var replay = Replay(scenario);
            foreach (var section in new[] { "config", "effects", "transitions", "finalSnapshot" })
            {
                var difference = ReferenceJson.FirstDifference(scenario[section]!, replay[section]!, section);
                Assert.True(difference is null, $"{scenario["name"]!.Text}: {difference}");
            }
        }
        Console.WriteLine(string.Create(CultureInfo.InvariantCulture, $"timelines: {scenarios.Count} scenarios compared"));
    }

    /// <summary>
    /// Each replay's transitions end with the snapshot's own log, so the ring-buffer diff that
    /// finds the transitions an event appended misses nothing.
    /// </summary>
    [Fact]
    public void testTheRecordedTransitionsEndWithTheSnapshotsOwnLog()
    {
        foreach (var scenario in LoadFixture()["scenarios"]!.Items)
        {
            var replay = Replay(scenario);
            var name = scenario["name"]!.Text;
            var recorded = replay["transitions"]!.Items;
            var log = replay.Log;
            Assert.True(recorded.Count >= log.Count, name);
            var tail = recorded.Skip(recorded.Count - log.Count).Select(item => item.CompactText).ToList();
            var expected = log.Select(transition => TransitionJson(replay.Dump, transition).CompactText).ToList();
            Assert.Equal(expected, tail);
        }
    }

    // MARK: - Replay

    /// <summary>What a replay produced, keyed like the fixture's scenario object.</summary>
    private sealed class ReplayResult(ReferenceDump dump, IReadOnlyList<Transition> log, Dictionary<string, ReferenceJson> sections)
    {
        public ReferenceDump Dump { get; } = dump;

        public IReadOnlyList<Transition> Log { get; } = log;

        public ReferenceJson? this[string key] => sections.GetValueOrDefault(key);
    }

    private static ReferenceJson LoadFixture()
    {
        using var document = JsonDocument.Parse(File.ReadAllText(FixturePath));
        return ReferenceJson.From(document.RootElement);
    }

    /// <summary>
    /// Builds the harness the recorder had, sends every event at its instant, and writes down what
    /// came back as <c>TimelineRecorder</c> does.
    /// </summary>
    private static ReplayResult Replay(ReferenceJson scenario)
    {
        using var zone = SchedulerCalendar.OverrideCurrentTimeZone(TimeZoneInfo.Utc);
        var dump = new ReferenceDump(Anchor);
        var hours = scenario["hours"]!.Text switch
        {
            "alwaysOn" => WorkingHours.AlwaysOn,
            "standard" => WorkingHours.Standard,
            var other => throw new InvalidOperationException($"unknown hours {other}"),
        };
        var harness = new SchedulerHarness(DecodeConfig(scenario["config"]!), hours, At(scenario["startAtMs"]!));
        var initialConfig = dump.Json(harness.Scheduler.Config);

        var effects = new List<ReferenceJson>();
        var transitions = new List<ReferenceJson>();
        IReadOnlyList<Transition> lastLog = harness.Snapshot.Transitions.Transitions;
        foreach (var (atMs, schedulerEvent) in Events(scenario["events"]!))
        {
            harness.Clock.Set(Anchor.AddMilliseconds(atMs));
            foreach (var effect in harness.Send(schedulerEvent))
            {
                effects.Add(ReferenceJson.Map(("atMs", ReferenceJson.Number(atMs)), ("effect", dump.Json(effect))));
            }
            var current = harness.Snapshot.Transitions.Transitions;
            transitions.AddRange(FreshTransitions(lastLog, current).Select(transition => TransitionJson(dump, transition)));
            lastLog = current;
        }

        return new ReplayResult(dump, lastLog, new Dictionary<string, ReferenceJson>
        {
            ["config"] = initialConfig,
            ["effects"] = ReferenceJson.List(effects),
            ["transitions"] = ReferenceJson.List(transitions),
            ["finalSnapshot"] = dump.Json(harness.Snapshot),
        });
    }

    /// <summary>
    /// The transitions an event appended. The log is a ring of twenty, so the new ones are what
    /// follows the longest overlap between the old log's tail and the new log's head.
    /// </summary>
    private static IEnumerable<Transition> FreshTransitions(IReadOnlyList<Transition> previous, IReadOnlyList<Transition> current)
    {
        for (var drop = 0; drop <= previous.Count; drop++)
        {
            var kept = previous.Skip(drop).ToList();
            if (current.Take(kept.Count).SequenceEqual(kept))
            {
                return current.Skip(kept.Count).ToList();
            }
        }
        return current;
    }

    private static ReferenceJson TransitionJson(ReferenceDump dump, Transition transition) => ReferenceJson.Map(
        ("atMs", dump.Json(transition.At)),
        ("from", ReferenceJson.Literal(transition.From.Name)),
        ("to", ReferenceJson.Literal(transition.To.Name)),
        ("reason", ReferenceJson.Literal(transition.Reason)));

    /// <summary>The events in order with their instants, the folded runs unfolded.</summary>
    private static IEnumerable<(long AtMs, SchedulerEvent Event)> Events(ReferenceJson events)
    {
        foreach (var entry in events.Items)
        {
            var atMs = Long(entry["atMs"]!);
            if (entry["event"] is { } single)
            {
                yield return (atMs, DecodeEvent(single));
                continue;
            }
            var every = Long(entry["everyMs"]!);
            var times = Long(entry["times"]!);
            var group = entry["events"]!.Items.Select(DecodeEvent).ToList();
            for (var index = 0L; index < times; index++)
            {
                foreach (var schedulerEvent in group)
                {
                    yield return (atMs + (index * every), schedulerEvent);
                }
            }
        }
    }

    // MARK: - Decoding the recorded values

    private static DateTimeOffset At(ReferenceJson milliseconds) => Anchor.AddMilliseconds(Long(milliseconds));

    private static long Long(ReferenceJson number) => long.Parse(number.Text, CultureInfo.InvariantCulture);

    private static int Int(ReferenceJson number) => int.Parse(number.Text, CultureInfo.InvariantCulture);

    private static bool Bool(ReferenceJson flag) => flag.Kind == ReferenceJson.JsonKind.Flag && flag.Text == "true";

    private static int? OptionalInt(ReferenceJson? number) =>
        number is null || number.Kind == ReferenceJson.JsonKind.Null ? null : Int(number);

    private static SchedulerEvent DecodeEvent(ReferenceJson json)
    {
        var name = json.Kind == ReferenceJson.JsonKind.Text ? json.Text : json["case"]!.Text;
        var values = json["values"];
        ReferenceJson Value(string label) => values?[label] ?? throw new InvalidOperationException($"{name} has no {label}");
        return name switch
        {
            "tick" => new SchedulerEvent.Tick(),
            "input" => new SchedulerEvent.Input(Int(Value("lastEventAgeSeconds"))),
            "userTakeBreakNow" => new SchedulerEvent.UserTakeBreakNow(),
            "userMakeDueIn" => new SchedulerEvent.UserMakeDueIn(Int(Value("seconds"))),
            "userPause" => new SchedulerEvent.UserPause(OptionalInt(Value("seconds"))),
            "userResume" => new SchedulerEvent.UserResume(),
            "userExtendPause" => new SchedulerEvent.UserExtendPause(Int(Value("seconds"))),
            "userStartSession" => new SchedulerEvent.UserStartSession(),
            "userEndSession" => new SchedulerEvent.UserEndSession(),
            "userStartNow" => new SchedulerEvent.UserStartNow(),
            "userSnooze" => new SchedulerEvent.UserSnooze(),
            "userSkip" => new SchedulerEvent.UserSkip(),
            "breakEnded" => new SchedulerEvent.BreakEnded(
                Int(Value("completedBlocks")), Int(Value("totalBlocks")), Int(Value("elapsed"))),
            "overlayPauseExpired" => new SchedulerEvent.OverlayPauseExpired(),
            "userMicroStartNow" => new SchedulerEvent.UserMicroStartNow(),
            "userMicroSnooze" => new SchedulerEvent.UserMicroSnooze(),
            "userMicroSkip" => new SchedulerEvent.UserMicroSkip(),
            "microEnded" => new SchedulerEvent.MicroEnded(),
            "idle" => new SchedulerEvent.Idle(Int(Value("seconds"))),
            "sleep" => new SchedulerEvent.Sleep(),
            "wake" => new SchedulerEvent.Wake(Int(Value("gapSeconds"))),
            "lock" => new SchedulerEvent.Lock(),
            "unlock" => new SchedulerEvent.Unlock(Int(Value("gapSeconds"))),
            "gapDetected" => new SchedulerEvent.GapDetected(Int(Value("seconds"))),
            "signals" => new SchedulerEvent.Signals(DecodeSignals(Value("_0"))),
            "focusFilter" => new SchedulerEvent.FocusFilter(Bool(Value("paused"))),
            "settingsChanged" => new SchedulerEvent.SettingsChanged(DecodeConfig(Value("_0"))),
            "breakLength" => new SchedulerEvent.BreakLength(Int(Value("seconds"))),
            "toastReverse" => new SchedulerEvent.ToastReverse(Value("_0").Text switch
            {
                "wasSitting" => ToastReversal.WasSitting,
                var other => throw new InvalidOperationException($"unknown reversal {other}"),
            }),
            _ => throw new InvalidOperationException($"unknown scheduler event {name}"),
        };
    }

    private static SignalSnapshot DecodeSignals(ReferenceJson json) => new()
    {
        IdleSeconds = Int(json["idleSeconds"]!),
        MicrophoneActive = Bool(json["microphoneActive"]!),
        ScreenCaptureActive = Bool(json["screenCaptureActive"]!),
        FullscreenActive = Bool(json["fullscreenActive"]!),
    };

    /// <summary>
    /// A recorded <c>SchedulerConfig</c>. Its calendar is opaque in the fixture: the replay's is
    /// the current one, which runs in UTC as the recording did.
    /// </summary>
    private static SchedulerConfig DecodeConfig(ReferenceJson json)
    {
        Assert.Equal("<opaque:Calendar>", json["calendar"]!.Text);
        return new SchedulerConfig
        {
            SitSeconds = Int(json["sitSeconds"]!),
            BreakSeconds = Int(json["breakSeconds"]!),
            MicroEnabled = Bool(json["microEnabled"]!),
            MicroEverySeconds = Int(json["microEverySeconds"]!),
            MicroMinGapBeforeFullSeconds = Int(json["microMinGapBeforeFullSeconds"]!),
            MicroSeconds = Int(json["microSeconds"]!),
            MicroCountInSeconds = Int(json["microCountInSeconds"]!),
            HeadsUpSeconds = Int(json["headsUpSeconds"]!),
            InputPauseSeconds = Int(json["inputPauseSeconds"]!),
            InputWaitCapSeconds = Int(json["inputWaitCapSeconds"]!),
            SnoozeSeconds = Int(json["snoozeSeconds"]!),
            MaxSnoozesPerBreak = Int(json["maxSnoozesPerBreak"]!),
            SkipDelaySeconds = Int(json["skipDelaySeconds"]!),
            CompletionFraction = double.Parse(json["completionFraction"]!.Text, CultureInfo.InvariantCulture),
            AwayThresholdSeconds = Int(json["awayThresholdSeconds"]!),
            AwayBehaviour = json["awayBehaviour"]!.Text switch
            {
                "reset" => AwayBehaviour.Reset,
                "pause" => AwayBehaviour.Pause,
                var other => throw new InvalidOperationException($"unknown away behaviour {other}"),
            },
            WakeQuietSeconds = Int(json["wakeQuietSeconds"]!),
            PostSuppressionGraceSeconds = Int(json["postSuppressionGraceSeconds"]!),
            DeferredBadgeSeconds = Int(json["deferredBadgeSeconds"]!),
            DeferredSnoozeAllowance = Int(json["deferredSnoozeAllowance"]!),
            WorkingHours = new WorkingHours(json["workingHours"]!["days"]!.Items.Select(day =>
                new DayHours(Bool(day["enabled"]!), Int(day["startMinutes"]!), Int(day["endMinutes"]!)))),
            Calendar = SchedulerCalendar.AutoupdatingCurrent,
        };
    }
}
