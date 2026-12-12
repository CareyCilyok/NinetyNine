using System.Text.RegularExpressions;
using FluentAssertions;

namespace NinetyNine.Web.Tests;

/// <summary>
/// Guards the markup against constructs the app's Content-Security-Policy
/// (<c>default-src 'self'</c>, no <c>script-src</c>, set in <c>Program.cs</c>)
/// silently blocks. The reconnect overlay's "Try again" and "Reload" buttons
/// once used inline <c>onclick="..."</c> handlers: they rendered, and clicking
/// them did nothing. bUnit cannot catch that — it does not enforce CSP — so
/// this scans the source instead.
/// </summary>
public class ContentSecurityPolicyMarkupTests
{
    // An HTML event attribute whose value is JavaScript, e.g. onclick="x()".
    // Blazor's @onclick="Handler" is a C# directive, not an attribute in the
    // rendered page, so the (?<!@) excludes it.
    private static readonly Regex InlineHandler =
        new(@"(?<![@\w-])on[a-z]+\s*=\s*""", RegexOptions.Compiled);

    // A javascript: URL, also blocked without 'unsafe-inline'.
    private static readonly Regex JavaScriptUrl =
        new(@"href\s*=\s*""\s*javascript:", RegexOptions.Compiled | RegexOptions.IgnoreCase);

    public static TheoryData<string> MarkupFiles() => new(MarkupPaths());

    private static IEnumerable<string> MarkupPaths() =>
        Directory
            .EnumerateFiles(WebProjectDirectory(), "*.*", SearchOption.AllDirectories)
            .Where(f => f.EndsWith(".razor", StringComparison.Ordinal)
                     || f.EndsWith(".html", StringComparison.Ordinal))
            .Where(f => !IsBuildOutput(f))
            .Select(f => Path.GetRelativePath(WebProjectDirectory(), f))
            .OrderBy(f => f, StringComparer.Ordinal);

    [Theory]
    [MemberData(nameof(MarkupFiles))]
    public void Markup_HasNoInlineScript_TheCspWouldBlock(string relativePath)
    {
        var text = File.ReadAllText(Path.Combine(WebProjectDirectory(), relativePath));

        InlineHandler.Matches(text).Select(m => m.Value)
            .Should().BeEmpty(
                "inline event handlers are blocked by the CSP; wire them up from a file under wwwroot/js");
        JavaScriptUrl.IsMatch(text)
            .Should().BeFalse("javascript: URLs are blocked by the CSP");
    }

    [Fact]
    public void Scan_FindsTheMarkup()
    {
        // A wrong path would make the theory above vacuously pass.
        MarkupPaths().Should().Contain(Path.Combine("Components", "App.razor"));
    }

    private static bool IsBuildOutput(string path) =>
        path.Split(Path.DirectorySeparatorChar).Any(part => part is "bin" or "obj");

    private static string WebProjectDirectory()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "src", "NinetyNine.Web");
            if (File.Exists(Path.Combine(candidate, "NinetyNine.Web.csproj")))
            {
                return candidate;
            }
        }
        throw new InvalidOperationException(
            "Could not find src/NinetyNine.Web above " + AppContext.BaseDirectory);
    }
}
