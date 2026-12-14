namespace Movez.Core.Strength;

/// <summary>How full the rep meter is.</summary>
/// <remarks>
/// Swift's <c>RepPacerState.Level</c>, an enum with two payload cases: <c>smooth(Double)</c> and
/// <c>stepped(filled:)</c>. The stepped form is what Reduce Motion asks for: whole segments only,
/// so that nothing on screen moves between reps.
/// </remarks>
public readonly record struct RepPacerLevel
{
    private RepPacerLevel(bool isStepped, double fill, int filled)
    {
        IsStepped = isStepped;
        Fill = fill;
        Filled = filled;
    }

    public bool IsStepped { get; }

    /// <summary>The smooth fill, 0 to 1; 0 on a stepped level.</summary>
    public double Fill { get; }

    /// <summary>The whole segments filled; 0 on a smooth level.</summary>
    public int Filled { get; }

    public static RepPacerLevel Smooth(double fill) => new(false, fill, 0);

    public static RepPacerLevel Stepped(int filled) => new(true, 0, filled);
}

/// <summary>What the rep meter shows at one moment of a set.</summary>
public sealed record RepPacerState
{
    public enum StageKind
    {
        /// <summary>A rep is under way.</summary>
        Rep,

        /// <summary>
        /// The cue between the two sides of a per-side set: the meter empties and the counter reads
        /// "Switch sides".
        /// </summary>
        SwitchSides,

        /// <summary>Every rep is done; the set's grace runs on the set clock with the meter still.</summary>
        Finished,
    }

    /// <summary>Where the fill is within the current rep.</summary>
    public enum PhaseKind
    {
        Rising,
        Holding,
        Falling,

        /// <summary>Between reps' worth of motion: the switch cue and after the last rep.</summary>
        Still,
    }

    /// <summary>What the chevron shows, so that direction never depends on colour alone.</summary>
    public enum DirectionKind
    {
        Up,
        Down,
        Hold,
        Paused,
        Stopped,
    }

    public required StageKind Stage { get; init; }

    /// <summary>1-based, counting a side at a time on a per-side set.</summary>
    public required int Rep { get; init; }

    /// <summary>The reps the counter counts to, a side on a per-side set.</summary>
    public required int Total { get; init; }

    /// <summary>0 for the first side (or a two-sided set), 1 from the switch cue on.</summary>
    public required int SideIndex { get; init; }

    public required PhaseKind Phase { get; init; }

    public required DirectionKind Direction { get; init; }

    public required RepPacerLevel Level { get; init; }

    /// <summary>"Rep 7 of 12", or "Switch sides" during the cue.</summary>
    public string Counter => Stage == StageKind.SwitchSides
        ? "Switch sides"
        : string.Create(System.Globalization.CultureInfo.InvariantCulture, $"Rep {Rep} of {Total}");
}

/// <summary>The rep meter's model: where a set's reps are as a function of the seconds it has run.</summary>
/// <remarks>
/// It knows nothing about strength mode, the library or the clock. It is handed a rep count and a
/// pace and asked about one moment, so a later mode can drive the same meter with its own numbers,
/// and a pause is nothing more than asking about the same moment again.
/// </remarks>
public sealed record RepPacer
{
    public int Reps { get; }

    public bool PerSide { get; }

    /// <summary>The pause at the top of each rep, zero for most doses.</summary>
    public int HoldSeconds { get; }

    /// <summary>One rep's rise and fall together; half of it is the rise.</summary>
    public int PaceSeconds { get; }

    public int SwitchSidesSeconds { get; }

    private RepPacer(int reps, bool perSide, int holdSeconds, int paceSeconds, int switchSidesSeconds)
    {
        Reps = reps;
        PerSide = perSide;
        HoldSeconds = holdSeconds;
        PaceSeconds = paceSeconds;
        SwitchSidesSeconds = switchSidesSeconds;
    }

    /// <summary>
    /// Swift's failable initialiser: null for a dose the meter cannot count (a time, a hold or a
    /// slow multi-part move, which has no meter at all).
    /// </summary>
    public static RepPacer? Make(int? reps, bool perSide, int? holdSeconds, int paceSeconds, int switchSidesSeconds)
    {
        if (reps is not { } count || count <= 0 || paceSeconds <= 0)
        {
            return null;
        }
        return new RepPacer(count, perSide, Math.Max(0, holdSeconds ?? 0), paceSeconds, switchSidesSeconds);
    }

    /// <summary>One rep, hold included.</summary>
    public double RepSeconds => PaceSeconds + HoldSeconds;

    /// <summary>Every rep of one side.</summary>
    public double SideSeconds => Reps * RepSeconds;

    /// <summary>When the meter stops: both sides and the cue between them on a per-side set.</summary>
    public double MeterSeconds => PerSide ? SideSeconds * 2 + SwitchSidesSeconds : SideSeconds;

    /// <summary>The meter <paramref name="elapsed"/> seconds into the set.</summary>
    /// <param name="elapsed">Seconds since the set began.</param>
    /// <param name="paused">Shows the paused chevron; the caller freezes <paramref name="elapsed"/> itself.</param>
    /// <param name="stepped">Reduce Motion's whole-segment output.</param>
    public RepPacerState State(double elapsed, bool paused = false, bool stepped = false)
    {
        elapsed = Math.Max(0, elapsed);
        var sideIndex = 0;
        var sideElapsed = elapsed;

        if (PerSide && elapsed >= SideSeconds)
        {
            sideIndex = 1;
            var cueEnds = SideSeconds + SwitchSidesSeconds;
            if (elapsed < cueEnds)
            {
                return Make(RepPacerState.StageKind.SwitchSides, Reps, 1, RepPacerState.PhaseKind.Still, 0, 0, paused, stepped);
            }
            sideElapsed = elapsed - cueEnds;
        }

        if (!(sideElapsed < SideSeconds))
        {
            return Make(RepPacerState.StageKind.Finished, Reps, sideIndex, RepPacerState.PhaseKind.Still, 0, Reps, paused, stepped);
        }

        var index = Math.Min(Reps - 1, (int)Math.Floor(sideElapsed / RepSeconds));
        var within = sideElapsed - index * RepSeconds;
        var half = PaceSeconds / 2.0;
        RepPacerState.PhaseKind phase;
        double fill;
        if (within < half)
        {
            phase = RepPacerState.PhaseKind.Rising;
            fill = EaseInOutSine(within / half);
        }
        else if (within < half + HoldSeconds)
        {
            phase = RepPacerState.PhaseKind.Holding;
            fill = 1;
        }
        else
        {
            phase = RepPacerState.PhaseKind.Falling;
            fill = 1 - EaseInOutSine((within - half - HoldSeconds) / half);
        }
        return Make(RepPacerState.StageKind.Rep, index + 1, sideIndex, phase, fill, index, paused, stepped);
    }

    private RepPacerState Make(
        RepPacerState.StageKind stage,
        int rep,
        int side,
        RepPacerState.PhaseKind phase,
        double fill,
        int filled,
        bool paused,
        bool stepped)
    {
        var direction = paused
            ? RepPacerState.DirectionKind.Paused
            : phase switch
            {
                RepPacerState.PhaseKind.Rising => RepPacerState.DirectionKind.Up,
                RepPacerState.PhaseKind.Holding => RepPacerState.DirectionKind.Hold,
                RepPacerState.PhaseKind.Falling => RepPacerState.DirectionKind.Down,
                _ => RepPacerState.DirectionKind.Stopped,
            };
        return new RepPacerState
        {
            Stage = stage,
            Rep = rep,
            Total = Reps,
            SideIndex = side,
            Phase = phase,
            Direction = direction,
            Level = stepped ? RepPacerLevel.Stepped(filled) : RepPacerLevel.Smooth(Math.Min(1, Math.Max(0, fill))),
        };
    }

    /// <summary>The design's even rhythm: slow at the ends of a rep, quickest through the middle.</summary>
    public static double EaseInOutSine(double fraction)
    {
        fraction = Math.Min(1, Math.Max(0, fraction));
        return (1 - Math.Cos(Math.PI * fraction)) / 2;
    }
}
