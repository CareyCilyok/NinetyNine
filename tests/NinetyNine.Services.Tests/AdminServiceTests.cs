using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services.Admin;
using NinetyNine.Services.Auth;

namespace NinetyNine.Services.Tests;

[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class AdminServiceTests(MongoFixture fixture)
{
    private const string Base = "https://app.winnerbreaks.com";

    private async Task<(AdminService Admin, TestEmailSender Email, Dictionary<string, Player> Players)> CreateAsync()
    {
        var repo = new PlayerRepository(fixture.CreateDbContext(), NullLogger<PlayerRepository>.Instance);
        var email = new TestEmailSender();
        var auth = new AuthService(repo, email, new PasswordHasher<Player>(), NullLogger<AuthService>.Instance);

        var players = new Dictionary<string, Player>();
        foreach (var (name, address, verified) in new[]
                 {
                     ("owner", "owner@winnerbreaks.com", true),
                     ("waiting", "waiting@winnerbreaks.com", false),
                     ("seeded", "seeded@example.local", true),
                     ("stuck", "stuck@example.local", false),
                 })
        {
            var player = new Player { DisplayName = name, EmailAddress = address, EmailVerified = verified };
            await repo.CreateAsync(player);
            players[name] = player;
        }

        var options = Options.Create(new AdminOptions { Admins = $"not-an-id, {players["owner"].PlayerId}" });
        options.Value.Merge();
        return (new AdminService(options, repo, auth), email, players);
    }

    [Fact]
    public async Task OnlyAnAdministrator_SeesTheAccounts_AndEverybodyElseGetsNotFound()
    {
        var (admin, _, players) = await CreateAsync();

        foreach (var caller in new[] { players["waiting"].PlayerId, Guid.Empty, Guid.NewGuid() })
        {
            admin.IsAdmin(caller).Should().BeFalse();
            (await admin.ListAccountsAsync(caller)).ErrorCode.Should().Be("AdminNotFound");
            (await admin.SendVerificationLinkAsync(caller, players["waiting"].PlayerId, Base)).ErrorCode.Should().Be("AdminNotFound");
        }

        var list = (await admin.ListAccountsAsync(players["owner"].PlayerId)).Value!;
        list.ToDictionary(a => a.DisplayName, a => (a.Email, a.IsAdmin)).Should().BeEquivalentTo(
            new Dictionary<string, (EmailState, bool)>
            {
                ["owner"] = (EmailState.Verified, true),
                ["waiting"] = (EmailState.NotVerified, false),
                ["seeded"] = (EmailState.VerifiedNowhere, false),
                ["stuck"] = (EmailState.Unreachable, false),
            });
        typeof(AdminAccount).GetProperties().Select(p => p.Name).Should()
            .NotContain(n => n.Contains("Address") || n.Contains("Password") || n.Contains("Token"),
                "the page can only show what the record carries");
    }

    [Fact]
    public async Task ALink_GoesOnlyToAnUnverifiedAddressThatCanReceiveIt()
    {
        var (admin, email, players) = await CreateAsync();
        var owner = players["owner"].PlayerId;

        (await admin.SendVerificationLinkAsync(owner, players["owner"].PlayerId, Base)).ErrorCode.Should().Be("AlreadyVerified");
        (await admin.SendVerificationLinkAsync(owner, players["seeded"].PlayerId, Base)).ErrorCode.Should().Be("AlreadyVerified");
        (await admin.SendVerificationLinkAsync(owner, players["stuck"].PlayerId, Base)).ErrorCode.Should().Be("CannotReceive");
        (await admin.SendVerificationLinkAsync(owner, Guid.NewGuid(), Base)).ErrorCode.Should().Be("PlayerNotFound");
        email.SentEmails.Should().BeEmpty();

        (await admin.SendVerificationLinkAsync(owner, players["waiting"].PlayerId, Base)).Success.Should().BeTrue();
        email.SentEmails.Should().ContainSingle().Which.To.Should().Be("waiting@winnerbreaks.com");
    }
}
