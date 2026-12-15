// The seed tool: gives a data folder that seed.ps1 made a library whose Steam is the made-up one in it, and four games
// added by hand; and that Steam its app cache, with the genres, developer and release date of each of its games.
// seed.ps1 runs it, after its refusals and the made-up Steam; on its own it is
//
//   dotnet run seed.cs -- <folder>
//
// It sends nothing anywhere and never asks the registry for Steam: the library is opened with the made-up Steam as
// the detected one, and the folder setting points to it before any refresh, so the launcher started on this folder
// reads that Steam alone. seeded.txt is written last: start.ps1 starts the launcher only on a folder that has it.
#:project ../../../src/GameLauncher.Core/GameLauncher.Core.csproj
#:property TargetFramework=net10.0-windows
#:property Platform=x64
// A file-based app is published ahead of time by default, which brings the AOT compiler's package and its warnings
// into a tool that is only ever run.
#:property PublishAot=false

using System.Text;
using GameLauncher.Core;

if (args.Length != 1)
{
    Console.Error.WriteLine("seed.cs: dotnet run seed.cs -- <folder>");
    return 2;
}

// The launcher's own check of a --data-folder: never its own folder, or one inside it.
var choice = Library.ChooseDataFolder(["--data-folder", args[0]]);
if (choice.Folder is not { } folder)
{
    Console.Error.WriteLine($"seed.cs refused: {choice.Refusal}: {args[0]}");
    return 1;
}
var steam = Path.Combine(folder, "steam");
if (!File.Exists(Path.Combine(steam, "steamapps", "libraryfolders.vdf")))
{
    Console.Error.WriteLine($"seed.cs refused: no made-up Steam in {folder}; seed.ps1 makes one first.");
    return 1;
}
if (File.Exists(Path.Combine(folder, "library.db")) || File.Exists(Path.Combine(folder, "seeded.txt")))
{
    Console.Error.WriteLine($"seed.cs refused: {folder} already has a library.");
    return 1;
}
WriteAppCache(Path.Combine(steam, "appcache", "appinfo.vdf"));

using (var library = Library.Open(folder, steamFolder: steam))
{
    library.SteamFolderOverride = steam;
    // Character Map is the only game agents may start. The others' executables do not exist: the broken one fails
    // to start, and DOOM and Portal are stand-ins named after public games, for the online sources to match.
    var games = Path.Combine(folder, "games");
    (string Executable, string Name)[] added =
    [
        (Path.Combine(Environment.SystemDirectory, "charmap.exe"), "Character Map (test)"),
        (Path.Combine(games, "Broken Game.exe"), "Broken Game (test)"),
        (Path.Combine(games, "DOOM.exe"), "DOOM"),
        (Path.Combine(games, "Portal.exe"), "Portal"),
    ];
    foreach (var (executable, name) in added)
    {
        if (library.AddManualGame(executable, name).Failure is { } failure)
        {
            Console.Error.WriteLine($"seed.cs: \"{name}\" was not added: {failure}");
            return 1;
        }
    }
}

File.WriteAllText(Path.Combine(folder, "seeded.txt"),
    $"Seeded by .scratch/external-sources/check/seed.ps1 on {DateTime.Now:yyyy-MM-dd HH:mm}: Steam is the made-up one " +
    $"in {steam}; four games added by hand. start.ps1 starts GameLauncher only on a folder with this file.{Environment.NewLine}");
Console.WriteLine($"seed.cs: {folder} seeded: Steam is {steam}; Character Map (test), Broken Game (test), DOOM and Portal added by hand.");
return 0;

// Steam's own file about its apps, in the layout that SteamTests.WriteAppCacheOf (tests/GameLauncher.Tests) explains:
// what the Steam store shows of the five public games, all of them Valve's. Portal 2 has no date there, as in a real
// file of Steam's.
static void WriteAppCache(string file)
{
    (int Id, int[] Genres, DateOnly? Released)[] apps =
    [
        (620, [1, 25], null), // Portal 2: action, adventure
        (220, [1], new(2004, 11, 16)), // Half-Life 2
        (570, [1, 2, 37], new(2013, 7, 9)), // Dota 2: action, strategy, free to play
        (730, [1, 37], new(2012, 8, 21)), // Counter-Strike 2
        (440, [1, 37], new(2007, 10, 10)), // Team Fortress 2
    ];
    var keys = new List<string>();
    byte[] entries =
    [
        .. apps.SelectMany(app =>
        {
            byte[] entry =
            [
                .. new byte[60],
                .. Block("appinfo", Block("common",
                    TextOf("type", "Game"),
                    Block("genres", [.. app.Genres.Select((genre, at) => NumberOf($"{at}", genre))]),
                    Block("associations", Block("0", TextOf("type", "developer"), TextOf("name", "Valve"))),
                    // At 18:00 in UTC it is the same day in Pacific time, which the store's dates are in.
                    app.Released is { } day
                        ? NumberOf("steam_release_date", (int)new DateTimeOffset(day, new(18, 0), TimeSpan.Zero).ToUnixTimeSeconds())
                        : [])),
                8,
            ];
            return (byte[])[.. Number(app.Id), .. Number(entry.Length), .. entry];
        }),
        .. Number(0), // no more apps
    ];
    File.WriteAllBytes(file,
    [
        .. Number(0x07564429), .. Number(1), .. BitConverter.GetBytes(16L + entries.Length),
        .. entries,
        .. Number(keys.Count), .. keys.SelectMany(Text),
    ]);

    byte[] Block(string key, params byte[][] values) => [0, .. Key(key), .. values.SelectMany(value => value), 8];
    byte[] TextOf(string key, string text) => [1, .. Key(key), .. Text(text)];
    byte[] NumberOf(string key, int number) => [2, .. Key(key), .. Number(number)];
    byte[] Key(string key)
    {
        if (!keys.Contains(key)) keys.Add(key);
        return Number(keys.IndexOf(key));
    }
    static byte[] Text(string text) => Encoding.UTF8.GetBytes(text + "\0");
    static byte[] Number(int number) => BitConverter.GetBytes(number);
}
