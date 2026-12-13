using System.Reflection;

namespace NinetyNine.Web;

/// <summary>
/// What this build is: the product version and the commit it was built from.
/// Both come from the assembly's informational version, which the SDK writes as
/// <c>version+commit</c>. A container build gets the commit from the
/// <c>SOURCE_REVISION</c> build argument (the image has no <c>.git</c>); a local
/// build gets it from the working tree, or has none.
/// </summary>
public static class BuildInfo
{
    private static readonly (string Version, string? Commit) Parsed = Parse(
        typeof(BuildInfo).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion);

    /// <summary>The product version, for example <c>0.11.0</c>.</summary>
    public static string Version => Parsed.Version;

    /// <summary>The full commit hash, or null when the build was not stamped.</summary>
    public static string? Commit => Parsed.Commit;

    /// <summary>The first seven characters of <see cref="Commit"/>, or null.</summary>
    public static string? ShortCommit => Commit is { Length: >= 7 } c ? c[..7] : Commit;

    /// <summary>Splits <c>version+commit</c>. Anything that is not a hex commit is ignored.</summary>
    public static (string Version, string? Commit) Parse(string? informationalVersion)
    {
        if (string.IsNullOrWhiteSpace(informationalVersion)) return ("unknown", null);

        var plus = informationalVersion.IndexOf('+');
        if (plus < 0) return (informationalVersion, null);

        var version = informationalVersion[..plus];
        var commit = informationalVersion[(plus + 1)..];
        var isHash = commit.Length is >= 7 and <= 64 && commit.All(Uri.IsHexDigit);
        return (version, isHash ? commit.ToLowerInvariant() : null);
    }
}
