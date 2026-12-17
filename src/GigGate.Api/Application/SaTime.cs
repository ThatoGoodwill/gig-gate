using System.Globalization;

namespace GigGate.Api.Application;

/// <summary>
/// South African time (FR-009, NFR-025). South Africa has no daylight saving, so it is always UTC+02:00;
/// a fixed offset is exact and avoids depending on time-zone data being installed in the container.
/// Everything is stored in UTC and only converted to South African time for display.
/// </summary>
public static class SaTime
{
    public static readonly TimeSpan Offset = TimeSpan.FromHours(2);

    /// <summary>
    /// Accepts "2026-12-20T18:00" (read as South African time) or anything with an explicit offset/Z.
    /// The result is always UTC, because PostgreSQL timestamptz only accepts offset 0 from Npgsql.
    /// </summary>
    public static bool TryParse(string? text, out DateTimeOffset utc)
    {
        utc = default;
        if (string.IsNullOrWhiteSpace(text) || text.Length > 40) return false;
        if (!DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)) return false;

        var local = parsed.Kind == DateTimeKind.Unspecified
            ? new DateTimeOffset(parsed, Offset)  // no offset given: the organiser meant South African time
            : new DateTimeOffset(parsed);         // explicit offset or Z: same instant
        utc = local.ToUniversalTime();
        return true;
    }

    /// <summary>Customer-facing text, e.g. 2026-12-20T18:00:00+02:00.</summary>
    public static string Format(DateTimeOffset value) =>
        value.ToOffset(Offset).ToString("yyyy-MM-dd'T'HH:mm:sszzz", CultureInfo.InvariantCulture);
}
