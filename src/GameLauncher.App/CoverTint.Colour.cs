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
}
