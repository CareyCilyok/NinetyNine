using System.Text.RegularExpressions;

namespace NinetyNine.Web.Services;

/// <summary>
/// The player's own time zone, for every date and time a page shows. Times are stored
/// in UTC and the server runs in UTC, so <c>ToLocalTime()</c> on the server gives UTC:
/// a game finished at 9 pm in Chicago showed as 3 am the next day. The browser says
/// its zone in the <see cref="CookieName"/> cookie (<c>wwwroot/js/time-zone.js</c>);
/// until it has, <c>Site:TimeZone</c> or <see cref="Fallback"/> is used.
/// </summary>
public sealed partial class PlayerClock(IHttpContextAccessor http, IConfiguration config)
{
    public const string CookieName = "nn_tz";

    /// <summary>Where the site's players are, for a browser that has not said yet.</summary>
    public const string Fallback = "America/Chicago";

    private TimeZoneInfo? _zone;

    public TimeZoneInfo Zone => _zone ??=
        Find(http.HttpContext?.Request.Cookies[CookieName]) ?? Find(config["Site:TimeZone"]) ?? Find(Fallback) ?? TimeZoneInfo.Utc;

    /// <summary>A stored time (UTC) as the player's clock shows it.</summary>
    public DateTime Local(DateTime stored) => TimeZoneInfo.ConvertTimeFromUtc(
        stored.Kind switch
        {
            DateTimeKind.Local => stored.ToUniversalTime(),
            DateTimeKind.Utc => stored,
            _ => DateTime.SpecifyKind(stored, DateTimeKind.Utc),
        },
        Zone);

    public DateTime? Local(DateTime? stored) => stored is { } t ? Local(t) : null;

    /// <summary>A zone by its IANA name, or null for anything else. The cookie comes from the browser.</summary>
    public static TimeZoneInfo? Find(string? id)
    {
        if (string.IsNullOrWhiteSpace(id) || id.Length > 64 || !ZoneName().IsMatch(id)) return null;
        try { return TimeZoneInfo.FindSystemTimeZoneById(id); }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException) { return null; }
    }

    [GeneratedRegex("^[A-Za-z0-9_+\\-]+(/[A-Za-z0-9_+\\-]+)*$")]
    private static partial Regex ZoneName();
}
