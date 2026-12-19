using System.Text;
using GameLauncher.Core;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Time.Testing;

namespace GameLauncher.Tests;

// The hours Steam had recorded for a game, taken once as its starting value. Steam is a made-up folder tree, as in
// SteamTests, with made-up accounts: what each one played is in "userdata\<account id>\config\localconfig.vdf",
// and "config\loginusers.vdf" lists who signed in on the machine and when.
public sealed class ImportTests : IDisposable
{
    const int Lantern = 990000010, Paper = 990000020, Quiet = 990000030, Fourth = 990000040;

    // Made-up 64-bit Steam ids. The low 32 bits are the account id that names the account's folder: 990000001, 990000002.
    const long Ada = 76561198950265729, Bo = 76561198950265730;

    static readonly Dictionary<int, string> Names = new()
    {
        [Lantern] = "Lantern Tides", [Paper] = "Paper Comet", [Quiet] = "Quiet Orbit", [Fourth] = "Fourth Light",
    };

    readonly string _root = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    readonly SessionTests.FakeProcesses _processes = new();
    readonly FakeTimeProvider _time = new();
    readonly List<Library> _opened = [];
    readonly Dictionary<long, long> _signedIn = []; // account, and when it last signed in (Unix seconds)
    Library _library;

    public ImportTests()
    {
        SteamTests.WriteLibraryFoldersOf(Steam, Steam);
        _library = Open();
    }

    string Steam => Path.Combine(_root, "Steam");

    string DataFolder => Path.Combine(_root, "data");

    DateTimeOffset Now => _time.GetUtcNow();

    public void Dispose()
    {
        foreach (var library in _opened) library.Dispose();
        Directory.Delete(_root, recursive: true);
    }

    // The network never answers: no test here is about covers.
    Library Open()
    {
        var library = Library.Open(DataFolder, _processes, _time, Steam, _ => new TaskCompletionSource<byte[]>().Task);
        _opened.Add(library);
        return library;
    }

    void Reopen()
    {
        _library.Dispose();
        _library = Open();
    }

    async Task Refresh() => Assert.Null(Assert.Single(await _library.Refresh()).Failure);

    // The games installed in Steam now, found by a refresh.
    async Task Discover(params int[] games)
    {
        foreach (var id in games) SteamTests.WriteManifest(Steam, id, Names[id]);
        await Refresh();
    }

    // The library's current record of a game, installed or not.
    Game The(int id) => _library.GetGames(includeNotInstalled: true).Single(game => game.Name == Names[id]);

    IEnumerable<string> Order(SortOrder sort, View view = View.All) =>
        _library.GetGames(sort: sort, view: view).Select(game => game.Name);

    // One session launched from the launcher: Steam starts the game at once and it runs so many minutes.
    void Play(int id, int minutes)
    {
        Assert.Null(_library.Launch(The(id)));
        _processes.Running.Add(Path.Combine(Steam, "steamapps", "common", $"app{id}", "game.exe"));
        Pass(TimeSpan.FromMinutes(minutes));
        _processes.Running.Clear();
        Pass(TimeSpan.FromMinutes(1));
    }

    // Second by second: the launcher looks at the running processes every few seconds.
    void Pass(TimeSpan time)
    {
        for (var second = 0; second < time.TotalSeconds; second++) _time.Advance(TimeSpan.FromSeconds(1));
    }

    // Where Steam keeps what an account played.
    string RecordOf(long account) =>
        Path.Combine(Steam, "userdata", (account & 0xFFFFFFFF).ToString(), "config", "localconfig.vdf");

    // An account that signed in to Steam here at `signedIn`, and what Steam recorded as played by it: per app the
    // minutes and the time it was last played, each written only when given. The rest of the file is there as Steam
    // has it, friends included, for the launcher to walk past.
    void WriteUser(long account, long signedIn, params (int App, uint? Minutes, DateTimeOffset? LastPlayed)[] apps)
    {
        _signedIn[account] = signedIn;
        WriteFile(Path.Combine(Steam, "config", "loginusers.vdf"), $$"""
            "users"
            {
            {{string.Join("\n", _signedIn.Select(user => $$"""
                "{{user.Key}}"
                {
                	"AccountName"		"madeup{{user.Key % 1000}}"
                	"PersonaName"		"Made-up player {{user.Key % 1000}}"
                	"RememberPassword"		"1"
                	"WantsOfflineMode"		"0"
                	"SkipOfflineModeWarning"		"0"
                	"AutoLogin"		"0"
                	"timestamp"		"{{user.Value}}"
                }
                """))}}
            }
            """);

        var records = apps.Select(app =>
        {
            var lines = new StringBuilder();
            if (app.LastPlayed is { } last) lines.Append($"\"LastPlayed\"\t\t\"{last.ToUnixTimeSeconds()}\"\n");
            if (app.Minutes is { } minutes) lines.Append($"\"Playtime\"\t\t\"{minutes}\"\n\"Playtime2wks\"\t\t\"0\"\n");
            return $"\"{app.App}\"\n{{\n{lines}\"cloud\"\n{{\n\"last_sync_state\"\t\t\"synchronized\"\n}}\n}}";
        });
        WriteFile(RecordOf(account), $$"""
            "UserLocalConfigStore"
            {
            	"Software"
            	{
            		"Valve"
            		{
            			"Steam"
            			{
            				"SmallMode"		"0"
            				"Apps"
            				{
            {{string.Join("\n", records)}}
            				}
            			}
            		}
            	}
            	"friends"
            	{
            		"990000077"
            		{
            			"name"		"Made-up friend"
            		}
            	}
            }
            """);
    }

    static void WriteFile(string file, string text)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        File.WriteAllText(file, text);
    }

    // The log so far. The library may be writing a line at this very moment.
    string Log()
    {
        var file = Assert.Single(Directory.GetFiles(_library.LogFolder));
        using var reader = new StreamReader(new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite));
        return reader.ReadToEnd();
    }

    // --- The acceptance criteria.

    [Fact]
    public async Task A_newly_discovered_Steam_game_with_120_recorded_minutes_shows_120_minutes_played()
    {
        WriteUser(Ada, 1, (Lantern, 120, null));

        await Discover(Lantern);

        Assert.Equal(TimeSpan.FromMinutes(120), The(Lantern).TimePlayed);
        Reopen();
        Assert.Equal(TimeSpan.FromMinutes(120), The(Lantern).TimePlayed);
    }

    [Fact]
    public async Task After_a_30_minute_session_it_shows_150_minutes()
    {
        WriteUser(Ada, 1, (Lantern, 120, null));
        await Discover(Lantern);

        Play(Lantern, 30);

        Assert.Equal(TimeSpan.FromMinutes(150), The(Lantern).TimePlayed);
    }

    [Fact]
    public async Task A_later_refresh_in_which_Steam_reports_500_minutes_leaves_the_baseline_at_120()
    {
        WriteUser(Ada, 1, (Lantern, 120, null));
        await Discover(Lantern);

        WriteUser(Ada, 1, (Lantern, 500, null));
        await Refresh();
        Reopen();
        await Refresh();

        Assert.Equal(TimeSpan.FromMinutes(120), The(Lantern).TimePlayed);
    }

    [Fact]
    public async Task A_game_with_no_sessions_reports_the_imported_last_played_time()
    {
        var lastPlayed = new DateTimeOffset(1999, 12, 24, 18, 30, 0, TimeSpan.Zero);
        WriteUser(Ada, 1, (Lantern, 120, lastPlayed));

        await Discover(Lantern);

        Assert.Equal(lastPlayed, The(Lantern).LastPlayed);
        // A session started here is later, and is last played from then on.
        var launched = Now;
        Play(Lantern, 10);
        Assert.InRange(The(Lantern).LastPlayed!.Value, launched, launched + TimeSpan.FromSeconds(5));
    }

    // --- Games the library had before.

    [Fact]
    public async Task A_Steam_game_found_by_an_older_launcher_gets_its_import_at_the_first_refresh_after_the_upgrade_and_never_again()
    {
        // As the launcher before this one left the library: Lantern Tides played here for 20 minutes, Paper Comet
        // uninstalled since, schema version 7 and nothing imported.
        await Discover(Lantern, Paper);
        Play(Lantern, 20);
        SteamTests.Uninstall(Steam, Paper);
        await Refresh();
        _library.Dispose();
        Sql("""
            DROP TABLE game_genres;
            DROP TABLE genres;
            DROP TABLE steam_descriptions;
            DROP TABLE online;
            ALTER TABLE games DROP COLUMN cover_from_sgdb;
            ALTER TABLE games DROP COLUMN imported_time;
            ALTER TABLE games DROP COLUMN imported_last_played;
            PRAGMA user_version = 7
            """);
        // Steam's record, written after that session, which it holds too.
        var lastPlayed = new DateTimeOffset(1999, 11, 5, 21, 0, 0, TimeSpan.Zero);
        WriteUser(Ada, 1, (Lantern, 320, null), (Paper, 45, lastPlayed));
        _library = Open();
        Assert.Equal(TimeSpan.FromMinutes(20), The(Lantern).TimePlayed); // nothing is imported before a refresh
        var changes = 0;
        _library.Changed += () => changes++;

        await Refresh();

        // 300 minutes imported and the 20 counted once, as a session; the game that is not installed gets its too.
        Assert.Equal(TimeSpan.FromMinutes(320), The(Lantern).TimePlayed);
        Assert.Equal(TimeSpan.FromMinutes(45), The(Paper).TimePlayed);
        Assert.Equal(lastPlayed, The(Paper).LastPlayed);
        Assert.False(The(Paper).Installed);
        Assert.Equal(1, changes);

        // Never again, whatever Steam says later.
        WriteUser(Ada, 1, (Lantern, 900, Now), (Paper, 900, Now));
        await Refresh();
        Reopen();
        await Refresh();
        Assert.Equal(TimeSpan.FromMinutes(320), The(Lantern).TimePlayed);
        Assert.Equal(TimeSpan.FromMinutes(45), The(Paper).TimePlayed);
        Assert.Equal(lastPlayed, The(Paper).LastPlayed);
    }

    [Fact]
    public async Task Time_played_here_that_Steam_has_already_counted_is_not_counted_twice_and_time_it_has_not_written_down_yet_is_kept()
    {
        await Discover(Lantern); // no account has signed in yet: nothing to import
        Play(Lantern, 30);
        var written = Now;
        Pass(TimeSpan.FromHours(1));
        Play(Lantern, 20);
        // Steam last wrote its record between the two sessions: its 200 minutes hold the first and not the second.
        WriteUser(Ada, 1, (Lantern, 200, null));
        File.SetLastWriteTimeUtc(RecordOf(Ada), written.UtcDateTime);

        await Refresh();

        Assert.Equal(TimeSpan.FromMinutes(200 + 20), The(Lantern).TimePlayed);
    }

    [Fact]
    public async Task Steam_recording_less_than_was_played_here_imports_nothing_and_takes_nothing_away()
    {
        await Discover(Lantern);
        Play(Lantern, 30);
        WriteUser(Ada, 1, (Lantern, 10, null));

        await Refresh();

        Assert.Equal(TimeSpan.FromMinutes(30), The(Lantern).TimePlayed);
    }

    [Fact]
    public async Task Steam_s_last_played_time_counts_when_it_is_later_than_the_last_session_here()
    {
        await Discover(Lantern);
        Play(Lantern, 30);
        Pass(TimeSpan.FromDays(2));
        var playedInSteam = Now; // started from Steam itself, which the launcher does not see
        WriteUser(Ada, 1, (Lantern, 90, playedInSteam));

        await Refresh();

        Assert.Equal(playedInSteam, The(Lantern).LastPlayed);
        // How long it was played there, nobody knows here.
        Assert.Null(_library.GetHistory(The(Lantern), DayOfWeek.Monday).LastSession);
    }

    // --- What Steam has, or has not, recorded.

    [Fact]
    public async Task A_game_Steam_has_no_record_of_starts_from_nothing_for_good()
    {
        WriteUser(Ada, 1, (Paper, 45, null)); // a record, of another game

        await Discover(Lantern);
        WriteUser(Ada, 1, (Paper, 45, null), (Lantern, 300, Now));
        await Refresh();

        Assert.Equal(TimeSpan.Zero, The(Lantern).TimePlayed);
        Assert.Null(The(Lantern).LastPlayed);
    }

    [Theory]
    [InlineData(null)] // played, but not for a whole minute: Steam writes when and not how long
    [InlineData(0u)]
    public async Task A_record_without_minutes_imports_its_last_played_time_and_starts_from_nothing_for_good(uint? minutes)
    {
        var lastPlayed = new DateTimeOffset(1999, 12, 30, 12, 0, 0, TimeSpan.Zero);
        WriteUser(Ada, 1, (Lantern, minutes, lastPlayed));

        await Discover(Lantern);
        WriteUser(Ada, 1, (Lantern, 300, Now));
        await Refresh();

        Assert.Equal(TimeSpan.Zero, The(Lantern).TimePlayed);
        Assert.Equal(lastPlayed, The(Lantern).LastPlayed);
        Assert.Equal(["Lantern Tides"], Order(SortOrder.Name, View.Recent));
    }

    [Theory]
    [InlineData("no account file")]
    [InlineData("account file cut off")]
    [InlineData("no account has signed in")]
    [InlineData("no record of the account")]
    [InlineData("record cut off")]
    [InlineData("record without its apps")]
    [InlineData("minutes that are not a number")]
    public async Task A_record_that_cannot_be_read_imports_nothing_and_the_next_readable_one_is_imported(string damage)
    {
        WriteUser(Ada, 1, (Lantern, 120, null));
        var accounts = Path.Combine(Steam, "config", "loginusers.vdf");
        var record = RecordOf(Ada);
        switch (damage)
        {
            case "no account file": File.Delete(accounts); break;
            case "account file cut off": File.WriteAllText(accounts, File.ReadAllText(accounts)[..60]); break;
            case "no account has signed in": File.WriteAllText(accounts, "\"users\"\n{\n}\n"); break;
            case "no record of the account": File.Delete(record); break;
            case "record cut off": File.WriteAllText(record, File.ReadAllText(record)[..200]); break;
            case "record without its apps": File.WriteAllText(record, File.ReadAllText(record).Replace("\"Apps\"", "\"Other\"")); break;
            case "minutes that are not a number": File.WriteAllText(record, File.ReadAllText(record).Replace("\"120\"", "\"12O\"")); break;
        }

        // The games are found all the same, and nothing is decided for them.
        await Discover(Lantern);
        Assert.Equal(TimeSpan.Zero, The(Lantern).TimePlayed);
        Assert.Contains("Steam's record of play time could not be read", Log());

        WriteUser(Ada, 1, (Lantern, 120, null));
        await Refresh();
        Assert.Equal(TimeSpan.FromMinutes(120), The(Lantern).TimePlayed);
    }

    // --- Accounts.

    [Fact]
    public async Task The_account_that_signed_in_last_is_read_and_a_later_switch_of_account_changes_no_import()
    {
        WriteUser(Ada, 1_700_000_000, (Lantern, 999, null));
        WriteUser(Bo, 1_700_000_500, (Lantern, 120, null));

        await Discover(Lantern);
        Assert.Equal(TimeSpan.FromMinutes(120), The(Lantern).TimePlayed);

        // Ada signs in again. Her record goes for the games new to the library, and for no other.
        WriteUser(Ada, 1_700_001_000, (Lantern, 777, null), (Paper, 45, null));
        await Discover(Paper);
        Assert.Equal(TimeSpan.FromMinutes(120), The(Lantern).TimePlayed);
        Assert.Equal(TimeSpan.FromMinutes(45), The(Paper).TimePlayed);
    }

    [Fact]
    public async Task A_game_uninstalled_and_installed_again_keeps_its_import()
    {
        var lastPlayed = new DateTimeOffset(1999, 12, 24, 18, 30, 0, TimeSpan.Zero);
        WriteUser(Ada, 1, (Lantern, 120, lastPlayed));
        await Discover(Lantern);

        SteamTests.Uninstall(Steam, Lantern);
        WriteUser(Ada, 1, (Lantern, 500, Now));
        await Refresh();
        Assert.False(The(Lantern).Installed);
        Assert.Equal(TimeSpan.FromMinutes(120), The(Lantern).TimePlayed);
        await Discover(Lantern);

        Assert.True(The(Lantern).Installed);
        Assert.Equal(TimeSpan.FromMinutes(120), The(Lantern).TimePlayed);
        Assert.Equal(lastPlayed, The(Lantern).LastPlayed);
    }

    // --- How the imported values show.

    [Fact]
    public async Task Imported_time_and_last_played_count_in_the_sort_orders_and_the_recent_view()
    {
        // Lantern Tides: 300 minutes in Steam, a week ago. Paper Comet: no record in Steam, an hour played here.
        // Quiet Orbit: never played anywhere.
        WriteUser(Ada, 1, (Lantern, 300, Now - TimeSpan.FromDays(7)));
        await Discover(Lantern, Paper, Quiet);
        Play(Paper, 60);

        Assert.Equal(["Lantern Tides", "Paper Comet", "Quiet Orbit"], Order(SortOrder.TimePlayed));
        Assert.Equal(["Paper Comet", "Lantern Tides", "Quiet Orbit"], Order(SortOrder.LastPlayed));
        Assert.Equal(["Paper Comet", "Lantern Tides"], Order(SortOrder.Name, View.Recent));
    }

    [Fact]
    public async Task Thousands_of_hours_are_imported_to_the_minute()
    {
        WriteUser(Ada, 1, (Lantern, 740_759, null)); // 12,345 hours and 59 minutes

        await Discover(Lantern);

        Assert.Equal(TimeSpan.FromHours(12_345) + TimeSpan.FromMinutes(59), The(Lantern).TimePlayed);
    }

    [Fact]
    public async Task The_log_counts_the_imports_and_names_no_game_and_no_account()
    {
        WriteUser(Ada, 1, (Lantern, 120, Now), (Paper, null, Now));
        await Discover(Lantern, Paper, Quiet);
        File.Delete(RecordOf(Ada)); // the next import cannot be read: the line says why, without the file's path
        await Discover(Fourth);

        var log = Log();
        Assert.Contains("Play time imported for 3 game(s), 2 of them with a record in Steam.", log);
        Assert.Contains("Steam's record of play time could not be read", log);
        string[] secrets =
        [
            "Lantern Tides", "Paper Comet", "Quiet Orbit", "Fourth Light", "990000010", "990000020", "990000030", "990000040",
            "990000001", Ada.ToString(), "madeup", "Made-up player", "Made-up friend", "userdata",
        ];
        foreach (var secret in secrets) Assert.DoesNotContain(secret, log);
    }

    // Changes the library file as no current build can, while it is closed.
    void Sql(string sql)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder
        {
            DataSource = Path.Combine(DataFolder, "library.db"), Pooling = false,
        }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }
}
