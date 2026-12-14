using System.Text;
using GameLauncher.Core;
using Microsoft.Data.Sqlite;

namespace GameLauncher.Tests;

// The keys the player brings for the online sources, as the library keeps them: encrypted by Windows for the
// player's account, in rows of the settings table. Nothing here sends anything: checking a key is not this file's.
public sealed class KeyTests : IDisposable
{
    readonly string _dataFolder = Directory.CreateTempSubdirectory("GameLauncherTests").FullName;
    Library _library;

    // Made up, and different in every run, so that a match in a file can only be the key itself.
    readonly string _sgdbKey = $"sgdb{Guid.NewGuid():N}";
    readonly string _clientId = $"client{Guid.NewGuid():N}";
    readonly string _secret = $"secret{Guid.NewGuid():N}";

    public KeyTests() => _library = Library.Open(_dataFolder);

    public void Dispose()
    {
        _library.Dispose();
        Directory.Delete(_dataFolder, recursive: true);
    }

    string LibraryFile => Path.Combine(_dataFolder, "library.db");

    void Reopen()
    {
        _library.Dispose();
        _library = Library.Open(_dataFolder);
    }

    void SaveAllKeys()
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        _library.SetKey(OnlineKey.TwitchClientId, _clientId);
        _library.SetKey(OnlineKey.TwitchClientSecret, _secret);
    }

    // --- At rest.

    [Fact]
    public void Saved_keys_are_in_no_file_of_the_data_folder_in_UTF8_or_UTF16_while_the_library_is_open_or_after()
    {
        // What the library writes is found where it is: a name, in the database's own files. So the scan reads them.
        var marker = $"Marker {Guid.NewGuid():N}";
        _library.AddManualGame(@"C:\Games\Hollow\hollow.exe", marker);

        SaveAllKeys();

        Assert.Contains(FilesContaining(_dataFolder, marker), file => file.StartsWith("library.db", StringComparison.Ordinal));
        AssertNowhere();
        Reopen(); // the write-ahead log is folded into the database by then
        _library.Dispose();
        Assert.Contains(FilesContaining(_dataFolder, marker), file => file == "library.db");
        AssertNowhere();
        // What the log says instead.
        var log = string.Concat(Directory.GetFiles(Path.Combine(_dataFolder, "logs")).Select(File.ReadAllText));
        Assert.Contains("Setting: the SteamGridDB key was saved.", log);
        Assert.Contains("Setting: the Twitch Client ID was saved.", log);
        Assert.Contains("Setting: the Twitch Client Secret was saved.", log);

        void AssertNowhere()
        {
            Assert.Empty(FilesContaining(_dataFolder, _sgdbKey));
            Assert.Empty(FilesContaining(_dataFolder, _clientId));
            Assert.Empty(FilesContaining(_dataFolder, _secret));
        }
    }

    // --- DPAPI.

    [Theory]
    [InlineData("")]
    [InlineData("ключ-")] // not only ASCII
    public void A_saved_key_reads_back_as_it_was_typed_without_the_spaces_around_it_also_after_a_reopen(string prefix)
    {
        var key = prefix + _sgdbKey;

        _library.SetKey(OnlineKey.SteamGridDb, $"  {key}\t\r\n");

        Assert.Equal(key, _library.ReadKey(OnlineKey.SteamGridDb));
        Assert.True(_library.HasKey(OnlineKey.SteamGridDb));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));
        // What is stored is a blob of Windows', as base64, and not the key in any form.
        var stored = (string)Sql("SELECT value FROM settings WHERE key = 'sgdb_key'")!;
        Assert.DoesNotContain(key, stored);
        Assert.True(Convert.FromBase64String(stored).AsSpan().IndexOf(Encoding.UTF8.GetBytes(key)) < 0);
        Reopen();
        Assert.Equal(key, _library.ReadKey(OnlineKey.SteamGridDb));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));
    }

    [Theory]
    [InlineData("flipped")] // a byte of the blob changed: Windows' own check of it fails
    [InlineData("not base64")]
    [InlineData("empty")]
    [InlineData("cut short")]
    public void A_damaged_key_reads_as_unreadable_and_nothing_throws_until_a_key_is_saved_again(string damage)
    {
        SaveAllKeys();
        var stored = (string)Sql("SELECT value FROM settings WHERE key = 'twitch_secret'")!;
        var blob = Convert.FromBase64String(stored);
        blob[^5] ^= 0x5A;
        var damaged = damage switch
        {
            "flipped" => Convert.ToBase64String(blob),
            "not base64" => "%% not a blob %%",
            "empty" => "",
            _ => stored[..(stored.Length / 2)],
        };
        Sql($"UPDATE settings SET value = '{damaged}' WHERE key = 'twitch_secret'");

        Assert.Equal(KeyState.Unreadable, _library.GetKeyState(OnlineSource.Igdb));
        Assert.True(_library.HasKey(OnlineKey.TwitchClientSecret)); // saved still, only not readable
        Assert.Null(_library.ReadKey(OnlineKey.TwitchClientSecret));
        // The other source, and the other half of IGDB's keys, are not touched by it.
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));
        Assert.Equal(_clientId, _library.ReadKey(OnlineKey.TwitchClientId));

        _library.SetKey(OnlineKey.TwitchClientSecret, _secret);

        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Igdb));
        Assert.Equal(_secret, _library.ReadKey(OnlineKey.TwitchClientSecret));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void An_empty_value_removes_the_key(string? value)
    {
        SaveAllKeys();

        _library.SetKey(OnlineKey.SteamGridDb, value);

        Assert.False(_library.HasKey(OnlineKey.SteamGridDb));
        Assert.Null(_library.ReadKey(OnlineKey.SteamGridDb));
        Assert.Equal(KeyState.Missing, _library.GetKeyState(OnlineSource.SteamGridDb));
        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM settings WHERE key = 'sgdb_key'"));
        Assert.Equal("Missing", Sql("SELECT value FROM settings WHERE key = 'sgdb_key_state'"));
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Igdb));
    }

    [Fact]
    public void IGDB_is_missing_its_key_until_both_Twitch_keys_are_saved_and_again_once_either_is_removed()
    {
        Assert.Equal(KeyState.Missing, _library.GetKeyState(OnlineSource.Igdb));

        _library.SetKey(OnlineKey.TwitchClientId, _clientId);
        Assert.Equal(KeyState.Missing, _library.GetKeyState(OnlineSource.Igdb));
        _library.SetKey(OnlineKey.TwitchClientSecret, _secret);
        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.Igdb));
        Assert.Equal(KeyState.Missing, _library.GetKeyState(OnlineSource.SteamGridDb)); // each source on its own key

        _library.SetKey(OnlineKey.TwitchClientId, null);
        Assert.Equal(KeyState.Missing, _library.GetKeyState(OnlineSource.Igdb));
        Assert.True(_library.HasKey(OnlineKey.TwitchClientSecret));
    }

    [Fact]
    public void Saving_a_key_again_makes_it_unchecked_whatever_the_last_check_found()
    {
        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);
        Sql("UPDATE settings SET value = 'Refused' WHERE key = 'sgdb_key_state'"); // as a check will write it
        Assert.Equal(KeyState.Refused, _library.GetKeyState(OnlineSource.SteamGridDb));

        _library.SetKey(OnlineKey.SteamGridDb, _sgdbKey);

        Assert.Equal(KeyState.Unchecked, _library.GetKeyState(OnlineSource.SteamGridDb));
    }

    // --- The IGDB token (R10).

    [Theory]
    [InlineData(OnlineKey.TwitchClientId, true)]
    [InlineData(OnlineKey.TwitchClientId, false)]
    [InlineData(OnlineKey.TwitchClientSecret, true)]
    [InlineData(OnlineKey.TwitchClientSecret, false)]
    public void Setting_or_removing_either_Twitch_key_drops_the_IGDB_token_and_its_expiry(OnlineKey key, bool set)
    {
        SaveAllKeys();
        var token = $"token{Guid.NewGuid():N}";
        StoreToken(token);

        _library.SetKey(key, set ? $"other{Guid.NewGuid():N}" : null);

        Assert.Equal(0L, Sql("SELECT COUNT(*) FROM settings WHERE key IN ('igdb_token', 'igdb_token_expires')"));
        var log = string.Concat(Directory.GetFiles(Path.Combine(_dataFolder, "logs")).Select(File.ReadAllText));
        Assert.Contains("; the IGDB token was dropped.", log);
        Assert.Empty(FilesContaining(_dataFolder, token));
    }

    [Fact]
    public void The_SteamGridDB_key_leaves_the_IGDB_token_alone()
    {
        SaveAllKeys();
        StoreToken($"token{Guid.NewGuid():N}");

        _library.SetKey(OnlineKey.SteamGridDb, $"other{Guid.NewGuid():N}");
        _library.SetKey(OnlineKey.SteamGridDb, null);

        Assert.Equal(2L, Sql("SELECT COUNT(*) FROM settings WHERE key IN ('igdb_token', 'igdb_token_expires')"));
    }

    // As the token is kept once the launcher asks Twitch for one: encrypted as the keys are, its expiry plain.
    void StoreToken(string token) => Sql(
        $"""
        INSERT INTO settings (key, value) VALUES ('igdb_token', '{Secrets.Protect(token)}'), ('igdb_token_expires', '4102444800')
        """);

    object? Sql(string sql)
    {
        using var db = new SqliteConnection(new SqliteConnectionStringBuilder { DataSource = LibraryFile, Pooling = false }.ToString());
        db.Open();
        using var command = db.CreateCommand();
        command.CommandText = sql;
        return command.ExecuteScalar();
    }

    /// <summary>
    /// The files under <paramref name="folder"/> whose bytes hold <paramref name="text"/> in UTF-8 or in UTF-16LE, by
    /// their paths relative to it. A file the library has open is read all the same.
    /// </summary>
    internal static List<string> FilesContaining(string folder, string text)
    {
        byte[][] forms = [Encoding.UTF8.GetBytes(text), Encoding.Unicode.GetBytes(text)];
        return
        [
            .. Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
                .Where(file =>
                {
                    using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
                    using var bytes = new MemoryStream();
                    stream.CopyTo(bytes);
                    return forms.Any(form => bytes.GetBuffer().AsSpan(0, (int)bytes.Length).IndexOf(form) >= 0);
                })
                .Select(file => Path.GetRelativePath(folder, file)),
        ];
    }
}
