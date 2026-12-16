using NinetyNine.Model;
using NinetyNine.Services.SeedData;

namespace NinetyNine.Services;

public sealed partial class DataSeeder
{
    /// <summary>
    /// Development seed only: puts <see cref="MockDataTemplates.Messages"/> on
    /// the mock communities' boards. A board that already has messages is left
    /// alone, so running it again adds nothing.
    /// </summary>
    private async Task<int> ReconcileMockMessagesAsync(CancellationToken ct)
    {
        var added = 0;
        foreach (var board in MockDataTemplates.Messages.GroupBy(m => m.CommunityName))
        {
            if (await communityRepository.GetByNameAsync(board.Key, ct) is not { } community) continue;
            if ((await communityMessageRepository.ListAsync(community.CommunityId, null, 1, ct)).Count > 0) continue;

            foreach (var template in board)
            {
                if (await playerRepository.GetByDisplayNameAsync(template.AuthorDisplayName, ct) is not { } author)
                    continue;
                await communityMessageRepository.AddAsync(new CommunityMessage
                {
                    CommunityId = community.CommunityId,
                    AuthorId = author.PlayerId,
                    Body = template.Body,
                    PostedAt = DateTime.UtcNow.AddHours(-template.HoursAgo),
                }, ct);
                added++;
            }
        }

        return added;
    }
}
