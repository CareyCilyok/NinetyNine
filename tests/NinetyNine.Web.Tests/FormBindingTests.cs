using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;

namespace NinetyNine.Web.Tests;

/// <summary>
/// A post fills in only the form that was sent, and the framework sets every
/// other [SupplyParameterFromForm] property on the page to null. An EditForm
/// given a null model throws, so a page with two forms answered every post
/// with a 500: finding a friend and inviting to a community were both broken.
/// Component tests cannot see it, because they do not post.
/// </summary>
public class FormBindingTests
{
    private static string ComponentsRoot([CallerFilePath] string path = "") => Path.GetFullPath(
        Path.Combine(Path.GetDirectoryName(path)!, "..", "..", "src", "NinetyNine.Web", "Components"));

    public static TheoryData<string> FilesWithSeveralForms =>
    [
        .. Directory.GetFiles(ComponentsRoot(), "*.razor", SearchOption.AllDirectories)
            .Where(f => Regex.Count(File.ReadAllText(f), @"^\s*\[SupplyParameterFromForm", RegexOptions.Multiline)
                // A shared component sits on a page with other forms, so one is enough.
                > (f.Contains($"{Path.DirectorySeparatorChar}Shared{Path.DirectorySeparatorChar}") ? 0 : 1))
            .Select(f => Path.GetRelativePath(ComponentsRoot(), f)),
    ];

    [Theory, MemberData(nameof(FilesWithSeveralForms))]
    public void AFormModel_IsNeverNull(string file)
    {
        var properties = Regex.Matches(
            File.ReadAllText(Path.Combine(ComponentsRoot(), file)),
            @"^\s*\[SupplyParameterFromForm[^\]]*\]\s*(?<property>(?:private|public)[^\n]+)", RegexOptions.Multiline);

        properties.Select(m => m.Groups["property"].Value.Trim()).Should().OnlyContain(
            p => p.Contains("set => field = value ?? new();"));
    }

    /// <summary>
    /// Blazor gives a posting EditForm its antiforgery token. A second, explicit
    /// one makes the browser send two, and every post is refused with a 400
    /// (DEF-003, and again in DEF-039). A plain form element still needs its own.
    /// </summary>
    [Fact]
    public void AnEditForm_NeverCarriesASecondAntiforgeryToken()
    {
        var doubled = Directory.GetFiles(ComponentsRoot(), "*.razor", SearchOption.AllDirectories)
            .Where(f => Regex.Matches(
                    Regex.Replace(File.ReadAllText(f), @"@\*.*?\*@", "", RegexOptions.Singleline),
                    @"<EditForm\b.*?</EditForm>", RegexOptions.Singleline)
                .Any(form => form.Value.Contains("<AntiforgeryToken")))
            .Select(f => Path.GetRelativePath(ComponentsRoot(), f));

        doubled.Should().BeEmpty();
    }
}
