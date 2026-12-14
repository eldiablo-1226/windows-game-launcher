// The seed tool: gives a data folder that seed.ps1 made a library whose Steam is the made-up one in it, and four games
// added by hand. seed.ps1 runs it, after its refusals and the made-up Steam; on its own it is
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
