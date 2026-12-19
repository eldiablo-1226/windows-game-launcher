using System.ComponentModel;
using GameLauncher.Core;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

public sealed class SessionTests : IDisposable
{
    readonly string _dataFolder = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly FakeProcesses _processes = new();
    readonly FakeTimeProvider _time = new();
    readonly List<Library> _opened = [];

    public void Dispose()
    {
        foreach (var library in _opened) library.Dispose();
        Directory.Delete(_dataFolder, recursive: true);
    }

    Library Open()
    {
        var library = Library.Open(_dataFolder, _processes, _time);
        _opened.Add(library);
        return library;
    }

    // Time passes in small steps, as it does for real. One large jump of the fake clock would run every timer that
    // came due with the clock already at the end of the jump.
    void Pass(TimeSpan time)
    {
        var step = TimeSpan.FromSeconds(30);
        for (; time > step; time -= step) _time.Advance(step);
        _time.Advance(time);
    }

    string ExecutableOf(string name) => Path.Combine(_dataFolder, name, name + ".exe");

    // A manual game whose executable exists on disk, as launching requires.
    Game Add(Library library, string name)
    {
        Directory.CreateDirectory(Path.Combine(_dataFolder, name));
        File.WriteAllText(ExecutableOf(name), "not a real executable");
        return library.AddManualGame(ExecutableOf(name), name).Game!;
    }

    [Fact]
    public void A_game_that_ran_for_90_minutes_has_90_minutes_played_and_was_last_played_when_it_was_launched()
    {
        var library = Open();
        var game = Add(library, "Hollow");
        var launchedAt = _time.GetUtcNow();

        Assert.Null(library.Launch(game));
        Pass(TimeSpan.FromMinutes(90));
        _processes.End(ExecutableOf("Hollow"));

        var played = library.GetGames().Single();
        Assert.Equal(TimeSpan.FromMinutes(90), played.TimePlayed);
        Assert.Equal(launchedAt, played.LastPlayed);

        library.Dispose();
        var afterRestart = Open().GetGames().Single();
        Assert.Equal(TimeSpan.FromMinutes(90), afterRestart.TimePlayed);
        Assert.Equal(launchedAt, afterRestart.LastPlayed);
    }

    [Fact]
    public void The_time_played_is_told_by_week_where_the_player_is_and_a_session_over_the_end_of_a_week_counts_in_both()
    {
        // In Tashkent it is the 6th of December 2026, a Sunday, an hour before midnight.
        _time.SetLocalTimeZone(TimeZoneInfo.CreateCustomTimeZone("ahead", TimeSpan.FromHours(5), null, null));
        _time.SetUtcNow(new(2026, 12, 6, 18, 0, 0, TimeSpan.Zero));
        var library = Open();
        var game = Add(library, "Hollow");
        Assert.Equal(Enumerable.Repeat(TimeSpan.Zero, 12), library.GetHistory(game, DayOfWeek.Monday).Weeks);

        library.Launch(game);
        Pass(TimeSpan.FromHours(3));
        _processes.End(ExecutableOf("Hollow"));
        _time.Advance(TimeSpan.FromDays(10)); // Thursday the 17th

        var weeks = library.GetHistory(game, DayOfWeek.Monday);
        Assert.Equal(new DateOnly(2026, 9, 28), weeks.Since);
        Assert.Equal(12, weeks.Weeks.Count);
        Assert.Equal([TimeSpan.Zero, TimeSpan.FromHours(1), TimeSpan.FromHours(2), TimeSpan.Zero], weeks.Weeks.TakeLast(4));

        // Where a week begins on Sunday.
        weeks = library.GetHistory(game, DayOfWeek.Sunday);
        Assert.Equal(new DateOnly(2026, 9, 27), weeks.Since);
        Assert.Equal([TimeSpan.Zero, TimeSpan.FromHours(3), TimeSpan.Zero], weeks.Weeks.TakeLast(3));
    }

    [Fact]
    public void How_long_the_last_session_was_is_told_once_it_is_over()
    {
        var library = Open();
        Add(library, "Hollow");
        Assert.Null(LastSession()); // never played

        Play(TimeSpan.FromMinutes(90));
        Play(TimeSpan.FromMinutes(20));
        Assert.Equal(TimeSpan.FromMinutes(20), LastSession());

        library.Launch(library.GetGames().Single());
        Pass(TimeSpan.FromMinutes(5));
        Assert.Null(LastSession());

        void Play(TimeSpan time)
        {
            library.Launch(library.GetGames().Single());
            Pass(time);
            _processes.End(ExecutableOf("Hollow"));
        }

        TimeSpan? LastSession() => library.GetHistory(library.GetGames().Single(), DayOfWeek.Monday).LastSession;
    }

    [Fact]
    public void A_session_cut_short_by_a_crash_is_closed_at_its_last_recorded_minute_on_the_next_open()
    {
        var crashed = Open();
        crashed.Launch(Add(crashed, "Hollow"));
        Pass(new TimeSpan(0, 5, 30));

        var reopened = Open(); // the first library was never closed, as after a crash

        Assert.Equal(TimeSpan.FromMinutes(5), reopened.GetGames().Single().TimePlayed);

        // Closed for good: the crashed library is still ticking in this test, and no longer moves the session.
        Pass(TimeSpan.FromMinutes(3));
        Assert.Equal(TimeSpan.FromMinutes(5), reopened.GetGames().Single().TimePlayed);
    }

    [Fact]
    public void Two_games_running_at_once_are_tracked_independently()
    {
        var library = Open();
        var hollow = Add(library, "Hollow");
        var celeste = Add(library, "Celeste");

        library.Launch(hollow);
        Pass(TimeSpan.FromMinutes(10));
        var celesteLaunchedAt = _time.GetUtcNow();
        library.Launch(celeste);
        Pass(TimeSpan.FromMinutes(20));
        _processes.End(ExecutableOf("Hollow"));
        Pass(TimeSpan.FromMinutes(5));
        _processes.End(ExecutableOf("Celeste"));

        var games = library.GetGames().ToDictionary(g => g.Name);
        Assert.Equal(TimeSpan.FromMinutes(30), games["Hollow"].TimePlayed);
        Assert.Equal(TimeSpan.FromMinutes(25), games["Celeste"].TimePlayed);
        Assert.Equal(celesteLaunchedAt, games["Celeste"].LastPlayed);
    }

    // Its tile and its page say so: after Play the launcher is out of the way, and may be looked at meanwhile.
    [Fact]
    public void A_game_is_running_from_its_launch_until_it_exits()
    {
        var library = Open();
        var game = Add(library, "Hollow");
        Add(library, "Celeste");
        Assert.All(library.GetGames(), each => Assert.Equal(RunState.NotRunning, each.RunState));

        library.Launch(game);
        Pass(TimeSpan.FromMinutes(10));
        Assert.Equal([("Celeste", RunState.NotRunning), ("Hollow", RunState.Running)], States(library));

        _processes.End(ExecutableOf("Hollow"));
        Assert.Equal([("Celeste", RunState.NotRunning), ("Hollow", RunState.NotRunning)], States(library));

        static IEnumerable<(string, RunState)> States(Library library) =>
            library.GetGames().Select(each => (each.Name, each.RunState));
    }

    [Fact]
    public void Launching_a_game_that_is_already_running_is_refused_and_records_no_second_session()
    {
        var library = Open();
        var game = Add(library, "Hollow");
        var launchedAt = _time.GetUtcNow();

        Assert.Null(library.Launch(game));
        Pass(TimeSpan.FromMinutes(10));
        Assert.Equal(LaunchFailure.AlreadyRunning, library.Launch(game));
        Pass(TimeSpan.FromMinutes(20));
        _processes.End(ExecutableOf("Hollow"));

        Assert.Single(_processes.Started);
        var played = library.GetGames().Single();
        Assert.Equal(TimeSpan.FromMinutes(30), played.TimePlayed); // a second session would have added 20 more
        Assert.Equal(launchedAt, played.LastPlayed);

        // Once it has exited, it can be launched again.
        Assert.Null(library.Launch(game));
    }

    [Fact]
    public void Launching_a_game_whose_executable_is_gone_returns_a_failure_reason_and_records_nothing()
    {
        var library = Open();
        var game = Add(library, "Hollow");
        File.Delete(ExecutableOf("Hollow"));

        Assert.Equal(LaunchFailure.ExecutableMissing, library.Launch(game));

        Assert.Empty(_processes.Started);
        AssertNeverPlayed(library);
    }

    [Fact]
    public void Launching_a_game_that_Windows_cannot_start_returns_a_failure_reason_and_records_nothing()
    {
        var library = Open();
        var game = Add(library, "Hollow");
        _processes.RefuseToStart = true;

        Assert.Equal(LaunchFailure.CouldNotStart, library.Launch(game));

        AssertNeverPlayed(library);
    }

    [Fact]
    public void A_game_is_started_in_the_folder_of_its_executable()
    {
        var library = Open();

        library.Launch(Add(library, "Hollow"));

        Assert.Equal([(ExecutableOf("Hollow"), "", Path.Combine(_dataFolder, "Hollow"))], _processes.Started);
    }

    [Fact]
    public void The_library_reports_a_change_when_a_session_ends()
    {
        var library = Open();
        var changes = 0;
        library.Changed += () => changes++;

        library.Launch(Add(library, "Hollow"));
        Pass(TimeSpan.FromMinutes(2));
        Assert.Equal(0, changes);
        _processes.End(ExecutableOf("Hollow"));

        Assert.Equal(1, changes);
    }

    void AssertNeverPlayed(Library library)
    {
        Pass(TimeSpan.FromMinutes(10));
        var game = library.GetGames().Single();
        Assert.Equal(TimeSpan.Zero, game.TimePlayed);
        Assert.Null(game.LastPlayed);
        Assert.Equal(RunState.NotRunning, game.RunState);
    }

    internal sealed class FakeProcesses : IProcessAdapter
    {
        readonly Dictionary<string, TaskCompletionSource> _running = [];

        public List<(string Executable, string Arguments, string WorkingFolder)> Started { get; } = [];
        public List<string> Opened { get; } = [];
        public bool RefuseToStart { get; set; }

        /// <summary>The executables of the processes a store started, for the launcher to find: the test's to fill.</summary>
        public List<string> Running { get; } = [];

        public Task Start(string executable, string arguments, string workingFolder)
        {
            if (RefuseToStart) throw new Win32Exception(193); // ERROR_BAD_EXE_FORMAT
            Started.Add((executable, arguments, workingFolder));
            return (_running[executable] = new()).Task;
        }

        public void Open(string link)
        {
            if (RefuseToStart) throw new Win32Exception(1155); // ERROR_NO_ASSOCIATION
            Opened.Add(link);
        }

        public IReadOnlyList<string> RunningExecutables() => [.. Running];

        public void End(string executable) => _running[executable].SetResult();
    }
}
