using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services.Auth;

namespace NinetyNine.Services.Tests;

/// <summary>
/// DEF-018: production had no SMTP host, so every verification email threw. The
/// exception escaped <see cref="AuthService.RegisterAsync"/> after the player was
/// saved, the request 500'd, and the account was left unable to sign in with its
/// name and email reserved. These tests pin down what happens instead, with
/// verification required (the default) and with the beta's switch turned off.
/// </summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class AuthServiceEmailFailureTests(MongoFixture fixture)
{
    private const string BaseUrl = "https://app.example.com";
    private const string ValidPassword = "Test1234!abc";

    private (AuthService svc, IPlayerRepository repo) CreateSut(bool requireVerification)
    {
        var ctx = fixture.CreateDbContext();
        var repo = new PlayerRepository(ctx, NullLogger<PlayerRepository>.Instance);
        var svc = new AuthService(
            repo,
            new ThrowingEmailSender(),
            new PasswordHasher<Player>(),
            NullLogger<AuthService>.Instance,
            options: Options.Create(new AuthOptions { RequireEmailVerification = requireVerification }));
        return (svc, repo);
    }

    private static string UniqueEmail() => $"mailfail_{Guid.NewGuid():N}@example.com";
    private static string UniqueName() => $"Mf{Guid.NewGuid():N}"[..16];

    [Fact]
    public async Task Register_EmailFails_VerificationRequired_RollsBackAndReturnsFail()
    {
        var (svc, repo) = CreateSut(requireVerification: true);
        var email = UniqueEmail();
        var name = UniqueName();

        var result = await svc.RegisterAsync(email, name, ValidPassword, ValidPassword, BaseUrl);

        result.Success.Should().BeFalse("an account that can never verify can never sign in");
        result.ErrorMessage.Should().Contain("verification email");
        (await repo.GetByEmailAsync(email)).Should().BeNull("the half-made account must be removed");
        (await repo.DisplayNameExistsAsync(name)).Should().BeFalse("the name must not stay reserved");
    }

    [Fact]
    public async Task Register_EmailFails_VerificationRequired_CanRetrySameNameAndEmail()
    {
        var (svc, _) = CreateSut(requireVerification: true);
        var email = UniqueEmail();
        var name = UniqueName();

        await svc.RegisterAsync(email, name, ValidPassword, ValidPassword, BaseUrl);
        var second = await svc.RegisterAsync(email, name, ValidPassword, ValidPassword, BaseUrl);

        second.ErrorMessage.Should().NotBe(AuthService.RegistrationRefused,
            "the first attempt's rollback must free both the email and the display name");
    }

    [Fact]
    public async Task Register_EmailFails_VerificationOff_KeepsAccountAndSignsIn()
    {
        var (svc, repo) = CreateSut(requireVerification: false);
        var email = UniqueEmail();
        var name = UniqueName();

        var result = await svc.RegisterAsync(email, name, ValidPassword, ValidPassword, BaseUrl);

        result.Success.Should().BeTrue();
        var stored = await repo.GetByEmailAsync(email);
        stored.Should().NotBeNull();
        stored!.EmailVerified.Should().BeFalse(
            "the switch skips the check, it does not claim the address was verified");

        var login = await svc.LoginAsync(name, ValidPassword);
        login.Success.Should().BeTrue("with verification off an unverified account can sign in");
    }

    [Fact]
    public async Task Login_Unverified_VerificationOn_StillBlocked()
    {
        // Seed an unverified account with the switch off, then sign in with it on.
        var (offSvc, repo) = CreateSut(requireVerification: false);
        var email = UniqueEmail();
        await offSvc.RegisterAsync(email, UniqueName(), ValidPassword, ValidPassword, BaseUrl);

        var onSvc = new AuthService(
            repo, new ThrowingEmailSender(), new PasswordHasher<Player>(),
            NullLogger<AuthService>.Instance);

        var login = await onSvc.LoginAsync(email, ValidPassword);

        login.Success.Should().BeFalse();
        login.ErrorMessage.Should().Be("Please verify your email before signing in.");
    }

    [Fact]
    public async Task ForgotPassword_EmailFails_ReturnsOkWithoutThrowing()
    {
        var (svc, _) = CreateSut(requireVerification: false);
        var email = UniqueEmail();
        await svc.RegisterAsync(email, UniqueName(), ValidPassword, ValidPassword, BaseUrl);

        var act = () => svc.ForgotPasswordAsync(email, BaseUrl);

        (await act.Should().NotThrowAsync()).Subject.Success.Should().BeTrue(
            "the response must look the same whether or not the address has an account");
    }

    [Fact]
    public async Task ResendVerification_EmailFails_ReturnsOkWithoutThrowing()
    {
        var (svc, _) = CreateSut(requireVerification: false);
        var email = UniqueEmail();
        await svc.RegisterAsync(email, UniqueName(), ValidPassword, ValidPassword, BaseUrl);

        var act = () => svc.ResendVerificationAsync(email, BaseUrl);

        (await act.Should().NotThrowAsync()).Subject.Success.Should().BeTrue();
    }

    /// <summary>Fails every send the way MailKitEmailSender does with no SMTP host.</summary>
    private sealed class ThrowingEmailSender : IEmailSender
    {
        private static Exception Failure() => new InvalidOperationException(
            "Email delivery failed: The host name cannot be empty. (Parameter 'host')");

        public Task SendVerificationAsync(string toEmail, string displayName, string verifyUrl,
            CancellationToken ct = default) => Task.FromException(Failure());

        public Task SendPasswordResetAsync(string toEmail, string displayName, string resetUrl,
            CancellationToken ct = default) => Task.FromException(Failure());

        public Task SendNoticeAsync(string toEmail, string displayName, string subject, string text,
            string? linkUrl, string? linkLabel, CancellationToken ct = default) => Task.FromException(Failure());
    }
}
