using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;

namespace GameLauncher.Core;

/// <summary>How the library starts and watches processes. Tests substitute it.</summary>
public interface IProcessAdapter
{
    /// <summary>
    /// Starts <paramref name="executable"/> in <paramref name="workingFolder"/>, with <paramref name="arguments"/>
    /// as the rest of its command line, unchanged. The returned task completes when the process exits.
    /// </summary>
    /// <exception cref="Win32Exception">Windows could not start the process.</exception>
    Task Start(string executable, string arguments, string workingFolder);

    /// <summary>Hands a protocol link, such as Steam's "run this game", to the program registered for it.</summary>
    /// <exception cref="Win32Exception">Windows could not open the link.</exception>
    void Open(string link);

    /// <summary>
    /// The full paths of the executables of the processes that are running now, one per process. A process that
    /// Windows does not let the launcher ask about is left out.
    /// </summary>
    IReadOnlyList<string> RunningExecutables();
}

sealed class WindowsProcesses : IProcessAdapter
{
    public Task Start(string executable, string arguments, string workingFolder)
    {
        // Through the shell, so that a game that needs elevation gets its consent prompt instead of failing. The
        // shell runs no command interpreter: the arguments reach the game's command line as they are, with nothing
        // expanded, split or quoted.
        var process = Process.Start(new ProcessStartInfo(executable, arguments)
        {
            WorkingDirectory = workingFolder,
            UseShellExecute = true,
        });
        return process is null ? Task.CompletedTask : WaitForExit(process);

        static async Task WaitForExit(Process process)
        {
            using (process) await process.WaitForExitAsync().ConfigureAwait(false);
        }
    }

    public void Open(string link) => Process.Start(new ProcessStartInfo(link) { UseShellExecute = true })?.Dispose();

    public IReadOnlyList<string> RunningExecutables()
    {
        var paths = new List<string>();
        var path = new char[short.MaxValue]; // the longest path Windows has
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            // Asked with the least access there is. Windows grants it for elevated processes too, which a game
            // or its anti-cheat may be; Process.MainModule asks for more and is refused there.
            using (var handle = OpenProcess(QueryLimitedInformation, false, process.Id))
            {
                var length = path.Length;
                if (!handle.IsInvalid && QueryFullProcessImageName(handle, 0, path, ref length))
                    paths.Add(new string(path, 0, length));
            }
        }
        return paths;
    }

    const int QueryLimitedInformation = 0x1000;

    [DllImport("kernel32.dll")]
    static extern SafeProcessHandle OpenProcess(int access, bool inheritHandle, int processId);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    static extern bool QueryFullProcessImageName(SafeProcessHandle process, int flags, [Out] char[] path, ref int length);
}
