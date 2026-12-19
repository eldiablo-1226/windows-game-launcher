using System.Reflection.PortableExecutable;
using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;

namespace GameLauncher.Core;

/// <summary>
/// The pictures covers are made of. They come from files nobody vouches for, so everything here throws rather
/// than return a picture that cannot be shown; the library catches it at the one place that makes a cover.
/// </summary>
static partial class Pictures
{
    // More than any cover needs. A picture beyond either is refused before it can fill the launcher's memory or
    // keep it busy for long.
    const int MaxBytes = 64 << 20, MaxSide = 16384;

    /// <summary>The bytes of a picture file, once Windows has decoded all of it.</summary>
    public static byte[] Read(string file)
    {
        var size = new FileInfo(file).Length;
        if (size > MaxBytes) throw new InvalidDataException($"The file is {size >> 20} MB; the most a cover may be is {MaxBytes >> 20} MB.");
        var picture = File.ReadAllBytes(file);
        Check(picture);
        return picture;
    }

    /// <summary>
    /// Throws unless Windows can decode the whole picture. The decoders asked are the ones the interface shows
    /// covers with, so what passes here can be shown, in whatever format it is.
    /// </summary>
    /// <exception cref="InvalidOperationException">
    /// Windows gave no decoder to ask: a fault of the machine, which says nothing of the picture. Whatever else is
    /// thrown is about the picture.
    /// </exception>
    public static void Check(byte[] picture)
    {
        var made = CoCreateInstance(
            ImagingFactory, 0, 1 /* in this process */, typeof(IImagingFactory).GUID, out var factory);
        if (made < 0) throw new InvalidOperationException($"Windows' imaging component could not be started (0x{made:X8}).");
        var stream = SHCreateMemStream(picture, picture.Length);
        IDecoder? decoder = null;
        IFrame? frame = null;
        try
        {
            decoder = factory.CreateDecoderFromStream(stream, 0, 0);
            frame = decoder.GetFrame(0);
            frame.GetSize(out var width, out var height);
            if (width is <= 0 or > MaxSide || height is <= 0 or > MaxSide)
                throw new InvalidDataException($"The picture is {width} by {height} pixels; the most a cover may be is {MaxSide} either way.");

            // Decoded to its last line, a strip at a time. A file that was cut off has a sound beginning too, and
            // some decoders (WebP) only notice when asked for the pixels. Others (JPEG, PNG) never object: they
            // show such a file as far as it goes, and so it passes here.
            const int lines = 16;
            var stride = width * 20; // room for the widest pixel Windows knows, so the format need not be asked
            var strip = new byte[stride * lines];
            for (var y = 0; y < height; y += lines)
            {
                var part = new Rectangle(0, y, width, Math.Min(lines, height - y));
                frame.CopyPixels(in part, stride, strip.Length, ref strip[0]);
            }
        }
        finally
        {
            // Now, and not when the garbage collector gets to them: they hold a copy of the file.
            foreach (var used in (object?[])[frame, decoder, factory]) (used as ComObject)?.FinalRelease();
            if (stream != 0) Marshal.Release(stream);
        }
    }

    /// <summary>
    /// The largest picture of the icon of an executable, as the bytes of an icon file with that one picture in it;
    /// null when the executable has no icon; checked as any picture is (<see cref="Check"/>). Read out of the file's
    /// resources by hand, so that nothing of the file is loaded into the launcher: an icon is a list of pictures
    /// (resource type 14), each a resource of its own (type 3).
    /// </summary>
    public static byte[]? LargestIcon(string executable)
    {
        using var file = File.OpenRead(executable);
        var headers = new PEHeaders(file);
        if (headers.PEHeader is not { } header ||
            !headers.TryGetDirectoryOffset(header.ResourceTableDirectory, out var resources)) return null;
        var reader = new BinaryReader(file);

        // The first icon is the one Explorer shows for the file.
        if (Resource(14, null) is not { } icon) return null;
        // After 6 bytes that end in the number of pictures, 14 bytes per picture: width and height (0 stands for
        // 256), colours, reserved, planes, bits per pixel, size in bytes, id. The largest wins, and of two that
        // large the one with more colours. Some lists announce more pictures than they hold, and Windows shows
        // those icons all the same: the pictures that are there count.
        var best = icon.Skip(6).Chunk(14).Take(BitConverter.ToUInt16(icon, 4)).Where(picture => picture.Length == 14)
            .MaxBy(picture => (picture[0] == 0 ? 256 : picture[0], BitConverter.ToUInt16(picture, 6)));
        if (best is null || Resource(3, BitConverter.ToUInt16(best, 12)) is not { } bytes) return null;
        // An icon file is the same list with, in place of each id, where in the file the picture starts.
        byte[] iconFile = [0, 0, 1, 0, 1, 0, .. best[..8], .. BitConverter.GetBytes(bytes.Length), 22, 0, 0, 0, .. bytes];
        Check(iconFile);
        return iconFile;

        // The bytes of the resource of this type that has this id, or of the first one of the type, in the first
        // language it comes in; null when there is none. Resources form a tree three levels deep: type, id,
        // language.
        byte[]? Resource(uint type, uint? id)
        {
            if (Follow(0, type) is not { } ofType || Follow(ofType, id) is not { } languages ||
                Follow(languages, null) is not { } data) return null;
            file.Position = resources + data;
            var (address, size) = (reader.ReadInt32(), reader.ReadUInt32());
            if (size > file.Length || !headers.TryGetDirectoryOffset(new(address, (int)size), out var at))
                throw new InvalidDataException("A resource of the executable lies outside the file.");
            file.Position = at;
            return reader.ReadBytes((int)size);
        }

        // Where the entry with this id leads, or else the first entry, of the level that starts at this offset
        // into the resources; null when there is no such entry. A level is 12 bytes that do not matter here, the
        // number of its entries with a name and of those with an id, and then the entries: id, and where it leads.
        uint? Follow(uint level, uint? id)
        {
            file.Position = resources + (level & int.MaxValue); // the top bit only says that a level follows
            file.Position += 12;
            for (var entries = reader.ReadUInt16() + reader.ReadUInt16(); entries > 0; entries--)
            {
                var (entry, leadsTo) = (reader.ReadUInt32(), reader.ReadUInt32());
                if (id is null || entry == id) return leadsTo;
            }
            return null;
        }
    }

    // The Windows Imaging Component, as far as it is used here. The methods of each interface are in the order
    // Windows defines them; the ones not called only hold their place.
    static readonly Guid ImagingFactory = new("cacaf262-9370-4615-a13b-9f5539da4c0a");

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(
        in Guid type, nint outer, int context, in Guid contract, out IImagingFactory instance);

    [LibraryImport("shlwapi.dll")]
    private static partial nint SHCreateMemStream(byte[] content, int size);

    [GeneratedComInterface, Guid("ec5ec8a9-c395-4314-9c77-54d7a935ff70")]
    internal partial interface IImagingFactory
    {
        void CreateDecoderFromFilename();
        IDecoder CreateDecoderFromStream(nint stream, nint vendor, int metadata);
    }

    [GeneratedComInterface, Guid("9edde9e7-8dee-47ea-99df-e6faf2ed44bf")]
    internal partial interface IDecoder
    {
        void QueryCapability();
        void Initialize();
        void GetContainerFormat();
        void GetDecoderInfo();
        void CopyPalette();
        void GetMetadataQueryReader();
        void GetPreview();
        void GetColorContexts();
        void GetThumbnail();
        void GetFrameCount();
        IFrame GetFrame(int index);
    }

    [GeneratedComInterface, Guid("3b16811b-6a43-4ec9-a813-3d930c13b940")]
    internal partial interface IFrame
    {
        void GetSize(out int width, out int height);
        void GetPixelFormat();
        void GetResolution();
        void CopyPalette();
        void CopyPixels(in Rectangle part, int stride, int size, ref byte pixels);
    }

    internal record struct Rectangle(int X, int Y, int Width, int Height);
}
