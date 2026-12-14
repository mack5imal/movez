using System.Globalization;
using Movez.Core.Library;

namespace Movez.Core.Scheduler;

/// <summary>One day's working window, as minutes from local midnight.</summary>
public readonly record struct DayHours(bool Enabled, int StartMinutes, int EndMinutes)
{
    public static DayHours Off { get; } = new(false, 9 * 60, 18 * 60);

    public static DayHours NineToSix { get; } = new(true, 9 * 60, 18 * 60);

    public bool IsValid => !Enabled || StartMinutes < EndMinutes;

    /// <summary>"9:00" — no leading zero on the hour, which is how the settings window shows it.</summary>
    public static string LabelFor(int minutes) =>
        string.Create(CultureInfo.InvariantCulture, $"{minutes / 60}:{minutes % 60:D2}");

    /// <remarks>Swift's <c>label</c> property; the static <c>label(minutes:)</c> is <see cref="LabelFor"/>.</remarks>
    public string Label => $"{LabelFor(StartMinutes)}–{LabelFor(EndMinutes)}";
}

/// <summary>Why a set of working hours cannot be saved.</summary>
public abstract record WorkingHoursError
{
    private WorkingHoursError()
    {
    }

    public sealed record EndNotAfterStart(string WeekdayLabel) : WorkingHoursError
    {
        public override string ErrorDescription =>
            $"{WeekdayLabel} ends before it starts. Working hours cannot cross midnight.";
    }

    public abstract string ErrorDescription { get; }
}

/// <summary>
/// One window per day. The scheduler stays quiet outside it unless the user starts a session by hand.
/// </summary>
/// <remarks>
/// A value, as Swift's struct is: <see cref="Days"/> is immutable, and <see cref="SetDay"/> replaces
/// it rather than writing into an array another copy shares.
/// </remarks>
public record struct WorkingHours
{
    /// <summary>Weekday numbers (1 is Sunday) in display order, Monday first.</summary>
    public static readonly IReadOnlyList<int> DisplayOrder = [2, 3, 4, 5, 6, 7, 1];

    public static readonly IReadOnlyList<string> ShortNames = ["Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat"];

    /// <summary>
    /// Takes the days indexed by weekday − 1, so index 0 is Sunday. Anything but seven days falls
    /// back to nine to six every day: the days are indexed by weekday everywhere, so a saved blob
    /// with the wrong number of entries would be a crash rather than a wrong answer.
    /// </summary>
    public WorkingHours(IEnumerable<DayHours> days)
    {
        var list = days.ToList();
        Days = new ValueList<DayHours>(list.Count == 7 ? list : Enumerable.Repeat(DayHours.NineToSix, 7));
    }

    /// <summary>Every day, all day — the shape the tests use when working hours are not what is under test.</summary>
    public static WorkingHours AlwaysOn { get; } = new(Enumerable.Repeat(new DayHours(true, 0, 24 * 60), 7));

    public static WorkingHours Standard { get; } = new([
        DayHours.Off,        // Sunday
        DayHours.NineToSix,  // Monday
        DayHours.NineToSix,
        DayHours.NineToSix,
        DayHours.NineToSix,
        DayHours.NineToSix,  // Friday
        DayHours.Off,        // Saturday
    ]);

    /// <summary>Indexed by weekday − 1, so index 0 is Sunday.</summary>
    public ValueList<DayHours> Days { get; private set; }

    /// <summary>Swift's <c>days[index] = day</c>.</summary>
    public void SetDay(int index, DayHours day)
    {
        var days = Days.ToArray();
        days[index] = day;
        Days = new ValueList<DayHours>(days);
    }

    public readonly DayHours Hours(DateTimeOffset date, SchedulerCalendar calendar) =>
        Days[(calendar.Weekday(date) - 1) % 7];

    public readonly bool IsWithin(DateTimeOffset date, SchedulerCalendar calendar)
    {
        var day = Hours(date, calendar);
        if (!day.Enabled)
        {
            return false;
        }
        var minutes = Minutes(date, calendar);
        return minutes >= day.StartMinutes && minutes < day.EndMinutes;
    }

    /// <summary>The next time the working day opens, searching up to a week ahead.</summary>
    public readonly DateTimeOffset? NextStart(DateTimeOffset after, SchedulerCalendar calendar) =>
        Boundary(after, calendar, day => day.StartMinutes);

    /// <summary>The next time the working day closes.</summary>
    public readonly DateTimeOffset? NextEnd(DateTimeOffset after, SchedulerCalendar calendar) =>
        Boundary(after, calendar, day => day.EndMinutes);

    /// <summary>Today's closing time, used by "Pause for the rest of the day".</summary>
    public readonly DateTimeOffset? EndOfToday(DateTimeOffset date, SchedulerCalendar calendar)
    {
        var day = Hours(date, calendar);
        if (!day.Enabled)
        {
            return null;
        }
        return Moment(date, day.EndMinutes, calendar);
    }

    private readonly DateTimeOffset? Boundary(DateTimeOffset after, SchedulerCalendar calendar, Func<DayHours, int> selector)
    {
        for (var offset = 0; offset <= 8; offset++)
        {
            var candidateDay = calendar.AddingDays(offset, after);
            var day = Hours(candidateDay, calendar);
            if (!day.Enabled)
            {
                continue;
            }
            var moment = Moment(candidateDay, selector(day), calendar);
            if (moment > after)
            {
                return moment;
            }
        }
        return null;
    }

    public readonly IReadOnlyList<WorkingHoursError> Validate()
    {
        var errors = new List<WorkingHoursError>();
        foreach (var weekday in DisplayOrder)
        {
            if (!Days[weekday - 1].IsValid)
            {
                errors.Add(new WorkingHoursError.EndNotAfterStart(ShortNames[weekday - 1]));
            }
        }
        return errors;
    }

    /// <summary>"Mon–Fri · 9:00–18:00", collapsing runs of consecutive days that share a window.</summary>
    public readonly string Summary()
    {
        var groups = new List<DayRun>();
        for (var position = 0; position < DisplayOrder.Count; position++)
        {
            var day = Days[DisplayOrder[position] - 1];
            if (!day.Enabled)
            {
                continue;
            }
            if (groups.Count > 0 && groups[^1].Hours == day && groups[^1].Last == position - 1)
            {
                groups[^1] = groups[^1] with { Last = position };
            }
            else
            {
                groups.Add(new DayRun(position, position, day));
            }
        }
        return groups.Count == 0 ? "Off" : string.Join(", ", groups.Select(group => group.Label));
    }

    /// <summary>The wall-clock minutes since midnight <paramref name="date"/> reads as.</summary>
    public static int Minutes(DateTimeOffset date, SchedulerCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        var (hour, minute) = calendar.HourAndMinute(date);
        return hour * 60 + minute;
    }

    /// <summary>A wall-clock time on the day a date falls on.</summary>
    /// <remarks>
    /// Built with the calendar rather than by adding seconds to midnight: on the two days a year the
    /// clocks change, midnight plus nine hours is not nine o'clock, and every working-hours boundary
    /// — the off-hours menu, "rest of the day", the day-reset check — would be an hour out.
    /// </remarks>
    public static DateTimeOffset Moment(DateTimeOffset dayOf, int minutes, SchedulerCalendar calendar)
    {
        ArgumentNullException.ThrowIfNull(calendar);
        var midnight = calendar.StartOfDay(dayOf);
        if (minutes >= 24 * 60)
        {
            return calendar.AddingDays(1, midnight);
        }
        return calendar.SettingTime(minutes / 60, minutes % 60, midnight);
    }

    /// <summary>A run of consecutive days sharing one window, as positions in <see cref="DisplayOrder"/>.</summary>
    private readonly record struct DayRun(int First, int Last, DayHours Hours)
    {
        public string Label
        {
            get
            {
                var firstName = ShortNames[DisplayOrder[First] - 1];
                var lastName = ShortNames[DisplayOrder[Last] - 1];
                var days = First == Last ? firstName : $"{firstName}–{lastName}";
                return $"{days} · {Hours.Label}";
            }
        }
    }
}
