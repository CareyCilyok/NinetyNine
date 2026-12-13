using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using NinetyNine.Model;

namespace NinetyNine.Repository.Repositories;

/// <inheritdoc cref="IFeedbackRepository"/>
public sealed class FeedbackRepository(
    INinetyNineDbContext context,
    ILogger<FeedbackRepository> logger) : IFeedbackRepository
{
    /// <summary>The name of the feedback sequence in the <c>counters</c> collection.</summary>
    public const string CounterName = "feedback";

    private readonly IMongoCollection<FeedbackItem> _items = context.FeedbackItems;
    private readonly IMongoCollection<BsonDocument> _counters = context.Counters;

    public async Task<FeedbackItem> CreateAsync(FeedbackItem item, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        // The counter can be behind the data after a restore from backup (the
        // counter document is older than the items). The unique index on
        // number catches that; heal the counter and try again.
        for (var attempt = 1; ; attempt++)
        {
            item.Number = await NextNumberAsync(ct);
            try
            {
                await _items.InsertOneAsync(item, cancellationToken: ct);
                return item;
            }
            catch (MongoWriteException ex)
                when (ex.WriteError?.Category == ServerErrorCategory.DuplicateKey && attempt < 3)
            {
                logger.LogWarning(
                    "Feedback number {Number} was already used; moving the counter past the highest stored number",
                    item.Number);
                await HealCounterAsync(ct);
            }
        }
    }

    private async Task<int> NextNumberAsync(CancellationToken ct)
    {
        var filter = Builders<BsonDocument>.Filter.Eq("_id", CounterName);
        var update = Builders<BsonDocument>.Update.Inc("seq", 1);
        var options = new FindOneAndUpdateOptions<BsonDocument>
        {
            IsUpsert = true,
            ReturnDocument = ReturnDocument.After,
        };

        try
        {
            var doc = await _counters.FindOneAndUpdateAsync(filter, update, options, ct);
            return doc["seq"].ToInt32();
        }
        catch (MongoCommandException ex) when (ex.Code == 11000)
        {
            // Two first-ever callers raced on the upsert. The document exists now.
            var doc = await _counters.FindOneAndUpdateAsync(filter, update, options, ct);
            return doc["seq"].ToInt32();
        }
    }

    private async Task HealCounterAsync(CancellationToken ct)
    {
        var highest = await _items.Find(FilterDefinition<FeedbackItem>.Empty)
            .SortByDescending(f => f.Number)
            .Project(f => f.Number)
            .FirstOrDefaultAsync(ct);

        await _counters.UpdateOneAsync(
            Builders<BsonDocument>.Filter.Eq("_id", CounterName),
            Builders<BsonDocument>.Update.Max("seq", highest),
            new UpdateOptions { IsUpsert = true },
            ct);
    }

    public async Task<FeedbackItem?> GetByNumberAsync(int number, CancellationToken ct = default) =>
        await _items.Find(f => f.Number == number).FirstOrDefaultAsync(ct);

    public async Task<IReadOnlyList<FeedbackItem>> ListBySubmitterAsync(Guid submitterId, CancellationToken ct = default) =>
        await _items.Find(f => f.SubmitterId == submitterId)
            .SortByDescending(f => f.CreatedAt)
            .ToListAsync(ct);

    public async Task<IReadOnlyList<FeedbackItem>> ListAllAsync(bool includeClosed, int limit = 200, CancellationToken ct = default)
    {
        var filter = includeClosed
            ? FilterDefinition<FeedbackItem>.Empty
            : Builders<FeedbackItem>.Filter.Ne(f => f.Status, FeedbackStatus.Closed);
        return await _items.Find(filter)
            .SortByDescending(f => f.CreatedAt)
            .Limit(limit)
            .ToListAsync(ct);
    }

    public async Task<bool> TryUpdateAsync(FeedbackItem item, long expectedRowVersion, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(item);

        item.RowVersion = expectedRowVersion + 1;
        item.UpdatedAt = DateTime.UtcNow;

        var result = await _items.ReplaceOneAsync(
            f => f.FeedbackId == item.FeedbackId && f.RowVersion == expectedRowVersion,
            item,
            cancellationToken: ct);
        return result.MatchedCount == 1;
    }

    public async Task<IReadOnlyList<FeedbackItem>> ListByStatusAsync(FeedbackStatus status, CancellationToken ct = default) =>
        await _items.Find(f => f.Status == status).SortBy(f => f.CreatedAt).ToListAsync(ct);

    public Task<long> CountBySubmitterSinceAsync(Guid submitterId, DateTime sinceUtc, CancellationToken ct = default) =>
        _items.CountDocumentsAsync(f => f.SubmitterId == submitterId && f.CreatedAt >= sinceUtc, cancellationToken: ct);

    public Task<long> CountOpenBySubmitterAsync(Guid submitterId, CancellationToken ct = default) =>
        _items.CountDocumentsAsync(
            f => f.SubmitterId == submitterId
                 && f.Status != FeedbackStatus.Resolved
                 && f.Status != FeedbackStatus.Closed,
            cancellationToken: ct);
}

/// <inheritdoc cref="IFeedbackNoteRepository"/>
public sealed class FeedbackNoteRepository(INinetyNineDbContext context) : IFeedbackNoteRepository
{
    private readonly IMongoCollection<FeedbackNote> _notes = context.FeedbackNotes;

    public Task AddAsync(FeedbackNote note, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(note);
        return _notes.InsertOneAsync(note, cancellationToken: ct);
    }

    public async Task<IReadOnlyList<FeedbackNote>> ListAsync(Guid feedbackId, CancellationToken ct = default) =>
        await _notes.Find(n => n.FeedbackId == feedbackId)
            .SortBy(n => n.CreatedAt)
            .ToListAsync(ct);

    public async Task<bool> PublishDraftAsync(Guid feedbackId, Guid noteId, CancellationToken ct = default)
    {
        var result = await _notes.UpdateOneAsync(
            n => n.NoteId == noteId && n.FeedbackId == feedbackId && n.Visibility == FeedbackNoteVisibility.Draft,
            Builders<FeedbackNote>.Update
                .Set(n => n.Visibility, FeedbackNoteVisibility.Published)
                .Set(n => n.CreatedAt, DateTime.UtcNow),
            cancellationToken: ct);
        return result.ModifiedCount == 1;
    }

    public Task<long> CountByAuthorSinceAsync(Guid authorPlayerId, DateTime sinceUtc, CancellationToken ct = default) =>
        _notes.CountDocumentsAsync(
            n => n.AuthorPlayerId == authorPlayerId && n.CreatedAt >= sinceUtc,
            cancellationToken: ct);
}

/// <inheritdoc cref="IFeedbackDiagnosticRepository"/>
public sealed class FeedbackDiagnosticRepository(INinetyNineDbContext context) : IFeedbackDiagnosticRepository
{
    private readonly IMongoCollection<FeedbackDiagnostic> _diagnostics = context.FeedbackDiagnostics;

    public Task SaveAsync(FeedbackDiagnostic diagnostic, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(diagnostic);
        return _diagnostics.ReplaceOneAsync(
            d => d.FeedbackId == diagnostic.FeedbackId, diagnostic,
            new ReplaceOptions { IsUpsert = true }, ct);
    }

    public async Task<FeedbackDiagnostic?> GetAsync(Guid feedbackId, CancellationToken ct = default) =>
        await _diagnostics.Find(d => d.FeedbackId == feedbackId).FirstOrDefaultAsync(ct);
}
