using Microsoft.Extensions.Logging;
using MongoDB.Bson;
using MongoDB.Driver;
using MongoDB.Driver.GridFS;

namespace NinetyNine.Repository.Storage;

/// <summary>Binary storage for images attached to feedback.</summary>
public interface IFeedbackFileStore
{
    /// <summary>Stores a file and returns its id.</summary>
    Task<string> UploadAsync(Stream content, string contentType, string filename, CancellationToken ct = default);

    /// <summary>Opens a stored file, or null when the id is unknown or malformed.</summary>
    Task<(Stream Content, string ContentType)?> DownloadAsync(string fileId, CancellationToken ct = default);

    Task DeleteAsync(string fileId, CancellationToken ct = default);
}

/// <summary>
/// GridFS bucket <c>feedback_files</c>. A separate bucket from avatars (which
/// use the default <c>fs</c> bucket), so feedback images can be listed,
/// counted and removed without touching avatars.
/// </summary>
public sealed class GridFsFeedbackFileStore(INinetyNineDbContext context, ILogger<GridFsFeedbackFileStore> logger)
    : IFeedbackFileStore
{
    /// <summary>The bucket name; its collections are <c>feedback_files.files</c> and <c>.chunks</c>.</summary>
    public const string BucketName = "feedback_files";

    private readonly GridFSBucket _bucket = new(context.Database, new GridFSBucketOptions { BucketName = BucketName });

    public async Task<string> UploadAsync(Stream content, string contentType, string filename, CancellationToken ct = default)
    {
        var options = new GridFSUploadOptions
        {
            Metadata = new BsonDocument { { "contentType", contentType } },
        };
        var id = await _bucket.UploadFromStreamAsync(filename, content, options, ct);
        return id.ToString();
    }

    public async Task<(Stream Content, string ContentType)?> DownloadAsync(string fileId, CancellationToken ct = default)
    {
        if (!ObjectId.TryParse(fileId, out var id)) return null;

        var info = await (await _bucket.FindAsync(
            Builders<GridFSFileInfo>.Filter.Eq("_id", id), cancellationToken: ct)).FirstOrDefaultAsync(ct);
        if (info is null) return null;

        var contentType = info.Metadata is { } m && m.TryGetValue("contentType", out var value) && value.IsString
            ? value.AsString
            : "application/octet-stream";
        return (await _bucket.OpenDownloadStreamAsync(id, cancellationToken: ct), contentType);
    }

    public async Task DeleteAsync(string fileId, CancellationToken ct = default)
    {
        if (!ObjectId.TryParse(fileId, out var id)) return;
        try
        {
            await _bucket.DeleteAsync(id, ct);
        }
        catch (GridFSFileNotFoundException)
        {
            logger.LogDebug("Feedback file {FileId} was already gone", fileId);
        }
    }
}
