using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <summary>The Rail's messages and passes (<c>rail_messages</c>, <c>rail_passes</c>).</summary>
public interface IRailRepository
{
    Task<IReadOnlyList<RailMessage>> ListMessagesAsync(Guid tableId, int limit, CancellationToken ct = default);
    Task<RailMessage?> GetMessageAsync(Guid messageId, CancellationToken ct = default);
    Task<long> CountMessagesSinceAsync(Guid authorId, DateTime since, CancellationToken ct = default);
    Task AddMessageAsync(RailMessage message, CancellationToken ct = default);
    /// <summary>Blanks the text and hides it; the message still counts toward its author's hourly limit.</summary>
    Task DeleteMessageAsync(Guid messageId, CancellationToken ct = default);

    Task<RailPass?> GetPassAsync(Guid passId, CancellationToken ct = default);
    Task<RailPass?> GetPassAsync(Guid tableId, Guid requesterId, CancellationToken ct = default);
    Task<IReadOnlyList<RailPass>> ListPassesAsync(Guid tableId, CancellationToken ct = default);
    Task<IReadOnlyList<RailPass>> ListWaitingForPlayerAsync(Guid playerId, CancellationToken ct = default);
    Task<long> CountAskedSinceAsync(Guid requesterId, DateTime since, CancellationToken ct = default);
    Task AddPassAsync(RailPass pass, CancellationToken ct = default);
    /// <summary>Saves the pass only if it still stands where it was read (<paramref name="expected"/>).</summary>
    Task<bool> UpdatePassAsync(RailPass pass, RailPassStatus expected, CancellationToken ct = default);

    /// <summary>Account deletion: what they wrote, and their passes.</summary>
    Task DeleteByPlayerAsync(Guid playerId, CancellationToken ct = default);
}
