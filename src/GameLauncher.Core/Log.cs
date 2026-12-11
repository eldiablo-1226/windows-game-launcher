using System.Globalization;

namespace GameLauncher.Core;

/// <summary>
/// The launcher's plain-text log files, all in one folder: one per day and one per crash. Only the newest
/// <see cref="Library.LogFilesKept"/> are kept. Nothing written here leaves the machine.
/// </summary>
static class Log
{
    static readonly Lock Gate = new(); // lines arrive from the interface thread, timers and process exits

    /// <summary>Adds a line to the log of the day.</summary>
    public static void Line(string folder, DateTimeOffset now, string message) =>
        Append(folder, $"{Stamp(now, "yyyy-MM-dd")}.log", $"{Stamp(now, "HH:mm:ss")} {message}");

    /// <summary>Writes an unhandled exception to a log of its own.</summary>
    public static void Crash(string folder, DateTimeOffset now, Exception exception) =>
        Append(folder, $"{Stamp(now, "yyyy-MM-dd HH-mm-ss")} crash.log", exception.ToString());

    // Whatever the calendar of the system: file names start with their date, so name order is age order.
    static string Stamp(DateTimeOffset time, string format) => time.ToString(format, CultureInfo.InvariantCulture);

    static void Append(string folder, string file, string text)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(folder);
                File.AppendAllText(Path.Combine(folder, file), text + Environment.NewLine);
                // ponytail: bounded in number of files, not in size. The launcher writes a few lines per run.
                var logs = Directory.GetFiles(folder, "*.log").Order(StringComparer.Ordinal);
                foreach (var old in logs.SkipLast(Library.LogFilesKept)) File.Delete(old);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // A log that cannot be written is never a reason for the launcher to fail.
            }
        }
    }
}
