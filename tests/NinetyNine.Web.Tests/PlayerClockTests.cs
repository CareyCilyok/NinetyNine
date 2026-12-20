using System.Runtime.CompilerServices;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using NinetyNine.Web.Services;

namespace NinetyNine.Web.Tests;

/// <summary>Times are stored in UTC; a player sees their own clock.</summary>
public class PlayerClockTests
{
    private static PlayerClock Clock(string? cookie, string? site = null)
    {
        var context = new DefaultHttpContext();
        if (cookie is not null) context.Request.Headers.Cookie = $"{PlayerClock.CookieName}={Uri.EscapeDataString(cookie)}";
        var config = new ConfigurationBuilder()
            .AddInMemoryCollection(site is null ? [] : [new("Site:TimeZone", site)]).Build();
        return new PlayerClock(new HttpContextAccessor { HttpContext = context }, config);
    }

    // 9 pm in Chicago on the 18th of December is 3 am UTC on the 19th.
    private static readonly DateTime NinePmInChicago = new(2026, 12, 19, 3, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void AGameFinishedAtNineInChicago_ShowsAtNineOnTheSameDay()
    {
        Clock("America/Chicago").Local(NinePmInChicago).Should().Be(new DateTime(2026, 12, 18, 21, 0, 0));
        Clock("America/Chicago").Local(DateTime.SpecifyKind(NinePmInChicago, DateTimeKind.Unspecified)).Hour
            .Should().Be(21, "a time read without its kind is still UTC");
    }

    [Fact]
    public void TheBrowsersZoneWins_ThenTheSites_ThenCentral()
    {
        Clock("Europe/London").Local(NinePmInChicago).Hour.Should().Be(3);
        Clock(null, site: "America/Denver").Local(NinePmInChicago).Hour.Should().Be(20);
        Clock(null).Zone.Id.Should().Be(PlayerClock.Fallback);
    }

    [Theory]
    [InlineData("Not/A_Zone")]
    [InlineData("../../etc/passwd")]
    [InlineData("America/Chicago; drop")]
    [InlineData("")]
    public void AnythingButAZoneIsIgnored(string cookie) =>
        Clock(cookie).Zone.Id.Should().Be(PlayerClock.Fallback);

    [Fact]
    public void NoTimeIsNoTime() => Clock("America/Chicago").Local((DateTime?)null).Should().BeNull();

    private static string WebRoot([CallerFilePath] string path = "") => Path.GetFullPath(
        Path.Combine(Path.GetDirectoryName(path)!, "..", "..", "src", "NinetyNine.Web"));

    /// <summary>The server runs in UTC, so its "local" time is UTC. Only PlayerClock knows the player's.</summary>
    [Fact]
    public void NothingShowsTheServersOwnClock()
    {
        var offenders = Directory.GetFiles(WebRoot(), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".razor") || f.EndsWith(".cs"))
            .Where(f => !f.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}") && !f.EndsWith("PlayerClock.cs"))
            .Where(f => File.ReadAllText(f).Contains("ToLocalTime()") || File.ReadAllText(f).Contains("DateTime.Now"))
            .Select(f => Path.GetRelativePath(WebRoot(), f));

        offenders.Should().BeEmpty();
    }

    /// <summary>
    /// "@(Clock.Local(x)).ToString(...)" ends the Razor expression at the bracket and prints
    /// ".ToString(...)" as text beside the time. It happened once, on 24 lines.
    /// </summary>
    [Fact]
    public void AFormatIsNeverLeftOutsideTheExpression()
    {
        var broken = Directory.GetFiles(Path.Combine(WebRoot(), "Components"), "*.razor", SearchOption.AllDirectories)
            .Where(f => System.Text.RegularExpressions.Regex.IsMatch(File.ReadAllText(f), @"@\(Clock\.Local\([^\n]*?\)\)\.To"))
            .Select(f => Path.GetRelativePath(WebRoot(), f));

        broken.Should().BeEmpty();
    }
}

