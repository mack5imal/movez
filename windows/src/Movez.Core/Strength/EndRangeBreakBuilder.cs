using Movez.Core.Library;
using Rule = Movez.Core.Strength.StrengthRelaxationRule;

namespace Movez.Core.Strength;

/// <summary>
/// Assembles an end-range break: four END moves of a minute each, served once the day's strength
/// breaks are done (S22).
/// </summary>
/// <remarks>
/// The draw is weighted by recency alone, nothing served today comes back while anything else is
/// left, and the regions the day's strength breaks worked are left alone where another move can
/// take their place: the point of the break is to open up what the sets did not touch.
///
/// Pure and deterministic: the same context and regions always build the same break, id included.
/// </remarks>
public sealed class EndRangeBreakBuilder(StrengthLibrary library)
{
    public StrengthLibrary Library { get; } = library;

    public const int BlockCount = 4;

    public static readonly IReadOnlyList<Rule> Ladder = [Rule.ServedToday, Rule.Excluded, Rule.Difficulty, Rule.Anything];

    private const ulong IdSalt = 0x454E_4452_414E_4745;

    private static readonly IReadOnlySet<StrengthEquipment> NoEquipment = new HashSet<StrengthEquipment>();

    /// <summary><paramref name="avoidingRegions"/> is every region the day's strength breaks worked.</summary>
    public EndRangeBreak Build(StrengthContext context, IReadOnlySet<Region> avoidingRegions)
    {
        var state = new StrengthDrawState(context.Seed);
        var pool = Library.MovementsIn(StrengthBucket.End);
        var chosen = new List<StrengthMovement>();

        for (var index = 0; index < BlockCount; index++)
        {
            var taken = new HashSet<string>(chosen.Select(movement => movement.Id), StringComparer.Ordinal);
            var pick = StrengthDraw.Pick(
                StrengthRelaxationSlot.Block(index + 1), Ladder, state,
                weight: movement => StrengthDraw.RecencyWeight(movement, context.Recency),
                candidates: letGo =>
                {
                    var options = pool.Where(movement =>
                    {
                        if (taken.Contains(movement.Id))
                        {
                            return false;
                        }
                        if (letGo.Contains(Rule.Anything))
                        {
                            return StrengthEligibility.IsPossible(movement, NoEquipment, context.SolidWallNearby);
                        }
                        return StrengthBreakBuilder.PassesShared(movement, context, letGo);
                    }).ToList();
                    return StrengthDraw.Preferring(options, movement => !avoidingRegions.Overlaps(movement.Regions));
                });
            if (pick is null)
            {
                break;
            }
            chosen.Add(pick);
        }

        return new EndRangeBreak(
            SeededGuid.Seeded(context.Seed, IdSalt),
            new ValueList<StrengthBlock>(chosen.Select(movement => new StrengthBlock(movement, StrengthTiming.EndRangeBlockSeconds))),
            new ValueList<StrengthRelaxation>(state.Relaxed));
    }
}
