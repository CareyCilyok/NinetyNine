using NinetyNine.Services;
using SkiaSharp;

namespace NinetyNine.Services.Tests;

/// <summary>
/// Pure pixel-geometry tests for <see cref="AvatarService"/>'s internal helpers.
/// No MongoDB: these run without Docker.
/// </summary>
public class AvatarImageTransformTests
{
    // A 3×2 source with every pixel a distinct colour, so any wrong mapping shows.
    //   row 0:  R  G  B
    //   row 1:  C  M  Y
    private static readonly SKColor[,] Source =
    {
        { SKColors.Red,  SKColors.Lime,    SKColors.Blue },
        { SKColors.Cyan, SKColors.Magenta, SKColors.Yellow },
    };

    private static SKBitmap MakeSource()
    {
        var bmp = new SKBitmap(3, 2, SKColorType.Rgba8888, SKAlphaType.Premul);
        for (int y = 0; y < 2; y++)
            for (int x = 0; x < 3; x++)
                bmp.SetPixel(x, y, Source[y, x]);
        return bmp;
    }

    [Fact]
    public void ApplyOrigin_TopLeft_IsNoOp()
    {
        using var src = MakeSource();
        AvatarService.ApplyOrigin(src, SKEncodedOrigin.TopLeft).Should().BeNull();
    }

    /// <summary>
    /// Each EXIF origin, with the upright result written out by hand. "Upright" is
    /// what a viewer that honours EXIF would display — the re-encoded avatar carries
    /// no EXIF, so the pixels themselves must already look like this.
    /// </summary>
    public static TheoryData<SKEncodedOrigin, string[]> Orientations => new()
    {
        // 2 = mirror horizontally
        { SKEncodedOrigin.TopRight,    new[] { "B G R", "Y M C" } },
        // 3 = rotate 180°
        { SKEncodedOrigin.BottomRight, new[] { "Y M C", "B G R" } },
        // 4 = mirror vertically
        { SKEncodedOrigin.BottomLeft,  new[] { "C M Y", "R G B" } },
        // 5 = transpose
        { SKEncodedOrigin.LeftTop,     new[] { "R C", "G M", "B Y" } },
        // 6 = rotate 90° clockwise (the usual portrait phone photo)
        { SKEncodedOrigin.RightTop,    new[] { "C R", "M G", "Y B" } },
        // 7 = transverse
        { SKEncodedOrigin.RightBottom, new[] { "Y B", "M G", "C R" } },
        // 8 = rotate 90° counter-clockwise
        { SKEncodedOrigin.LeftBottom,  new[] { "B Y", "G M", "R C" } },
    };

    [Theory]
    [MemberData(nameof(Orientations))]
    public void ApplyOrigin_ProducesUprightPixels(SKEncodedOrigin origin, string[] expectedRows)
    {
        using var src = MakeSource();

        using var result = AvatarService.ApplyOrigin(src, origin);

        result.Should().NotBeNull();
        var actualRows = Enumerable.Range(0, result!.Height)
            .Select(y => string.Join(" ", Enumerable.Range(0, result.Width)
                .Select(x => Name(result.GetPixel(x, y)))))
            .ToArray();
        actualRows.Should().Equal(expectedRows);
    }

    [Theory]
    [InlineData(100, 100, 512, 100, 100)]    // within bounds: untouched, never upscaled
    [InlineData(512, 512, 512, 512, 512)]    // exactly at bounds
    [InlineData(1024, 1024, 512, 512, 512)]
    [InlineData(1024, 512, 512, 512, 256)]   // landscape keeps 2:1
    [InlineData(600, 1800, 512, 171, 512)]   // portrait keeps 1:3 (170.67 rounds to 171)
    [InlineData(10000, 1, 512, 512, 1)]      // extreme ratio never collapses to 0
    public void FitWithin_PreservesAspectRatio(int w, int h, int max, int expectedW, int expectedH)
    {
        AvatarService.FitWithin(w, h, max).Should().Be((expectedW, expectedH));
    }

    private static string Name(SKColor c)
    {
        if (c == SKColors.Red) return "R";
        if (c == SKColors.Lime) return "G";
        if (c == SKColors.Blue) return "B";
        if (c == SKColors.Cyan) return "C";
        if (c == SKColors.Magenta) return "M";
        if (c == SKColors.Yellow) return "Y";
        return c.ToString();
    }

    [Theory]
    [InlineData(512, 512, 64, 64, 64)]
    [InlineData(512, 256, 128, 128, 64)]
    [InlineData(100, 50, 128, 100, 50)]
    public void Shrink_FitsTheSize_AndNeverGrows(int width, int height, int max, int wantWidth, int wantHeight)
    {
        using var bitmap = new SkiaSharp.SKBitmap(width, height);
        using var image = SkiaSharp.SKImage.FromBitmap(bitmap);
        using var png = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 100);

        var small = AvatarService.Shrink(png.ToArray(), max);
        small.Should().NotBeNull();
        small!.Value.ContentType.Should().Be("image/png");
        var info = SkiaSharp.SKBitmap.DecodeBounds(small.Value.Bytes);
        (info.Width, info.Height).Should().Be((wantWidth, wantHeight));
        AvatarService.Shrink([1, 2, 3], max).Should().BeNull();
    }
}
