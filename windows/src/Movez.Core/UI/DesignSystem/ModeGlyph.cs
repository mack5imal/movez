using Movez.Core.Modes;

namespace Movez.Core.UI.DesignSystem;

/// <summary>A point on a glyph's grid, y pointing down.</summary>
public readonly record struct GridPoint(double X, double Y);

/// <summary>A rectangle on a glyph's grid.</summary>
public readonly record struct GridRect(double X, double Y, double Width, double Height);

/// <summary>
/// A mode's glyph: the line drawing in front of its name on every badge and inside the tray icon's
/// circle.
/// </summary>
/// <remarks>
/// The port of Swift's <c>ModeGlyph</c>. The vectors are the design's, written on its 20×20 grid
/// and scaled to whatever box the glyph is drawn in. A glyph is only ever stroked, never filled,
/// with round caps and joins. Which glyph a mode wears is not decided here:
/// <see cref="ModeDefinition"/> names it by id, and <see cref="Named"/> looks it up, so a mode
/// added later picks a glyph without a branch anywhere in the UI. The app turns the elements into
/// its own geometry; they are kept here so both the drawing and the tests read one set.
/// </remarks>
public sealed record ModeGlyph(string Id, IReadOnlyList<ModeGlyph.Element> Elements)
{
    /// <summary>One piece of a glyph, in grid units, as the design writes them.</summary>
    public abstract record Element
    {
        private Element()
        {
        }

        public sealed record Move(GridPoint To) : Element;

        public sealed record Line(GridPoint To) : Element;

        public sealed record Curve(GridPoint To, GridPoint Control1, GridPoint Control2) : Element;

        /// <summary>A rounded corner from the current point, as SVG's quarter arcs draw one.</summary>
        public sealed record Corner(GridPoint At, GridPoint Then, double Radius) : Element;

        public sealed record RoundedRect(GridRect Box, double Radius) : Element;
    }

    /// <summary>The design's grid.</summary>
    public const double Grid = 20;

    /// <summary>The badge stroke on the 20-unit grid; it scales with the glyph.</summary>
    public const double GridStroke = 1.8;

    /// <summary>The stroke width the design gives a badge glyph drawn <paramref name="size"/> points square.</summary>
    public static double BadgeStroke(double size) => GridStroke * size / Grid;

    private static GridPoint P(double x, double y) => new(x, y);

    // The four glyphs

    /// <summary>A sine wave.</summary>
    public static ModeGlyph Movement { get; } = new("mode.movement",
    [
        new Element.Move(P(2, 10)),
        new Element.Curve(P(10, 10), P(4.5, 4), P(7.5, 4)),
        // The design's `S` reflects the previous control point through (10, 10).
        new Element.Curve(P(18, 10), P(12.5, 16), P(15.5, 16)),
    ]);

    /// <summary>A dumbbell.</summary>
    public static ModeGlyph Strength { get; } = new("mode.strength",
    [
        new Element.RoundedRect(new GridRect(3.5, 5, 3.5, 10), 1.2),
        new Element.RoundedRect(new GridRect(13, 5, 3.5, 10), 1.2),
        new Element.Move(P(7, 10)), new Element.Line(P(13, 10)),
        new Element.Move(P(1.5, 10)), new Element.Line(P(3.5, 10)),
        new Element.Move(P(16.5, 10)), new Element.Line(P(18.5, 10)),
    ]);

    /// <summary>A tally of five.</summary>
    public static ModeGlyph Hundreds { get; } = new("mode.hundreds",
        new[] { 4.5, 8, 11.5, 15 }
            .SelectMany(column => new Element[] { new Element.Move(P(column, 4)), new Element.Line(P(column, 16)) })
            .Concat([new Element.Move(P(2.5, 14)), new Element.Line(P(17.5, 6))])
            .ToList());

    /// <summary>A clipboard with a tick.</summary>
    public static ModeGlyph PersonalTraining { get; } = new("mode.pt",
    [
        new Element.Move(P(7.5, 4)),
        new Element.Line(P(6.5, 4)),
        new Element.Corner(P(4.5, 4), P(4.5, 6), 2),
        new Element.Line(P(4.5, 15.5)),
        new Element.Corner(P(4.5, 17.5), P(6.5, 17.5), 2),
        new Element.Line(P(13.5, 17.5)),
        new Element.Corner(P(15.5, 17.5), P(15.5, 15.5), 2),
        new Element.Line(P(15.5, 6)),
        new Element.Corner(P(15.5, 4), P(13.5, 4), 2),
        new Element.Line(P(12.5, 4)),
        new Element.RoundedRect(new GridRect(7.5, 2.5, 5, 3), 1),
        new Element.Move(P(7.5, 11)), new Element.Line(P(9.5, 13)), new Element.Line(P(13, 9)),
    ]);

    /// <summary>Every glyph the design draws, by id. 100s and PT have glyphs but no mode yet.</summary>
    public static IReadOnlyDictionary<string, ModeGlyph> Library { get; } =
        new[] { Movement, Strength, Hundreds, PersonalTraining }.ToDictionary(glyph => glyph.Id, StringComparer.Ordinal);

    /// <summary>The glyph a definition names, or null for an id the design has not drawn.</summary>
    public static ModeGlyph? Named(string id) => Library.GetValueOrDefault(id);

    /// <summary>The glyph in front of the mode's name on badges and mode controls.</summary>
    public static ModeGlyph? Badge(ModeDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return Named(definition.BadgeGlyph);
    }

    /// <summary>The glyph inside the tray icon's circle.</summary>
    public static ModeGlyph? MenuBar(ModeDefinition definition)
    {
        ArgumentNullException.ThrowIfNull(definition);
        return Named(definition.MenuBarGlyph);
    }

    /// <summary>
    /// Where a rounded corner touches its two edges and which way it turns: the tangent points of
    /// a circle of <paramref name="radius"/> fitted between the line from <paramref name="from"/>
    /// to <paramref name="corner"/> and the line on to <paramref name="then"/>. This is what Core
    /// Graphics' <c>addArc(tangent1End:tangent2End:radius:)</c> computes, so the app's geometry
    /// draws the same corner without a tangent-arc primitive of its own.
    /// </summary>
    /// <returns>The two tangent points, and whether the turn is clockwise in y-down coordinates.</returns>
    public static (GridPoint Start, GridPoint End, bool Clockwise) CornerTangents(
        GridPoint from, GridPoint corner, GridPoint then, double radius)
    {
        var (ax, ay) = Normalised(from.X - corner.X, from.Y - corner.Y);
        var (bx, by) = Normalised(then.X - corner.X, then.Y - corner.Y);
        var angle = Math.Acos(Math.Clamp(ax * bx + ay * by, -1, 1));
        var distance = radius / Math.Tan(angle / 2);
        var start = new GridPoint(corner.X + ax * distance, corner.Y + ay * distance);
        var end = new GridPoint(corner.X + bx * distance, corner.Y + by * distance);
        var cross = (corner.X - from.X) * (then.Y - corner.Y) - (corner.Y - from.Y) * (then.X - corner.X);
        return (start, end, cross > 0);
    }

    private static (double X, double Y) Normalised(double x, double y)
    {
        var length = Math.Sqrt(x * x + y * y);
        return length == 0 ? (0, 0) : (x / length, y / length);
    }

    public bool Equals(ModeGlyph? other) => other is not null && Id == other.Id && Elements.SequenceEqual(other.Elements);

    public override int GetHashCode() => Id.GetHashCode(StringComparison.Ordinal);
}
