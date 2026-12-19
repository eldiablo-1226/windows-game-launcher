namespace GameLauncher.App;

// The colour rule of the cover tint, on pixels alone: no window, no file, no Windows type, so that the tests run it
// as it is (they link this file).
static partial class CoverTint
{
    /// <summary>
    /// The dominant colour of a picture given as BGRA pixels, 8 bits each, alpha straight; none when it has no colour
    /// of its own. Pixels are counted in buckets of 4 bits per channel, leaving out those that are mostly transparent
    /// (around an icon), grey (low saturation), very dark or very light; the pixels of the fullest bucket are averaged.
    /// A bucket of fewer than one pixel in fifty is no colour of the picture's: a grey poster with a speck of red has
    /// none.
    /// </summary>
    public static (byte R, byte G, byte B)? Dominant(ReadOnlySpan<byte> bgra)
    {
        var count = new int[4096];
        var sum = new int[4096 * 3];
        for (var i = 0; i + 3 < bgra.Length; i += 4)
        {
            int b = bgra[i], g = bgra[i + 1], r = bgra[i + 2], alpha = bgra[i + 3];
            int max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b));
            // Value under a fifth; lightness over four fifths; saturation (of HSV) under three tenths.
            if (alpha < 128 || max < 51 || max + min > 408 || (max - min) * 10 < max * 3) continue;
            var bucket = r >> 4 << 8 | g >> 4 << 4 | b >> 4;
            count[bucket]++;
            sum[bucket * 3] += r;
            sum[bucket * 3 + 1] += g;
            sum[bucket * 3 + 2] += b;
        }
        var fullest = Array.IndexOf(count, count.Max());
        var n = count[fullest];
        if (n == 0 || n * 50 < bgra.Length / 4) return null;
        return ((byte)(sum[fullest * 3] / n), (byte)(sum[fullest * 3 + 1] / n), (byte)(sum[fullest * 3 + 2] / n));
    }

    /// <summary>
    /// The colours of a button filled with a cover's colour, on a page given as it is at its nearest to the button: at its
    /// lightest if it is dark, at its darkest if it is light. The fill is lighter than a dark page and darker than a light
    /// one, as Windows' own accent is in its two themes, and stands out from it by at least 3 to 1 (WCAG): a colour that
    /// does not is moved in HSL lightness until it does, and no further. The text is black or white, whichever contrasts
    /// more with the fill; pointer-over and pressed are the fill moved 8 and 16 points of lightness away from the text,
    /// darker under white and lighter under black, so they only gain contrast.
    /// </summary>
    public static ButtonColours ForButton((byte R, byte G, byte B) fill, (byte R, byte G, byte B) page)
    {
        // Black and white contrast alike at a luminance of about 0.179, each 4.58 to 1 there: every colour reaches that
        // with one of them, and a dark page is one that white does.
        var behind = Luminance(page) + 0.05;
        var dark = 1.05 / behind >= behind / 0.05;
        bool StandsOut((byte, byte, byte) colour) =>
            (Luminance(colour) + 0.05) is var front && (dark ? front / behind : behind / front) >= 3;
        var rest = fill;
        for (var points = 1; points <= 100 && !StandsOut(rest); points++) rest = Lighten(fill, (dark ? 0.01 : -0.01) * points);

        var luminance = Luminance(rest) + 0.05;
        var (away, text) = 1.05 / luminance >= luminance / 0.05 ? (-1, (byte)255) : (1, (byte)0);
        return new(rest, Lighten(rest, 0.08 * away), Lighten(rest, 0.16 * away), (text, text, text));
    }

    /// <summary>
    /// A picture given as BGRA pixels, blurred: a box blur, three times across and three times down, which is close to
    /// a Gaussian; pixels past an edge repeat the edge's. Alpha is blurred like the colours.
    /// </summary>
    public static byte[] Blur(byte[] bgra, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNotEqual(bgra.Length, width * height * 4);
        // ponytail: straight alpha is blurred as it comes, so the colour of clear pixels (black, as decoded) darkens
        // the edge of an opaque area beside them. An icon gets no fallback picture (D5); a cover with clear areas would
        // want premultiplied pixels, which this blurs cleanly as it is.
        // Sums are kept whole across the passes and divided once at the end, so no pass rounds away what the next
        // would spread. The largest, 255 × 5⁶ at a radius of 2, fits an int with room to spare.
        var sums = Array.ConvertAll(bgra, value => (int)value);
        for (var pass = 0; pass < 3; pass++)
        {
            Box(sums, width, height, 4, width * 4);
            Box(sums, height, width, width * 4, 4);
        }
        var divisor = (int)Math.Pow(2 * BlurRadius + 1, 6);
        return Array.ConvertAll(sums, sum => (byte)((sum + divisor / 2) / divisor));
    }

    // ponytail: chosen on paper, a Gaussian's spread of about 2.4 pixels (a thirteenth of the cover's width), and seen
    // only in a stretched preview, not on the page; the game page that shows it may tune it.
    const int BlurRadius = 2;

    // One box pass over `lines` lines of `count` pixels: each value becomes the sum of those within the radius along
    // its line. Pixels are `step` bytes apart in a line, and lines `stride` bytes apart.
    static void Box(int[] values, int count, int lines, int step, int stride)
    {
        var line = new int[count];
        for (var n = 0; n < lines; n++)
            for (var channel = 0; channel < 4; channel++)
            {
                var start = n * stride + channel;
                for (var i = 0; i < count; i++) line[i] = values[start + i * step];
                for (var i = 0; i < count; i++)
                {
                    var sum = 0;
                    for (var k = -BlurRadius; k <= BlurRadius; k++) sum += line[Math.Clamp(i + k, 0, count - 1)];
                    values[start + i * step] = sum;
                }
            }
    }

    // WCAG's relative luminance of an sRGB colour.
    static double Luminance((byte R, byte G, byte B) colour)
    {
        static double Linear(byte channel) =>
            channel / 255.0 is var c && c <= 0.04045 ? c / 12.92 : Math.Pow((c + 0.055) / 1.055, 2.4);
        return 0.2126 * Linear(colour.R) + 0.7152 * Linear(colour.G) + 0.0722 * Linear(colour.B);
    }

    // The colour moved by `step` of HSL lightness (0 to 1), its hue and saturation kept, stopping at black or white.
    // In HSL each channel is the lightness plus a share of the chroma set by the hue, and at a given saturation the
    // chroma goes as 1 − |2L − 1|: the channels' distances from the lightness scale by that.
    static (byte R, byte G, byte B) Lighten((byte R, byte G, byte B) colour, double step)
    {
        double r = colour.R / 255.0, g = colour.G / 255.0, b = colour.B / 255.0;
        var lightness = (Math.Max(r, Math.Max(g, b)) + Math.Min(r, Math.Min(g, b))) / 2;
        var moved = Math.Clamp(lightness + step, 0, 1);
        // Black and white have no chroma to scale (and would divide by zero).
        var scale = lightness is 0 or 1 ? 0 : (1 - Math.Abs(2 * moved - 1)) / (1 - Math.Abs(2 * lightness - 1));
        byte Channel(double c) => (byte)Math.Round(Math.Clamp(moved + (c - lightness) * scale, 0, 1) * 255);
        return (Channel(r), Channel(g), Channel(b));
    }
}

/// <summary>
/// A cover-coloured button's fills at rest, under the pointer and pressed, and its text. The button's second line uses
/// the same foreground at full opacity, so it has the first line's contrast and needs no colour of its own.
/// </summary>
sealed record ButtonColours(
    (byte R, byte G, byte B) Rest,
    (byte R, byte G, byte B) PointerOver,
    (byte R, byte G, byte B) Pressed,
    (byte R, byte G, byte B) Foreground);
