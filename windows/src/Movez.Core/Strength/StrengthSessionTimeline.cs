using System.Globalization;
using Movez.Core.Library;
using Movez.Core.Scheduler;

namespace Movez.Core.Strength;

/// <summary>
/// What a strength or end-range break is doing at each second, as a value driven only by the
/// times it is handed.
/// </summary>
/// <remarks>
/// The overlay's view model owns one and asks it where the break is; the views only render the
/// answer. Keeping it free of the clock, the chimes and the window system is what lets a whole
/// break replay in a test, pauses and early presses included (S11).
///
/// A strength break runs lead-in → warm-up → lead-in → set 1 → rest → set 2 → rest → set 3 →
/// cool-down, then closes. A rest's last five seconds are the next set's lead-in, so a set after a
/// rest has no lead-in of its own, and the cool-down runs straight on from the last set. An
/// end-range break is the movement-break flow: each block after its own lead-in.
///
/// Swift's is a mutable struct; this is a record class, so a copy is taken with <c>with { }</c>
/// rather than by assignment. Its segments are a <see cref="ValueList{T}"/>, so two timelines in
/// the same place compare equal as Swift's do.
/// </remarks>
public sealed record StrengthSessionTimeline
{
    /// <summary>
    /// How long a press keeps the disc from acting again. A double click, or Space pressed twice,
    /// is one intention: it ends the set, and must not also skip the rest the set just earned.
    /// </summary>
    public const double PressGuardSeconds = 1;

    /// <summary>
    /// The shape of the session, not the app's mode: a break of working sets, or the end-range
    /// break's movement-style blocks.
    /// </summary>
    public enum Flow
    {
        WorkingSets,
        EndRange,
    }

    /// <summary>
    /// A segment's kind. Swift's enum carries a number on <c>set</c>, <c>rest(beforeSet:)</c> and
    /// <c>block</c>; it is 0 on the others.
    /// </summary>
    public readonly record struct Kind
    {
        public enum KindCase
        {
            /// <summary>The moment to read what comes next; the segment after it is what it leads into.</summary>
            LeadIn,
            WarmUp,

            /// <summary>A working set, 1-based.</summary>
            Set,

            /// <summary>The rest before the given set, 1-based.</summary>
            Rest,
            CoolDown,

            /// <summary>An end-range block, 1-based.</summary>
            Block,
        }

        private Kind(KindCase value, int number)
        {
            Value = value;
            Number = number;
        }

        public KindCase Value { get; }

        public int Number { get; }

        public static Kind LeadIn => new(KindCase.LeadIn, 0);

        public static Kind WarmUp => new(KindCase.WarmUp, 0);

        public static Kind CoolDown => new(KindCase.CoolDown, 0);

        public static Kind Set(int number) => new(KindCase.Set, number);

        public static Kind Rest(int beforeSet) => new(KindCase.Rest, beforeSet);

        public static Kind Block(int number) => new(KindCase.Block, number);

        /// <summary>The segments that are a move being done, which are what a break counts as completed.</summary>
        public bool IsWork => Value is KindCase.WarmUp or KindCase.Set or KindCase.CoolDown or KindCase.Block;

        public override string ToString() => Value switch
        {
            KindCase.Set => string.Create(CultureInfo.InvariantCulture, $"set({Number})"),
            KindCase.Rest => string.Create(CultureInfo.InvariantCulture, $"rest(beforeSet: {Number})"),
            KindCase.Block => string.Create(CultureInfo.InvariantCulture, $"block({Number})"),
            _ => Value.ToString(),
        };
    }

    /// <param name="Movement">The move being done, or null for a lead-in or a rest, which show the next segment's.</param>
    /// <param name="Dose">The library's dose text; empty for the warm-up, which has no rep target.</param>
    /// <param name="Pacer">The rep meter, on a working set whose dose it can count.</param>
    /// <param name="SideSwitchAt">Seconds into the segment at which a per-side move changes to its second side.</param>
    /// <param name="Column">The strip column the segment belongs to, 0-based.</param>
    public sealed record Segment(
        Kind Kind,
        int Seconds,
        StrengthMovement? Movement,
        string Dose,
        RepPacer? Pacer,
        double? SideSwitchAt,
        int Column);

    /// <summary>
    /// Something that happened to the session. Swift's enum: <c>started(Kind)</c> (a segment
    /// began, lead-ins included), <c>setEnded(Int)</c> (a working set ended, by its clock or by
    /// Done), <c>sideSwitched</c> and <c>closed</c>.
    /// </summary>
    public readonly record struct TimelineEvent
    {
        public enum EventCase
        {
            Started,
            SetEnded,
            SideSwitched,
            Closed,
        }

        private TimelineEvent(EventCase value, Kind started, int setNumber)
        {
            Value = value;
            StartedKind = started;
            SetNumber = setNumber;
        }

        public EventCase Value { get; }

        /// <summary>The segment that began, on a <see cref="EventCase.Started"/> event.</summary>
        public Kind StartedKind { get; }

        /// <summary>The set that ended, on a <see cref="EventCase.SetEnded"/> event.</summary>
        public int SetNumber { get; }

        public static TimelineEvent Started(Kind kind) => new(EventCase.Started, kind, 0);

        public static TimelineEvent SetEnded(int number) => new(EventCase.SetEnded, default, number);

        public static TimelineEvent SideSwitched => new(EventCase.SideSwitched, default, 0);

        public static TimelineEvent Closed => new(EventCase.Closed, default, 0);

        public override string ToString() => Value switch
        {
            EventCase.Started => $"started({StartedKind})",
            EventCase.SetEnded => string.Create(CultureInfo.InvariantCulture, $"setEnded({SetNumber})"),
            EventCase.SideSwitched => "sideSwitched",
            _ => "closed",
        };
    }

    public Flow SessionFlow { get; }

    public ValueList<Segment> Segments { get; }

    public DateTimeOffset StartedAt { get; }

    /// <summary>The number of strip columns: warm-up, the sets and the cool-down, or the end-range blocks.</summary>
    public int Columns { get; }

    public int Index { get; private set; }

    /// <summary>Session seconds at which the current segment began.</summary>
    public double SegmentStart { get; private set; }

    public bool SideSwitched { get; private set; }

    public int CompletedWork { get; private set; }

    public DateTimeOffset? PausedAt { get; private set; }

    /// <summary>Every finished pause added together; the session's own time is the wall clock less this.</summary>
    public double PausedTotal { get; private set; }

    /// <summary>Session seconds of the last press that did something.</summary>
    private double? lastPressAt;

    // Building

    public StrengthSessionTimeline(StrengthBreak strengthBreak, DateTimeOffset startedAt)
    {
        var segments = new List<Segment>();
        var warmUp = strengthBreak.WarmUp;
        segments.Add(LeadInSegment(0));
        segments.Add(new Segment(
            Kind.WarmUp, warmUp.Seconds, warmUp.Movement, "", null,
            warmUp.PerSide ? warmUp.SecondsPerSide : null, 0));
        for (var offset = 0; offset < strengthBreak.Sets.Count; offset++)
        {
            var set = strengthBreak.Sets[offset];
            var column = offset + 1;
            if (offset == 0)
            {
                segments.Add(LeadInSegment(column));
            }
            else
            {
                segments.Add(new Segment(
                    Kind.Rest(set.SetNumber), StrengthTiming.RestSeconds, null, "", null, null, column));
            }
            segments.Add(WorkingSet(set, column));
        }
        var coolDown = strengthBreak.CoolDown;
        segments.Add(new Segment(
            Kind.CoolDown, coolDown.Seconds, coolDown.Movement, coolDown.ShownDose, null,
            coolDown.PerSide ? coolDown.SecondsPerSide : null, strengthBreak.Sets.Count + 1));
        SessionFlow = Flow.WorkingSets;
        Segments = new ValueList<Segment>(segments);
        Columns = strengthBreak.Sets.Count + 2;
        StartedAt = startedAt;
    }

    public StrengthSessionTimeline(EndRangeBreak endRangeBreak, DateTimeOffset startedAt)
    {
        var segments = endRangeBreak.Blocks.SelectMany((block, offset) => new[]
        {
            LeadInSegment(offset),
            new Segment(
                Kind.Block(offset + 1), block.Seconds, block.Movement, block.ShownDose, null,
                block.PerSide ? block.SecondsPerSide : null, offset),
        });
        SessionFlow = Flow.EndRange;
        Segments = new ValueList<Segment>(segments);
        Columns = endRangeBreak.Blocks.Count;
        StartedAt = startedAt;
    }

    private static Segment LeadInSegment(int column) =>
        new(Kind.LeadIn, StrengthTiming.LeadInSeconds, null, "", null, null, column);

    /// <summary>A set's length is the one its builder planned, so the overlay and the scheduler agree.</summary>
    private static Segment WorkingSet(StrengthSet set, int column)
    {
        var pacer = RepPacer.Make(
            set.Reps,
            set.PerSide,
            set.HoldSeconds,
            StrengthTiming.RepPaceSeconds,
            StrengthTiming.SwitchSidesSeconds);
        double? switchAt = null;
        if (set.PerSide)
        {
            // With a meter the sides change as the cue starts; without one, halfway.
            switchAt = pacer?.SideSeconds ?? set.PlannedSeconds / 2.0;
        }
        return new Segment(Kind.Set(set.SetNumber), set.PlannedSeconds, set.Movement, set.Dose, pacer, switchAt, column);
    }

    // Reading

    public bool IsClosed => Index >= Segments.Count;

    public bool IsPaused => PausedAt is not null;

    public Segment? Current => Index >= 0 && Index < Segments.Count ? Segments[Index] : null;

    /// <summary>The segment after the current one, which a lead-in or a rest shows.</summary>
    public Segment? Following => Index + 1 >= 0 && Index + 1 < Segments.Count ? Segments[Index + 1] : null;

    public int TotalWork => Segments.Count(segment => segment.Kind.IsWork);

    public int TotalSeconds => Segments.Aggregate(0, (total, segment) => total + segment.Seconds);

    /// <summary>
    /// The session's own seconds: they stand still while paused. Taken as Swift takes an interval
    /// (<see cref="SwiftDate"/>), so a fractional elapsed time is the Mac's to the last digit.
    /// </summary>
    public double Elapsed(DateTimeOffset now) =>
        Math.Max(0, SwiftDate.Interval(PausedAt ?? now, StartedAt) - PausedTotal);

    public double SegmentElapsed(DateTimeOffset now) => Math.Max(0, Elapsed(now) - SegmentStart);

    public double SegmentRemaining(DateTimeOffset now) =>
        Current is not { } current ? 0 : Math.Max(0, current.Seconds - SegmentElapsed(now));

    /// <summary>The rest of the segment on screen, then every later one as planned.</summary>
    public double BreakRemaining(DateTimeOffset now)
    {
        if (IsClosed)
        {
            return 0;
        }
        var later = Segments.Skip(Index + 1).Aggregate(0, (total, segment) => total + segment.Seconds);
        return SegmentRemaining(now) + later;
    }

    // Driving

    /// <summary>
    /// Catches the session up to <paramref name="now"/>. A segment that has run out hands over at
    /// its planned end, not at the moment this noticed, so late updates never stretch the break; an
    /// update late enough to cover several segments walks through each.
    /// </summary>
    public List<TimelineEvent> Update(DateTimeOffset now)
    {
        if (IsPaused)
        {
            return [];
        }
        var events = new List<TimelineEvent>();
        var time = Elapsed(now);
        while (Current is { } current && time >= SegmentStart + current.Seconds)
        {
            events.AddRange(FinishSegment(SegmentStart + current.Seconds));
        }
        if (Current is { SideSwitchAt: { } switchAt } && !SideSwitched && time - SegmentStart >= switchAt)
        {
            SideSwitched = true;
            events.Add(TimelineEvent.SideSwitched);
        }
        return events;
    }

    /// <summary>The disc, and Space on a strength break.</summary>
    /// <remarks>
    /// On a set it ends the set and starts the rest at once; on a rest it skips to the rest's last
    /// five seconds, so the next set still gets its lead-in; on the warm-up and the cool-down it
    /// moves on. A lead-in ignores it, because those seconds are for reading what comes next. On
    /// an end-range break it is the movement break's Next. Paused, nothing moves.
    /// </remarks>
    public List<TimelineEvent> Press(DateTimeOffset now)
    {
        if (IsPaused || IsClosed)
        {
            return [];
        }
        var pressedOn = Index;
        var events = Update(now);
        // A catch-up that ran the segment on screen out means the press was aimed at a segment
        // that has already ended, so it must not act on the next one, which the user never saw.
        if (Index != pressedOn || Current is not { } current)
        {
            return events;
        }
        var time = Elapsed(now);
        if (lastPressAt is { } last && time - last < PressGuardSeconds)
        {
            return events;
        }

        switch (SessionFlow, current.Kind.Value)
        {
            case (Flow.WorkingSets, Kind.KindCase.LeadIn):
                return events;
            case (Flow.WorkingSets, Kind.KindCase.Rest):
                double lead = StrengthTiming.LeadInSeconds;
                if (!(SegmentRemaining(now) > lead))
                {
                    return events;
                }
                SegmentStart = time + lead - current.Seconds;
                break;
            case (Flow.EndRange, Kind.KindCase.LeadIn):
                // As in a movement break, Next during a lead-in passes the block it leads into.
                events.AddRange(FinishSegment(time));
                events.AddRange(FinishSegment(time));
                break;
            default:
                events.AddRange(FinishSegment(time));
                break;
        }
        lastPressAt = time;
        return events;
    }

    public void Pause(DateTimeOffset now)
    {
        if (IsPaused || IsClosed)
        {
            return;
        }
        PausedAt = now;
    }

    public void Resume(DateTimeOffset now)
    {
        if (PausedAt is not { } pausedAt)
        {
            return;
        }
        PausedTotal += SwiftDate.Interval(now, pausedAt);
        PausedAt = null;
    }

    private List<TimelineEvent> FinishSegment(double nextStartsAt)
    {
        if (Current is not { } current)
        {
            return [];
        }
        var events = new List<TimelineEvent>();
        if (current.Kind.IsWork)
        {
            CompletedWork += 1;
        }
        if (current.Kind.Value == Kind.KindCase.Set)
        {
            events.Add(TimelineEvent.SetEnded(current.Kind.Number));
        }
        Index += 1;
        SegmentStart = nextStartsAt;
        SideSwitched = false;
        events.Add(Current is { } next ? TimelineEvent.Started(next.Kind) : TimelineEvent.Closed);
        return events;
    }
}
