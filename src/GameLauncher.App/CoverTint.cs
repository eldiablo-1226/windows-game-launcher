using System.Collections.Concurrent;
using Windows.Graphics.Imaging;
using Windows.UI;

namespace GameLauncher.App;

/// <summary>
/// The cover tint: the dominant colour of a cover (see <see cref="Dominant"/>), which the game page glows with behind
/// its header. It is presentation only: nothing of it is kept in the library. It is kept beside the cover's file
/// instead, in a file of its own named after it (see <see cref="Colour"/>).
/// </summary>
static partial class CoverTint
{
    // Per file and its last change, for the life of the window, which is the life of the process. A failure is kept
    // too: a picture that cannot be read is not read again until it changes.
    static readonly ConcurrentDictionary<(string File, DateTime Written), Task<Color?>> Known = new();

    /// <summary>
    /// The dominant colour of a cover file, or none: decoded at 32 by 48 pixels, off the interface thread, the first
    /// time it is ever asked for, and read from beside the cover after that. Never throws: a file that is gone or is
    /// no picture has no colour.
    /// </summary>
    public static Task<Color?> Of(string file) => Task.Run(() =>
    {
        try
        {
            return Known.GetOrAdd((file, File.GetLastWriteTimeUtc(file)), _ => Colour(file));
        }
        catch (Exception e)
            when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            return Task.FromResult<Color?>(null);
        }
    });

    /// <summary>
    /// A cover file's pixels at 32 by 48, BGRA, alpha straight, for the game page's blurred fallback picture; none when
    /// the file cannot be read or decoded. Decoded off the interface thread each time it is asked for, and not kept:
    /// one small decode per page opened, where keeping it beside every colour would grow with every hover.
    /// </summary>
    public static Task<byte[]?> Small(string file) => Task.Run(() => Decode(file));

    // The colour is kept in "<cover>.tint", as six hex digits, or empty for a cover with none, written once it is
    // known: a cover is decoded for its colour the first time it is ever hovered, and not again in this run or the
    // next. Decoding it at each first hover of a run made garbage enough to bring the collections that cost the grid
    // frames (store-ux ticket 10). A cover's file is never written again under its name (Library.StoreCover), and
    // the library deletes the tint with it; one older than its cover, or unreadable, is made again.
    static async Task<Color?> Colour(string file)
    {
        var kept = file + ".tint";
        try
        {
            if (File.GetLastWriteTimeUtc(kept) >= File.GetLastWriteTimeUtc(file) && Parse(File.ReadAllBytes(kept), out var colour))
                return colour;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        if (await Decode(file) is not { } pixels) return null; // not kept: the file may be readable another time
        var found = Dominant(pixels) is (var r, var g, var b) ? Color.FromArgb(255, r, g, b) : (Color?)null;
        try
        {
            File.WriteAllText(kept, found is { } c ? $"{c.R:X2}{c.G:X2}{c.B:X2}" : "");
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        return found;
    }

    // Read as bytes, not as text: no reader and its buffers for six characters, once per cover hovered.
    static bool Parse(byte[] text, out Color? colour)
    {
        colour = null;
        if (text.Length == 0) return true;
        if (text.Length != 6 || !uint.TryParse(text, System.Globalization.NumberStyles.AllowHexSpecifier, null, out var rgb)) return false;
        colour = Color.FromArgb(255, (byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb);
        return true;
    }

    static async Task<byte[]?> Decode(string file)
    {
        try
        {
            using var stream = File.OpenRead(file).AsRandomAccessStream();
            var decoder = await BitmapDecoder.CreateAsync(stream);
            var pixels = await decoder.GetPixelDataAsync(BitmapPixelFormat.Bgra8, BitmapAlphaMode.Straight,
                new BitmapTransform { ScaledWidth = 32, ScaledHeight = 48, InterpolationMode = BitmapInterpolationMode.Fant },
                ExifOrientationMode.IgnoreExifOrientation, ColorManagementMode.DoNotColorManage);
            return pixels.DetachPixelData();
        }
        // ponytail: any failure of the file or of the platform's decoders, whose errors are COM codes of every kind:
        // a tint or a fallback picture is not worth more than its absence.
        catch (Exception)
        {
            return null;
        }
    }
}
