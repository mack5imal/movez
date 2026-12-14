using Movez.Core.Library;
using Movez.Core.Routine;

namespace Movez.Core.Strength;

/// <summary>What has been used today, as both modes' builders must see it (S8).</summary>
/// <remarks>
/// A day can mix modes, and the two libraries describe some exercises twice: a strength move whose
/// <c>v4_overlap</c> is <c>same</c> is the same exercise as its movement-library id, and that id
/// counts together with its whole family (DECISIONS 45). So a served id is widened to everything it
/// is the same as before either builder reads it. A <c>similar</c> overlap is related but different
/// enough to share a day, so it widens nothing.
/// </remarks>
public sealed class CrossModeUsage
{
    /// <summary>The day's used set, in each library's own ids.</summary>
    public sealed record Used
    {
        /// <summary>Movement-library ids a movement builder must not serve again today.</summary>
        public IReadOnlySet<string> MovementIds { get; init; } = new HashSet<string>();

        /// <summary>Strength-library ids a strength builder must not serve again today.</summary>
        public IReadOnlySet<string> StrengthIds { get; init; } = new HashSet<string>();

        public bool Equals(Used? other) =>
            other is not null
            && ContextEquality.Sets(MovementIds, other.MovementIds)
            && ContextEquality.Sets(StrengthIds, other.StrengthIds);

        public override int GetHashCode() =>
            HashCode.Combine(ContextEquality.Hash(MovementIds), ContextEquality.Hash(StrengthIds));
    }

    private readonly FamilyIndex families;
    private readonly Dictionary<string, HashSet<string>> membersByFamily;

    /// <summary>Each strength id with a <c>same</c> overlap, and the movement-library id it is the same as.</summary>
    private readonly Dictionary<string, string> sameMovementByStrength;

    public CrossModeUsage(MovementLibrary movementLibrary, StrengthLibrary strengthLibrary)
    {
        families = new FamilyIndex(movementLibrary);
        membersByFamily = movementLibrary.Movements
            .GroupBy(movement => movement.FamilyKey, StringComparer.Ordinal)
            .ToDictionary(
                group => group.Key,
                group => new HashSet<string>(group.Select(movement => movement.Id), StringComparer.Ordinal),
                StringComparer.Ordinal);
        sameMovementByStrength = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var movement in strengthLibrary.Movements)
        {
            if (movement.V4Overlap is not { Kind: StrengthOverlapKind.Same } overlap)
            {
                continue;
            }
            sameMovementByStrength[movement.Id] = overlap.Id;
        }
    }

    /// <summary>Widens today's served ids from both libraries into the set each builder excludes.</summary>
    /// <remarks>
    /// Every family touched today, whether by a movement served directly or by the <c>same</c>
    /// counterpart of a strength move, is used up whole in both libraries: all its movement ids, and
    /// every strength id that is <c>same</c> as any of its members.
    ///
    /// Swift's <c>used(movementIds:strengthIds:)</c>; C# cannot name a method after the nested
    /// <see cref="Used"/> type it returns.
    /// </remarks>
    public Used UsedToday(IEnumerable<string> servedMovements, IEnumerable<string> servedStrength)
    {
        var movementIds = new HashSet<string>(servedMovements, StringComparer.Ordinal);
        var strengthIds = new HashSet<string>(servedStrength, StringComparer.Ordinal);
        var usedFamilies = new HashSet<string>(families.Keys(movementIds), StringComparer.Ordinal);
        foreach (var id in strengthIds.ToList())
        {
            if (sameMovementByStrength.TryGetValue(id, out var counterpart))
            {
                usedFamilies.Add(families.Key(counterpart));
            }
        }

        foreach (var family in usedFamilies)
        {
            // An id the library no longer knows is a family of one, already in the served set.
            if (membersByFamily.TryGetValue(family, out var members))
            {
                movementIds.UnionWith(members);
            }
        }
        foreach (var (strengthId, counterpart) in sameMovementByStrength)
        {
            if (usedFamilies.Contains(families.Key(counterpart)))
            {
                strengthIds.Add(strengthId);
            }
        }
        return new Used { MovementIds = movementIds, StrengthIds = strengthIds };
    }
}
