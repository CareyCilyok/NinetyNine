using NinetyNine.Services.Auth;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using NinetyNine.Model;
using NinetyNine.Services.Maintenance;

namespace NinetyNine.Services.Tests;

[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class SiteMaintenanceServiceTests(MongoFixture fixture)
{
    private static Player NewPlayer(string name) => new()
    {
        DisplayName = name,
        EmailAddress = $"{name.ToLowerInvariant()}@example.local",
    };

    private static Game GameWith(Guid playerId, Guid venueId, params int[] frameScores)
    {
        var g = new Game { PlayerId = playerId, VenueId = venueId };
        g.InitializeFrames();
        foreach (var score in frameScores)
            g.CompleteCurrentFrame(score >= 3 ? 1 : 0, score >= 3 ? score - 1 : score);
        return g;
    }

    [Fact]
    public void Classify_SeparatesTestersMockAndRegistered()
    {
        SiteMaintenanceService.Classify("carey").Should().Be(AccountKind.SeededTester);
        SiteMaintenanceService.Classify("kyle").Should().Be(AccountKind.SeededTester);
        SiteMaintenanceService.Classify(DataSeeder.MockPlayerDisplayNames[0]).Should().Be(AccountKind.Mock);
        SiteMaintenanceService.Classify("Weatherby66").Should().Be(AccountKind.Registered);
        SiteMaintenanceService.Classify("Carey").Should().Be(AccountKind.Registered, "display names are case-sensitive");
    }

    [Fact]
    public void Render_StripsControlCharactersFromStoredNames()
    {
        var hostile = "Bar\u001b[2J\u001b[31m\nACCOUNTS: forged";
        var inv = new SiteInventory(
            "db",
            new Dictionary<string, long>(),
            [],
            [],
            [new VenueSummary(Guid.NewGuid(), hostile, false, hostile, 0, false)],
            [new CommunitySummary(hostile, hostile, 0)],
            0, 0);

        var text = SiteMaintenanceService.Render(inv);

        text.Should().NotContain("\u001b");
        text.Split('\n').Should().NotContain(line => line.StartsWith("ACCOUNTS: forged"));
        SiteMaintenanceService.Safe(new string('x', 200)).Length.Should().Be(60);

        // Bidirectional override, zero-width space, a lone surrogate, private use.
        SiteMaintenanceService.Safe("ab\u202Ecd\u200Bef\uD800gh\uE000").Should().Be("ab?cd?ef?gh?");
        // Ordinary non-ASCII text and a real emoji (a surrogate pair) survive.
        SiteMaintenanceService.Safe("Caf\u00e9 \U0001F3B1").Should().Be("Caf\u00e9 \U0001F3B1");
    }

    [Fact]
    public void IsDemoGame_MatchesOnlyTheSeedersHandWrittenScores()
    {
        var demo = GameWith(Guid.NewGuid(), Guid.NewGuid(), 6, 9, 4, 11, 7, 5, 8, 10, 6);
        var demoInProgress = GameWith(Guid.NewGuid(), Guid.NewGuid(), 7, 4, 9);
        var real = GameWith(Guid.NewGuid(), Guid.NewGuid(), 6, 9, 4, 11, 7, 5, 8, 10, 5);
        var empty = GameWith(Guid.NewGuid(), Guid.NewGuid());

        SiteMaintenanceService.IsDemoGame(demo).Should().BeTrue();
        SiteMaintenanceService.IsDemoGame(demoInProgress).Should().BeTrue();
        SiteMaintenanceService.IsDemoGame(real).Should().BeFalse("one frame differs");
        SiteMaintenanceService.IsDemoGame(empty).Should().BeFalse();
    }

    [Fact]
    public async Task Inventory_SaysWhoRequiredVerificationWouldLockOut_WithoutShowingAnAddress()
    {
        var ctx = fixture.CreateDbContext();
        Player With(string name, string address, bool verified, bool retired = false)
        {
            var p = NewPlayer(name);
            p.EmailAddress = address;
            p.EmailVerified = verified;
            p.RetiredAt = retired ? DateTime.UtcNow : null;
            return p;
        }
        await ctx.Players.InsertManyAsync(
        [
            With("sure", "sure@winnerbreaks.com", true),
            With("waiting", "waiting@winnerbreaks.com", false),
            With("seeded", "seeded@example.local", true),
            With("stuck", "stuck@example.local", false),
            With("gone", "", false, retired: true),
        ]);

        var inv = await new SiteMaintenanceService(ctx).GetInventoryAsync();

        inv.Accounts.ToDictionary(a => a.DisplayName, a => a.Email).Should().BeEquivalentTo(new Dictionary<string, EmailState>
        {
            ["sure"] = EmailState.Verified,
            ["waiting"] = EmailState.NotVerified,
            ["seeded"] = EmailState.VerifiedNowhere,
            ["stuck"] = EmailState.Unreachable,
            ["gone"] = EmailState.Deleted,
        });
        var text = SiteMaintenanceService.Render(inv);
        text.Should().Contain("1 locked out until they use the link (they can ask for another): waiting")
            .And.Contain("1 locked out, and no link can reach their address: stuck")
            .And.NotContain("@");
    }

    [Fact]
    public async Task Inventory_CountsAccountsAndListsOnlyNonMockGames_WithoutChangingAnything()
    {
        var ctx = fixture.CreateDbContext();
        var tester = NewPlayer("carey");
        var mock = NewPlayer(DataSeeder.MockPlayerDisplayNames[0]);
        var registered = NewPlayer("Weatherby66");
        await ctx.Players.InsertManyAsync([tester, mock, registered]);

        var home = new Venue { Name = "Carey's Home Table", Private = true, CreatedByPlayerId = registered.PlayerId };
        await ctx.Venues.InsertOneAsync(home);

        await ctx.Games.InsertManyAsync(
        [
            GameWith(tester.PlayerId, home.VenueId, 5, 7, 11, 3, 9, 6, 8, 4, 10),   // demo
            GameWith(tester.PlayerId, home.VenueId, 2, 2, 2),                       // real, in progress
            GameWith(mock.PlayerId, home.VenueId, 1, 1, 1, 1, 1, 1, 1, 1, 1),
            GameWith(registered.PlayerId, home.VenueId, 4, 4, 4, 4, 4, 4, 4, 4, 4),
        ]);

        var before = await ctx.Games.CountDocumentsAsync(FilterDefinition<Game>.Empty);
        var inv = await new SiteMaintenanceService(ctx).GetInventoryAsync();

        inv.Accounts.Single(a => a.DisplayName == "carey").Should().Match<AccountSummary>(a =>
            a.Kind == AccountKind.SeededTester && a.GamesCompleted == 1 && a.GamesInProgress == 1 && a.DemoGames == 1);
        inv.Accounts.Single(a => a.DisplayName == "Weatherby66").Should().Match<AccountSummary>(a =>
            a.Kind == AccountKind.Registered && a.GamesCompleted == 1 && a.VenuesCreated == 1);
        inv.Accounts.Count(a => a.Kind == AccountKind.Mock).Should().Be(1);

        inv.GamesOfRealPlayers.Should().HaveCount(3, "the mock player's game is counted, not listed");
        inv.GamesOfRealPlayers.Count(g => g.IsDemo).Should().Be(1);
        inv.Venues.Single().Should().Match<VenueSummary>(v => v.Games == 4 && v.CreatedBy == "Weatherby66" && v.Seeded);
        inv.CollectionCounts["games"].Should().Be(4);

        (await ctx.Games.CountDocumentsAsync(FilterDefinition<Game>.Empty)).Should().Be(before, "the inventory only reads");
        SiteMaintenanceService.Render(inv).Should().Contain("Weatherby66").And.Contain("DEMO");
    }

    [Fact]
    public async Task Backup_WritesEveryDocument_AsBsonThatReadsBackIdentically()
    {
        var ctx = fixture.CreateDbContext();
        var player = NewPlayer("backup_me");
        await ctx.Players.InsertOneAsync(player);
        var venueId = Guid.NewGuid();
        await ctx.Games.InsertManyAsync(
            Enumerable.Range(0, 25).Select(_ => GameWith(player.PlayerId, venueId, 4, 4, 4, 4, 4, 4, 4, 4, 4)));

        var dir = Path.Combine(Path.GetTempPath(), "nn-backup-test-" + Guid.NewGuid().ToString("N"));
        try
        {
            var result = await new SiteMaintenanceService(ctx).BackupAsync(dir);

            result.DocumentCounts["games"].Should().Be(25);
            result.DocumentCounts["players"].Should().Be(1);
            File.Exists(Path.Combine(dir, "manifest.json")).Should().BeTrue();

            // Read games.bson back the way mongorestore would: documents back to back.
            var docs = new List<BsonDocument>();
            await using (var stream = File.OpenRead(Path.Combine(dir, "games.bson")))
            {
                while (stream.Position < stream.Length)
                    docs.Add(BsonSerializer.Deserialize<BsonDocument>(stream));
            }

            docs.Should().HaveCount(25);

            if (!OperatingSystem.IsWindows())
            {
                File.GetUnixFileMode(Path.Combine(dir, "players.bson"))
                    .Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite, "a backup holds password hashes");
                File.GetUnixFileMode(dir)
                    .Should().Be(UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }

            // A second backup into the same, now non-empty, directory is refused.
            var again = () => new SiteMaintenanceService(ctx).BackupAsync(dir);
            await again.Should().ThrowAsync<IOException>();
            var stored = await ctx.Database.GetCollection<BsonDocument>("games")
                .Find(FilterDefinition<BsonDocument>.Empty).ToListAsync();
            docs.Select(d => d.ToJson()).Should().BeEquivalentTo(stored.Select(d => d.ToJson()));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }
}
