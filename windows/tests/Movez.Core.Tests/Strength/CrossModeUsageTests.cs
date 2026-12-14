using Movez.Core.Library;
using Movez.Core.Strength;

namespace Movez.Core.Tests.Strength;

/// <summary>A move served in either mode is not served again that day in either mode (S8).</summary>
public sealed class CrossModeUsageTests
{
    private static MovementLibrary MovementLibrary => StrengthTestSupport.MovementLibrary;

    private static StrengthLibrary StrengthLibrary => StrengthTestSupport.Library;

    private static CrossModeUsage Usage => new(MovementLibrary, StrengthLibrary);

    /// <summary>
    /// A real <c>same</c> pair whose movement-library side belongs to a family with other members,
    /// read out of the libraries rather than assumed (HNG-01 and STR-01 in the current files).
    /// </summary>
    private sealed record SamePair(string Strength, string Movement, IReadOnlyList<string> FamilyMates);

    /// <remarks>
    /// Swift throws <c>XCTSkip</c> when the libraries hold no such pair; xUnit 2 has no dynamic
    /// skip, so the test fails instead, which is louder about a library that lost its pairs.
    /// </remarks>
    private static SamePair SameOverlapInAFamily()
    {
        foreach (var move in StrengthLibrary.Movements)
        {
            if (move.V4Overlap is not { Kind: StrengthOverlapKind.Same } overlap)
            {
                continue;
            }
            var counterpart = MovementLibrary.Movements.FirstOrDefault(movement => movement.Id == overlap.Id);
            if (counterpart?.Family is not { } family)
            {
                continue;
            }
            var mates = MovementLibrary.Movements
                .Where(movement => movement.Family == family && movement.Id != counterpart.Id)
                .Select(movement => movement.Id)
                .ToList();
            if (mates.Count > 0)
            {
                return new SamePair(move.Id, counterpart.Id, mates);
            }
        }
        Assert.Fail("the libraries have no same overlap inside a family");
        return null!;
    }

    private static (string Strength, string Movement) SimilarOverlap()
    {
        var move = StrengthLibrary.Movements.FirstOrDefault(movement => movement.V4Overlap?.Kind == StrengthOverlapKind.Similar);
        if (move?.V4Overlap is not { } overlap)
        {
            Assert.Fail("the strength library has no similar overlap");
            return default;
        }
        return (move.Id, overlap.Id);
    }

    [Fact]
    public void testTheLibrariesCarryTheNamedPair()
    {
        Assert.Equal(new StrengthOverlap("STR-01", StrengthOverlapKind.Same), StrengthLibrary.Movement("HNG-01")?.V4Overlap);
    }

    [Fact]
    public void testNothingServedLeavesEverythingEligible()
    {
        Assert.Equal(new CrossModeUsage.Used(), Usage.UsedToday([], []));
    }

    [Fact]
    public void testAMovementServedExcludesItsSameStrengthCounterpart()
    {
        var pair = SameOverlapInAFamily();
        var used = Usage.UsedToday([pair.Movement], []);
        Assert.True(used.StrengthIds.Contains(pair.Strength), $"{pair.Movement} served excludes {pair.Strength}");
        Assert.True(used.MovementIds.IsSupersetOf(pair.FamilyMates), "and its family stays used");
    }

    [Fact]
    public void testAStrengthMoveServedExcludesItsSameMovementAndThatMovementsFamily()
    {
        var pair = SameOverlapInAFamily();
        var used = Usage.UsedToday([], [pair.Strength]);
        Assert.True(used.MovementIds.Contains(pair.Movement), $"{pair.Strength} served excludes {pair.Movement}");
        Assert.True(used.MovementIds.IsSupersetOf(pair.FamilyMates), "and every member of its family");
        Assert.Contains(pair.Strength, used.StrengthIds);
    }

    [Fact]
    public void testAFamilyMateServedExcludesTheStrengthMoveThatIsSameAsAnotherMember()
    {
        var pair = SameOverlapInAFamily();
        var mate = pair.FamilyMates[0];
        var used = Usage.UsedToday([mate], []);
        Assert.Contains(pair.Movement, used.MovementIds);
        Assert.True(
            used.StrengthIds.Contains(pair.Strength),
            $"{mate} shares a family with {pair.Movement}, which is the same as {pair.Strength}");
    }

    [Fact]
    public void testASimilarOverlapExcludesNothingInEitherDirection()
    {
        var pair = SimilarOverlap();
        var fromMovement = Usage.UsedToday([pair.Movement], []);
        Assert.False(fromMovement.StrengthIds.Contains(pair.Strength), "similar is different enough to share a day");

        var fromStrength = Usage.UsedToday([], [pair.Strength]);
        Assert.DoesNotContain(pair.Movement, fromStrength.MovementIds);
        Assert.True(fromStrength.StrengthIds.SetEquals([pair.Strength]));
    }

    [Fact]
    public void testAStrengthMoveWithNoOverlapOnlyExcludesItself()
    {
        var plain = StrengthLibrary.Movements.FirstOrDefault(movement => movement.V4Overlap is null);
        Assert.NotNull(plain);
        var used = Usage.UsedToday([], [plain.Id]);
        Assert.Equal(new CrossModeUsage.Used { StrengthIds = new HashSet<string> { plain.Id } }, used);
    }
}
