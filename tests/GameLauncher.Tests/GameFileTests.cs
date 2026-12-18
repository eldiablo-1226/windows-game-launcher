using GameLauncher.Core;

namespace GameLauncher.Tests;

// The files a player drops on the launcher. The shortcuts are made by Windows itself, as the desktop's are.
public sealed class GameFileTests : IDisposable
{
    readonly string _root = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    string Write(string name, string text = "")
    {
        var path = Path.Combine(_root, name);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, text);
        return path;
    }

    string Shortcut(string name, string target, string arguments = "", string folder = "")
    {
        var (made, path) = (Path.Combine(_root, "made.lnk"), Path.Combine(_root, name));
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        var shortcut = shell.CreateShortcut(made);
        (shortcut.TargetPath, shortcut.Arguments, shortcut.WorkingDirectory) = (target, arguments, folder);
        shortcut.Save();
        File.Move(made, path); // the script host saves under no name outside the system's code page
        return path;
    }

    [Fact]
    public void An_executable_is_the_game_itself()
    {
        var game = Write(@"Hollow\hollow.EXE");

        Assert.Equal((new GameFile(game, "hollow"), null), GameFile.Read(game));
    }

    [Fact]
    public void A_shortcut_gives_its_program_its_own_name_its_arguments_and_its_folder()
    {
        var game = Write(@"Hollow\hollow.exe");
        var saves = Directory.CreateDirectory(Path.Combine(_root, "Saves")).FullName;

        Assert.Equal((new GameFile(game, "Hollow Knight", "-windowed \"a b\"", saves), null),
            GameFile.Read(Shortcut("Hollow Knight.lnk", game, "-windowed \"a b\"", saves)));
    }

    [Fact]
    public void A_shortcut_in_the_folder_of_its_program_or_in_one_that_is_gone_names_no_folder()
    {
        var game = Write(@"Hollow\hollow.exe");

        Assert.Equal("", GameFile.Read(Shortcut("A.lnk", game, folder: Path.GetDirectoryName(game) + "\\")).File!.WorkingFolder);
        Assert.Equal("", GameFile.Read(Shortcut("B.lnk", game, folder: Path.Combine(_root, "gone"))).File!.WorkingFolder);
    }

    [Theory]
    [InlineData("hollow.exe - Shortcut.lnk")]
    [InlineData("hollow.exe — ярлык.lnk")]
    [InlineData("hollow - Ярлык (2).lnk")]
    public void A_shortcut_named_by_Windows_takes_the_name_of_its_program(string name) =>
        Assert.Equal("hollow", GameFile.Read(Shortcut(name, Write(@"Hollow\hollow.exe"))).File!.Name);

    [Fact]
    public void A_shortcut_to_a_Steam_game_is_told_from_the_others()
    {
        Assert.Equal((null, GameFileFailure.SteamGame),
            GameFile.Read(Write("Portal.url", "[InternetShortcut]\r\nIconIndex=0\r\nURL=steam://rungameid/400\r\n")));
        Assert.Equal((null, GameFileFailure.SteamGame),
            GameFile.Read(Shortcut("Portal.lnk", Write(@"Steam\steam.exe"), "-applaunch 400")));
    }

    [Fact]
    public void What_leads_to_no_program_is_refused()
    {
        var gone = Write("gone.exe");
        var toGone = Shortcut("Gone.lnk", gone);
        File.Delete(gone);

        foreach (var path in new[]
        {
            gone, toGone, Write("notes.txt"), Directory.CreateDirectory(Path.Combine(_root, "folder")).FullName,
            Write("broken.lnk", "not a shortcut"), Path.Combine(_root, "none.lnk"), Path.Combine(_root, "none.url"),
            Shortcut("Notes.lnk", Write("more.txt")), Shortcut("Folder.lnk", _root),
            Write("site.url", "[InternetShortcut]\r\nURL=https://example.com/\r\n"),
        })
            Assert.Equal((null, GameFileFailure.NotAProgram), GameFile.Read(path));
    }
}
