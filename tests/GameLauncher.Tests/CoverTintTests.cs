using GameLauncher.App;

namespace GameLauncher.Tests;

// The colour rules of the game page's cover tint, its Play button and its fallback picture, which live in App (their
// file is linked into this project): run on colours and on pictures of the size the page decodes a cover at, made up
// here, without a window.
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

    public static TheoryData<byte, byte, byte> Fills => new()
    {
        // Dark and light, near and at the ends.
        { 0, 0, 0 }, { 16, 16, 16 }, { 40, 30, 60 }, { 240, 240, 240 }, { 250, 240, 200 }, { 255, 255, 255 },
        // Mid-grey.
        { 128, 128, 128 },
        // Saturated reds, greens, blues and yellows, bright and deep.
        { 255, 0, 0 }, { 200, 20, 30 }, { 120, 0, 0 },
        { 0, 255, 0 }, { 30, 160, 40 }, { 0, 90, 0 },
        { 0, 0, 255 }, { 40, 90, 230 }, { 0, 0, 120 },
        { 255, 255, 0 }, { 230, 200, 30 }, { 120, 110, 0 },
        // Either side of the 0.18-luminance crossover, where black and white contrast alike (4.58 to 1): the first of
        // each pair takes white, the second black.
        { 117, 117, 117 }, { 118, 118, 118 },
        { 228, 34, 34 }, { 229, 34, 34 },
        { 27, 135, 27 }, { 27, 136, 27 },
        { 94, 113, 189 }, { 95, 114, 190 },
        { 137, 116, 0 }, { 138, 117, 0 },
    };

    // The page behind the button at its nearest to it, as GamePage gives it: the window's own grey under white art in the
    // dark theme, and under black art in the light one. Everywhere else it is further away: darker, or lighter.
    static readonly (byte, byte, byte) DarkPage = (94, 94, 94), LightPage = (186, 186, 186);

    static IEnumerable<((byte, byte, byte) Page, ButtonColours Colours)> OnBothPages(byte r, byte g, byte b) =>
        [(DarkPage, CoverTint.ForButton((r, g, b), DarkPage)), (LightPage, CoverTint.ForButton((r, g, b), LightPage))];

    [Theory, MemberData(nameof(Fills))]
    public void A_button_stands_out_from_the_page_lighter_than_a_dark_one_and_darker_than_a_light_one(byte r, byte g, byte b)
    {
        foreach (var (page, colours) in OnBothPages(r, g, b))
        {
            Assert.True(Contrast(colours.Rest, page) >= 3, $"{colours.Rest} on {page}: {Contrast(colours.Rest, page):F2}");
            Assert.Equal(page == DarkPage, Luminance(colours.Rest) > Luminance(page));
        }
    }

    [Fact]
    public void A_colour_that_stands_out_is_the_buttons_as_it_is()
    {
        foreach (var fill in new (byte, byte, byte)[] { (250, 240, 200), (255, 255, 0), (95, 220, 170) })
            Assert.Equal(fill, CoverTint.ForButton(fill, DarkPage).Rest);
        foreach (var fill in new (byte, byte, byte)[] { (20, 55, 55), (120, 0, 0), (0, 0, 255) })
            Assert.Equal(fill, CoverTint.ForButton(fill, LightPage).Rest);
    }

    [Theory, MemberData(nameof(Fills))]
    public void A_colour_that_does_not_is_moved_no_further_than_it_must_and_keeps_its_hue(byte r, byte g, byte b)
    {
        foreach (var (page, colours) in OnBothPages(r, g, b))
        {
            if (colours.Rest == (r, g, b)) continue;
            Assert.True(Contrast(colours.Rest, page) < 3.2, $"{colours.Rest} on {page}: {Contrast(colours.Rest, page):F2}");
            if (Hue((r, g, b)) is { } hue)
                Assert.True(Hue(colours.Rest) is { } moved && Math.Abs(Math.IEEERemainder(moved - hue, 360)) < 3,
                    $"{hue:F0} became {Hue(colours.Rest):F0}");
            else
                Assert.Null(Hue(colours.Rest));
        }
    }

    [Theory, MemberData(nameof(Fills))]
    public void A_buttons_text_is_black_or_white_and_every_state_has_at_least_AA_contrast(byte r, byte g, byte b)
    {
        (byte, byte, byte) black = (0, 0, 0), white = (255, 255, 255);

        foreach (var (_, colours) in OnBothPages(r, g, b))
        {
            Assert.Equal(Contrast(colours.Rest, white) >= Contrast(colours.Rest, black) ? white : black, colours.Foreground);
            foreach (var state in new[] { colours.Rest, colours.PointerOver, colours.Pressed })
                Assert.True(Contrast(state, colours.Foreground) >= 4.5, $"{state} under {colours.Foreground}");
        }
    }

    [Theory, MemberData(nameof(Fills))]
    public void Pointer_over_and_pressed_move_away_from_the_text(byte r, byte g, byte b)
    {
        foreach (var (_, colours) in OnBothPages(r, g, b))
        {
            double rest = Luminance(colours.Rest), over = Luminance(colours.PointerOver), pressed = Luminance(colours.Pressed);

            // Only black under white text, or white under black, has nowhere to go.
            if (colours.Rest == Opposite(colours.Foreground))
                Assert.Equal((rest, rest), (over, pressed));
            else if (colours.Foreground == (255, 255, 255))
                Assert.True(pressed <= over && over < rest, $"{colours}");
            else
                Assert.True(pressed >= over && over > rest, $"{colours}");
        }
    }

    [Fact]
    public void Blur_spreads_a_single_bright_pixel_to_its_neighbours()
    {
        var blurred = CoverTint.Blur(Picture((x, y) => (x, y) == (16, 24) ? (255, 255, 255) : (16, 24, 32)), 32, 48);

        var centre = Pixel(blurred, 16, 24);
        Assert.True(centre.R is > 16 and < 255, $"{centre}");
        foreach (var (x, y) in new[] { (15, 24), (17, 24), (16, 23), (16, 25) })
        {
            var neighbour = Pixel(blurred, x, y);
            Assert.True(neighbour.R > 16 && neighbour.R <= centre.R, $"({x}, {y}): {neighbour}");
        }
        Assert.True(Pixel(blurred, 0, 0) == (16, 24, 32, 255), "a far pixel is untouched");
    }

    [Fact]
    public void Blur_keeps_each_channels_total_within_one_percent()
    {
        // A lone bright pixel, and a poster with stripes, a gradient, a light block against an edge and a corner that
        // fades out. (On black, the lone pixel's own 255 would lose about a twentieth: the far reach of its spread is
        // under half a level a pixel, and rounds to nothing. A cover has no such empty field.)
        var lone = Picture((x, y) => (x, y) == (16, 24) ? (255, 255, 255) : (16, 24, 32));
        var poster = Picture((x, y) => x > 26 && y < 12 ? (250, 240, 200) : (200 - y * 3, 40 + x * 5, (x / 3 % 2) * 180));
        for (var i = 3; i < poster.Length; i += 4) poster[i] = (byte)Math.Min(255, i / 4 % 32 * 12 + i / 128 * 2);

        foreach (var picture in new[] { lone, poster })
        {
            var blurred = CoverTint.Blur(picture, 32, 48);
            for (var channel = 0; channel < 4; channel++)
            {
                long before = Total(picture, channel), after = Total(blurred, channel);
                Assert.True(Math.Abs(after - before) <= before / 100.0, $"channel {channel}: {before} → {after}");
            }
        }
    }

    [Fact]
    public void Blur_leaves_a_uniform_picture_as_it_is()
    {
        var picture = Picture((_, _) => (90, 140, 210));
        for (var i = 3; i < picture.Length; i += 4) picture[i] = 200;

        Assert.Equal(picture, CoverTint.Blur(picture, 32, 48));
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

    static (byte R, byte G, byte B, byte A) Pixel(byte[] bgra, int x, int y)
    {
        var at = (y * 32 + x) * 4;
        return (bgra[at + 2], bgra[at + 1], bgra[at], bgra[at + 3]);
    }

    static long Total(byte[] bgra, int channel)
    {
        long total = 0;
        for (var i = channel; i < bgra.Length; i += 4) total += bgra[i];
        return total;
    }

    static (byte R, byte G, byte B) Opposite((byte R, byte G, byte B) colour) =>
        ((byte)(255 - colour.R), (byte)(255 - colour.G), (byte)(255 - colour.B));

    // In degrees; none for a grey.
    static double? Hue((byte R, byte G, byte B) colour)
    {
        double r = colour.R, g = colour.G, b = colour.B, max = Math.Max(r, Math.Max(g, b)), chroma = max - Math.Min(r, Math.Min(g, b));
        if (chroma == 0) return null;
        return 60 * (max == r ? (g - b) / chroma : max == g ? (b - r) / chroma + 2 : (r - g) / chroma + 4);
    }

    // WCAG 2's contrast ratio and relative luminance, written out here rather than taken from App, so that the tests
    // check the button's colours against the standard and not against themselves.
    static double Contrast((byte, byte, byte) a, (byte, byte, byte) b)
    {
        double la = Luminance(a), lb = Luminance(b);
        return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
    }

    static double Luminance((byte R, byte G, byte B) colour)
    {
        static double Linear(byte channel)
        {
            var c = channel / 255.0;
            return c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        }
        return 0.2126 * Linear(colour.R) + 0.7152 * Linear(colour.G) + 0.0722 * Linear(colour.B);
    }
}
