using Movez.Core.Scheduler;

namespace Movez.Core.Tests.Scheduler;

using Scheduler = Movez.Core.Scheduler.Scheduler;

/// <summary>
/// Drives a <see cref="Scheduler"/> the way the coordinator will: a manual clock, a 2 s tick, and a
/// recording of every effect so tests can assert on the order they arrive in. The port of
/// <c>SchedulerHarness</c> in <c>Tests/movezTests/SchedulerTestSupport.swift</c>.
/// </summary>
public sealed class SchedulerHarness
{
    public const double TickSeconds = 2;

    /// <summary>Monday 7 September 2026, 09:00 local — a weekday inside the default working hours.</summary>
    public static readonly DateTimeOffset MondayMorning = LocalTime(new DateTime(2026, 9, 7, 9, 0, 0, DateTimeKind.Unspecified));

    private readonly List<SchedulerEffect> effects = [];

    /// <summary>
    /// Working hours default to always-on so that tests about the core cycle are not cut short by
    /// the end of the working day; the working-hours tests pass <see cref="WorkingHours.Standard"/>.
    /// </summary>
    public SchedulerHarness(SchedulerConfig? config = null, WorkingHours? workingHours = null, DateTimeOffset? startAt = null)
    {
        var configured = config ?? new SchedulerConfig();
        configured.WorkingHours = workingHours ?? WorkingHours.AlwaysOn;
        Clock = new ManualClock(startAt ?? MondayMorning);
        Scheduler = new Scheduler(configured, Clock.Now);
    }

    public ManualClock Clock { get; }

    public Scheduler Scheduler { get; }

    public IReadOnlyList<SchedulerEffect> Effects => effects;

    public SchedulerState State => Scheduler.State;

    public SchedulerSnapshot Snapshot => Scheduler.Snapshot;

    public DateTimeOffset Start => Scheduler.Snapshot.BoutStartedAt;

    public DateTimeOffset Now => Clock.Now;

    public IReadOnlyList<string> EffectNames => effects.Select(effect => effect.Name).ToList();

    /// <summary>A wall-clock time in the machine's zone as an instant, as Swift's <c>Calendar.current.date(from:)</c>.</summary>
    public static DateTimeOffset LocalTime(DateTime wallClock) =>
        new(wallClock, TimeZoneInfo.Local.GetUtcOffset(wallClock));

    /// <summary>2026-09-<paramref name="day"/> at the given local time, as the Swift tests' <c>date(day:hour:minute:)</c>.</summary>
    public static DateTimeOffset Date(int day, int hour, int minute = 0) =>
        LocalTime(new DateTime(2026, 9, day, hour, minute, 0, DateTimeKind.Unspecified));

    public IReadOnlyList<SchedulerEffect> Send(SchedulerEvent schedulerEvent)
    {
        var produced = Scheduler.Handle(schedulerEvent, Clock.Now);
        effects.AddRange(produced);
        return produced;
    }

    /// <summary>Advances in 2 s ticks, optionally reporting continuous typing to each tick.</summary>
    public void Run(double seconds, int? inputAge = null)
    {
        double elapsed = 0;
        while (elapsed < seconds)
        {
            Clock.Advance(TickSeconds);
            elapsed += TickSeconds;
            if (inputAge is { } age)
            {
                Send(new SchedulerEvent.Input(age));
            }
            Send(new SchedulerEvent.Tick());
        }
    }

    /// <summary>Advances until <paramref name="predicate"/> holds or the budget runs out.</summary>
    public bool Run(Func<SchedulerState, bool> predicate, double limit = 4 * 3600)
    {
        double elapsed = 0;
        while (elapsed < limit)
        {
            if (predicate(Scheduler.State))
            {
                return true;
            }
            Clock.Advance(TickSeconds);
            elapsed += TickSeconds;
            Send(new SchedulerEvent.Tick());
        }
        return predicate(Scheduler.State);
    }

    public void ClearEffects() => effects.Clear();

    public bool Contains(SchedulerEffect effect) => effects.Contains(effect);
}

/// <summary>The Swift tests' <c>SchedulerState</c> extension.</summary>
public static class SchedulerStateTestExtensions
{
    public static bool IsHeadsUp(this SchedulerState state) => state is SchedulerState.HeadsUp;

    public static bool IsFullBreak(this SchedulerState state) => state is SchedulerState.FullBreak;

    public static bool IsPendingFull(this SchedulerState state) => state is SchedulerState.PendingFull;

    public static bool IsSnoozed(this SchedulerState state) => state is SchedulerState.Snoozed;

    public static bool IsMicroCountIn(this SchedulerState state) => state is SchedulerState.MicroCountIn;

    public static bool IsMicroRunning(this SchedulerState state) => state is SchedulerState.MicroRunning;

    public static bool IsSitting(this SchedulerState state) => state == new SchedulerState.Sitting();
}

/// <summary>
/// Swift's <c>XCTAssertDate</c>: dates compared to within an accuracy, which keeps the intent
/// readable when a tick's granularity makes an exact match the wrong assertion.
/// </summary>
public static class DateAssert
{
    public static void Equal(DateTimeOffset? expected, DateTimeOffset? actual, double accuracy = 1, string message = "")
    {
        if (expected is not { } wanted || actual is not { } got)
        {
            Assert.True(expected == actual, $"{message} (expected {expected}, got {actual})");
            return;
        }
        var difference = Math.Abs((got - wanted).TotalSeconds);
        Assert.True(difference <= accuracy, $"{message} (expected {wanted:O}, got {got:O}, {difference} s apart)");
    }
}
