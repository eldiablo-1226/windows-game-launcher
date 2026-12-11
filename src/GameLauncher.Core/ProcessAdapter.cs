using System.ComponentModel;
using System.Diagnostics;

namespace GameLauncher.Core;

/// <summary>How the library starts and watches processes. Tests substitute it.</summary>
public interface IProcessAdapter
{
    /// <summary>
    /// Starts <paramref name="executable"/> in <paramref name="workingFolder"/>. The returned task completes when
    /// the process exits.
    /// </summary>
    /// <exception cref="Win32Exception">Windows could not start the process.</exception>
    Task Start(string executable, string workingFolder);
}

sealed class WindowsProcesses : IProcessAdapter
{
    public Task Start(string executable, string workingFolder)
    {
        // Through the shell, so that a game that needs elevation gets its consent prompt instead of failing.
        var process = Process.Start(new ProcessStartInfo(executable)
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
}
