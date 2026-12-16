using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Caching.Memory;
using NinetyNine.Repository.Storage;
using NinetyNine.Services;

namespace NinetyNine.Web.Auth;

/// <summary>
/// Minimal API endpoints for player avatars:
/// <list type="bullet">
///   <item><c>GET /api/avatars/{playerId}</c> — stream the stored image, if the
///   viewer's relationship to the player clears the avatar's audience setting.</item>
///   <item><c>POST /api/avatars/upload</c> — multipart upload from the Edit Profile page.</item>
///   <item><c>POST /api/avatars/remove</c> — remove the current avatar.</item>
/// </list>
/// </summary>
/// <remarks>
/// The two POSTs are the targets of plain HTML forms on <c>/players/me/edit</c>
/// (static SSR can't bind multipart through <c>[SupplyParameterFromForm]</c>). They
/// always answer with a redirect back to that page carrying <c>?avatar=&lt;status&gt;</c>,
/// which the page renders as a message — never a bare error status the browser
/// would show as a blank page.
/// </remarks>
public static class AvatarEndpoint
{
    /// <summary>Rate-limit policy for the upload and remove endpoints.</summary>
    public const string RateLimitPolicy = "avatar";

    /// <summary>Where the POST endpoints send the browser back to.</summary>
    public const string EditProfilePath = "/players/me/edit";

    /// <summary>
    /// Request-body cap: the 2 MB image plus room for the multipart envelope and
    /// the antiforgery field. The service re-checks the image itself at 2 MB.
    /// </summary>
    private const long MaxRequestBytes = AvatarService.MaxUploadBytes + 64 * 1024;

    /// <summary>
    /// Status values sent back to the Edit Profile page in <c>?avatar=</c>.
    /// The page maps each to a message; keep the two in step.
    /// </summary>
    public static class Status
    {
        public const string Updated = "updated";
        public const string Removed = "removed";
        public const string Missing = "missing";
        public const string TooLarge = "too-large";
        public const string Unsupported = "unsupported";
        public const string Invalid = "invalid";
        public const string Dimensions = "dimensions";
        public const string Expired = "expired";
    }

    /// <summary>The sizes a picture is served at. Anything else is refused, so nobody can fill the cache.</summary>
    private static readonly int[] Sizes = [64, 128, 256];

    /// <summary>The smallest size that covers <paramref name="px"/> pixels, or the stored one.</summary>
    public static int SizeFor(int px) => Sizes.FirstOrDefault(s => s >= px, AvatarService.MaxDimensionPx);

    /// <summary>Where <c>PlayerAvatar</c> remembers what one viewer may see of a player's picture.</summary>
    public static string CacheKey(Guid playerId, Guid? viewerId) => $"avatar-url:{playerId:N}:{viewerId:N}";

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/avatars/{playerId:guid}", async (
            Guid playerId,
            HttpContext context,
            IAvatarStore avatarStore,
            IPlayerService playerService,
            IMemoryCache cache,
            CancellationToken ct,
            int? s = null) =>
        {
            // Gate on ProfileVisibility.AvatarAudience through the single read path —
            // never re-implement the audience check here. Anonymous viewers are allowed
            // through and see Public avatars only. A hidden avatar answers 404, not 403,
            // so the response doesn't reveal that one exists.
            Guid? viewerId = TryGetPlayerId(context, out var id) ? id : null;
            var profile = await playerService.GetProfileForViewerAsync(playerId, viewerId, ct);
            var avatar = profile?.Avatar;
            if (avatar is null)
                return Results.NotFound();

            // The URL is stable per player while the image behind it changes on every
            // upload, so cache by validator, not by age: the storage key is unique per
            // upload, making it a correct ETag. "no-cache" means revalidate — a 304
            // costs a round trip but never shows a replaced avatar, and because the
            // audience check above runs first, a viewer whose access is revoked gets
            // 404 on revalidation rather than a 304 that keeps their cached copy alive.
            var size = s is { } asked && Sizes.Contains(asked) && asked < Math.Max(avatar.WidthPx, avatar.HeightPx) ? asked : 0;
            var etag = size == 0 ? $"\"{avatar.StorageKey}\"" : $"\"{avatar.StorageKey}-{size}\"";
            context.Response.Headers.CacheControl = "private, no-cache";
            context.Response.Headers.ETag = etag;
            context.Response.Headers.XContentTypeOptions = "nosniff";

            if (context.Request.Headers.IfNoneMatch == etag)
                return Results.StatusCode(StatusCodes.Status304NotModified);

            var smallKey = (nameof(AvatarEndpoint), avatar.StorageKey, size);
            if (size > 0 && cache.TryGetValue(smallKey, out (byte[] Bytes, string ContentType) ready))
                return Results.Bytes(ready.Bytes, ready.ContentType);

            var result = await avatarStore.DownloadAsync(avatar.StorageKey, ct);
            if (result is null)
                return Results.NotFound();

            var (stream, contentType) = result.Value;
            if (size == 0) return Results.Stream(stream, contentType);

            byte[] stored;
            await using (stream)
            {
                using var buffer = new MemoryStream();
                await stream.CopyToAsync(buffer, ct);
                stored = buffer.ToArray();
            }
            if (AvatarService.Shrink(stored, size) is not { } small) return Results.Bytes(stored, contentType);
            cache.Set(smallKey, small, new MemoryCacheEntryOptions { SlidingExpiration = TimeSpan.FromHours(1) });
            return Results.Bytes(small.Bytes, small.ContentType);
        })
        .AllowAnonymous();

        app.MapPost("/api/avatars/upload", async (
            HttpContext context,
            IAntiforgery antiforgery,
            IPlayerService playerService,
            IMemoryCache cache,
            ILoggerFactory loggerFactory,
            CancellationToken ct) =>
        {
            if (!TryGetPlayerId(context, out var playerId))
                return Results.LocalRedirect("/login");

            // Read the form BEFORE validating antiforgery. Validation reads the form too,
            // and wraps any read failure — including Kestrel's 413 for an over-limit
            // body — in AntiforgeryValidationException, so an oversized upload would be
            // reported as "page expired". Reading first surfaces the 413 as itself;
            // validation then uses the cached form.
            IFormCollection form;
            try
            {
                form = await context.Request.ReadFormAsync(ct);
            }
            catch (BadHttpRequestException ex) when (ex.StatusCode == StatusCodes.Status413PayloadTooLarge)
            {
                return Back(Status.TooLarge);
            }
            catch (InvalidDataException)
            {
                return Back(Status.Invalid); // malformed multipart body
            }

            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                return Back(Status.Expired);
            }

            var file = form.Files.GetFile("file");

            if (file is null || file.Length == 0)
                return Back(Status.Missing);

            if (file.Length > AvatarService.MaxUploadBytes)
                return Back(Status.TooLarge);

            await using var stream = file.OpenReadStream();
            var result = await playerService.SetAvatarAsync(
                playerId, stream, string.IsNullOrWhiteSpace(file.ContentType) ? "application/octet-stream" : file.ContentType, ct);

            if (!result.Success)
            {
                loggerFactory.CreateLogger(typeof(AvatarEndpoint)).LogInformation(
                    "Avatar upload rejected for player {PlayerId}: {ErrorCode}", playerId, result.ErrorCode);
            }

            cache.Remove(CacheKey(playerId, playerId));
            return Back(result.Success ? Status.Updated : ToStatus(result.ErrorCode));
        })
        .RequireAuthorization()
        .RequireRateLimiting(RateLimitPolicy)
        .WithMetadata(new RequestSizeLimitAttribute(MaxRequestBytes));

        app.MapPost("/api/avatars/remove", async (
            HttpContext context,
            IAntiforgery antiforgery,
            IPlayerService playerService,
            IMemoryCache cache,
            CancellationToken ct) =>
        {
            if (!TryGetPlayerId(context, out var playerId))
                return Results.LocalRedirect("/login");

            try
            {
                await antiforgery.ValidateRequestAsync(context);
            }
            catch (AntiforgeryValidationException)
            {
                return Back(Status.Expired);
            }

            await playerService.RemoveAvatarAsync(playerId, ct);
            cache.Remove(CacheKey(playerId, playerId));
            return Back(Status.Removed);
        })
        .RequireAuthorization()
        .RequireRateLimiting(RateLimitPolicy);
    }

    /// <summary>Maps an <c>AvatarService.Error*</c> code to a page status.</summary>
    internal static string ToStatus(string? errorCode) => errorCode switch
    {
        AvatarService.ErrorTooLarge => Status.TooLarge,
        AvatarService.ErrorUnsupportedType => Status.Unsupported,
        AvatarService.ErrorDimensionsTooLarge => Status.Dimensions,
        _ => Status.Invalid,
    };

    private static IResult Back(string status)
        => Results.LocalRedirect($"{EditProfilePath}?avatar={status}");

    private static bool TryGetPlayerId(HttpContext context, out Guid playerId)
    {
        playerId = default;
        var claim = context.User.FindFirst(ClaimNames.PlayerId)?.Value;
        return Guid.TryParse(claim, out playerId);
    }
}
