using GameLauncher.Core;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

public sealed class DiagnosticsTests : IDisposable
{
    readonly string _dataFolder = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;

    public void Dispose() => Directory.Delete(_dataFolder, recursive: true);

    [Fact]
    public void Log_files_never_exceed_the_retention_limit()
    {
        var time = new FakeTimeProvider(new DateTimeOffset(2026, 1, 1, 12, 0, 0, TimeSpan.Zero));
        var days = 3 * Library.LogFilesKept;
        var logFolder = "";

        for (var day = 1; day <= days; day++)
        {
            // A bad day in the launcher's life: it starts, which goes to the log of that day, and then it crashes,
            // which gets a log of its own.
            using (var library = Library.Open(_dataFolder, time: time)) logFolder = library.LogFolder;
            Library.RecordCrash(_dataFolder, new InvalidOperationException($"crash of day {day}."), time);

            Assert.InRange(Directory.GetFiles(logFolder).Length, 1, Library.LogFilesKept);
            time.Advance(TimeSpan.FromDays(1));
        }

        // The limit is reached, and it is the newest files that are kept.
        var logs = Directory.GetFiles(logFolder).Select(File.ReadAllText).ToList();
        Assert.Equal(Library.LogFilesKept, logs.Count);
        Assert.Contains(logs, log => log.Contains($"crash of day {days}."));
        Assert.DoesNotContain(logs, log => log.Contains("crash of day 1."));
    }

    [Fact]
    public void A_recorded_crash_is_reported_by_the_next_open_and_not_by_the_one_after()
    {
        using (var before = Library.Open(_dataFolder)) Assert.False(before.PreviousRunCrashed);

        Library.RecordCrash(_dataFolder, new InvalidOperationException("the tile fell off"));

        using (var next = Library.Open(_dataFolder))
        {
            Assert.True(next.PreviousRunCrashed);
            Assert.Contains(Directory.GetFiles(next.LogFolder), log => File.ReadAllText(log).Contains("the tile fell off"));
        }
        using (var after = Library.Open(_dataFolder)) Assert.False(after.PreviousRunCrashed);
    }

    [Fact]
    public void A_crash_before_the_library_ever_existed_is_reported_by_its_first_open()
    {
        var neverOpened = Path.Combine(_dataFolder, "GameLauncher");

        Library.RecordCrash(neverOpened, new InvalidOperationException("crashed on the very first start"));

        using var library = Library.Open(neverOpened);
        Assert.True(library.PreviousRunCrashed);
    }
}
