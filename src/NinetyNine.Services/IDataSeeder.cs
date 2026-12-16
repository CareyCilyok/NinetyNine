namespace NinetyNine.Services;

/// <summary>
/// Seeds the database. Two modes:
/// <list type="bullet">
///   <item><see cref="SeedMode.Production"/> — seeds only the public real-
///     world venues (the "live" data shared across deployments). Skips
///     all mock players, mock games, mock matches, mock communities, and
///     the dev beta-test players. Idempotent.</item>
///   <item><see cref="SeedMode.Development"/> — full mock seed: every
///     production venue + the private dev home table + the seven dev
///     beta-test players (carey/george/carey_b/tom/jeri/eli/kyle) + the
///     original three's hand-crafted demo games + the seeded "Pocket
///     Sports" community + the 33 mock player roster + their generated
///     game histories + the 20 mock concurrent matches + the 5 themed
///     mock communities. Idempotent.</item>
/// </list>
/// <para>
/// The mode is selected by the caller from <c>Seed:Mode</c> config.
/// <see cref="DataSeeder"/> reads no environment state on its own —
/// the caller (Program.cs) decides which mode to run.
/// </para>
/// </summary>
public interface IDataSeeder
{
    /// <summary>
    /// The display names of the dev beta-test players, in display order.
    /// Used by the mock auth endpoints to list "sign in as" options.
    /// NOT seeded in <see cref="SeedMode.Production"/>. Every account
    /// in this list is reconciled to be email-verified and unlocked on
    /// every dev startup so beta testers cannot brick themselves out.
    /// </summary>
    /// <remarks>
    /// There are two Careys on the original score cards — the primary user
    /// (Carey Cilyok) and a second player also named Carey. DisplayName must
    /// be unique, so the second Carey is seeded as <c>carey_b</c>. <c>tom</c>,
    /// <c>jeri</c>, <c>eli</c>, and <c>kyle</c> are beta-only additions with
    /// no preset demo games (real beta testers build their own game history).
    /// </remarks>
    public static readonly IReadOnlyList<string> TestPlayerDisplayNames = new[]
    {
        "carey",
        "george",
        "carey_b",
        "tom",
        "jeri",
        "eli",
        "kyle",
    };

    /// <summary>
    /// The provider name used for mock linked identities on seeded test players.
    /// </summary>
    public const string MockProvider = "Mock";

    /// <summary>
    /// The accounts <see cref="SeedMode.Beta"/> creates and keeps present. A
    /// subset of <see cref="TestPlayerDisplayNames"/>.
    ///
    /// <para>
    /// Empty since 2026-12-15: players on the live site register themselves.
    /// Do not add a name that somebody may have registered. The seeder would
    /// "repair" that account at every start, which can reset its password and
    /// overwrite its email.
    /// </para>
    /// </summary>
    public static readonly IReadOnlyList<string> BetaTesterDisplayNames = [];

    Task SeedAsync(SeedMode mode, CancellationToken ct = default);
}

/// <summary>
/// Selects which seed dataset the seeder writes. See <see cref="IDataSeeder"/>
/// for the per-mode rules.
/// </summary>
public enum SeedMode
{
    /// <summary>Production deployments — real venues only; no mock data.</summary>
    Production = 0,

    /// <summary>Dev / integration testing — full mock dataset.</summary>
    Development = 1,

    /// <summary>
    /// A live site used by real people: the public venues and the named
    /// friends-and-family accounts in <see cref="IDataSeeder.BetaTesterDisplayNames"/>,
    /// and nothing invented — no mock players, games, matches or communities.
    /// </summary>
    Beta = 2,
}
