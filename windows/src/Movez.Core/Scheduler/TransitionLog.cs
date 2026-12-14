using System.Globalization;
using Movez.Core.Library;

namespace Movez.Core.Scheduler;

/// <summary>One recorded state change.</summary>
public sealed record Transition(DateTimeOffset At, SchedulerState From, SchedulerState To, string Reason)
{
    /// <summary>Swift's <c>"\(at.timeIntervalSince1970)-\(from.name)-\(to.name)"</c>.</summary>
    public string Id => string.Create(
        CultureInfo.InvariantCulture,
        $"{(At - DateTimeOffset.UnixEpoch).TotalSeconds:R}-{From.Name}-{To.Name}");

    /// <summary>"09:55:00  sitting → pending_full  (full break due)", in the machine's local time.</summary>
    public string Line() => $"{TimeText(At)}  {From.Name} → {To.Name}  ({Reason})";

    /// <summary>
    /// "09:55:00": Swift's <c>TransitionLog.timeFormatter</c>, in the machine's current zone as
    /// <see cref="SchedulerCalendar.AutoupdatingCurrent"/> reads it, so a test that pins the zone
    /// pins this too.
    /// </summary>
    public static string TimeText(DateTimeOffset date) =>
        TimeZoneInfo.ConvertTime(date, SchedulerCalendar.AutoupdatingCurrent.TimeZone).ToString("HH:mm:ss", CultureInfo.InvariantCulture);
}

/// <summary>
/// The last twenty transitions, newest last. Sleep and idle bugs take a day to reproduce; this
/// ring buffer is what makes them readable after the fact.
/// </summary>
/// <remarks>
/// Immutable, so it is a value as Swift's struct is: <see cref="Appending"/> returns the longer log
/// and a snapshot copied before an append never sees it.
/// </remarks>
public sealed record TransitionLog
{
    public const int Capacity = 20;

    public TransitionLog()
    {
    }

    public TransitionLog(IEnumerable<Transition> transitions)
    {
        Transitions = new ValueList<Transition>(transitions);
    }

    public ValueList<Transition> Transitions { get; private init; } = new([]);

    public TransitionLog Appending(Transition transition)
    {
        var all = Transitions.Append(transition).ToList();
        if (all.Count > Capacity)
        {
            all.RemoveRange(0, all.Count - Capacity);
        }
        return new TransitionLog(all);
    }

    public IReadOnlyList<Transition> NewestFirst => Transitions.Reverse().ToList();

    public int Count => Transitions.Count;

    public string Rendered() => string.Join("\n", Transitions.Select(transition => transition.Line()));
}
