using Movez.Core.Library;

namespace Movez.Core.Routine;

/// <summary>
/// The optional emphasis a user picks in settings. Every focus is a set of body regions: what to
/// work, not which kind of movement to do. Balance is already in every break, so "more balance"
/// had nothing left to ask for.
/// </summary>
public enum Focus
{
    [RawValue("none")] None,
    [RawValue("moreUpperBack")] MoreUpperBack,
    [RawValue("moreHips")] MoreHips,
    [RawValue("moreNeckShoulders")] MoreNeckShoulders,
    [RawValue("moreHandsEyes")] MoreHandsEyes,
    [RawValue("moreCore")] MoreCore,
}

public static class FocusExtensions
{
    public static IReadOnlyList<Focus> AllCases => RawValues.AllCases<Focus>();

    public static string RawValue(this Focus focus) => RawValues.Of(focus);

    public static string DisplayName(this Focus focus) => focus switch
    {
        Focus.None => "None",
        Focus.MoreUpperBack => "More upper back",
        Focus.MoreHips => "More hips",
        Focus.MoreNeckShoulders => "More neck and shoulders",
        Focus.MoreHandsEyes => "More hands and eyes",
        Focus.MoreCore => "More core",
        _ => throw new ArgumentOutOfRangeException(nameof(focus), focus, null),
    };

    /// <summary>Regions this focus pushes toward, weighted up during selection.</summary>
    public static IReadOnlySet<Region> BoostedRegions(this Focus focus) => focus switch
    {
        Focus.None => new HashSet<Region>(),
        Focus.MoreUpperBack => new HashSet<Region> { Region.Thoracic, Region.Chest, Region.Shoulder },
        Focus.MoreHips => new HashSet<Region> { Region.Hip, Region.Glute },
        Focus.MoreNeckShoulders => new HashSet<Region> { Region.Neck, Region.Shoulder },
        Focus.MoreHandsEyes => new HashSet<Region> { Region.WristForearm, Region.Eyes },
        Focus.MoreCore => new HashSet<Region> { Region.LumbarCore },
        _ => throw new ArgumentOutOfRangeException(nameof(focus), focus, null),
    };
}

/// <summary>
/// Everything the builder needs to assemble one full break. Pure data: the same context always
/// produces the same routine.
/// </summary>
/// <remarks>
/// Swift's struct is copied on assignment and mutated in place; here a context is a record whose
/// properties are settable, so a test can configure one the way a Swift closure takes it
/// <c>inout</c>, and the builder copies it with <c>with</c> before relaxing anything. Equality is by
/// the members of each set and map, as Swift's synthesized <c>Hashable</c> compares them.
/// </remarks>
public sealed record RoutineContext
{
    /// <summary>
    /// Everything served today, in full breaks and micro-breaks alike. Nothing is served twice in a
    /// day.
    /// </summary>
    public IReadOnlySet<string> UsedMovementIdsToday { get; set; } = new HashSet<string>();

    public IReadOnlySet<Region> UsedStrRegionsLastBreak { get; set; } = new HashSet<Region>();

    public IReadOnlySet<Equipment> Equipment { get; set; } = new HashSet<Equipment>();

    /// <summary>
    /// What the user has said they do not have. Never relaxed: a movement that needs stairs cannot
    /// be done without them, however short of options the builder is.
    /// </summary>
    public IReadOnlySet<Requirement> Unavailable { get; set; } = new HashSet<Requirement>();

    public IReadOnlySet<string> Excluded { get; set; } = new HashSet<string>();

    public Focus Focus { get; set; } = Focus.None;

    public int DifficultyCap { get; set; } = 2;

    public IReadOnlySet<string> UnlockedDiff3 { get; set; } = new HashSet<string>();

    /// <summary>How recently each movement was served, as <see cref="Recency"/> scores it.</summary>
    public IReadOnlyDictionary<string, double> Recency { get; set; } = new Dictionary<string, double>();

    public ulong Seed { get; set; }

    public bool Equals(RoutineContext? other) =>
        other is not null
        && ContextEquality.Sets(UsedMovementIdsToday, other.UsedMovementIdsToday)
        && ContextEquality.Sets(UsedStrRegionsLastBreak, other.UsedStrRegionsLastBreak)
        && ContextEquality.Sets(Equipment, other.Equipment)
        && ContextEquality.Sets(Unavailable, other.Unavailable)
        && ContextEquality.Sets(Excluded, other.Excluded)
        && Focus == other.Focus
        && DifficultyCap == other.DifficultyCap
        && ContextEquality.Sets(UnlockedDiff3, other.UnlockedDiff3)
        && ContextEquality.Maps(Recency, other.Recency)
        && Seed == other.Seed;

    public override int GetHashCode() => HashCode.Combine(
        ContextEquality.Hash(UsedMovementIdsToday), ContextEquality.Hash(Excluded), Focus, DifficultyCap, Seed);
}

/// <summary>Inputs for one micro-break.</summary>
public sealed record MicroContext
{
    /// <summary>Everything served today, in full breaks and micro-breaks alike.</summary>
    public IReadOnlySet<string> UsedMovementIdsToday { get; set; } = new HashSet<string>();

    public IReadOnlySet<string> LastMicroMovementIds { get; set; } = new HashSet<string>();

    public IReadOnlySet<string> NextFullRoutineIds { get; set; } = new HashSet<string>();

    public IReadOnlySet<string> Excluded { get; set; } = new HashSet<string>();

    /// <summary>What the user has said they do not have.</summary>
    public IReadOnlySet<Requirement> Unavailable { get; set; } = new HashSet<Requirement>();

    /// <summary>
    /// The same cap and difficulty-3 unlocks a full break keeps to: a Beginner is a Beginner in a
    /// micro-break too.
    /// </summary>
    public int DifficultyCap { get; set; } = 2;

    public IReadOnlySet<string> UnlockedDiff3 { get; set; } = new HashSet<string>();

    /// <summary>How recently each movement was served, as <see cref="Recency"/> scores it.</summary>
    public IReadOnlyDictionary<string, double> Recency { get; set; } = new Dictionary<string, double>();

    public ulong Seed { get; set; }

    public bool Equals(MicroContext? other) =>
        other is not null
        && ContextEquality.Sets(UsedMovementIdsToday, other.UsedMovementIdsToday)
        && ContextEquality.Sets(LastMicroMovementIds, other.LastMicroMovementIds)
        && ContextEquality.Sets(NextFullRoutineIds, other.NextFullRoutineIds)
        && ContextEquality.Sets(Excluded, other.Excluded)
        && ContextEquality.Sets(Unavailable, other.Unavailable)
        && DifficultyCap == other.DifficultyCap
        && ContextEquality.Sets(UnlockedDiff3, other.UnlockedDiff3)
        && ContextEquality.Maps(Recency, other.Recency)
        && Seed == other.Seed;

    public override int GetHashCode() => HashCode.Combine(
        ContextEquality.Hash(UsedMovementIdsToday), ContextEquality.Hash(LastMicroMovementIds), DifficultyCap, Seed);
}

/// <summary>Swift's value equality for the sets and maps a context holds.</summary>
internal static class ContextEquality
{
    public static bool Sets<T>(IReadOnlySet<T> left, IReadOnlySet<T> right) =>
        left.Count == right.Count && left.All(right.Contains);

    public static bool Maps(IReadOnlyDictionary<string, double> left, IReadOnlyDictionary<string, double> right) =>
        left.Count == right.Count
        && left.All(entry => right.TryGetValue(entry.Key, out var value) && value.Equals(entry.Value));

    /// <summary>An order-independent hash, since a set has no order.</summary>
    public static int Hash<T>(IReadOnlySet<T> set)
    {
        var hash = 0;
        foreach (var item in set)
        {
            hash ^= item is null ? 0 : EqualityComparer<T>.Default.GetHashCode(item);
        }
        return hash;
    }
}
