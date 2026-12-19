using System.IO.Compression;
using System.Runtime.InteropServices;
using System.Text;
using GameLauncher.Core;

namespace GameLauncher.Tests;

public sealed class CoverTests : IDisposable
{
    readonly string _dataFolder = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;

    // Where the player keeps games and pictures: anywhere but the data folder.
    readonly string _elsewhere = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;

    public void Dispose()
    {
        Directory.Delete(_dataFolder, recursive: true);
        Directory.Delete(_elsewhere, recursive: true);
    }

    [Fact]
    public void A_game_added_with_an_image_has_a_cover_file_inside_the_data_folder_and_it_survives_deleting_the_original_image()
    {
        var picture = Png(60, 90);
        var image = Path.Combine(_elsewhere, "Hollow cover.png");
        File.WriteAllBytes(image, picture);
        string cover;
        using (var library = Library.Open(_dataFolder))
        {
            var game = library.AddManualGame(Path.Combine(_elsewhere, "hollow.exe"), "Hollow", image).Game!;

            Assert.False(game.CoverIsIcon);
            cover = Assert.IsType<string>(game.Cover);
            Assert.StartsWith(_dataFolder + Path.DirectorySeparatorChar, cover);
            File.Delete(image);
            Assert.Equal(picture, File.ReadAllBytes(cover));
            Assert.Equal(game, library.GetGames().Single());
        }

        using var reopened = Library.Open(_dataFolder);

        Assert.Equal(cover, reopened.GetGames().Single().Cover);
    }

    [Fact]
    public void A_game_added_without_an_image_gets_a_cover_taken_from_its_executables_icon()
    {
        byte[] small = Png(32, 32, red: 200), large = Png(256, 256, green: 200), medium = Png(48, 48, blue: 200);
        var executable = ExecutableWithIcon(small, large, medium);
        using var library = Library.Open(_dataFolder);

        var game = library.AddManualGame(executable, "Hollow").Game!;

        Assert.True(game.CoverIsIcon);
        var cover = Assert.IsType<string>(game.Cover);
        Assert.StartsWith(_dataFolder + Path.DirectorySeparatorChar, cover);
        // The cover is the largest of the icon's pictures, as it is in the executable, in a file of its own.
        var stored = File.ReadAllBytes(cover);
        Assert.Equal(large, stored[^large.Length..]);
        Assert.True(stored.Length < large.Length + small.Length);
        Assert.Equal(stored, Library.IconOf(executable)); // which the dialog that adds a game shows
        Assert.Equal(game, library.GetGames().Single());
    }

    [Fact]
    public void An_icon_that_announces_more_pictures_than_it_holds_still_gives_the_cover()
    {
        byte[] small = Png(32, 32, red: 200), large = Png(256, 256, green: 200);
        var executable = ExecutableWithIcon(announced: 6, small, large);
        using var library = Library.Open(_dataFolder);

        var game = library.AddManualGame(executable, "Hollow").Game!;

        Assert.True(game.CoverIsIcon);
        Assert.Equal(large, File.ReadAllBytes(game.Cover!)[^large.Length..]);
    }

    [Theory]
    [InlineData("an executable without an icon")]
    [InlineData("not an executable at all")]
    [InlineData("a file that is not there")]
    public void A_game_whose_executable_has_no_icon_has_no_cover_and_still_queries_normally(string what)
    {
        var executable = Path.Combine(_elsewhere, "hollow.exe");
        if (what == "an executable without an icon") File.Copy(typeof(CoverTests).Assembly.Location, executable);
        if (what == "not an executable at all") File.WriteAllText(executable, "not a real executable");
        using var library = Library.Open(_dataFolder);

        var game = library.AddManualGame(executable, "Hollow").Game!;

        Assert.Null(game.Cover);
        Assert.Null(Library.IconOf(executable));
        Assert.False(game.CoverIsIcon);
        Assert.Equal(game, library.GetGames().Single());
        Assert.Equal("Hollow", game.Name);
        Assert.Contains("\"Hollow\" has no cover", File.ReadAllText(Directory.GetFiles(library.LogFolder).Single()));
    }

    [Theory]
    [InlineData("text under a picture's name")]
    [InlineData("a picture cut off in its header")]
    [InlineData("a picture cut off after its header")]
    [InlineData("an empty file")]
    [InlineData("a file that is not there")]
    [InlineData("a picture wider than any cover")]
    public void A_picture_that_cannot_be_shown_does_not_keep_the_game_from_being_added(string what)
    {
        var image = Path.Combine(_elsewhere, "Hollow cover.png");
        var whole = Png(60, 90);
        if (what == "text under a picture's name") File.WriteAllText(image, "This is not a picture.");
        if (what == "a picture cut off in its header") File.WriteAllBytes(image, whole[..20]);
        // Windows shows a JPEG or PNG that ends early as far as it goes, so those are pictures still. Not so a
        // WebP: this one, of a single pixel, has a sound header and lacks its last 8 bytes.
        if (what == "a picture cut off after its header")
            File.WriteAllBytes(image, Convert.FromBase64String("UklGRiIAAABXRUJQVlA4IBYAAAAwAQCdASoBAAEADsD+JaQAA3AAAAAA")[..^8]);
        if (what == "an empty file") File.WriteAllBytes(image, []);
        if (what == "a picture wider than any cover") File.WriteAllBytes(image, Png(16385, 1));
        var icon = Png(256, 256);
        using var library = Library.Open(_dataFolder);

        var game = library.AddManualGame(ExecutableWithIcon(icon), "Hollow", image).Game!;

        // The icon stands in, the picture is nowhere in the data folder, and the log says why.
        Assert.True(game.CoverIsIcon);
        Assert.Equal(game, library.GetGames().Single());
        Assert.Equal([game.Cover!], Directory.GetFiles(Path.GetDirectoryName(game.Cover)!));
        Assert.Equal(icon, File.ReadAllBytes(game.Cover!)[^icon.Length..]);
        Assert.Contains(image, File.ReadAllText(Directory.GetFiles(library.LogFolder).Single()));
    }

    [Fact]
    public void A_picture_is_told_by_its_content_whatever_its_file_is_called()
    {
        var picture = Png(60, 90);
        var image = Path.Combine(_elsewhere, "Hollow cover"); // no extension
        File.WriteAllBytes(image, picture);
        using var library = Library.Open(_dataFolder);

        var game = library.AddManualGame(Path.Combine(_elsewhere, "hollow.exe"), "Hollow", image).Game!;

        Assert.False(game.CoverIsIcon);
        Assert.Equal(picture, File.ReadAllBytes(game.Cover!));
    }

    [Fact]
    public void An_executable_that_is_already_in_the_library_keeps_the_cover_it_has()
    {
        var first = Path.Combine(_elsewhere, "first.png");
        var second = Path.Combine(_elsewhere, "second.png");
        File.WriteAllBytes(first, Png(60, 90, red: 200));
        File.WriteAllBytes(second, Png(60, 90, green: 200));
        var executable = Path.Combine(_elsewhere, "hollow.exe");
        using var library = Library.Open(_dataFolder);
        var game = library.AddManualGame(executable, "Hollow", first).Game!;

        Assert.Equal(ManualGameFailure.AlreadyInLibrary, library.AddManualGame(executable, "Hollow again", second).Failure);

        Assert.Equal(game, library.GetGames().Single());
        Assert.Equal(File.ReadAllBytes(first), File.ReadAllBytes(game.Cover!));
        Assert.Equal([game.Cover!], Directory.GetFiles(Path.GetDirectoryName(game.Cover!)!));
    }

    // An executable whose icon has these pictures, written into it by Windows as the tools that build games do.
    // Icon pictures are square; one of 256 pixels is recorded as 0, since a byte holds no more.
    string ExecutableWithIcon(params byte[][] pictures) => ExecutableWithIcon(pictures.Length, pictures);

    string ExecutableWithIcon(int announced, params byte[][] pictures) =>
        WriteExecutableWithIcon(Path.Combine(_elsewhere, "hollow.exe"), announced, pictures);

    internal static string WriteExecutableWithIcon(string executable, params byte[][] pictures) =>
        WriteExecutableWithIcon(executable, pictures.Length, pictures);

    static string WriteExecutableWithIcon(string executable, int announced, params byte[][] pictures)
    {
        File.Copy(typeof(CoverTests).Assembly.Location, executable); // a real executable file with no icon in it
        var update = BeginUpdateResource(executable, false);
        Assert.NotEqual(0, update);
        List<byte> icon = [0, 0, 1, 0, (byte)announced, 0];
        for (var id = 1; id <= pictures.Length; id++)
        {
            var picture = pictures[id - 1];
            var side = picture[19]; // the low byte of a PNG's width
            Assert.True(UpdateResource(update, 3 /* a picture of an icon */, id, 0, picture, picture.Length));
            icon.AddRange([side, side, 0, 0, 1, 0, 32, 0, .. BitConverter.GetBytes(picture.Length), (byte)id, 0]);
        }
        Assert.True(UpdateResource(update, 14 /* an icon: the list of its pictures */, 1, 0, icon.ToArray(), icon.Count));
        Assert.True(EndUpdateResource(update, false));
        return executable;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern nint BeginUpdateResource(string file, bool deleteExisting);

    [DllImport("kernel32.dll")]
    static extern bool UpdateResource(nint update, nint type, nint name, ushort language, byte[] data, int size);

    [DllImport("kernel32.dll")]
    static extern bool EndUpdateResource(nint update, bool discard);

    // A picture made here, in one colour: the bytes of a PNG file.
    internal static byte[] Png(int width, int height, byte red = 40, byte green = 90, byte blue = 160)
    {
        var lines = new MemoryStream();
        using (var packed = new ZLibStream(lines, CompressionLevel.Fastest, leaveOpen: true))
        {
            for (var y = 0; y < height; y++)
            {
                packed.WriteByte(0); // this line is stored as it is
                for (var x = 0; x < width; x++) packed.Write([red, green, blue, 255]);
            }
        }

        var png = new MemoryStream();
        png.Write([0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A]);
        Chunk("IHDR", [.. BigEndian(width), .. BigEndian(height), 8, 6, 0, 0, 0]); // 8 bits each of red, green, blue, alpha
        Chunk("IDAT", lines.ToArray());
        Chunk("IEND", []);
        return png.ToArray();

        void Chunk(string type, byte[] data)
        {
            byte[] checkedPart = [.. Encoding.ASCII.GetBytes(type), .. data];
            var crc = uint.MaxValue;
            foreach (var b in checkedPart)
            {
                crc ^= b;
                for (var bit = 0; bit < 8; bit++) crc = (crc & 1) != 0 ? (crc >> 1) ^ 0xEDB88320 : crc >> 1;
            }
            png.Write(BigEndian(data.Length));
            png.Write(checkedPart);
            png.Write(BigEndian((int)~crc));
        }

        static byte[] BigEndian(int value) => [(byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8), (byte)value];
    }
}
