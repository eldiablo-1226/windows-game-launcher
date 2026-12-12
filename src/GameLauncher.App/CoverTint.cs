using System.Collections.Concurrent;
using Windows.Graphics.Imaging;
using Windows.UI;

namespace GameLauncher.App;

/// <summary>
/// The cover tint: the dominant colour of a cover (see <see cref="Dominant"/>), which the game page glows with behind
/// its header. It is presentation only: nothing of it is kept in the library.
/// </summary>
static partial class CoverTint
{
    // Per file and its last change, for the life of the window, which is the life of the process. A failure is kept
    // too: a picture that cannot be read is not read again until it changes.
    static readonly ConcurrentDictionary<(string File, DateTime Written), Task<Color?>> Known = new();

    /// <summary>
    /// The dominant colour of a cover file, or none: decoded at 32 by 48 pixels, off the interface thread, the first
    /// time it is asked for. Never throws: a file that is gone or is no picture has no colour.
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

    static async Task<Color?> Colour(string file) =>
        await Decode(file) is { } pixels && Dominant(pixels) is (var r, var g, var b) ? Color.FromArgb(255, r, g, b) : null;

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
