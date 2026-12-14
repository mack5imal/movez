namespace Movez.Core.Library;

/// <summary>Bodyweight replacements for the 18 movements that list optional equipment.</summary>
/// <remarks>
/// The brief has equipment movements substituted with their bodyweight peers, which mattered when
/// a break was a template of slots. Since breaks became pooled draws (DECISIONS 23e and 28) a swap
/// changes nothing about what can be drawn: every peer is itself in the pool, so an unowned
/// equipment movement is in effect left out. <c>RoutineBuilder.Candidates</c> still resolves through
/// here only so that the order of its pool, and so the movement a seed lands on, stays as recorded.
///
/// Chaining rule 6 in the library document names three explicit swaps; everything else falls back
/// to "the bodyweight peer with the same Counteracts value". The ladder below adds the two tiers
/// the document leaves implicit so that every equipment movement resolves to something:
///
/// 1. the explicit table
/// 2. same bucket, no equipment, identical <c>counteracts</c>
/// 3. same bucket, no equipment, overlapping region, most overlap first
/// 4. any bucket, no equipment, overlapping region (needed for FLX-38, the only foot-roller
///    movement, which has no equipment-free peer inside FLX)
///
/// Ties go to the lower id. They used to go to the closest <c>block_seconds</c>, a length estimate
/// the library no longer carries because every movement runs a minute (DECISIONS 88). Every sort
/// here is stable with an ordinal id comparison, which is Swift's <c>&lt;</c> on the ASCII ids.
/// </remarks>
public static class Substitutions
{
    /// <summary>Chaining rule 6's named swaps, in the order the document lists them.</summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyList<string>> Explicit =
        new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal)
        {
            ["STR-17"] = ["FLX-18", "STR-16"],
            ["STR-09"] = ["STR-04"],
            ["CIR-18"] = ["CIR-12"],
        };

    /// <summary>
    /// Every bodyweight movement that can stand in for <paramref name="movement"/>, best first. Never
    /// empty for a movement in the shipped library; empty only for a movement that needs no substitute.
    /// </summary>
    public static IReadOnlyList<Movement> BodyweightPeers(Movement movement, MovementLibrary library)
    {
        if (!movement.NeedsEquipment)
        {
            return [];
        }

        if (Explicit.TryGetValue(movement.Id, out var ids))
        {
            var resolved = ids.Select(library.Movement).OfType<Movement>().ToList();
            if (resolved.Count > 0)
            {
                return resolved;
            }
        }

        var sameBucket = library.MovementsIn(movement.Bucket)
            .Where(peer => peer.Id != movement.Id && !peer.NeedsEquipment)
            .ToList();

        var sameCounteracts = sameBucket.Where(peer => peer.Counteracts == movement.Counteracts).ToList();
        if (sameCounteracts.Count > 0)
        {
            return sameCounteracts.OrderBy(peer => peer.Id, StringComparer.Ordinal).ToList();
        }

        var overlappingInBucket = sameBucket.Where(peer => peer.SharedRegions(movement).Count > 0).ToList();
        if (overlappingInBucket.Count > 0)
        {
            return ByRegionMatch(overlappingInBucket, movement);
        }

        var overlappingAnywhere = library.Movements
            .Where(peer => peer.Id != movement.Id && !peer.NeedsEquipment && peer.SharedRegions(movement).Count > 0)
            .ToList();
        return ByRegionMatch(overlappingAnywhere, movement);
    }

    /// <summary>The single best bodyweight replacement, or null when the movement needs no substitute.</summary>
    public static Movement? BodyweightPeer(Movement movement, MovementLibrary library)
    {
        var peers = BodyweightPeers(movement, library);
        return peers.Count > 0 ? peers[0] : null;
    }

    /// <summary>Replaces <paramref name="movement"/> when the user owns none of its equipment; otherwise returns it unchanged.</summary>
    public static Movement Resolve(Movement movement, IReadOnlySet<Equipment> owned, MovementLibrary library)
    {
        if (!movement.NeedsEquipment)
        {
            return movement;
        }
        if (movement.EquipmentOptional.Any(owned.Contains))
        {
            return movement;
        }
        return BodyweightPeer(movement, library) ?? movement;
    }

    /// <summary>Swift's <c>betterRegionMatch</c>: most shared regions first, then the lower id.</summary>
    private static List<Movement> ByRegionMatch(IEnumerable<Movement> peers, Movement movement) =>
        peers.OrderByDescending(peer => peer.SharedRegions(movement).Count)
            .ThenBy(peer => peer.Id, StringComparer.Ordinal)
            .ToList();
}
