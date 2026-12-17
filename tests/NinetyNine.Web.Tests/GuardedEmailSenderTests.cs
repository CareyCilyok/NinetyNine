using System.Net;
using System.Threading.RateLimiting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NinetyNine.Web.Auth;
using NinetyNine.Web.Auth.EmailSender;

namespace NinetyNine.Web.Tests;

public class GuardedEmailSenderTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now { get; set; } = new(2026, 12, 17, 23, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private readonly MockEmailSenderAdapter _inner = new(new MockEmailSender());
    private readonly Clock _clock = new();

    private GuardedEmailSender Sender(int maxPerDay = 10) =>
        new(_inner, maxPerDay, _clock, NullLogger<GuardedEmailSender>.Instance);

    private static Task Notice(GuardedEmailSender s) => s.SendNoticeAsync("ann@mail.com", "Ann", "s", "t", null, null, default);
    private int _who;
    private Task Verify(GuardedEmailSender s) => s.SendVerificationAsync($"new{_who++}@mail.com", "Ann", "u", default);
    private static Task Reset(GuardedEmailSender s, string to = "ann@mail.com") => s.SendPasswordResetAsync(to, "Ann", "u", default);

    [Fact]
    public async Task AFloodOfOtherMail_LeavesRoomForPasswordResets()
    {
        var sender = Sender(maxPerDay: 10);
        for (var i = 0; i < 5; i++) await Notice(sender);
        await sender.Invoking(Notice).Should().ThrowAsync<InvalidOperationException>("notices may use half");
        for (var i = 0; i < 3; i++) await Verify(sender);
        await sender.Invoking(Verify).Should().ThrowAsync<InvalidOperationException>();
        for (var i = 0; i < 2; i++) await Reset(sender, $"p{i}@mail.com");
        await sender.Invoking(s => Reset(s)).Should().ThrowAsync<InvalidOperationException>("that was the last of ten");

        _clock.Now = _clock.Now.AddHours(2);
        await Notice(sender); // a new day
    }

    [Fact]
    public async Task TheSameLink_IsSentTwice_ButANewOneAlwaysGetsThrough()
    {
        var sender = Sender(maxPerDay: 100);
        Task Link(string url) => sender.SendPasswordResetAsync("ann@mail.com", "Ann", url, default);

        await Link("one");
        await Link("one");
        await sender.Invoking(_ => Link("one")).Should().ThrowAsync<InvalidOperationException>("it is in her inbox already");
        for (var i = 0; i < 20; i++) await Link($"new {i}");
        await Notice(sender);
    }

    [Fact]
    public async Task AskingForTheTwoKindsInTurn_DoesNotStartTheCountAgain()
    {
        var sender = Sender(maxPerDay: 100);
        Task Forgot() => sender.SendPasswordResetAsync("ann@mail.com", "Ann", "reset", default);
        Task Resend() => sender.SendVerificationAsync("Ann@mail.com", "Ann", "verify", default);

        for (var i = 0; i < GuardedEmailSender.TimesPerLink; i++)
        {
            await Forgot();
            await Resend();
        }
        await FluentActions.Awaiting(Forgot).Should().ThrowAsync<InvalidOperationException>();
        await FluentActions.Awaiting(Resend).Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task TheLastOfTheDay_IsKeptForPeopleAskingForTheFirstTime()
    {
        var sender = Sender(maxPerDay: 10);
        await Reset(sender);
        for (var i = 0; i < 8; i++) await Reset(sender, $"p{i}@mail.com");
        await sender.Invoking(s => Reset(s)).Should().ThrowAsync<InvalidOperationException>("ann has had one");
        await Reset(sender, "bob@mail.com");
    }

    [Theory]
    [InlineData("ann@mail.com", true)]
    [InlineData("ann@testing.com", true)]
    [InlineData("george@example.local", false)]
    [InlineData("ann@example.com", false)]
    [InlineData("ann@mail.example.com", false)]
    [InlineData("ann@localhost", false)]
    [InlineData("not an address", false)]
    public void Mail_GoesOnlyWhereSomebodyCouldReceiveIt(string address, bool can) =>
        GuardedEmailSender.CanReceive(address).Should().Be(can);

    [Fact]
    public async Task AnAddressThatCannotExist_IsSkipped_AndCostsNothing()
    {
        var sender = Sender(maxPerDay: 1);
        await Reset(sender, "george@example.local");
        await Reset(sender);
    }

    [Fact]
    public void AMessage_HasPlainText_AndIsNamedAfterTheSite()
    {
        var message = new MailKitEmailSender(
            Options.Create(new EmailSettings { FromAddress = "noreply@winnerbreaks.com" }), NullLogger<MailKitEmailSender>.Instance)
            .BuildMessage("ann@mail.com", "Ann", "Hello", "<p>Hi</p>", "Hi");
        message.TextBody.Should().Be("Hi");
        message.HtmlBody.Should().Be("<p>Hi</p>");
        message.MessageId.Should().EndWith("@winnerbreaks.com");
        message.Headers["Auto-Submitted"].Should().Be("auto-generated");
    }

    [Fact]
    public void PagesThatSendMail_AreLimitedByVisitor_AndNothingElseIs()
    {
        using var limiter = AuthEndpoints.EmailLimiter();
        bool Try(string method, string path, string ip)
        {
            var context = new DefaultHttpContext();
            context.Request.Method = method;
            context.Request.Path = path;
            context.Connection.RemoteIpAddress = IPAddress.Parse(ip);
            using var lease = limiter.AttemptAcquire(context);
            return lease.IsAcquired;
        }

        for (var i = 0; i < AuthEndpoints.EmailTries; i++)
            Try("POST", i % 2 == 0 ? "/register" : "/Forgot-Password/", "203.0.113.1").Should().BeTrue();
        Try("POST", "/resend-verification", "203.0.113.1").Should().BeFalse("the pages share one count");
        Try("POST", "/register", "203.0.113.2").Should().BeTrue("somebody else has their own");
        Try("GET", "/register", "203.0.113.1").Should().BeTrue();
        Try("POST", "/login", "203.0.113.1").Should().BeTrue();
    }
}
