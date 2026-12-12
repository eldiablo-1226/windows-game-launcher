using GameLauncher.App;

namespace GameLauncher.Tests;

// The colour rule of the game page's cover tint, which lives in App (its file is linked into this project): run on
// pictures of the size the page decodes a cover at, made up here, without a window.
public sealed class CoverTintTests
{
    [Fact]
    public void A_red_poster_gives_red()
    {
        var colour = CoverTint.Dominant(Picture((x, y) => (200 + y % 8, 24 + x % 8, 32)));

        Assert.True(colour is { R: >= 200, G: < 40, B: < 40 }, $"{colour}");
    }

    [Fact]
    public void A_grey_poster_gives_none()
    {
        Assert.Null(CoverTint.Dominant(Picture((x, y) => (y * 5, y * 5 + 2, y * 5 + 1))));
    }

    [Fact]
    public void A_dark_poster_with_one_saturated_area_gives_that_areas_colour()
    {
        var colour = CoverTint.Dominant(Picture((x, y) =>
            x is >= 4 and < 14 && y is >= 30 and < 40 ? (40, 170, 230) : (10 + x % 4, 12, 16 + y % 4)));

        Assert.Equal<(byte, byte, byte)?>((40, 170, 230), colour);
    }

    // 32 by 48 pixels, opaque, in BGRA.
    static byte[] Picture(Func<int, int, (int R, int G, int B)> colour)
    {
        var pixels = new byte[32 * 48 * 4];
        for (var y = 0; y < 48; y++)
            for (var x = 0; x < 32; x++)
            {
                var (r, g, b) = colour(x, y);
                var at = (y * 32 + x) * 4;
                (pixels[at], pixels[at + 1], pixels[at + 2], pixels[at + 3]) = ((byte)b, (byte)g, (byte)r, 255);
            }
        return pixels;
    }
}
