using Microsoft.Extensions.Options;
using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services.Feedback;

namespace NinetyNine.Services;

/// <inheritdoc cref="ICommunityResultsService"/>
public sealed class CommunityResultsService(
    ICommunityRepository communities,
    ICommunityMemberRepository members,
    IPlaySessionRepository sessions,
    IRackRepository racks,
    IMatchRepository matches,
    IGameRepository games,
    IPlayerRepository players,
    IFriendService friends,
    IOptions<FeedbackOptions> siteOwners) : ICommunityResultsService
{
    // Some of what is found is dropped again, for a member who agreed later or a block.
    private const int Window = ICommunityResultsService.PageSize * 5;

    public async Task<IReadOnlyList<CommunityResult>?> ListAsync(
        Guid viewerId, Guid communityId, CancellationToken ct = default)
    {
        if (await communities.GetByIdAsync(communityId, ct) is not { ShowsResults: true }
            || await members.GetMembershipAsync(communityId, viewerId, ct) is null)
            return null;

        var since = (await members.ListSharingResultsAsync(communityId, ct))
            .ToDictionary(m => m.PlayerId, m => m.ResultsSharedSince!.Value);
        foreach (var blocked in await friends.GetBlockedIdsAsync(viewerId, ct)) since.Remove(blocked);
        if (since.Count < 2) return [];

        bool Agreed(IEnumerable<Guid> playerIds, DateTime? finished) =>
            playerIds.All(id => since.TryGetValue(id, out var from) && from <= finished);

        var earliest = since.Values.Min();
        var races = (await sessions.GetFinishedBetweenAsync(since.Keys, earliest, Window, ct))
            .Where(s => Agreed(s.PlayerIds, s.CompletedAt)).ToList();
        var nineties = (await matches.GetFinishedBetweenAsync(since.Keys, earliest, Window, ct))
            .Where(m => Agreed(m.PlayerIds, m.CompletedAt)).ToList();

        var latest = races.Select(s => (At: s.CompletedAt!.Value, Race: (PlaySession?)s, Match: (Match?)null))
            .Concat(nineties.Select(m => (At: m.CompletedAt!.Value, Race: (PlaySession?)null, Match: (Match?)m)))
            .OrderByDescending(x => x.At)
            .Take(ICommunityResultsService.PageSize)
            .ToList();

        var names = new Dictionary<Guid, string>();
        async Task<(Guid, string)> Named(Guid id)
        {
            if (!names.TryGetValue(id, out var name))
                names[id] = name = (await players.GetByIdAsync(id, ct))?.DisplayName ?? "Player";
            return (id, name);
        }

        var played = (await racks.GetBySessionsAsync(
            [.. latest.Where(x => x.Race is not null).Select(x => x.Race!.SessionId)], ct)).ToLookup(r => r.SessionId);
        var results = new List<CommunityResult>();
        foreach (var (at, race, match) in latest)
        {
            var sides = new List<ResultSide>();
            if (race is not null)
            {
                var score = SessionScorer.Score(race, race.Parts[0], [.. played[race.SessionId].OrderBy(r => r.RackNumber)]);
                for (var seat = 0; seat < race.Seats.Count; seat++)
                {
                    var people = new List<(Guid, string)>();
                    foreach (var player in race.Seats[seat].Players) people.Add(await Named(player.PlayerId!.Value));
                    sides.Add(new ResultSide(people, score.Scores[seat], race.WinningSeat == seat));
                }
                results.Add(new CommunityResult(at, race.Parts[0].Discipline, race.Table.Size, sides, IsHandicapped(race)));
                continue;
            }

            var cards = new List<Game>();
            foreach (var id in match!.GameIds)
                if (await games.GetByIdAsync(id, ct) is { } card) cards.Add(card);
            // One card each is played for the total; more than that, for games won.
            var wins = cards.Count > match.PlayerIds.Count ? MatchService.TallySequentialWins(match, cards) : null;
            foreach (var id in match.PlayerIds)
                sides.Add(new ResultSide(
                    [await Named(id)],
                    wins?[id] ?? cards.Where(c => c.PlayerId == id).Sum(c => c.TotalScore),
                    match.WinnerPlayerId == id));
            results.Add(new CommunityResult(
                at,
                cards.Count > 0 && cards.All(c => c.IsEfrenVariant) ? GameDiscipline.Efren99 : GameDiscipline.Standard99,
                cards.FirstOrDefault()?.TableSize ?? TableSize.Unknown,
                sides,
                Handicapped: cards.Select(c => c.IsEfrenVariant).Distinct().Count() > 1));
        }
        return results;
    }

    private static bool IsHandicapped(PlaySession race) =>
        !string.IsNullOrEmpty(race.HandicapNote)
        || race.Seats.Any(s => s.StartingScore > 0 || s.HasTheBreaks || s.Spot is not null)
        || race.Seats.Select(s => (s.Target, s.RackTarget)).Distinct().Count() > 1;

    public async Task<bool> IsSharingAsync(Guid playerId, Guid communityId, CancellationToken ct = default) =>
        (await members.GetMembershipAsync(communityId, playerId, ct))?.ResultsSharedSince is not null;

    public async Task<ServiceResult> SetSharingAsync(
        Guid playerId, Guid communityId, bool share, CancellationToken ct = default)
    {
        if (await members.GetMembershipAsync(communityId, playerId, ct) is not { } membership)
            return ServiceResult.Fail("NotAMember", "Join the community first.");
        // Pressing it twice must not move the date on and drop what is already shown.
        if (share != membership.ResultsSharedSince is not null)
            await members.SetResultsSharedAsync(communityId, playerId, share ? DateTime.UtcNow : null, ct);
        return ServiceResult.Ok();
    }

    public async Task<(Community Community, bool IsMember)?> FindSuggestionAsync(
        Guid playerId, CancellationToken ct = default)
    {
        foreach (var owner in siteOwners.Value.TriagerPlayerIds)
        {
            var theirs = (await communities.ListByOwnerPlayerAsync(owner, ct))
                .Where(c => c is { ShowsResults: true, Visibility: CommunityVisibility.Public }
                            && !c.RemovedPlayerIds.Contains(playerId))
                .OrderBy(c => c.CreatedAt);
            foreach (var community in theirs)
            {
                var membership = await members.GetMembershipAsync(community.CommunityId, playerId, ct);
                if (membership?.ResultsSharedSince is null) return (community, membership is not null);
            }
        }
        return null;
    }
}
