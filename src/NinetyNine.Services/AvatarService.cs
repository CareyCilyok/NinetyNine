using Microsoft.Extensions.Logging;
using NinetyNine.Model;
using NinetyNine.Repository.Storage;
using SkiaSharp;

namespace NinetyNine.Services;

/// <summary>
/// Validates, normalises, resizes, and stores player avatar images.
/// </summary>
/// <remarks>
/// <para>
/// Input is untrusted user upload, decoded by native code (Skia). The checks run
/// cheapest-first so hostile input is rejected before any pixel is decoded:
/// claimed content type → byte cap (enforced while reading, so it holds for
/// non-seekable streams) → header sniff of the actual format → header-declared
/// dimensions (decompression-bomb guard) → full decode.
/// </para>
/// <para>
/// The stored format is the one <em>detected</em> from the bytes, not the one the
/// client claimed. The image is re-encoded, which drops all metadata — including
/// EXIF GPS location — after the EXIF orientation has been applied to the pixels.
/// </para>
/// </remarks>
public sealed class AvatarService(
    IAvatarStore avatarStore,
    ILogger<AvatarService> logger)
{
    /// <summary>Largest accepted upload, in bytes.</summary>
    public const long MaxUploadBytes = 2 * 1024 * 1024; // 2 MB

    /// <summary>Stored avatars fit within this square, aspect ratio preserved.</summary>
    public const int MaxDimensionPx = 512;

    /// <summary>
    /// Largest source image the decoder will allocate for. A 2 MB PNG can declare
    /// tens of thousands of pixels per side; this caps the decode buffer at ~100 MB.
    /// Covers a 24 MP phone photo.
    /// </summary>
    public const long MaxSourcePixels = 25_000_000;

    /// <summary>Longest accepted source side, independent of total pixel count.</summary>
    public const int MaxSourceSidePx = 10_000;

    public const string ErrorUnsupportedType = "AvatarUnsupportedType";
    public const string ErrorTooLarge = "AvatarTooLarge";
    public const string ErrorInvalidImage = "AvatarInvalidImage";
    public const string ErrorDimensionsTooLarge = "AvatarDimensionsTooLarge";

    private static readonly HashSet<string> AllowedContentTypes = new(StringComparer.OrdinalIgnoreCase)
    {
        "image/png",
        "image/jpeg",
        "image/webp"
    };

    /// <summary>
    /// Processes and stores an avatar for the given player.
    /// </summary>
    /// <param name="player">The player whose avatar is being updated.</param>
    /// <param name="imageContent">Raw image stream. Need not be seekable.</param>
    /// <param name="contentType">MIME type the client claimed for the upload.</param>
    /// <param name="ct">Cancellation token.</param>
    /// <returns>
    /// The stored <see cref="AvatarRef"/>, or a failure carrying one of the
    /// <c>Error*</c> codes on this class. Nothing is stored on failure.
    /// </returns>
    public async Task<ServiceResult<AvatarRef>> ProcessAndStoreAsync(
        Player player, Stream imageContent, string contentType, CancellationToken ct = default)
    {
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(imageContent);
        ArgumentException.ThrowIfNullOrWhiteSpace(contentType);

        if (!AllowedContentTypes.Contains(contentType))
            return Fail(ErrorUnsupportedType,
                $"Content type '{contentType}' is not allowed. Accepted types: {string.Join(", ", AllowedContentTypes)}");

        var bytes = await ReadCappedAsync(imageContent, MaxUploadBytes, ct);
        if (bytes is null)
            return Fail(ErrorTooLarge,
                $"Image exceeds maximum allowed size of {MaxUploadBytes / 1024 / 1024} MB.");

        logger.LogDebug(
            "Processing avatar upload for player {PlayerId}: claimed {ContentType}, {Bytes} bytes",
            player.PlayerId, contentType, bytes.Length);

        var processed = Process(bytes);
        if (!processed.Success)
        {
            logger.LogInformation(
                "Rejected avatar upload for player {PlayerId}: {ErrorCode}",
                player.PlayerId, processed.ErrorCode);
            return Fail(processed.ErrorCode!, processed.ErrorMessage!);
        }

        var image = processed.Value!;

        await using var outputStream = new MemoryStream(image.Encoded, writable: false);
        string filename = $"avatar_{player.PlayerId:N}{image.Extension}";
        string storageKey = await avatarStore.UploadAsync(outputStream, image.ContentType, filename, ct);

        var avatarRef = new AvatarRef
        {
            StorageKey = storageKey,
            ContentType = image.ContentType,
            WidthPx = image.Width,
            HeightPx = image.Height,
            SizeBytes = image.Encoded.Length,
            UploadedAt = DateTime.UtcNow
        };

        logger.LogInformation(
            "Avatar stored for player {PlayerId}: {Width}x{Height} {ContentType}, key={StorageKey}",
            player.PlayerId, image.Width, image.Height, image.ContentType, storageKey);

        return ServiceResult<AvatarRef>.Ok(avatarRef);
    }

    /// <summary>
    /// A smaller copy of a stored avatar, or null when it cannot be read. Only
    /// for images this class stored: those are its own output.
    /// </summary>
    public static (byte[] Bytes, string ContentType)? Shrink(byte[] stored, int maxSidePx)
    {
        ArgumentNullException.ThrowIfNull(stored);
        return Process(stored, maxSidePx) is { Success: true, Value: { } image } ? (image.Encoded, image.ContentType) : null;
    }

    // ── Image pipeline ────────────────────────────────────────────────────────

    internal sealed record ProcessedImage(
        byte[] Encoded, string ContentType, string Extension, int Width, int Height);

    /// <summary>
    /// Decodes an upload and re-encodes it: the stored bytes are always this
    /// method's output, never the uploader's. Also used for feedback images.
    /// </summary>
    internal static ServiceResult<ProcessedImage> Process(byte[] bytes, int maxDimensionPx = MaxDimensionPx)
    {
        using var data = SKData.CreateCopy(bytes);
        using var codec = SKCodec.Create(data);
        if (codec is null)
            return ImageFail(ErrorInvalidImage, "The file is not a readable image.");

        // The detected format decides everything downstream. A GIF or BMP that
        // claimed to be image/png stops here, before any decode.
        if (!TryGetOutputFormat(codec.EncodedFormat, out var format, out var outContentType, out var extension))
            return ImageFail(ErrorUnsupportedType,
                $"Images in {codec.EncodedFormat} format are not supported. Use PNG, JPEG, or WebP.");

        var info = codec.Info;
        if (info.Width <= 0 || info.Height <= 0)
            return ImageFail(ErrorInvalidImage, "The image has no pixels.");

        if (info.Width > MaxSourceSidePx || info.Height > MaxSourceSidePx
            || (long)info.Width * info.Height > MaxSourcePixels)
            return ImageFail(ErrorDimensionsTooLarge,
                $"Image dimensions {info.Width}x{info.Height} are too large.");

        using var decoded = SKBitmap.Decode(codec);
        if (decoded is null)
            return ImageFail(ErrorInvalidImage, "The image could not be decoded.");

        using var oriented = ApplyOrigin(decoded, codec.EncodedOrigin);
        var source = oriented ?? decoded;

        var (targetW, targetH) = FitWithin(source.Width, source.Height, maxDimensionPx);
        using var resized = targetW == source.Width && targetH == source.Height
            ? null
            : source.Resize(
                new SKImageInfo(targetW, targetH, source.ColorType, source.AlphaType),
                new SKSamplingOptions(SKCubicResampler.Mitchell));
        var final = resized ?? source;

        using var image = SKImage.FromBitmap(final);
        using var encoded = image.Encode(format, Quality(format));
        if (encoded is null)
            return ImageFail(ErrorInvalidImage, "The image could not be re-encoded.");

        return ServiceResult<ProcessedImage>.Ok(new ProcessedImage(
            encoded.ToArray(), outContentType, extension, final.Width, final.Height));
    }

    private static bool TryGetOutputFormat(
        SKEncodedImageFormat detected,
        out SKEncodedImageFormat format, out string contentType, out string extension)
    {
        (format, contentType, extension) = detected switch
        {
            SKEncodedImageFormat.Png => (SKEncodedImageFormat.Png, "image/png", ".png"),
            SKEncodedImageFormat.Jpeg => (SKEncodedImageFormat.Jpeg, "image/jpeg", ".jpg"),
            SKEncodedImageFormat.Webp => (SKEncodedImageFormat.Webp, "image/webp", ".webp"),
            _ => (detected, "", ""),
        };
        return contentType.Length > 0;
    }

    /// <summary>JPEG and WebP are lossy; PNG ignores the value.</summary>
    private static int Quality(SKEncodedImageFormat format) =>
        format == SKEncodedImageFormat.Png ? 100 : 85;

    /// <summary>
    /// Largest size within a <paramref name="max"/> square that preserves aspect
    /// ratio. Never upscales.
    /// </summary>
    internal static (int Width, int Height) FitWithin(int width, int height, int max)
    {
        if (width <= max && height <= max)
            return (width, height);

        double scale = Math.Min((double)max / width, (double)max / height);
        return (Math.Max(1, (int)Math.Round(width * scale)),
                Math.Max(1, (int)Math.Round(height * scale)));
    }

    /// <summary>
    /// Bakes an EXIF orientation into the pixels so the re-encoded image — which
    /// carries no EXIF — displays upright. Returns null when no transform is needed.
    /// </summary>
    /// <remarks>
    /// Each case maps a source pixel (x, y) to its upright position, with w and h the
    /// source width and height. Canvas operations compose right-to-left: the last
    /// call applies to the point first.
    /// </remarks>
    internal static SKBitmap? ApplyOrigin(SKBitmap source, SKEncodedOrigin origin)
    {
        if (origin == SKEncodedOrigin.TopLeft)
            return null;

        int w = source.Width, h = source.Height;
        bool swapsAxes = origin is SKEncodedOrigin.LeftTop or SKEncodedOrigin.RightTop
            or SKEncodedOrigin.RightBottom or SKEncodedOrigin.LeftBottom;

        var result = new SKBitmap(new SKImageInfo(
            swapsAxes ? h : w, swapsAxes ? w : h, source.ColorType, source.AlphaType));

        using var canvas = new SKCanvas(result);
        switch (origin)
        {
            case SKEncodedOrigin.TopRight:      // mirror horizontally: (w - x, y)
                canvas.Translate(w, 0);
                canvas.Scale(-1, 1);
                break;
            case SKEncodedOrigin.BottomRight:   // rotate 180°: (w - x, h - y)
                canvas.Translate(w, h);
                canvas.RotateDegrees(180);
                break;
            case SKEncodedOrigin.BottomLeft:    // mirror vertically: (x, h - y)
                canvas.Translate(0, h);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.LeftTop:       // transpose: (y, x)
                canvas.RotateDegrees(90);
                canvas.Scale(1, -1);
                break;
            case SKEncodedOrigin.RightTop:      // rotate 90° clockwise: (h - y, x)
                canvas.Translate(h, 0);
                canvas.RotateDegrees(90);
                break;
            case SKEncodedOrigin.RightBottom:   // transverse: (h - y, w - x)
                canvas.Translate(h, w);
                canvas.RotateDegrees(90);
                canvas.Scale(-1, 1);
                break;
            case SKEncodedOrigin.LeftBottom:    // rotate 90° counter-clockwise: (y, w - x)
                canvas.Translate(0, w);
                canvas.RotateDegrees(-90);
                break;
        }

        // Nearest: an orientation change is an exact pixel remap, nothing to filter.
        canvas.DrawBitmap(source, 0, 0, new SKSamplingOptions(SKFilterMode.Nearest));
        canvas.Flush();
        return result;
    }

    /// <summary>
    /// Reads at most <paramref name="maxBytes"/> from the stream. Returns null if the
    /// stream holds more, without buffering the excess. Works on non-seekable streams,
    /// where <c>Length</c> can't be checked up front.
    /// </summary>
    private static async Task<byte[]?> ReadCappedAsync(Stream stream, long maxBytes, CancellationToken ct)
    {
        if (stream.CanSeek && stream.Length - stream.Position > maxBytes)
            return null;

        using var buffer = new MemoryStream();
        var chunk = new byte[81920];
        int read;
        while ((read = await stream.ReadAsync(chunk, ct)) > 0)
        {
            if (buffer.Length + read > maxBytes)
                return null;
            buffer.Write(chunk, 0, read);
        }
        return buffer.ToArray();
    }

    private static ServiceResult<AvatarRef> Fail(string code, string message)
        => ServiceResult<AvatarRef>.Fail(code, message);

    private static ServiceResult<ProcessedImage> ImageFail(string code, string message)
        => ServiceResult<ProcessedImage>.Fail(code, message);
}
