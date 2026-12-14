using System.Text.Json;
using Movez.Core.Scheduler;
using Movez.Core.Tests.Scheduler;

namespace Movez.Core.Tests.Parity;

/// <summary>
/// The C# side of the canonical encoder: its text is the Mac encoder's text, so a value written
/// here can be held next to the fixture's line by line as well as value by value.
/// </summary>
public sealed class ReferenceDumpTests
{
    /// <summary>The fixture read in and written back out is the file the Mac app committed, byte for byte.</summary>
    [Fact]
    [Trait("Category", "Fixture")]
    public void testTheTimelinesFixtureRoundTripsThroughThePrettyWriter()
    {
        // A Windows checkout turns the committed LF endings into CRLF; the writer always ends a
        // line with LF, as the Mac encoder does, so the file is compared as committed.
        var text = File.ReadAllText(TimelineReplayTests.FixturePath).Replace("\r\n", "\n", StringComparison.Ordinal);
        using var document = JsonDocument.Parse(text);
        Assert.Equal(text, ReferenceJson.From(document.RootElement).PrettyText);
    }

    [Theory]
    [InlineData(0.5, "0.5")]
    [InlineData(1.0, "1.0")]
    [InlineData(-2.0, "-2.0")]
    [InlineData(0.0, "0.0")]
    [InlineData(1000.0, "1000.0")]
    [InlineData(0.1, "0.1")]
    [InlineData(0.0001, "0.0001")]
    [InlineData(0.00001, "1e-05")]
    [InlineData(1.5e-7, "1.5e-07")]
    [InlineData(1e15, "1000000000000000.0")]
    [InlineData(1e16, "1e+16")]
    [InlineData(1.25e20, "1.25e+20")]
    [InlineData(123.456, "123.456")]
    public void testDoublesAreWrittenAsSwiftDescribesThem(double value, string expected)
    {
        Assert.Equal(expected, ReferenceDump.SwiftDouble(value).Text);
    }

    [Fact]
    public void testAnEnumCaseWithAnUnlabelledPayloadIsWrittenUnderUnderscoreZero()
    {
        var dump = new ReferenceDump(TimelineReplayTests.Anchor);
        var effect = new SchedulerEffect.Chime(Chime.Toast);
        Assert.Equal("{\"case\":\"chime\",\"values\":{\"_0\":\"toast\"}}", dump.Json(effect).CompactText);
        Assert.Equal("\"tick\"", dump.Json(new SchedulerEvent.Tick()).CompactText);
        Assert.Equal("{\"case\":\"wake\",\"values\":{\"gapSeconds\":600}}", dump.Json(new SchedulerEvent.Wake(600)).CompactText);
    }

    [Fact]
    public void testDatesOutsideATimelineAreIsoInUtcWithMilliseconds()
    {
        var date = new DateTimeOffset(2026, 9, 7, 11, 0, 0, 250, TimeSpan.FromHours(2));
        Assert.Equal("\"2026-09-07T09:00:00.250Z\"", new ReferenceDump().Json(date).CompactText);
        Assert.Equal("1500", new ReferenceDump(TimelineReplayTests.Anchor).Json(TimelineReplayTests.Anchor.AddMilliseconds(1500)).CompactText);
    }
}
