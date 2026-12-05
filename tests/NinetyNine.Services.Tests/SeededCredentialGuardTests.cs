using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services;

namespace NinetyNine.Services.Tests;

[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class SeededCredentialGuardTests(MongoFixture fixture)
{
    private const string Dev = DataSeeder.DevPassword;
    private const string GeorgeNew = "Gx7#kq2Lmz9!";

    private readonly PasswordHasher<Player> _hasher = new();

    private (SeededCredentialGuard Guard, PlayerRepository Repo) Create()
    {
        var repo = new PlayerRepository(fixture.CreateDbContext(), NullLogger<PlayerRepository>.Instance);
        return (new SeededCredentialGuard(repo, _hasher, NullLogger<SeededCredentialGuard>.Instance), repo);
    }

    private async Task<Player> AddPlayer(
        PlayerRepository repo, string displayName, string password, string? email = null)
    {
        var player = new Player
        {
            PlayerId = Guid.NewGuid(),
            DisplayName = displayName,
            EmailAddress = email ?? $"{displayName}@example.local",
            EmailVerified = true,
            FirstName = "Seeded",
            FargoRating = 500,
        };
        player.PasswordHash = _hasher.HashPassword(player, password);
        await repo.CreateAsync(player);
        return player;
    }

    private bool Accepts(Player p, string password) =>
        _hasher.VerifyHashedPassword(p, p.PasswordHash!, password) != PasswordVerificationResult.Failed;

    private static Dictionary<string, string> Passwords(params (string Name, string Pw)[] entries) =>
        entries.ToDictionary(e => e.Name, e => e.Pw, StringComparer.OrdinalIgnoreCase);

    // ── SecureAsync ──────────────────────────────────────────────────────────

    [Fact]
    public async Task ConfiguredTester_GetsTheirPassword_AndTheDevPasswordStopsWorking()
    {
        var (guard, repo) = Create();
        var george = await AddPlayer(repo, "george", Dev);
        george.FailedLoginAttempts = 3;
        george.LockedOutUntil = DateTime.UtcNow.AddMinutes(10);
        await repo.UpdateAsync(george);

        var outcome = await guard.SecureAsync(Passwords(("george", GeorgeNew)));

        outcome.PasswordsSet.Should().Be(1);
        var after = (await repo.GetByDisplayNameAsync("george"))!;
        Accepts(after, GeorgeNew).Should().BeTrue();
        Accepts(after, Dev).Should().BeFalse("the published password must no longer sign in");
        after.FailedLoginAttempts.Should().Be(0);
        after.LockedOutUntil.Should().BeNull("a fresh password shouldn't start out locked");
    }

    [Fact]
    public async Task UnlistedTester_OnDevPassword_IsLocked()
    {
        var (guard, repo) = Create();
        await AddPlayer(repo, "carey", Dev);

        var outcome = await guard.SecureAsync(Passwords(("george", GeorgeNew)));

        outcome.Locked.Should().Be(1);
        var carey = (await repo.GetByDisplayNameAsync("carey"))!;
        Accepts(carey, Dev).Should().BeFalse();
        carey.PasswordHash.Should().NotBeNullOrEmpty(
            "a locked account still has a real hash, so sign-in fails instead of throwing");
    }

    [Fact]
    public async Task MockPlayer_IsLocked_WithItsDataIntact()
    {
        var (guard, repo) = Create();
        var mock = await AddPlayer(repo, "mock_amateur_07", Dev);

        await guard.SecureAsync(Passwords());

        var after = (await repo.GetByIdAsync(mock.PlayerId))!;
        Accepts(after, Dev).Should().BeFalse();
        after.DisplayName.Should().Be("mock_amateur_07");
        after.FargoRating.Should().Be(500);
        after.EmailAddress.Should().Be("mock_amateur_07@example.local");
    }

    [Fact]
    public async Task RegisteredUser_IsNeverTouched_EvenOnTheDevPassword()
    {
        // Real accounts are out of scope: only the seeded domain is guarded. (A real
        // user who chose Test1234!a is their own problem, not the seeder's.)
        var (guard, repo) = Create();
        var real = await AddPlayer(repo, "realplayer", Dev, email: "someone@gmail.com");

        var outcome = await guard.SecureAsync(Passwords());

        outcome.Locked.Should().Be(0);
        var after = (await repo.GetByIdAsync(real.PlayerId))!;
        after.PasswordHash.Should().Be(real.PasswordHash);
    }

    [Fact]
    public async Task ConfiguredNames_OutsideTheBetaRoster_AreIgnored()
    {
        // The secret must not be able to set the password of an arbitrary account.
        var (guard, repo) = Create();
        var mock = await AddPlayer(repo, "mock_pro_01", Dev);

        var outcome = await guard.SecureAsync(Passwords(("mock_pro_01", GeorgeNew)));

        outcome.UnknownTesters.Should().Equal("mock_pro_01");
        outcome.PasswordsSet.Should().Be(0);
        var after = (await repo.GetByIdAsync(mock.PlayerId))!;
        Accepts(after, GeorgeNew).Should().BeFalse();
        Accepts(after, Dev).Should().BeFalse("it is still locked like any other mock player");
    }

    [Fact]
    public async Task SeededAccount_AlreadyOffTheDevPassword_IsLeftAlone()
    {
        var (guard, repo) = Create();
        var eli = await AddPlayer(repo, "eli", "Own3d!Passwd");

        var outcome = await guard.SecureAsync(Passwords());

        outcome.Locked.Should().Be(0);
        (await repo.GetByIdAsync(eli.PlayerId))!.PasswordHash.Should().Be(eli.PasswordHash);
    }

    [Fact]
    public async Task SecondRun_WithTheSameInput_ChangesNothing()
    {
        var (guard, repo) = Create();
        await AddPlayer(repo, "george", Dev);
        await AddPlayer(repo, "carey", Dev);
        await AddPlayer(repo, "mock_amateur_01", Dev);
        var passwords = Passwords(("george", GeorgeNew));

        var first = await guard.SecureAsync(passwords);
        var georgeHash = (await repo.GetByDisplayNameAsync("george"))!.PasswordHash;
        var second = await guard.SecureAsync(passwords);

        first.PasswordsSet.Should().Be(1);
        first.Locked.Should().Be(2);
        second.PasswordsSet.Should().Be(0);
        second.Locked.Should().Be(0);
        (await repo.GetByDisplayNameAsync("george"))!.PasswordHash.Should().Be(georgeHash,
            "an unchanged password must not be re-hashed on every startup");
    }

    [Fact]
    public async Task ChangingTheConfiguredPassword_RotatesIt()
    {
        var (guard, repo) = Create();
        await AddPlayer(repo, "george", Dev);
        await guard.SecureAsync(Passwords(("george", GeorgeNew)));

        await guard.SecureAsync(Passwords(("george", "R0tated!Pass")));

        var after = (await repo.GetByDisplayNameAsync("george"))!;
        Accepts(after, "R0tated!Pass").Should().BeTrue();
        Accepts(after, GeorgeNew).Should().BeFalse();
    }

    [Fact]
    public async Task TesterLockedEarlier_GetsAccessWhenLaterAddedToTheSecret()
    {
        var (guard, repo) = Create();
        await AddPlayer(repo, "kyle", Dev);
        await guard.SecureAsync(Passwords());           // first deploy: kyle not listed → locked

        await guard.SecureAsync(Passwords(("kyle", "K1yle#Later")));

        Accepts((await repo.GetByDisplayNameAsync("kyle"))!, "K1yle#Later").Should().BeTrue();
    }
}

/// <summary>Parsing of the base64 JSON setting. No MongoDB.</summary>
public class SeededCredentialGuardParseTests
{
    private static string B64(string json) => Convert.ToBase64String(System.Text.Encoding.UTF8.GetBytes(json));

    private static IReadOnlyDictionary<string, string> Parse(string? value) =>
        SeededCredentialGuard.ParseBetaTesterPasswords(value, NullLogger.Instance);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Unset_YieldsEmpty_WhichLocksEveryone(string? value) =>
        Parse(value).Should().BeEmpty();

    [Theory]
    [InlineData("not base64 at all!!")]
    public void NotBase64_YieldsEmpty(string value) => Parse(value).Should().BeEmpty();

    [Fact]
    public void Base64OfNonJson_YieldsEmpty() => Parse(B64("george=Gx7#kq2Lmz9!")).Should().BeEmpty();

    [Fact]
    public void ValidEntries_AreReturned_WithCaseInsensitiveNames()
    {
        var result = Parse(B64("""{"george":"Gx7#kq2Lmz9!","Tom":"T0m$ecretPw"}"""));

        result.Should().HaveCount(2);
        result["GEORGE"].Should().Be("Gx7#kq2Lmz9!");
        result["tom"].Should().Be("T0m$ecretPw");
    }

    [Fact]
    public void PasswordsWithShellAndEnvFileMetacharacters_SurviveIntact()
    {
        // The reason for base64: `$`, ` #`, quotes and `=` would be mangled in .env.
        const string tricky = "a$B c#1 \"q\"=x!";
        Parse(B64($$"""{"george":{{System.Text.Json.JsonSerializer.Serialize(tricky)}}}"""))["george"]
            .Should().Be(tricky);
    }

    [Fact]
    public void TheDevPassword_IsRejected()
    {
        var result = Parse(B64($$"""{"george":"{{DataSeeder.DevPassword}}","tom":"T0m$ecretPw"}"""));

        result.Should().ContainKey("tom").And.NotContainKey("george");
    }

    [Fact]
    public void PasswordsFailingThePolicy_AreRejected()
    {
        var result = Parse(B64("""{"george":"short","tom":"alllowercase1!","eli":"E1i#Strong9"}"""));

        result.Keys.Should().BeEquivalentTo(["eli"]);
    }
}
