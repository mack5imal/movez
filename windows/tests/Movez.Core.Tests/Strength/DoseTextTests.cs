using Movez.Core.Strength;

namespace Movez.Core.Tests.Strength;

/// <summary>The design's dose display rule.</summary>
public sealed class DoseTextTests
{
    [Fact]
    public void testATwoSidedDoseIsVerbatim()
    {
        Assert.Equal(new DoseText("12 reps", null), new DoseText("12 reps"));
    }

    [Fact]
    public void testSideIsSpeltOut()
    {
        Assert.Equal("10 each side", new DoseText("10/side").Line);
        Assert.Equal("25 s each side", new DoseText("25 s/side").Line);
        Assert.Null(new DoseText("25 s/side").Modifier);
    }

    [Fact]
    public void testEachDirectionPerSideKeepsItsCommaOnTheDoseLine()
    {
        Assert.Equal(new DoseText("2 each direction, each side", null), new DoseText("2 each direction/side"));
    }

    [Fact]
    public void testTextAfterTheFirstCommaMovesToTheModifierLine()
    {
        Assert.Equal(new DoseText("12 reps", "Alternating · 2 s hold"), new DoseText("12 reps, alternating, 2 s hold"));
        Assert.Equal(new DoseText("4 each side", "3 s hold"), new DoseText("4/side, 3 s hold"));
    }

    [Fact]
    public void testEverythingElseIsVerbatim()
    {
        foreach (var dose in new[] { "6 × 5 s", "8 slow reps", "30 s hold", "45–60 s" })
        {
            Assert.Equal(new DoseText(dose, null), new DoseText(dose));
        }
    }

    /// <summary>Every dose in the bundled library reads without a stray "/side" or a trailing comma.</summary>
    [Fact]
    public void testEveryLibraryDoseDisplaysCleanly()
    {
        foreach (var movement in StrengthTestSupport.Library.Movements)
        {
            var text = new DoseText(movement.Dose);
            Assert.False(text.Line.Contains("/side", StringComparison.Ordinal), movement.Id);
            Assert.False(text.Line.Length == 0, movement.Id);
            Assert.False(text.Modifier?.Contains(',', StringComparison.Ordinal) ?? false, movement.Id);
        }
    }
}
