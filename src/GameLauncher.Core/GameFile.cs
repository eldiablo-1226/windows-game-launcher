using System.Runtime.InteropServices;
using System.Runtime.InteropServices.Marshalling;
using System.Text.RegularExpressions;

namespace GameLauncher.Core;

/// <summary>Why a file does not give a game to add.</summary>
public enum GameFileFailure
{
    /// <summary>Not an executable, nor a shortcut to one that is there.</summary>
    NotAProgram,

    /// <summary>A shortcut to a game of Steam, which comes into the library on its own.</summary>
    SteamGame,
}

/// <summary>
/// What a file of the player's says of a game to add by hand: an executable, or a shortcut to one, as on the desktop.
/// </summary>
/// <param name="WorkingFolder">Empty for the folder of the executable.</param>
public sealed partial record GameFile(string Executable, string Name, string Arguments = "", string WorkingFolder = "")
{
    /// <summary>Reads the file. Nothing is started, and no missing target is searched for. Touches the disk.</summary>
    public static (GameFile? File, GameFileFailure? Failure) Read(string path)
    {
        switch (Path.GetExtension(path).ToLowerInvariant())
        {
            case ".exe" when File.Exists(path):
                return (new(path, Library.SuggestName(path)), null);
            case ".url":
                return (null, LeadsToSteam(path) ? GameFileFailure.SteamGame : GameFileFailure.NotAProgram);
            case ".lnk":
                break;
            default:
                return (null, GameFileFailure.NotAProgram);
        }

        // ponytail: a shortcut made by Windows Installer ("advertised") names an icon in C:\Windows\Installer as its
        // target. Ask MsiGetShortcutTarget if a game ever comes with one.
        if (Shortcut(path) is not var (target, arguments, folder)
            || !Path.GetExtension(target).Equals(".exe", StringComparison.OrdinalIgnoreCase) || !File.Exists(target))
            return (null, GameFileFailure.NotAProgram);
        if (Path.GetFileName(target).Equals("steam.exe", StringComparison.OrdinalIgnoreCase)
            && arguments.Contains("-applaunch", StringComparison.OrdinalIgnoreCase))
            return (null, GameFileFailure.SteamGame);

        // A folder that is the executable's own, or is not there, is left to the launcher, which uses the executable's.
        folder = Environment.ExpandEnvironmentVariables(folder);
        if (!Path.IsPathFullyQualified(folder) || !Directory.Exists(folder)
            || Path.TrimEndingDirectorySeparator(folder).Equals(Path.GetDirectoryName(target), StringComparison.OrdinalIgnoreCase))
            folder = "";
        // A shortcut is mostly named as its game is; one that Windows named after the file says less than the file.
        var name = Path.GetFileNameWithoutExtension(path);
        return (new(target, NamedByWindows().IsMatch(name) ? Library.SuggestName(target) : name, arguments, folder), null);
    }

    // "hollow.exe - Shortcut", "hollow.exe — ярлык (2)"
    [GeneratedRegex(@"\s[-\u2013\u2014]\s(shortcut|\u044f\u0440\u043b\u044b\u043a)(\s*\(\d+\))?$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NamedByWindows();

    static bool LeadsToSteam(string path)
    {
        try
        {
            return File.ReadLines(path).Take(100).Any(line => line.StartsWith("URL=steam:", StringComparison.OrdinalIgnoreCase));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // What a .lnk file holds, read by Windows; null when it cannot be read.
    static unsafe (string Target, string Arguments, string Folder)? Shortcut(string path)
    {
        const int Longest = short.MaxValue; // the longest path, and the longest command line, Windows has
        if (CoCreateInstance(ShellLink, 0, 1 /* in this process */, typeof(IShellLink).GUID, out var link) < 0) return null;
        try
        {
            ((IPersistFile)link).Load(path, 0 /* to read */);
            var text = new char[Longest];
            fixed (char* buffer = text)
            {
                link.GetPath(buffer, Longest, 0, 0);
                var target = new string(buffer);
                buffer[0] = '\0';
                link.GetArguments(buffer, Longest);
                var arguments = new string(buffer);
                buffer[0] = '\0';
                link.GetWorkingDirectory(buffer, Longest);
                return (target, arguments, new string(buffer));
            }
        }
        catch (Exception e) when (e is COMException or IOException or UnauthorizedAccessException or ArgumentException)
        {
            return null; // not a shortcut, whatever its name says, or not to be opened
        }
    }

    static readonly Guid ShellLink = new("00021401-0000-0000-c000-000000000046");

    [LibraryImport("ole32.dll")]
    private static partial int CoCreateInstance(
        in Guid type, nint outer, int context, in Guid contract, out IShellLink instance);

    // Only what is called has its parameters; the others hold their place in the table.
    [GeneratedComInterface, Guid("000214f9-0000-0000-c000-000000000046")]
    internal unsafe partial interface IShellLink
    {
        void GetPath(char* path, int length, nint found, int flags);
        void GetIDList();
        void SetIDList();
        void GetDescription();
        void SetDescription();
        void GetWorkingDirectory(char* folder, int length);
        void SetWorkingDirectory();
        void GetArguments(char* arguments, int length);
    }

    [GeneratedComInterface, Guid("0000010b-0000-0000-c000-000000000046")]
    internal partial interface IPersistFile
    {
        void GetClassID();
        void IsDirty();
        void Load([MarshalAs(UnmanagedType.LPWStr)] string path, int mode);
    }
}
