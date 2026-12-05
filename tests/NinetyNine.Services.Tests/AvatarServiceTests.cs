using Microsoft.Extensions.Logging.Abstractions;
using NinetyNine.Model;
using NinetyNine.Repository;
using NinetyNine.Repository.Storage;
using NinetyNine.Services;
using SkiaSharp;

namespace NinetyNine.Services.Tests;

[Collection(MongoCollection.Name)]
[Trait("Category", "Integration")]
public class AvatarServiceTests(MongoFixture fixture)
{
    private AvatarService CreateService() => CreateService(out _);

    private AvatarService CreateService(out GridFsAvatarStore store)
    {
        var ctx = fixture.CreateDbContext();
        store = new GridFsAvatarStore(ctx, NullLogger<GridFsAvatarStore>.Instance);
        return new AvatarService(store, NullLogger<AvatarService>.Instance);
    }

    private static Player MakePlayer() => new() { PlayerId = Guid.NewGuid(), DisplayName = "AvatarTest" };

    /// <summary>Encodes a solid-colour image of the given size and format.</summary>
    internal static MemoryStream MakeImageStream(
        SKEncodedImageFormat format, int width = 10, int height = 10)
    {
        using var bitmap = new SKBitmap(width, height);
        bitmap.Erase(SKColors.SeaGreen);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(format, 90);
        return new MemoryStream(data.ToArray());
    }

    /// <summary>A valid 1×1 GIF — a real image in a format avatars don't accept.</summary>
    private static MemoryStream MakeGifStream() => new(Convert.FromBase64String(
        "R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7"));

    // ── Accepted formats ─────────────────────────────────────────────────────

    [Theory]
    [InlineData(SKEncodedImageFormat.Png, "image/png")]
    [InlineData(SKEncodedImageFormat.Jpeg, "image/jpeg")]
    [InlineData(SKEncodedImageFormat.Webp, "image/webp")]
    public async Task ProcessAndStoreAsync_Accepts_SupportedFormats(
        SKEncodedImageFormat format, string contentType)
    {
        var svc = CreateService();
        using var stream = MakeImageStream(format);

        var result = await svc.ProcessAndStoreAsync(MakePlayer(), stream, contentType);

        result.Success.Should().BeTrue(result.ErrorMessage);
        result.Value!.StorageKey.Should().NotBeNullOrEmpty();
        result.Value.ContentType.Should().Be(contentType);
        result.Value.WidthPx.Should().Be(10);
        result.Value.HeightPx.Should().Be(10);
        result.Value.SizeBytes.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task ProcessAndStoreAsync_StoresTheDetectedFormat_NotTheClaimedOne()
    {
        var svc = CreateService(out var store);
        using var stream = MakeImageStream(SKEncodedImageFormat.Png);

        // The client claims JPEG; the bytes are PNG. The stored content type must
        // describe the stored bytes, or browsers are told the wrong thing.
        var result = await svc.ProcessAndStoreAsync(MakePlayer(), stream, "image/jpeg");

        result.Success.Should().BeTrue(result.ErrorMessage);
        result.Value!.ContentType.Should().Be("image/png");

        var downloaded = await store.DownloadAsync(result.Value.StorageKey);
        downloaded.Should().NotBeNull();
        using var codec = SKCodec.Create(downloaded!.Value.content);
        codec.EncodedFormat.Should().Be(SKEncodedImageFormat.Png);
    }

    // ── Resizing ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task ProcessAndStoreAsync_ResizesOversizedImage_PreservingAspectRatio()
    {
        var svc = CreateService();
        using var stream = MakeImageStream(SKEncodedImageFormat.Png, width: 1024, height: 512);

        var result = await svc.ProcessAndStoreAsync(MakePlayer(), stream, "image/png");

        result.Success.Should().BeTrue(result.ErrorMessage);
        result.Value!.WidthPx.Should().Be(512);
        result.Value.HeightPx.Should().Be(256);
    }

    [Fact]
    public async Task ProcessAndStoreAsync_DoesNotUpscaleSmallImages()
    {
        var svc = CreateService();
        using var stream = MakeImageStream(SKEncodedImageFormat.Png, width: 64, height: 32);

        var result = await svc.ProcessAndStoreAsync(MakePlayer(), stream, "image/png");

        result.Value!.WidthPx.Should().Be(64);
        result.Value.HeightPx.Should().Be(32);
    }

    // ── Rejections ───────────────────────────────────────────────────────────

    [Fact]
    public async Task ProcessAndStoreAsync_Rejects_DisallowedClaimedContentType()
    {
        var svc = CreateService();
        using var stream = new MemoryStream(new byte[] { 0xFF, 0xFE });

        var result = await svc.ProcessAndStoreAsync(MakePlayer(), stream, "application/pdf");

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(AvatarService.ErrorUnsupportedType);
    }

    [Fact]
    public async Task ProcessAndStoreAsync_Rejects_UnsupportedFormatDisguisedAsPng()
    {
        var svc = CreateService();
        using var stream = MakeGifStream();

        var result = await svc.ProcessAndStoreAsync(MakePlayer(), stream, "image/png");

        result.Success.Should().BeFalse("the detected format decides, not the claimed type");
        result.ErrorCode.Should().Be(AvatarService.ErrorUnsupportedType);
    }

    [Fact]
    public async Task ProcessAndStoreAsync_Rejects_BytesThatAreNotAnImage()
    {
        var svc = CreateService();
        using var stream = new MemoryStream("definitely not a picture"u8.ToArray());

        var result = await svc.ProcessAndStoreAsync(MakePlayer(), stream, "image/png");

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(AvatarService.ErrorInvalidImage);
    }

    [Fact]
    public async Task ProcessAndStoreAsync_Rejects_OversizedSeekableInput()
    {
        var svc = CreateService();
        using var stream = new MemoryStream(new byte[3 * 1024 * 1024]);

        var result = await svc.ProcessAndStoreAsync(MakePlayer(), stream, "image/png");

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(AvatarService.ErrorTooLarge);
    }

    [Fact]
    public async Task ProcessAndStoreAsync_Rejects_OversizedNonSeekableInput()
    {
        var svc = CreateService();
        // A request body isn't seekable, so Length can't be checked up front. The old
        // implementation skipped the size check entirely for such streams.
        using var stream = new NonSeekableStream(new byte[3 * 1024 * 1024]);

        var result = await svc.ProcessAndStoreAsync(MakePlayer(), stream, "image/png");

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(AvatarService.ErrorTooLarge);
    }

    [Fact]
    public async Task ProcessAndStoreAsync_Rejects_DecompressionBomb_BeforeDecoding()
    {
        var svc = CreateService();
        // A few hundred bytes whose header declares 20000×20000 — 400 MP, ~1.6 GB
        // to decode. It must be refused from the header alone.
        using var stream = new MemoryStream(MakePngClaimingDimensions(20_000, 20_000));

        var result = await svc.ProcessAndStoreAsync(MakePlayer(), stream, "image/png");

        result.Success.Should().BeFalse();
        result.ErrorCode.Should().Be(AvatarService.ErrorDimensionsTooLarge);
    }

    // ── Helpers ──────────────────────────────────────────────────────────────

    /// <summary>
    /// A small valid PNG with its IHDR width and height rewritten (and the chunk CRC
    /// recomputed) so the header declares dimensions the pixel data doesn't have.
    /// </summary>
    private static byte[] MakePngClaimingDimensions(int width, int height)
    {
        using var ms = MakeImageStream(SKEncodedImageFormat.Png, 1, 1);
        var png = ms.ToArray();

        // Layout: 8-byte signature, then IHDR: length(4) "IHDR"(4) data(13) crc(4).
        // Width and height are the first 8 bytes of IHDR data, big-endian.
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(16, 4), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(png.AsSpan(20, 4), height);
        var crc = Crc32(png.AsSpan(12, 4 + 13)); // over chunk type + data
        System.Buffers.Binary.BinaryPrimitives.WriteUInt32BigEndian(png.AsSpan(29, 4), crc);
        return png;
    }

    /// <summary>PNG's CRC-32 (ISO-HDLC polynomial), bitwise — fine for 17 bytes.</summary>
    private static uint Crc32(ReadOnlySpan<byte> bytes)
    {
        uint crc = 0xFFFFFFFF;
        foreach (var b in bytes)
        {
            crc ^= b;
            for (int i = 0; i < 8; i++)
                crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
        }
        return ~crc;
    }

    /// <summary>A read-only stream that refuses Length and Seek, like a request body.</summary>
    private sealed class NonSeekableStream(byte[] data) : Stream
    {
        private readonly MemoryStream _inner = new(data);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position
        {
            get => throw new NotSupportedException();
            set => throw new NotSupportedException();
        }
        public override int Read(byte[] buffer, int offset, int count) => _inner.Read(buffer, offset, count);
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        protected override void Dispose(bool disposing)
        {
            if (disposing) _inner.Dispose();
            base.Dispose(disposing);
        }
    }
}
