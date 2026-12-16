using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using NinetyNine.Web;
using NinetyNine.Web.Components.Pages;

namespace NinetyNine.Web.Tests;

/// <summary>
/// Keeps the credits page complete: a photograph or a shipped package that is
/// not credited fails here.
/// </summary>
public class CreditsTests : BunitContext
{
    private static string SourceRoot([CallerFilePath] string path = "") =>
        Path.GetFullPath(Path.Combine(Path.GetDirectoryName(path)!, "..", "..", "src"));

    private static List<Credit> All => [.. Credits.Groups.SelectMany(g => g.Credits)];

    [Fact]
    public void EveryPhotograph_IsCredited()
    {
        var photos = Directory.GetFiles(
            Path.Combine(SourceRoot(), "NinetyNine.Web", "wwwroot", "img", "billiards"), "*.jpg");

        photos.Should().NotBeEmpty();
        photos.Select(Path.GetFileName).Should().BeSubsetOf(All.Select(c => c.Title));
    }

    [Fact]
    public void EveryShippedPackage_IsCredited()
    {
        var packages = Directory.GetFiles(SourceRoot(), "*.csproj", SearchOption.AllDirectories)
            .SelectMany(f => Regex.Matches(File.ReadAllText(f), "PackageReference Include=\"([^\"]+)\""))
            .Select(m => m.Groups[1].Value)
            .Where(p => !p.StartsWith("Microsoft.", StringComparison.Ordinal)) // ".NET, ASP.NET Core and Blazor"
            .Distinct()
            .ToList();

        packages.Should().NotBeEmpty();
        foreach (var package in packages)
            All.Should().Contain(c => package.StartsWith(c.Title, StringComparison.Ordinal),
                $"{package} ships with the app");
    }

    [Fact]
    public void ThePage_ListsEverySource_AndLinksAreAbsolute()
    {
        var cut = Render<Sources>();

        cut.Find(".nn-credits__code a").GetAttribute("href").Should().Be("https://github.com/CareyCilyok/NinetyNine");
        cut.FindAll(".nn-credits__list li").Should().HaveCount(All.Count);
        cut.FindAll("a.nn-credits__name").Should().OnlyContain(a => a.GetAttribute("href")!.StartsWith("https://"));
        cut.FindAll("section[id]").Select(s => s.Id).Should().OnlyHaveUniqueItems();
    }
}
