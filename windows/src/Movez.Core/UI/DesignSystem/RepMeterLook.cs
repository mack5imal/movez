using Movez.Core.Strength;

namespace Movez.Core.UI.DesignSystem;

/// <summary>
/// What the rep meter draws for one pacer state, kept apart from the view so a test can ask which
/// look a state produces without rendering anything. The port of Swift's <c>RepMeterLook</c>, one
/// nested record per case.
/// </summary>
public abstract record RepMeterLook
{
    private RepMeterLook()
    {
    }

    /// <summary>One step of the Reduce Motion ladder, counted from the bottom.</summary>
    public enum Segment
    {
        Done,
        Current,
        Later,
    }

    /// <summary>The default look: a fill that rises and falls with each rep, and a chevron that says which.</summary>
    public sealed record Smooth(double FillHeight, RepPacerState.DirectionKind Chevron) : RepMeterLook;

    /// <summary>Reduce Motion: one whole segment per rep, nothing moving between reps.</summary>
    public sealed record Stepped(IReadOnlyList<Segment> Segments) : RepMeterLook
    {
        public bool Equals(Stepped? other) => other is not null && Segments.SequenceEqual(other.Segments);

        public override int GetHashCode() => Segments.Count;
    }

    /// <summary>Between the sides of a per-side set: the meter empties and shows the swap glyph.</summary>
    public sealed record SwitchCue : RepMeterLook;

    /// <summary>
    /// The look for <paramref name="state"/>. The pacer state is the same either way; Reduce
    /// Motion alone decides between the ladder and the fill, so the two can never disagree about
    /// where the set is.
    /// </summary>
    public static RepMeterLook Make(RepPacerState state, bool reduceMotion)
    {
        ArgumentNullException.ThrowIfNull(state);
        if (state.Stage == RepPacerState.StageKind.SwitchSides)
        {
            return new SwitchCue();
        }
        if (reduceMotion)
        {
            return new Stepped(SegmentsFor(state));
        }
        return new Smooth(FillHeightFor(Fraction(state)), state.Direction);
    }

    /// <summary>
    /// The fill's height for a fraction of a rep's travel (Swift's <c>fillHeight(for:)</c>, renamed because
    /// the smooth case carries a FillHeight): one pill's worth at rest, the whole
    /// track at the top.
    /// </summary>
    public static double FillHeightFor(double fraction)
    {
        var travel = Tokens.Metric.RepMeter.Height - Tokens.Metric.RepMeterMinFill;
        return Tokens.Metric.RepMeterMinFill + travel * Math.Min(1, Math.Max(0, fraction));
    }

    // A stepped reading carries no position within the rep, so the fill rests.
    private static double Fraction(RepPacerState state) => state.Level.IsStepped ? 0 : state.Level.Fill;

    private static List<Segment> SegmentsFor(RepPacerState state)
    {
        var total = Math.Max(0, state.Total);
        var done = state.Level.IsStepped
            ? state.Level.Filled
            : state.Stage == RepPacerState.StageKind.Finished ? total : Math.Max(0, state.Rep - 1);
        int? current = state.Stage == RepPacerState.StageKind.Rep ? state.Rep - 1 : null;
        return Enumerable.Range(0, total)
            .Select(index => index == current ? Segment.Current : index < done ? Segment.Done : Segment.Later)
            .ToList();
    }
}
