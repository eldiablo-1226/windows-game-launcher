using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;

namespace GameLauncher.Core;

/// <summary>A service the launcher asks about games beside the stores that found them.</summary>
public enum OnlineSource
{
    /// <summary>Covers and hero art, with the player's own key.</summary>
    SteamGridDb,

    /// <summary>Descriptions, genres, developers and release dates, through the player's own Twitch application.</summary>
    Igdb,

    /// <summary>The descriptions of Steam games, in the language of the interface. It needs no key.</summary>
    SteamStore,
}

/// <summary>A key the player brings, as it is typed into Settings.</summary>
public enum OnlineKey
{
    /// <summary>SteamGridDB's API key.</summary>
    SteamGridDb,

    /// <summary>The Client ID of the player's Twitch application, the first half of what IGDB needs.</summary>
    TwitchClientId,

    /// <summary>The Client Secret of the same application, the second half.</summary>
    TwitchClientSecret,
}

/// <summary>What is known of a source's key. Kept in the library, except where it says otherwise.</summary>
public enum KeyState
{
    /// <summary>No key is saved, or only one of the two that IGDB needs. Nothing is sent to the source.</summary>
    Missing,

    /// <summary>Saved, and not checked since.</summary>
    Unchecked,

    /// <summary>The service took it at the last check.</summary>
    Working,

    /// <summary>The service refused it. Nothing is sent to the source until a key is saved again.</summary>
    Refused,

    /// <summary>The last check got no answer that said either way: a timeout, an unreachable or failing service.</summary>
    CouldNotCheck,

    /// <summary>
    /// Saved, but Windows cannot decrypt it on this account: after an administrator reset the password, or in a
    /// library copied from another account. Not kept: read from the saved key each time. Nothing is sent to the
    /// source until a key is saved again.
    /// </summary>
    Unreadable,
}

/// <summary>Why a source stopped for the rest of the run. Everything else goes on working.</summary>
public enum OnlineFailure
{
    /// <summary>The service refused the key.</summary>
    KeyRefused,

    /// <summary>The service asked for fewer requests, and kept asking.</summary>
    RateLimited,

    /// <summary>The service did not answer in time.</summary>
    TimedOut,

    /// <summary>The service could not be reached: no network, or no such host.</summary>
    Unreachable,

    /// <summary>The service's answers could not be used, several times in a row. The log has the details.</summary>
    Error,
}

/// <summary>The language a Steam store description is asked for in.</summary>
public enum StoreLanguage
{
    English,
    Russian,
}

/// <summary>How a game is linked to its IGDB entry, if it is.</summary>
public enum LinkState
{
    /// <summary>IGDB was not asked about the game yet.</summary>
    NotAsked,

    /// <summary>Linked by the launcher: by Steam app id, by name, or to the first search result.</summary>
    Linked,

    /// <summary>IGDB was asked and has no entry for the game.</summary>
    NoMatch,

    /// <summary>Linked by the player, to the entry they chose.</summary>
    LinkedByPlayer,

    /// <summary>The player took the link away. The launcher does not link the game again by itself.</summary>
    UnlinkedByPlayer,
}

/// <summary>How taking a library back from schema version 9 to 8 went (<see cref="Library.UndoSchema9"/>).</summary>
public enum SchemaUndo
{
    /// <summary>The library is at schema version 8 again; a copy of it as it was is kept beside it.</summary>
    Done,

    /// <summary>The library is not at schema version 9: there is nothing to take out. Nothing was changed.</summary>
    NothingToUndo,

    /// <summary>The library was written by a launcher newer than this one. Nothing was changed.</summary>
    TooNew,

    /// <summary>Something went wrong; the log says what. The library is as it was before.</summary>
    Failed,
}

/// <summary>
/// The player's keys as the library keeps them: encrypted by Windows (DPAPI) for the Windows user, so that the
/// file alone, copied to another account or machine, does not give them away. Windows is called directly: .NET's own
/// wrapper ships only with the desktop frameworks, which Core does not use.
/// </summary>
static partial class Secrets
{
    // Mixed into every key, so that another program of the same Windows user that asks DPAPI without it reads
    // nothing. Not a secret: anything running as the player can read it out of this file.
    static ReadOnlySpan<byte> Entropy => "GameLauncher: keys of online sources"u8;

    const int UiForbidden = 0x1; // CRYPTPROTECT_UI_FORBIDDEN: fail rather than ask the player anything

    /// <summary>The value encrypted for the current Windows user, as base64 text.</summary>
    /// <exception cref="CryptographicException">Windows could not encrypt it.</exception>
    public static unsafe string Protect(string value)
    {
        var plain = Encoding.UTF8.GetBytes(value);
        Blob encrypted = default;
        try
        {
            fixed (byte* data = plain)
            fixed (byte* entropy = Entropy)
            {
                if (!CryptProtectData(new(plain.Length, (nint)data), 0, new(Entropy.Length, (nint)entropy), 0, 0,
                        UiForbidden, out encrypted))
                    throw new CryptographicException(Marshal.GetLastPInvokeErrorMessage());
            }
            return Convert.ToBase64String(new ReadOnlySpan<byte>((void*)encrypted.Data, encrypted.Size));
        }
        finally
        {
            CryptographicOperations.ZeroMemory(plain);
            if (encrypted.Data != 0) LocalFree(encrypted.Data);
        }
    }

    /// <summary>
    /// The value <see cref="Protect"/> encrypted; null when it cannot be read here: text that is not what Protect
    /// returns, a damaged blob, or one encrypted for another Windows user or machine. Never throws for any of them.
    /// </summary>
    public static unsafe string? Unprotect(string stored)
    {
        // ponytail: the bytes Windows hands back are wiped, but the key lives on as a string, which .NET cannot wipe,
        // until the garbage collector reuses its memory. Hand callers pinned bytes if keys in a memory dump ever matter.
        byte[] blob;
        try
        {
            blob = Convert.FromBase64String(stored);
        }
        catch (FormatException)
        {
            return null;
        }

        Blob plain = default;
        try
        {
            fixed (byte* data = blob)
            fixed (byte* entropy = Entropy)
            {
                if (!CryptUnprotectData(new(blob.Length, (nint)data), 0, new(Entropy.Length, (nint)entropy), 0, 0,
                        UiForbidden, out plain))
                    return null;
            }
            return Encoding.UTF8.GetString(new ReadOnlySpan<byte>((void*)plain.Data, plain.Size));
        }
        finally
        {
            // Wiped before it goes back to Windows, where the next allocation would find it.
            if (plain.Data != 0)
            {
                CryptographicOperations.ZeroMemory(new Span<byte>((void*)plain.Data, plain.Size));
                LocalFree(plain.Data);
            }
        }
    }

    // DATA_BLOB. What Windows returns in one is its memory, given back with LocalFree.
    internal record struct Blob(int Size, nint Data);

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptProtectData(
        in Blob data, nint description, in Blob entropy, nint reserved, nint prompt, int flags, out Blob encrypted);

    [LibraryImport("crypt32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool CryptUnprotectData(
        in Blob data, nint description, in Blob entropy, nint reserved, nint prompt, int flags, out Blob plain);

    [LibraryImport("kernel32.dll")]
    private static partial nint LocalFree(nint memory);
}
