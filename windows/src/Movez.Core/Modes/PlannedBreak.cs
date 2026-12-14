using Movez.Core.History;
using Movez.Core.Strength;

namespace Movez.Core.Modes;

using Routine = Movez.Core.Routine.Routine;

/// <summary>The full break the coordinator is about to serve, whichever mode built it.</summary>
/// <remarks>
/// It lives in <c>Modes/</c> because it is where the kinds of break meet: everything outside reads
/// a break through <see cref="PlannedSeconds"/>, <see cref="MovementIds"/> and <see cref="Kind"/>
/// rather than asking which one it holds. The accessors Swift adds in <c>ModeBuilder.swift</c>
/// (<c>id</c>, <c>parts</c> and the three optional views) are in <c>ModeBuilder.cs</c>.
/// </remarks>
public abstract partial record PlannedBreak
{
    private PlannedBreak()
    {
    }

    /// <remarks>
    /// The property is declared rather than synthesised so it can hide the base's optional
    /// <see cref="PlannedBreak.Routine"/>, which keeps Swift's name for both.
    /// </remarks>
    public sealed record Movement(Routine Routine) : PlannedBreak
    {
        public new Routine Routine { get; init; } = Routine;
    }

    public sealed record Strength(StrengthBreak StrengthBreak) : PlannedBreak
    {
        public new StrengthBreak StrengthBreak { get; init; } = StrengthBreak;
    }

    public sealed record EndRange(EndRangeBreak EndRangeBreak) : PlannedBreak
    {
        public new EndRangeBreak EndRangeBreak { get; init; } = EndRangeBreak;
    }

    /// <summary>How long the break is planned to run, lead-ins included.</summary>
    public int PlannedSeconds => this switch
    {
        Movement movement => movement.Routine.TotalSeconds,
        Strength strength => strength.StrengthBreak.PlannedSeconds,
        EndRange endRange => endRange.EndRangeBreak.PlannedSeconds,
        _ => throw new InvalidOperationException("an unknown kind of break"),
    };

    /// <summary>The ids served, each in its own library's namespace.</summary>
    public IReadOnlyList<string> MovementIds => this switch
    {
        Movement movement => movement.Routine.MovementIds,
        Strength strength => strength.StrengthBreak.MovementIds,
        EndRange endRange => endRange.EndRangeBreak.MovementIds,
        _ => throw new InvalidOperationException("an unknown kind of break"),
    };

    /// <summary>What the break is recorded as in history, which <see cref="StrengthDayPlanner"/> replays.</summary>
    public BreakKind Kind => this switch
    {
        Movement => BreakKind.Movement,
        Strength strength => strength.StrengthBreak.Letter.BreakKind(),
        EndRange => BreakKind.EndRange,
        _ => throw new InvalidOperationException("an unknown kind of break"),
    };
}

/// <summary>Which kind of full break a heads-up announces, and the words that kind gets.</summary>
/// <remarks>
/// It lives beside <see cref="PlannedBreak"/> so the panel never asks which mode it is showing: the
/// panel takes a title and, unless the break counts its own, a body from here. Swift's enum carries
/// <c>loaded</c> on its strength case only, so it is false on the other two.
/// </remarks>
public readonly record struct HeadsUpAnnouncement
{
    public enum AnnouncementKind
    {
        Movement,
        Strength,
        EndRange,
    }

    private HeadsUpAnnouncement(AnnouncementKind kind, bool loaded)
    {
        Kind = kind;
        Loaded = loaded;
    }

    public AnnouncementKind Kind { get; }

    /// <summary>
    /// True when any set holds equipment. Bodyweight only is a valid setup (DECISIONS 56), and its
    /// breaks hold no weights to have nearby.
    /// </summary>
    public bool Loaded { get; }

    public static HeadsUpAnnouncement Movement => new(AnnouncementKind.Movement, false);

    public static HeadsUpAnnouncement EndRange => new(AnnouncementKind.EndRange, false);

    public static HeadsUpAnnouncement Strength(bool loaded) => new(AnnouncementKind.Strength, loaded);

    public static HeadsUpAnnouncement From(PlannedBreak planned) => planned switch
    {
        PlannedBreak.Movement => Movement,
        PlannedBreak.Strength strength => Strength(strength.StrengthBreak.Sets.Any(set => !set.Movement.IsBodyweight)),
        PlannedBreak.EndRange => EndRange,
        _ => throw new InvalidOperationException("an unknown kind of break"),
    };

    public string Title => Kind switch
    {
        AnnouncementKind.Movement => "Movement break in a minute",
        AnnouncementKind.Strength => "Strength break in a minute",
        AnnouncementKind.EndRange => "End-range break in a minute",
        _ => throw new InvalidOperationException("an unknown announcement"),
    };

    /// <summary>
    /// A strength break is always three sets and an end-range break four stretches, so their bodies
    /// are the design's fixed sentences. Null for Movement, whose body counts its own break.
    /// </summary>
    public string? FixedBody => Kind switch
    {
        AnnouncementKind.Movement => null,
        AnnouncementKind.Strength when Loaded => "About 5 minutes, three sets. Have your weights nearby.",
        AnnouncementKind.Strength => "About 5 minutes, three sets.",
        AnnouncementKind.EndRange => "Four minutes, four stretches. No weights needed.",
        _ => throw new InvalidOperationException("an unknown announcement"),
    };
}
