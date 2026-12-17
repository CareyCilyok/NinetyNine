using Microsoft.Extensions.Logging.Abstractions;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;

namespace NinetyNine.Repository.Tests;

[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class NotificationRepositoryTests(MongoFixture fixture)
{
    [Fact]
    public async Task OpeningAPage_ReadsOnlyThatPlayersNotificationsAboutIt()
    {
        var repo = new NotificationRepository(fixture.CreateDbContext(), NullLogger<NotificationRepository>.Instance);
        var (me, other) = (Guid.NewGuid(), Guid.NewGuid());
        foreach (var (player, link) in new (Guid, string?)[]
                 {
                     (me, "/feedback/1"), (me, "/feedback/1#replies"), (me, "/feedback/12"), (me, null), (other, "/feedback/1"),
                 })
        {
            await repo.CreateAsync(new Notification { PlayerId = player, Type = "T", Message = "m", LinkUrl = link });
        }

        (await repo.MarkReadByLinkAsync(me, "/feedback/1", DateTime.UtcNow)).Should().Be(2);
        (await repo.MarkReadByLinkAsync(me, "/feedback/1", DateTime.UtcNow)).Should().Be(0, "they are read already");

        (await repo.CountUnreadAsync(me)).Should().Be(2);
        (await repo.CountUnreadAsync(other)).Should().Be(1);

        (await repo.MarkAllReadAsync(me, DateTime.UtcNow)).Should().Be(2);
        (await repo.CountUnreadAsync(me)).Should().Be(0);
        (await repo.CountUnreadAsync(other)).Should().Be(1);
    }
}
