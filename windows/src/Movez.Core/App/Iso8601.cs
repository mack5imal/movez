using System.Globalization;
using System.Text.Json;

namespace Movez.Core.App;

/// <summary>
/// Dates as Foundation's <c>.iso8601</c> coding strategy writes and reads them: UTC, whole
/// seconds, a trailing Z. The state and history files both use it, so either app reads the
/// other's.
/// </summary>
internal static class Iso8601
{
    public static string Format(DateTimeOffset date) =>
        date.UtcDateTime.ToString("yyyy-MM-dd'T'HH:mm:ss'Z'", CultureInfo.InvariantCulture);

    public static DateTimeOffset Parse(string text) =>
        DateTimeOffset.TryParseExact(
            text,
            ["yyyy-MM-dd'T'HH:mm:ssK", "yyyy-MM-dd'T'HH:mm:ss'Z'"],
            CultureInfo.InvariantCulture,
            DateTimeStyles.AssumeUniversal,
            out var date)
            ? date
            : throw new JsonException($"not an ISO 8601 date: {text}");
}
