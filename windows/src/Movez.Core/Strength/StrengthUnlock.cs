using Movez.Core.History;
using Movez.Core.Library;

namespace Movez.Core.Strength;

/// <summary>Which strength difficulty-3 moves the user has earned (S9).</summary>
/// <remarks>
/// Unlike movement mode, which unlocks a difficulty-3 movement through one difficulty-2 peer in the
/// same tissue, a strength pattern unlocks as a whole: five completions of any of its difficulty-2
/// moves in total. A strength pattern is a single movement skill, so practice on any of its
/// intermediate moves earns the harder versions of it, and no one difficulty-2 move has to be
/// served five times out of a rotation that deliberately spreads the draws.
/// </remarks>
public static class StrengthUnlock
{
    /// <summary>Shared with movement mode so that both modes ask for the same amount of practice.</summary>
    public const int Threshold = HistoryStore.DifficultyUnlockThreshold;

    /// <summary>The buckets whose difficulty-3 moves are unlocked by these completions.</summary>
    public static IReadOnlySet<StrengthBucket> UnlockedBuckets(StrengthLibrary library, IEnumerable<MovementCompletion> completions)
    {
        var bucketById = new Dictionary<string, StrengthBucket>(StringComparer.Ordinal);
        foreach (var movement in library.Movements)
        {
            if (movement.Difficulty == 2)
            {
                bucketById[movement.Id] = movement.Bucket;
            }
        }
        var counts = new Dictionary<StrengthBucket, int>();
        foreach (var completion in completions)
        {
            if (bucketById.TryGetValue(completion.MovementId, out var bucket))
            {
                counts[bucket] = counts.GetValueOrDefault(bucket) + 1;
            }
        }
        return new HashSet<StrengthBucket>(counts.Where(entry => entry.Value >= Threshold).Select(entry => entry.Key));
    }
}
