using System.Security.Cryptography;
using Microsoft.Data.Sqlite;

namespace GameLauncher.Core;

// The online sources: SteamGridDB, IGDB and the Steam store. Their keys, and the way back from the schema that keeps
// what they found.
public sealed partial class Library
{
    /// <summary>
    /// Saves a key the player brings, encrypted for the current Windows user, or takes it away when
    /// <paramref name="value"/> is null, empty or nothing but spaces. Spaces around a key are not kept. The key's
    /// source is then <see cref="KeyState.Unchecked"/>, or <see cref="KeyState.Missing"/> while IGDB lacks one of its
    /// two keys; either Twitch key also drops the IGDB token the launcher holds. Nothing is sent anywhere, and the key
    /// is never written to the log. A key Windows cannot encrypt is not saved, and everything stays as it was: the log
    /// says why.
    /// </summary>
    public void SetKey(OnlineKey key, string? value)
    {
        var row = RowOf(key);
        var source = SourceOf(key);
        string? blob = null;
        if (!string.IsNullOrWhiteSpace(value))
        {
            try
            {
                blob = Secrets.Protect(value.Trim());
            }
            catch (CryptographicException e)
            {
                Note($"Setting: the {NameOf(key)} was not saved: Windows could not encrypt it: {e.Message}");
                return;
            }
        }

        bool tokenDropped;
        lock (_gate)
        {
            if (_disposed) return;
            using var transaction = _db.BeginTransaction();
            Set(row, blob);
            var complete = KeysOf(source).All(each => Setting(RowOf(each)) is not null);
            Set(StateRowOf(source), (complete ? KeyState.Unchecked : KeyState.Missing).ToString());
            // A token was given for the application the keys named; another one needs one of its own.
            tokenDropped = source == OnlineSource.Igdb &&
                Execute("DELETE FROM settings WHERE key IN ('igdb_token', 'igdb_token_expires')") > 0;
            transaction.Commit();
        }
        Note($"Setting: the {NameOf(key)} was {(blob is null ? "removed" : "saved")}" +
            $"{(tokenDropped ? "; the IGDB token was dropped" : "")}.");
    }

    /// <summary>Whether a key is saved, whether or not it can be read or works.</summary>
    public bool HasKey(OnlineKey key)
    {
        lock (_gate) return !_disposed && Setting(RowOf(key)) is not null;
    }

    /// <summary>
    /// What is known of the key of <paramref name="source"/>: <see cref="KeyState.Missing"/> until every key it
    /// needs is saved, <see cref="KeyState.Unreadable"/> when Windows cannot decrypt one of them, and otherwise what
    /// the last check found. The Steam store needs no key: <see cref="KeyState.Missing"/>, always.
    /// </summary>
    public KeyState GetKeyState(OnlineSource source)
    {
        var keys = KeysOf(source);
        if (keys.Length == 0) return KeyState.Missing;
        string?[] blobs;
        string? state;
        lock (_gate)
        {
            if (_disposed) return KeyState.Missing;
            blobs = [.. keys.Select(key => Setting(RowOf(key)))];
            state = Setting(StateRowOf(source));
        }

        // Decrypted outside the lock: a running game's session is not kept waiting on Windows.
        // ponytail: decrypted at every call, a fraction of a millisecond per key, to tell an unreadable key. Remember
        // the answer until the key is saved again if anything ever asks this many times a second.
        if (blobs.Any(blob => blob is null)) return KeyState.Missing;
        if (blobs.Any(blob => Secrets.Unprotect(blob!) is null)) return KeyState.Unreadable;
        return Enum.TryParse<KeyState>(state, out var known) &&
            known is KeyState.Working or KeyState.Refused or KeyState.CouldNotCheck
            ? known
            : KeyState.Unchecked;
    }

    // The key as the player typed it; null when none is saved or it cannot be read on this Windows account.
    internal string? ReadKey(OnlineKey key)
    {
        string? blob;
        lock (_gate) blob = _disposed ? null : Setting(RowOf(key));
        return blob is null ? null : Secrets.Unprotect(blob);
    }

    // The settings rows of the keys, each holding the base64 of a DPAPI blob, and of the states of their sources.
    static string RowOf(OnlineKey key) => key switch
    {
        OnlineKey.SteamGridDb => "sgdb_key",
        OnlineKey.TwitchClientId => "twitch_client_id",
        OnlineKey.TwitchClientSecret => "twitch_secret",
        _ => throw new ArgumentOutOfRangeException(nameof(key)),
    };

    static string StateRowOf(OnlineSource source) => source switch
    {
        OnlineSource.SteamGridDb => "sgdb_key_state",
        OnlineSource.Igdb => "igdb_key_state",
        _ => throw new ArgumentOutOfRangeException(nameof(source)),
    };

    static OnlineSource SourceOf(OnlineKey key) =>
        key == OnlineKey.SteamGridDb ? OnlineSource.SteamGridDb : OnlineSource.Igdb;

    static OnlineKey[] KeysOf(OnlineSource source) => source switch
    {
        OnlineSource.SteamGridDb => [OnlineKey.SteamGridDb],
        OnlineSource.Igdb => [OnlineKey.TwitchClientId, OnlineKey.TwitchClientSecret],
        _ => [],
    };

    // For the log, as Settings names them.
    static string NameOf(OnlineKey key) => key switch
    {
        OnlineKey.SteamGridDb => "SteamGridDB key",
        OnlineKey.TwitchClientId => "Twitch Client ID",
        _ => "Twitch Client Secret",
    };

    /// <summary>
    /// Takes the library in <paramref name="dataFolder"/> back from schema version 9 to 8, for a launcher from before
    /// the online sources: what they found goes, and SteamGridDB's covers of Steam games with it, so that the earlier
    /// launcher asks Steam for those again. Every game, session, hour played, flag and setting stays, the keys too, and
    /// so do the covers of games added by hand, wherever they came from. The library as it was is kept beside it in
    /// "library.v9.db". Run while no launcher has the library open: this opens its own connection, never
    /// <see cref="Open"/>. Never throws: anything that goes wrong is <see cref="SchemaUndo.Failed"/>, with the
    /// library as it was, and the reason is in the log.
    /// </summary>
    public static SchemaUndo UndoSchema9(string dataFolder)
    {
        var library = Path.Combine(dataFolder, "library.db");
        var logFolder = LogFolderIn(dataFolder);
        void Line(string message) => Log.Line(logFolder, TimeProvider.System.GetLocalNow(), message);

        // No library is not one at version 9, and nothing is made where there was none: not even the log.
        if (!File.Exists(library)) return SchemaUndo.NothingToUndo;
        try
        {
            List<string> standIns = [];
            using (var db = new SqliteConnection(new SqliteConnectionStringBuilder
            {
                DataSource = library,
                Mode = SqliteOpenMode.ReadWrite, // never creates a file
                Pooling = false, // a pooled connection would keep the file open after this returns
                ForeignKeys = true, // as the library opens it, so the tables go in an order its keys allow
            }.ToString()))
            {
                db.Open();
                SqliteCommand Command(string sql)
                {
                    var command = db.CreateCommand(); // in the transaction, once one is begun
                    command.CommandText = sql;
                    return command;
                }

                // Checked before anything is written, so that a library at any other version stays exactly as it was.
                long version;
                using (var command = Command("PRAGMA user_version")) version = (long)command.ExecuteScalar()!;
                if (version != 9)
                {
                    Line($"Schema 9 was not undone: the library has schema version {version}" +
                        $"{(version > 9 ? ", from a newer launcher" : "")}. Nothing was changed.");
                    return version > 9 ? SchemaUndo.TooNew : SchemaUndo.NothingToUndo;
                }

                // As the migrations keep their copies: VACUUM INTO, which a file copy is not, holds what is still in
                // the write-ahead log. One left by an earlier undo is of an older state, and gives way.
                var copy = Path.Combine(dataFolder, "library.v9.db");
                File.Delete(copy);
                using (var command = Command("VACUUM INTO $copy"))
                {
                    command.Parameters.AddWithValue("$copy", copy);
                    command.ExecuteNonQuery();
                }

                // One transaction: a failure anywhere leaves the library at version 9, as it was.
                using var transaction = db.BeginTransaction();
                using (var command = Command(
                    "SELECT cover FROM games WHERE source <> 'Manual' AND cover_from_sgdb = 1 AND cover IS NOT NULL"))
                using (var reader = command.ExecuteReader())
                {
                    while (reader.Read()) standIns.Add(reader.GetString(0));
                }
                // The tables that point to others go first.
                using (var command = Command(
                    """
                    UPDATE games SET cover = NULL WHERE source <> 'Manual' AND cover_from_sgdb = 1;
                    DROP TABLE game_genres;
                    DROP TABLE genres;
                    DROP TABLE steam_descriptions;
                    DROP TABLE online;
                    ALTER TABLE games DROP COLUMN cover_from_sgdb;
                    PRAGMA user_version = 8
                    """))
                {
                    command.ExecuteNonQuery();
                }
                transaction.Commit();
            }

            // Only now that no game uses them. One that cannot be deleted stays behind, unused, as DeleteCover leaves it.
            var covers = Path.Combine(dataFolder, "covers");
            foreach (var file in standIns)
            {
                try
                {
                    File.Delete(Path.Combine(covers, file));
                    File.Delete(Path.Combine(covers, file + ".tint"));
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    Line($"The cover file {file} is no longer used and could not be deleted: {e.Message}");
                }
            }
            Line("Schema 9 undone: the library is at schema version 8 again; the library as it was is kept in " +
                $"library.v9.db. {standIns.Count} SteamGridDB cover(s) of Steam games were taken out and their files " +
                "deleted, for Steam to be asked again.");
            return SchemaUndo.Done;
        }
        catch (Exception e)
        {
            Line($"Schema 9 could not be undone; the library is as it was: {e}");
            return SchemaUndo.Failed;
        }
    }
}
