using System.Globalization;
using Movez.Core.Scheduler;

namespace Movez.Core.Tests.Scheduler;

/// <summary>
/// The day key seeds every break, so it must not depend on the PC's culture: a Thai install counts
/// years in the Buddhist era and a German one formats dates its own way, and either would change
/// the key, and with it every routine, if the key were formatted with the current culture.
/// </summary>
public class DayKeyTests
{
    private static readonly string[] Cultures = ["th-TH", "de-DE", "ja-JP", "ar-SA"];

    private static readonly DateTimeOffset Instant = new(2026, 9, 7, 9, 30, 0, TimeSpan.Zero);

    private static string InvariantGregorianKey(DateTimeOffset instant, TimeZoneInfo zone) =>
        TimeZoneInfo.ConvertTime(instant, zone).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    [Fact]
    public void TheKeyIsTheSameUnderThaiAndGermanCultures()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            var expected = InvariantGregorianKey(Instant, TimeZoneInfo.Local);
            foreach (var name in new[] { "th-TH", "de-DE" })
            {
                CultureInfo.CurrentCulture = new CultureInfo(name);
                Assert.Equal(expected, DayKey.Key(Instant));
                Assert.Equal(expected, DayKey.Key(Instant, TimeZoneInfo.Local));
                Assert.Equal("2026-09-07", DayKey.Key(Instant, TimeZoneInfo.Utc));
            }

            // The trap the explicit calendar avoids: the Thai culture's own calendar is a different era.
            CultureInfo.CurrentCulture = new CultureInfo("th-TH");
            Assert.Equal("2569", Instant.ToString("yyyy", CultureInfo.CurrentCulture));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }

    [Fact]
    public void TheKeyIsTheLocalDayNotTheUtcDay()
    {
        var lateEvening = new DateTimeOffset(2026, 12, 31, 23, 30, 0, TimeSpan.Zero);
        Assert.Equal("2026-12-31", DayKey.Key(lateEvening, TimeZoneInfo.Utc));
        var ahead = TimeZoneInfo.CreateCustomTimeZone("UTC+02", TimeSpan.FromHours(2), "UTC+02", "UTC+02");
        Assert.Equal("2027-01-01", DayKey.Key(lateEvening, ahead));
        var behind = TimeZoneInfo.CreateCustomTimeZone("UTC-10", TimeSpan.FromHours(-10), "UTC-10", "UTC-10");
        Assert.Equal("2026-12-31", DayKey.Key(lateEvening, behind));
    }

    [Fact]
    public void ASeedFromTheKeyIsTheSameUnderEveryCulture()
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            var seeds = Cultures.Select(name =>
            {
                CultureInfo.CurrentCulture = new CultureInfo(name);
                return Movez.Core.Routine.SplitMix64.Seed(DayKey.Key(Instant, TimeZoneInfo.Utc), 0);
            });
            Assert.All(seeds, seed => Assert.Equal(6105847281128915303UL, seed));
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}
