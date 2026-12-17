using Microsoft.Extensions.Logging.Abstractions;
using MongoDB.Driver;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Services.Tests;

/// <summary>Who can read, write and delete on a community's message board.</summary>
[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class CommunityMessageServiceTests
{
    private readonly INinetyNineDbContext _ctx;
    private readonly CommunityMessageService _service;
    private readonly FriendService _friends;
    private readonly NotificationService _notifications;

    public CommunityMessageServiceTests(MongoFixture fixture)
    {
        _ctx = fixture.CreateDbContext();
        var players = new PlayerRepository(_ctx, NullLogger<PlayerRepository>.Instance);
        _notifications = new NotificationService(
            new NotificationRepository(_ctx, NullLogger<NotificationRepository>.Instance), players,
            new ConsoleNotificationDeliveryService(NullLogger<ConsoleNotificationDeliveryService>.Instance),
            NullLogger<NotificationService>.Instance);
        _friends = new FriendService(
            new FriendshipRepository(_ctx, NullLogger<FriendshipRepository>.Instance),
            new FriendRequestRepository(_ctx, NullLogger<FriendRequestRepository>.Instance),
            players,
            new PlayerBlockRepository(_ctx, NullLogger<PlayerBlockRepository>.Instance),
            _notifications,
            NullLogger<FriendService>.Instance);
        _service = new CommunityMessageService(
            new CommunityMessageRepository(_ctx),
            new CommunityRepository(_ctx, NullLogger<CommunityRepository>.Instance),
            new CommunityMemberRepository(_ctx, NullLogger<CommunityMemberRepository>.Instance),
            players, _friends, _notifications, NullLogger<CommunityMessageService>.Instance);
    }

    private async Task<Guid> Community(string name = "Regulars")
    {
        var community = new Community { Name = name, Slug = name.ToLowerInvariant() };
        await _ctx.Communities.InsertOneAsync(community);
        return community.CommunityId;
    }

    private async Task<Guid> Member(Guid community, string name, CommunityRole role = CommunityRole.Member)
    {
        var player = new Player { DisplayName = name, EmailAddress = $"{name}@example.local" };
        await _ctx.Players.InsertOneAsync(player);
        await Join(community, player.PlayerId, role);
        return player.PlayerId;
    }

    private Task Join(Guid community, Guid player, CommunityRole role = CommunityRole.Member) =>
        _ctx.CommunityMembers.InsertOneAsync(new CommunityMembership
        {
            CommunityId = community,
            PlayerId = player,
            Role = role,
            JoinedAt = DateTime.UtcNow.AddMinutes(-5),
        });

    private async Task<CommunityMessage> Post(Guid community, Guid author, string body = "Anyone up for a set?")
    {
        // The database keeps milliseconds, so two posts in the same one have no
        // order. People are slower than that; a test is not.
        await Task.Delay(5);
        var result = await _service.PostAsync(author, community, body);
        result.Success.Should().BeTrue(result.ErrorMessage);
        return result.Value!;
    }

    [Fact]
    public async Task AMessage_TellsTheOtherMembersOnce_UntilTheyLook()
    {
        var community = await Community();
        var author = await Member(community, "tom");
        var reader = await Member(community, "jeri");
        var blocked = await Member(community, "eli");
        (await _friends.BlockPlayerAsync(blocked, author)).Success.Should().BeTrue();
        Task<long> Waiting(Guid player) => _notifications.CountUnreadAsync(player);

        await Post(community, author);
        await Post(community, author);

        (await Waiting(reader)).Should().Be(1, "a second message adds nothing while the first is unread");
        (await Waiting(author)).Should().Be(0);
        (await Waiting(blocked)).Should().Be(0, "they cannot see the message");
        var notice = (await _notifications.ListAsync(reader)).Single();
        notice.Message.Should().Be("New messages in Regulars.", "it never repeats what somebody wrote");
        NotificationService.IsEmailed(notice.Type).Should().BeFalse();

        await _notifications.MarkOpenedAsync(reader, $"/communities/{community}");
        (await Waiting(reader)).Should().Be(0);
        await Post(community, author);
        (await Waiting(reader)).Should().Be(1);
    }

    [Fact]
    public async Task AMessage_ReachesEveryMemberOfABigCommunity()
    {
        var community = await Community();
        var author = await Member(community, "tom");
        var crowd = Enumerable.Range(0, 120).Select(_ => Guid.NewGuid()).ToList();
        foreach (var player in crowd) await Join(community, player);

        await Post(community, author);

        (await _ctx.Notifications.DistinctAsync(n => n.PlayerId, n => true)).ToList().Should().BeEquivalentTo(crowd);
    }

    [Fact]
    public async Task OnlyMembers_CanReadOrWrite_EvenInAPublicCommunity()
    {
        var community = await Community();
        var member = await Member(community, "tom");
        await Post(community, member);
        var stranger = Guid.NewGuid();

        (await _service.GetPageAsync(member, community)).Value!.Messages.Should().ContainSingle()
            .Which.AuthorName.Should().Be("tom");
        (await _service.GetPageAsync(stranger, community)).ErrorCode.Should().Be("NotAMember");
        (await _service.PostAsync(stranger, community, "hi")).ErrorCode.Should().Be("NotAMember");
    }

    [Fact]
    public async Task AnAuthorDeletesTheirOwn_AndAnOwnerOrAdminAny()
    {
        var community = await Community();
        var author = await Member(community, "tom");
        var other = await Member(community, "eli");
        var admin = await Member(community, "jeri", CommunityRole.Admin);

        var first = await Post(community, author);
        (await _service.DeleteAsync(other, community, first.MessageId)).ErrorCode.Should().Be("MessageNotFound");
        (await _service.DeleteAsync(author, community, first.MessageId)).Success.Should().BeTrue();

        var second = await Post(community, author);
        (await _service.GetPageAsync(other, community)).Value!.Messages[0].CanDelete.Should().BeFalse();
        (await _service.DeleteAsync(admin, community, second.MessageId)).Success.Should().BeTrue();
        (await _service.GetPageAsync(other, community)).Value!.Messages.Should().BeEmpty();
    }

    [Fact]
    public async Task AnAdminOfOneBoard_CannotDeleteFromAnother_ByChangingTheAddress()
    {
        var mine = await Community("Mine");
        var theirs = await Community("Theirs");
        var admin = await Member(mine, "jeri", CommunityRole.Admin);
        var message = await Post(theirs, await Member(theirs, "tom"));

        (await _service.DeleteAsync(admin, mine, message.MessageId)).ErrorCode.Should().Be("MessageNotFound");
        (await _service.DeleteAsync(admin, theirs, message.MessageId)).ErrorCode.Should().Be("MessageNotFound");
    }

    [Fact]
    public async Task Messages_AreCheckedAndLimited()
    {
        var community = await Community();
        var member = await Member(community, "tom");

        (await _service.PostAsync(member, community, "  \n ")).ErrorCode.Should().Be("MessageEmpty");
        (await _service.PostAsync(member, community, new string('x', CommunityMessage.MaxBodyLength + 1)))
            .ErrorCode.Should().Be("MessageTooLong");
        (await Post(community, member, " <b>hi</b>‮there ")).Body.Should().Be(
            "<b>hi</b>there", "markup is kept as text, and characters that reorder text are dropped");

        for (var i = 1; i < ICommunityMessageService.MaxPerHour; i++) await Post(community, member, $"{i}");
        (await _service.PostAsync(member, community, "one more")).ErrorCode.Should().Be("MessageRateLimited");
    }

    [Fact]
    public async Task ALongBoard_ComesInPages_NewestFirst()
    {
        var community = await Community();
        var member = await Member(community, "tom");
        var start = DateTime.UtcNow.AddHours(-1);
        await _ctx.CommunityMessages.InsertManyAsync(Enumerable.Range(1, 45).Select(i => new CommunityMessage
        {
            CommunityId = community,
            AuthorId = member,
            Body = $"{i}",
            PostedAt = start.AddMinutes(i),
        }));

        var seen = new List<string>();
        DateTime? before = null;
        do
        {
            var page = (await _service.GetPageAsync(member, community, before)).Value!;
            seen.AddRange(page.Messages.Select(m => m.Message.Body));
            before = page.OlderThan;
        } while (before is not null);

        seen.Should().Equal(Enumerable.Range(1, 45).Reverse().Select(i => $"{i}"));
    }

    [Fact]
    public async Task Unread_IsWhatOthersPosted_SinceTheMemberLastLooked()
    {
        var community = await Community();
        var tom = await Member(community, "tom");
        var eli = await Member(community, "eli");
        await Post(community, tom, "first");
        await Post(community, tom, "second");

        var unread = (await _service.ListUnreadAsync(eli)).Should().ContainSingle().Subject;
        unread.Count.Should().Be(2);
        unread.Latest.Message.Body.Should().Be("second");
        (await _service.ListUnreadAsync(tom)).Should().BeEmpty("your own messages are not news");

        await _service.MarkReadAsync(eli, community);
        (await _service.ListUnreadAsync(eli)).Should().BeEmpty();

        await Post(community, tom, "third");
        (await _service.ListUnreadAsync(eli)).Should().ContainSingle().Which.Count.Should().Be(1);
    }

    [Fact]
    public async Task ABlock_HidesMessagesBothWays()
    {
        var community = await Community();
        var tom = await Member(community, "tom");
        var eli = await Member(community, "eli");
        await Post(community, tom);
        await Post(community, eli);
        (await _friends.BlockPlayerAsync(tom, eli)).Success.Should().BeTrue();

        (await _service.GetPageAsync(tom, community)).Value!.Messages.Should().OnlyContain(m => m.AuthorName == "tom");
        (await _service.GetPageAsync(eli, community)).Value!.Messages.Should().OnlyContain(m => m.AuthorName == "eli");
        (await _service.ListUnreadAsync(tom)).Should().BeEmpty();
    }
}
