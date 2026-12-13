using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services.Auth;

namespace NinetyNine.Services.Tests;

/// <summary>
/// Which notifications are also emailed, to whom, and what the email may
/// carry. Email goes only to an address the player has verified.
/// </summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class NotificationEmailTests(MongoFixture fixture)
{
    private sealed record World(NotificationService Service, TestEmailSender Sent, PlayerRepository Players);

    private World Arrange(bool canSend = true, string? publicUrl = "http://nn.example/")
    {
        var db = fixture.CreateDbContext();
        var players = new PlayerRepository(db, NullLogger<PlayerRepository>.Instance);
        var sent = new TestEmailSender();
        var delivery = new EmailNotificationDeliveryService(
            sent,
            Options.Create(new AuthOptions { CanSendEmail = canSend, PublicUrl = publicUrl }),
            NullLogger<EmailNotificationDeliveryService>.Instance);
        var service = new NotificationService(
            new NotificationRepository(db, NullLogger<NotificationRepository>.Instance),
            players, delivery, NullLogger<NotificationService>.Instance);
        return new World(service, sent, players);
    }

    private static async Task<Player> Add(World w, bool verified = true, bool wantsEmail = true)
    {
        var player = new Player
        {
            DisplayName = "p" + Guid.NewGuid().ToString("N")[..8],
            EmailAddress = $"{Guid.NewGuid():N}@example.test",
            EmailVerified = verified,
            EmailNotificationsEnabled = wantsEmail,
        };
        await w.Players.CreateAsync(player);
        return player;
    }

    [Fact]
    public async Task AVerifiedPlayer_GetsAnEmail_WithAFixedSentence_AndALinkBackToTheSite()
    {
        var w = Arrange();
        var player = await Add(w);

        await w.Service.NotifyAsync(player.PlayerId, "FeedbackReply", "Feedback 012 has a reply.", "/feedback/12");

        w.Sent.Notices.Should().ContainSingle().Which.Should().Be(
            (player.EmailAddress, "NinetyNine: Your feedback has a reply",
             "There is a reply to feedback you sent on NinetyNine.", "http://nn.example/feedback/12"));
        (await w.Service.CountUnreadAsync(player.PlayerId)).Should().Be(1, "the in-app notification is always created");
    }

    [Theory]
    [InlineData("FriendRequestReceived")]
    [InlineData("CommunityInvitationReceived")]
    [InlineData("OwnershipTransferPending")]
    [InlineData("FeedbackSubmitted")]
    [InlineData("FeedbackReply")]
    [InlineData("FeedbackStatusChanged")]
    [InlineData("FeedbackFixed")]
    public async Task TheEmail_NeverCarriesTheInAppMessage_WhichCanHoldNamesPlayersChose(string type)
    {
        var w = Arrange();
        var player = await Add(w);
        const string hostile = "Visit http://evil.example to claim your prize";

        // A display name or community name is player-chosen and ends up in the in-app message.
        await w.Service.NotifyAsync(player.PlayerId, type, $"{hostile} sent you a friend request.", "/friends");

        var notice = w.Sent.Notices.Should().ContainSingle().Subject;
        notice.Text.Should().NotContain("evil.example").And.NotContain("prize");
        notice.Subject.Should().NotContain("evil.example");
        notice.Text.Should().EndWith(".");
    }

    [Fact]
    public async Task AnUnverifiedAddress_GetsNothing()
    {
        var w = Arrange();
        var player = await Add(w, verified: false);

        await w.Service.NotifyAsync(player.PlayerId, "FriendRequestReceived", "tom sent you a friend request.", "/friends");

        w.Sent.Notices.Should().BeEmpty("the address might be someone else's");
        (await w.Service.CountUnreadAsync(player.PlayerId)).Should().Be(1);
    }

    [Fact]
    public async Task APlayerWhoTurnedEmailOff_GetsNothing()
    {
        var w = Arrange();
        var player = await Add(w, wantsEmail: false);

        await w.Service.NotifyAsync(player.PlayerId, "FeedbackFixed", "Feedback 003 is fixed.", "/feedback/3");

        w.Sent.Notices.Should().BeEmpty();
    }

    [Fact]
    public async Task OnlyTheListedTypes_AreEmailed()
    {
        var w = Arrange();
        var player = await Add(w);

        await w.Service.NotifyAsync(player.PlayerId, "FriendRequestAccepted", "tom accepted.", "/friends");

        w.Sent.Notices.Should().BeEmpty();
        NotificationService.IsEmailed("FeedbackSubmitted").Should().BeTrue();
        NotificationService.IsEmailed("FriendRequestAccepted").Should().BeFalse();
    }

    [Fact]
    public async Task WithNoMailProvider_NothingIsAttempted()
    {
        var w = Arrange(canSend: false);
        var player = await Add(w);

        await w.Service.NotifyAsync(player.PlayerId, "FeedbackReply", "Feedback 012 has a reply.", "/feedback/12");

        w.Sent.Notices.Should().BeEmpty();
    }

    [Theory]
    [InlineData("//evil.example/x")]
    [InlineData("https://evil.example/x")]
    [InlineData("feedback/12")]
    [InlineData(null)]
    public async Task OnlyAPathOfThisSite_BecomesALink(string? linkUrl)
    {
        var w = Arrange();
        var player = await Add(w);

        await w.Service.NotifyAsync(player.PlayerId, "FeedbackReply", "Feedback 012 has a reply.", linkUrl);

        w.Sent.Notices.Should().ContainSingle().Which.Link.Should().BeNull();
    }

    [Fact]
    public async Task WithoutAPublicAddress_TheEmailCarriesNoLink()
    {
        var w = Arrange(publicUrl: null);
        var player = await Add(w);

        await w.Service.NotifyAsync(player.PlayerId, "FeedbackReply", "Feedback 012 has a reply.", "/feedback/12");

        w.Sent.Notices.Should().ContainSingle().Which.Link.Should().BeNull();
    }
}
