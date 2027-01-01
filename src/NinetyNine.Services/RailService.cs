using NinetyNine.Model;
using NinetyNine.Repository.Repositories;
using NinetyNine.Services.Feedback;

namespace NinetyNine.Services;

/// <inheritdoc cref="IRailService"/>
public sealed class RailService(
    IRailRepository rail,
    ISweatService sweat,
    IPlayerRepository players,
    IFriendService friends,
    INotificationService notifications) : IRailService
{
    public const string NotOnTheRail = "NotOnTheRail";
    public const string PlayersTalk = "PlayersTalk";
    public const string Empty = "EmptyMessage";
    public const string TooMany = "TooManyMessages";
    public const string NotYours = "NotYours";
    public const string AlreadyOnTheRail = "AlreadyOnTheRail";
    public const string AlreadyAsked = "AlreadyAsked";
    public const string TooManyAsks = "TooManyAsks";
    public const string NotOnTheTable = "NotOnTheTable";
    public const string Answered = "AlreadyAnswered";
    public const string JoinRequestType = "RailJoinRequest";
    public const string RequestsUrl = "/rail/requests";

    public async Task<ServiceResult<RailView>> GetAsync(Guid viewerId, RailRef table, CancellationToken ct = default)
    {
        if (await AccessAsync(viewerId, table, ct) is not { } access)
            return ServiceResult<RailView>.Fail(NotOnTheRail, "That rail isn't one you're on.");

        var hidden = (await friends.GetBlockedIdsAsync(viewerId, ct)).ToHashSet();
        var names = new Dictionary<Guid, string>();
        var said = new List<RailSaid>();
        foreach (var m in await rail.ListMessagesAsync(access.TableId, IRailService.Shown, ct))
        {
            if (hidden.Contains(m.AuthorId)) continue;
            said.Add(new RailSaid(m, await NameAsync(m.AuthorId, names, ct), m.AuthorId == viewerId || access.IsPlayer));
        }

        var guests = new List<RailGuest>();
        if (access.IsPlayer)
        {
            foreach (var p in await rail.ListPassesAsync(access.TableId, ct))
                if (p.Status == RailPassStatus.Allowed) guests.Add(new RailGuest(p.RequesterId, await NameAsync(p.RequesterId, names, ct)));
        }

        return ServiceResult<RailView>.Ok(new RailView(access.TableId, access.PlayerIds, access.IsPlayer, !access.IsPlayer && !access.IsOver, said, guests));
    }

    public async Task<ServiceResult<RailMessage>> SayAsync(Guid authorId, RailRef table, string? body, CancellationToken ct = default)
    {
        if (await AccessAsync(authorId, table, ct) is not { IsOver: false } access)
            return ServiceResult<RailMessage>.Fail(NotOnTheRail, "That rail isn't one you're on.");
        if (access.IsPlayer)
            return ServiceResult<RailMessage>.Fail(PlayersTalk, "The players answer by voice.");

        var text = FeedbackService.Clean(body);
        if (text.Length > RailMessage.MaxBodyLength) text = text[..RailMessage.MaxBodyLength];
        if (text.Length == 0) return ServiceResult<RailMessage>.Fail(Empty, "Say something first.");
        if (await rail.CountMessagesSinceAsync(authorId, DateTime.UtcNow.AddHours(-1), ct) >= IRailService.MaxPerHour)
            return ServiceResult<RailMessage>.Fail(TooMany, "That's 20 this hour. Give it a minute.");

        var message = new RailMessage { TableId = access.TableId, AuthorId = authorId, Body = text };
        await rail.AddMessageAsync(message, ct);
        return ServiceResult<RailMessage>.Ok(message);
    }

    public async Task<ServiceResult> DeleteAsync(Guid callerId, RailRef table, Guid messageId, CancellationToken ct = default)
    {
        if (await AccessAsync(callerId, table, ct) is not { } access) return ServiceResult.Fail(NotOnTheRail, "That rail isn't one you're on.");
        if (await rail.GetMessageAsync(messageId, ct) is not { DeletedAt: null } message || message.TableId != access.TableId)
            return ServiceResult.Fail(NotYours, "That message isn't here.");
        if (message.AuthorId != callerId && !access.IsPlayer) return ServiceResult.Fail(NotYours, "Only its author or a player can delete that.");
        await rail.DeleteMessageAsync(messageId, ct);
        return ServiceResult.Ok();
    }

    public async Task<ServiceResult> AskAsync(Guid requesterId, RailRef table, CancellationToken ct = default)
    {
        if (await sweat.SeatsAsync(table.Id, table.IsSet, ct) is not { IsLive: true } seats)
            return ServiceResult.Fail(NotOnTheTable, "That game isn't on the table.");
        // A request reaches the players' notifications: somebody blocked either way can't send one, and is told
        // what a missing game says. (Sweating itself ignores blocks: owner, 2027-01-01.)
        if (await BlockedAsync(requesterId, seats.PlayerIds, ct))
            return ServiceResult.Fail(NotOnTheTable, "That game isn't on the table.");
        if (seats.PlayerIds.Contains(requesterId) || await AccessAsync(requesterId, table, ct) is not null)
            return ServiceResult.Fail(AlreadyOnTheRail, "You're already on that rail.");
        if (await rail.GetPassAsync(seats.TableId, requesterId, ct) is not null)
            return ServiceResult.Fail(AlreadyAsked, "You've asked already.");
        if (await rail.CountAskedSinceAsync(requesterId, DateTime.UtcNow.AddHours(-1), ct) >= IRailService.MaxAsksPerHour)
            return ServiceResult.Fail(TooManyAsks, "That's enough asking for this hour.");

        await rail.AddPassAsync(new RailPass
        {
            TableId = seats.TableId,
            RefId = table.Id,
            IsSet = table.IsSet,
            PlayerIds = [.. seats.PlayerIds],
            RequesterId = requesterId,
        }, ct);
        var name = (await players.GetByIdAsync(requesterId, ct))?.DisplayName ?? "Somebody";
        foreach (var playerId in seats.PlayerIds)
            await notifications.NotifyAsync(playerId, JoinRequestType, $"{name} asked to join the rail of your game.", RequestsUrl, ct);
        return ServiceResult.Ok();
    }

    public async Task<bool> CanAskAsync(Guid requesterId, RailRef table, CancellationToken ct = default) =>
        await sweat.SeatsAsync(table.Id, table.IsSet, ct) is { IsLive: true } seats
        && !seats.PlayerIds.Contains(requesterId)
        && !await BlockedAsync(requesterId, seats.PlayerIds, ct)
        && await AccessAsync(requesterId, table, ct) is null;

    public async Task<bool> HasAskedAsync(Guid requesterId, RailRef table, CancellationToken ct = default) =>
        await sweat.SeatsAsync(table.Id, table.IsSet, ct) is { } seats
        && await rail.GetPassAsync(seats.TableId, requesterId, ct) is { Status: RailPassStatus.Waiting };

    public async Task<IReadOnlyList<RailAsk>> WaitingAsync(Guid playerId, CancellationToken ct = default)
    {
        var names = new Dictionary<Guid, string>();
        var waiting = new List<RailAsk>();
        foreach (var pass in await rail.ListWaitingForPlayerAsync(playerId, ct))
        {
            if (await sweat.SeatsAsync(pass.RefId, pass.IsSet, ct) is not { IsLive: true }) continue;
            if (await BlockedAsync(pass.RequesterId, [playerId], ct)) continue;
            var others = new List<string>();
            foreach (var id in pass.PlayerIds) others.Add(await NameAsync(id, names, ct));
            waiting.Add(new RailAsk(pass, await NameAsync(pass.RequesterId, names, ct), string.Join(" vs ", others),
                new RailRef(pass.RefId, pass.IsSet)));
        }
        return waiting;
    }

    public async Task<ServiceResult> AnswerAsync(Guid playerId, Guid passId, bool letIn, CancellationToken ct = default)
    {
        if (await rail.GetPassAsync(passId, ct) is not { } pass || !pass.PlayerIds.Contains(playerId))
            return ServiceResult.Fail(NotYours, "That request isn't yours to answer.");
        if (pass.Status != RailPassStatus.Waiting) return ServiceResult.Fail(Answered, "That's been answered.");
        if (letIn && await BlockedAsync(pass.RequesterId, pass.PlayerIds, ct)) letIn = false;
        pass.Status = letIn ? RailPassStatus.Allowed : RailPassStatus.Declined;
        pass.DecidedBy = playerId;
        pass.DecidedAt = DateTime.UtcNow;
        // Two players answering at once: the first answer stands.
        return await rail.UpdatePassAsync(pass, RailPassStatus.Waiting, ct)
            ? ServiceResult.Ok()
            : ServiceResult.Fail(Answered, "That's been answered.");
    }

    public async Task<ServiceResult> RemoveAsync(Guid playerId, RailRef table, Guid guestId, CancellationToken ct = default)
    {
        if (await AccessAsync(playerId, table, ct) is not { IsPlayer: true } access)
            return ServiceResult.Fail(NotYours, "Only a player can remove somebody.");
        if (await rail.GetPassAsync(access.TableId, guestId, ct) is not { Status: RailPassStatus.Allowed } pass)
            return ServiceResult.Fail(NotYours, "Only somebody who asked to join can be removed.");
        pass.Status = RailPassStatus.Removed;
        pass.DecidedBy = playerId;
        pass.DecidedAt = DateTime.UtcNow;
        await rail.UpdatePassAsync(pass, RailPassStatus.Allowed, ct);
        return ServiceResult.Ok();
    }

    private sealed record Access(Guid TableId, IReadOnlyCollection<Guid> PlayerIds, bool IsPlayer, bool IsOver);

    private async Task<Access?> AccessAsync(Guid personId, RailRef table, CancellationToken ct)
    {
        if (table.IsSet)
        {
            var race = (await sweat.GetRaceAsync(personId, table.Id, ct)).Value;
            return race is null ? null : new Access(race.Id, race.PlayerIds, race.PlayerIds.Contains(personId), race.IsOver);
        }
        var view = (await sweat.GetAsync(personId, table.Id, ct)).Value;
        return view is null ? null : new Access(view.Id, view.PlayerIds, view.PlayerIds.Contains(personId), view.IsOver);
    }

    private async Task<bool> BlockedAsync(Guid personId, IReadOnlyCollection<Guid> playerIds, CancellationToken ct)
    {
        var blocked = await friends.GetBlockedIdsAsync(personId, ct);
        return playerIds.Any(blocked.Contains);
    }

    private async Task<string> NameAsync(Guid id, Dictionary<Guid, string> names, CancellationToken ct)
    {
        if (!names.TryGetValue(id, out var name))
            names[id] = name = (await players.GetByIdAsync(id, ct))?.DisplayName ?? "Somebody";
        return name;
    }
}
