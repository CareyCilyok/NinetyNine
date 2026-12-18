using System.Text;
using MongoDB.Bson;
using MongoDB.Driver;
using NinetyNine.Model;
using NinetyNine.Repository;

namespace NinetyNine.Services.Maintenance;

/// <summary>What kind of account a player is, for site maintenance.</summary>
public enum AccountKind
{
    /// <summary>One of the named beta testers in <see cref="IDataSeeder.TestPlayerDisplayNames"/>.</summary>
    SeededTester,

    /// <summary>An invented player from the Development mock roster.</summary>
    Mock,

    /// <summary>Anyone else: a person who registered through the site.</summary>
    Registered,
}

public sealed record AccountSummary(
    Guid PlayerId,
    string DisplayName,
    AccountKind Kind,
    DateTime CreatedAt,
    DateTime? LastLoginAt,
    bool PasswordChanged,
    int GamesCompleted,
    int GamesInProgress,
    int DemoGames,
    int Matches,
    int Friends,
    int VenuesCreated,
    EmailState Email = EmailState.Verified);

/// <summary>Whether an account's address is known to be its owner's. Never the address itself.</summary>
public enum EmailState
{
    /// <summary>Verified, at an address that can receive mail.</summary>
    Verified,

    /// <summary>Not verified, but a link can be sent: required verification locks them out until they use it.</summary>
    NotVerified,

    /// <summary>Marked verified by the seeder at an address nobody can have. Not locked out, and not reachable.</summary>
    VerifiedNowhere,

    /// <summary>Not verified and no link can reach them: required verification locks them out for good.</summary>
    Unreachable,

    /// <summary>The account was deleted: nobody signs in to it.</summary>
    Deleted,
}

public sealed record GameSummary(
    Guid GameId,
    string Player,
    DateTime WhenPlayed,
    string Venue,
    string State,
    int Total,
    int FramesDone,
    bool IsDemo,
    bool InMatch,
    bool HasBallSets);

public sealed record VenueSummary(Guid VenueId, string Name, bool Private, string? CreatedBy, int Games, bool Seeded);

public sealed record CommunitySummary(string Name, string Owner, int Members);

/// <summary>A read-only picture of what is in the database, for deciding what to keep.</summary>
public sealed record SiteInventory(
    string DatabaseName,
    IReadOnlyDictionary<string, long> CollectionCounts,
    IReadOnlyList<AccountSummary> Accounts,
    IReadOnlyList<GameSummary> GamesOfRealPlayers,
    IReadOnlyList<VenueSummary> Venues,
    IReadOnlyList<CommunitySummary> Communities,
    int MatchesTotal,
    int MatchesWithOnlyMockPlayers);

public sealed record BackupResult(string Directory, IReadOnlyDictionary<string, long> DocumentCounts, long Bytes);

/// <summary>
/// Owner tools that look at, or copy, the whole database. Nothing here
/// changes data: <see cref="GetInventoryAsync"/> only reads, and
/// <see cref="BackupAsync"/> writes files outside the database.
/// </summary>
public sealed class SiteMaintenanceService(INinetyNineDbContext db)
{
    public static AccountKind Classify(string displayName)
    {
        if (IDataSeeder.TestPlayerDisplayNames.Contains(displayName, StringComparer.Ordinal))
            return AccountKind.SeededTester;
        if (DataSeeder.MockPlayerDisplayNames.Contains(displayName, StringComparer.Ordinal))
            return AccountKind.Mock;
        return AccountKind.Registered;
    }

    /// <summary>True when a game's frame scores match one of the seeder's hand-written demo games.</summary>
    public static bool IsDemoGame(Game game)
    {
        var scores = game.Frames
            .Where(f => f.IsCompleted)
            .OrderBy(f => f.FrameNumber)
            .Select(f => f.FrameScore)
            .ToArray();
        return scores.Length > 0 && DataSeeder.DemoGameFrameScores.Any(d => d.SequenceEqual(scores));
    }

    public async Task<SiteInventory> GetInventoryAsync(CancellationToken ct = default)
    {
        var players = await db.Players.Find(FilterDefinition<Player>.Empty).ToListAsync(ct);
        var games = await db.Games.Find(FilterDefinition<Game>.Empty).ToListAsync(ct);
        var venues = await db.Venues.Find(FilterDefinition<Venue>.Empty).ToListAsync(ct);
        var matches = await db.Matches.Find(FilterDefinition<Match>.Empty).ToListAsync(ct);
        var friendships = await db.Friendships.Find(FilterDefinition<Friendship>.Empty).ToListAsync(ct);
        var communities = await db.Communities.Find(FilterDefinition<Community>.Empty).ToListAsync(ct);
        var members = await db.CommunityMembers.Find(FilterDefinition<CommunityMembership>.Empty).ToListAsync(ct);

        var kindById = players.ToDictionary(p => p.PlayerId, p => Classify(p.DisplayName));
        var nameById = players.ToDictionary(p => p.PlayerId, p => p.DisplayName);
        var venueNameById = venues.ToDictionary(v => v.VenueId, v => v.Name);
        var gamesInMatches = matches.SelectMany(m => m.GameIds).ToHashSet();

        string NameOf(Guid id) => nameById.GetValueOrDefault(id, "(deleted player)");

        var accounts = players
            .Select(p =>
            {
                var mine = games.Where(g => g.PlayerId == p.PlayerId).ToList();
                return new AccountSummary(
                    p.PlayerId,
                    p.DisplayName,
                    kindById[p.PlayerId],
                    p.CreatedAt,
                    p.LastLoginAt,
                    p.PasswordChangedAt is not null,
                    GamesCompleted: mine.Count(g => g.IsCompleted),
                    GamesInProgress: mine.Count(g => !g.IsCompleted),
                    DemoGames: mine.Count(IsDemoGame),
                    Matches: matches.Count(m => m.PlayerIds.Contains(p.PlayerId)),
                    Friends: friendships.Count(f => f.PlayerAId == p.PlayerId || f.PlayerBId == p.PlayerId),
                    VenuesCreated: venues.Count(v => v.CreatedByPlayerId == p.PlayerId),
                    Email: p.RetiredAt is not null ? EmailState.Deleted : (p.EmailVerified, Auth.EmailAddresses.CanReceive(p.EmailAddress)) switch
                    {
                        (true, true) => EmailState.Verified,
                        (false, true) => EmailState.NotVerified,
                        (true, false) => EmailState.VerifiedNowhere,
                        (false, false) => EmailState.Unreachable,
                    });
            })
            .OrderBy(a => a.Kind)
            .ThenBy(a => a.DisplayName, StringComparer.OrdinalIgnoreCase)
            .ToList();

        // Every game of a non-mock player is listed individually: these are
        // the ones a person has to look at to say "that one is real".
        var realGames = games
            .Where(g => kindById.GetValueOrDefault(g.PlayerId, AccountKind.Registered) != AccountKind.Mock)
            .OrderBy(g => NameOf(g.PlayerId), StringComparer.OrdinalIgnoreCase)
            .ThenBy(g => g.WhenPlayed)
            .Select(g => new GameSummary(
                g.GameId,
                NameOf(g.PlayerId),
                g.WhenPlayed,
                venueNameById.GetValueOrDefault(g.VenueId, "(unknown venue)"),
                g.GameState.ToString(),
                g.TotalScore,
                g.CompletedFrames,
                IsDemoGame(g),
                gamesInMatches.Contains(g.GameId),
                g.Frames.Any(f => f.BallsPocketed is not null)))
            .ToList();

        var venueSummaries = venues
            .OrderBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
            .Select(v => new VenueSummary(
                v.VenueId,
                v.Name,
                v.Private,
                v.CreatedByPlayerId is { } c ? NameOf(c) : null,
                games.Count(g => g.VenueId == v.VenueId),
                DataSeeder.SeededVenueNames.Contains(v.Name, StringComparer.OrdinalIgnoreCase)))
            .ToList();

        var communitySummaries = communities
            .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
            .Select(c => new CommunitySummary(
                c.Name, NameOf(c.OwnerPlayerId), members.Count(m => m.CommunityId == c.CommunityId)))
            .ToList();

        var counts = new SortedDictionary<string, long>(StringComparer.Ordinal);
        foreach (var name in await (await db.Database.ListCollectionNamesAsync(cancellationToken: ct)).ToListAsync(ct))
        {
            counts[name] = await db.Database.GetCollection<BsonDocument>(name)
                .CountDocumentsAsync(FilterDefinition<BsonDocument>.Empty, cancellationToken: ct);
        }

        return new SiteInventory(
            db.Database.DatabaseNamespace.DatabaseName,
            counts,
            accounts,
            realGames,
            venueSummaries,
            communitySummaries,
            matches.Count,
            matches.Count(m => m.PlayerIds.All(id => kindById.GetValueOrDefault(id, AccountKind.Mock) == AccountKind.Mock)));
    }

    /// <summary>
    /// Copies every collection (GridFS avatars included) to
    /// <paramref name="directory"/> as one <c>&lt;collection&gt;.bson</c> file
    /// each — raw BSON documents back to back, the layout <c>mongodump</c>
    /// writes, so <c>mongorestore</c> can load it — plus a
    /// <c>manifest.json</c> of document counts.
    /// </summary>
    public async Task<BackupResult> BackupAsync(string directory, CancellationToken ct = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(directory);

        // A backup holds password hashes and email addresses. Write it into a
        // directory this call creates (or an empty one), readable by the owner
        // only, and never into a directory that already has files in it —
        // which could be someone else's, or a previous backup to overwrite.
        if (Directory.Exists(directory) && Directory.EnumerateFileSystemEntries(directory).Any())
            throw new IOException($"Backup directory '{directory}' already exists and is not empty.");

        if (OperatingSystem.IsWindows())
            Directory.CreateDirectory(directory);
        else
            Directory.CreateDirectory(directory, OwnerOnlyDirectory);

        var counts = new SortedDictionary<string, long>(StringComparer.Ordinal);
        long bytes = 0;

        var names = await (await db.Database.ListCollectionNamesAsync(cancellationToken: ct)).ToListAsync(ct);
        foreach (var name in names.Order(StringComparer.Ordinal))
        {
            var collection = db.Database.GetCollection<RawBsonDocument>(name);
            long n = 0;

            await using (var file = CreateOwnerOnly(Path.Combine(directory, name + ".bson")))
            {
                using var cursor = await collection.FindAsync(
                    FilterDefinition<RawBsonDocument>.Empty, cancellationToken: ct);
                while (await cursor.MoveNextAsync(ct))
                {
                    foreach (var doc in cursor.Current)
                    {
                        using (doc)
                        {
                            // Copy out of the driver's buffer: a document can span
                            // several pooled chunks, so one backing segment is not
                            // always the whole document.
                            var length = doc.Slice.Length;
                            var buffer = new byte[length];
                            doc.Slice.GetBytes(0, buffer, 0, length);
                            await file.WriteAsync(buffer, ct);
                            bytes += length;
                            n++;
                        }
                    }
                }
            }

            counts[name] = n;
        }

        var manifest = new BsonDocument
        {
            { "database", db.Database.DatabaseNamespace.DatabaseName },
            { "takenAtUtc", DateTime.UtcNow.ToString("O") },
            { "collections", new BsonDocument(counts.Select(kv => new BsonElement(kv.Key, kv.Value))) },
        };
        await using (var manifestFile = CreateOwnerOnly(Path.Combine(directory, "manifest.json")))
        await using (var writer = new StreamWriter(manifestFile))
        {
            await writer.WriteAsync(manifest.ToJson(new MongoDB.Bson.IO.JsonWriterSettings { Indent = true }));
        }

        return new BackupResult(directory, counts, bytes);
    }

    private const UnixFileMode OwnerOnlyDirectory =
        UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;

    /// <summary>Creates a new file (never reuses one) that only its owner can read or write.</summary>
    private static FileStream CreateOwnerOnly(string path)
    {
        var options = new FileStreamOptions { Mode = FileMode.CreateNew, Access = FileAccess.Write };
        if (!OperatingSystem.IsWindows())
            options.UnixCreateMode = UnixFileMode.UserRead | UnixFileMode.UserWrite;
        return new FileStream(path, options);
    }

    /// <summary>
    /// Makes a stored string safe to print: venue and community names are
    /// typed by users, and a control character (an ANSI escape, a newline)
    /// in one could rewrite the terminal or forge a line of this report.
    /// </summary>
    public static string Safe(string? value)
    {
        if (string.IsNullOrEmpty(value)) return "";

        // Walk by text element so a surrogate pair is never split, and replace
        // anything that is not ordinary visible text: control and format
        // characters (which include the bidirectional overrides that can make
        // a line read differently from what it says), separators, lone
        // surrogates, private-use and unassigned code points.
        var sb = new StringBuilder();
        var elements = System.Globalization.StringInfo.GetTextElementEnumerator(value);
        var count = 0;
        while (elements.MoveNext())
        {
            if (count == 57 && new System.Globalization.StringInfo(value).LengthInTextElements > 60)
            {
                sb.Append("...");
                break;
            }

            var element = (string)elements.Current;
            sb.Append(element.All(IsPrintable) && !element.Any(char.IsSurrogate) || IsValidSurrogatePair(element)
                ? element
                : "?");
            count++;
        }
        return sb.ToString();
    }

    private static bool IsValidSurrogatePair(string element) =>
        element.Length == 2 && char.IsSurrogatePair(element[0], element[1])
        && IsPrintableCategory(System.Globalization.CharUnicodeInfo.GetUnicodeCategory(element, 0));

    private static bool IsPrintable(char c) =>
        IsPrintableCategory(System.Globalization.CharUnicodeInfo.GetUnicodeCategory(c));

    private static bool IsPrintableCategory(System.Globalization.UnicodeCategory category) => category is not
        (System.Globalization.UnicodeCategory.Control
        or System.Globalization.UnicodeCategory.Format
        or System.Globalization.UnicodeCategory.LineSeparator
        or System.Globalization.UnicodeCategory.ParagraphSeparator
        or System.Globalization.UnicodeCategory.Surrogate
        or System.Globalization.UnicodeCategory.PrivateUse
        or System.Globalization.UnicodeCategory.OtherNotAssigned);

    /// <summary>Plain-text rendering of an inventory, for a terminal.</summary>
    private static string EmailText(EmailState state) => state switch
    {
        EmailState.Verified => "verified",
        EmailState.NotVerified => "NOT verified",
        EmailState.VerifiedNowhere => "verified, cannot receive",
        EmailState.Deleted => "account deleted",
        _ => "NOT verified, cannot receive",
    };

    public static string Render(SiteInventory inv)
    {
        // Sanitise every database-sourced string once, up front.
        inv = inv with
        {
            DatabaseName = Safe(inv.DatabaseName),
            Accounts = inv.Accounts.Select(a => a with { DisplayName = Safe(a.DisplayName) }).ToList(),
            GamesOfRealPlayers = inv.GamesOfRealPlayers
                .Select(g => g with { Player = Safe(g.Player), Venue = Safe(g.Venue) }).ToList(),
            Venues = inv.Venues
                .Select(v => v with { Name = Safe(v.Name), CreatedBy = v.CreatedBy is null ? null : Safe(v.CreatedBy) }).ToList(),
            Communities = inv.Communities.Select(c => c with { Name = Safe(c.Name), Owner = Safe(c.Owner) }).ToList(),
            CollectionCounts = inv.CollectionCounts.ToDictionary(kv => Safe(kv.Key), kv => kv.Value),
        };

        var sb = new StringBuilder();
        static string D(DateTime? d) => d?.ToString("yyyy-MM-dd") ?? "never";

        sb.AppendLine($"DATABASE {inv.DatabaseName}");
        sb.AppendLine();
        sb.AppendLine("COLLECTIONS");
        foreach (var (name, count) in inv.CollectionCounts)
            sb.AppendLine($"  {name,-28} {count,7}");

        foreach (var kind in Enum.GetValues<AccountKind>())
        {
            var group = inv.Accounts.Where(a => a.Kind == kind).ToList();
            sb.AppendLine();
            sb.AppendLine($"ACCOUNTS: {kind} ({group.Count})");
            if (group.Count == 0) continue;

            if (kind == AccountKind.Mock)
            {
                sb.AppendLine($"  games completed {group.Sum(a => a.GamesCompleted)}, in progress {group.Sum(a => a.GamesInProgress)}, " +
                              $"signed in at least once: {group.Count(a => a.LastLoginAt is not null)}, changed password: {group.Count(a => a.PasswordChanged)}");
                var active = group.Where(a => a.LastLoginAt is not null || a.PasswordChanged).ToList();
                foreach (var a in active)
                    sb.AppendLine($"  ! {a.DisplayName,-22} last sign-in {D(a.LastLoginAt)}, password changed: {a.PasswordChanged}");
                continue;
            }

            sb.AppendLine($"  {"name",-22} {"created",-10} {"last in",-10} {"done",4} {"open",4} {"demo",4} {"match",5} {"frnds",5} {"venues",6} {"pw-changed",-10} email");
            foreach (var a in group)
                sb.AppendLine($"  {a.DisplayName,-22} {D(a.CreatedAt),-10} {D(a.LastLoginAt),-10} {a.GamesCompleted,4} {a.GamesInProgress,4} {a.DemoGames,4} {a.Matches,5} {a.Friends,5} {a.VenuesCreated,6} {(a.PasswordChanged ? "yes" : "no"),-10} {EmailText(a.Email)}");
        }

        // What turning on Auth:RequireEmailVerification would do. Names only: never an address.
        var real = inv.Accounts.Where(a => a.Kind != AccountKind.Mock).ToList();
        sb.AppendLine();
        sb.AppendLine("IF EMAIL VERIFICATION WERE REQUIRED TO SIGN IN");
        foreach (var (state, says) in new[]
                 {
                     (EmailState.NotVerified, "locked out until they use the link (they can ask for another)"),
                     (EmailState.Unreachable, "locked out, and no link can reach their address"),
                     (EmailState.VerifiedNowhere, "not locked out, but the address is not theirs and cannot receive mail"),
                 })
        {
            var names = real.Where(a => a.Email == state).Select(a => a.DisplayName).ToList();
            sb.AppendLine($"  {names.Count,3} {says}{(names.Count == 0 ? "" : ": " + string.Join(", ", names))}");
        }
        sb.AppendLine($"  {real.Count(a => a.Email == EmailState.Verified),3} verified at an address that can receive mail");

        sb.AppendLine();
        sb.AppendLine($"GAMES OF NON-MOCK PLAYERS ({inv.GamesOfRealPlayers.Count})");
        sb.AppendLine($"  {"player",-16} {"when (UTC)",-16} {"state",-10} {"tot",3} {"fr",2} {"kind",-6} {"balls",-5} venue");
        foreach (var g in inv.GamesOfRealPlayers)
        {
            var kind = g.IsDemo ? "DEMO" : g.InMatch ? "match" : "real?";
            sb.AppendLine($"  {g.Player,-16} {g.WhenPlayed:yyyy-MM-dd HH:mm} {g.State,-10} {g.Total,3} {g.FramesDone,2} {kind,-6} {(g.HasBallSets ? "yes" : "no"),-5} {g.Venue}");
        }

        sb.AppendLine();
        sb.AppendLine($"VENUES ({inv.Venues.Count})");
        foreach (var v in inv.Venues)
            sb.AppendLine($"  {v.Name,-40} {(v.Private ? "private" : "public"),-7} games {v.Games,4}  {(v.Seeded ? "seeded" : "added"),-6} owner {v.CreatedBy ?? "(none)"}");

        sb.AppendLine();
        sb.AppendLine($"COMMUNITIES ({inv.Communities.Count})");
        foreach (var c in inv.Communities)
            sb.AppendLine($"  {c.Name,-40} owner {c.Owner,-16} members {c.Members}");

        sb.AppendLine();
        sb.AppendLine($"MATCHES {inv.MatchesTotal} total, {inv.MatchesWithOnlyMockPlayers} between mock players only");
        return sb.ToString();
    }
}
