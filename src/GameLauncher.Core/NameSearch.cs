using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace GameLauncher.Core;

/// <summary>
/// A search by name, the way players write the names of games: its words in any order, without the signs and the accents,
/// a number for a Roman numeral and the first letters of the words for the words.
/// </summary>
sealed partial class NameSearch
{
    readonly string _typed;
    readonly string[] _parts; // the words typed, parted where letters meet digits too: "civ6" is "civ" and "6"
    readonly string _whole, _wholeNumbered; // all of them in one, as typed and with numbers for numerals

    public NameSearch(string typed)
    {
        _typed = typed.Trim();
        _parts = [.. Parts().Matches(WithoutSigns(Letters(_typed))).Select(part => part.Value)];
        _whole = string.Concat(_parts);
        _wholeNumbered = string.Concat(_parts.Select(Rawg.Numbered));
    }

    /// <summary>
    /// How near a name is to what was typed: 0 when the name begins with it or has it for its initials, 1 when words of the
    /// name begin with every part of it, or its initials with all of it, 2 when it is somewhere inside; null when the name
    /// is not found. What has no letter or digit is looked for as it stands.
    /// </summary>
    public int? Nearness(string name)
    {
        if (_parts.Length == 0) return name.Contains(_typed, StringComparison.OrdinalIgnoreCase) ? 0 : null;

        // ponytail: every name is taken apart anew at every key, 16 ms for 5,000 of them. Keep them taken apart if that is
        // ever felt.
        var letters = Letters(name);
        var plain = WithoutSigns(letters);
        var words = letters.Split([' ', '-'], StringSplitOptions.RemoveEmptyEntries);
        var numbered = Array.ConvertAll(words, Rawg.Numbered);
        // A number is whole in them: "gtav" and "gta5" for "Grand Theft Auto V", "l4d2" for "Left 4 Dead 2".
        var initials = Initials(words);
        var initialsNumbered = Initials(numbered);

        if (!_parts.All(part => plain.Contains(part, StringComparison.Ordinal)
            || initials.Contains(part, StringComparison.Ordinal) || BeginsWord(part))) return null;
        if (string.Concat(words).StartsWith(_whole, StringComparison.Ordinal)
            || string.Concat(numbered).StartsWith(_wholeNumbered, StringComparison.Ordinal)
            || initials == _whole || initialsNumbered == _wholeNumbered) return 0;
        return _parts.All(BeginsWord) || initials.StartsWith(_whole, StringComparison.Ordinal)
            || initialsNumbered.StartsWith(_wholeNumbered, StringComparison.Ordinal) ? 1 : 2;

        bool BeginsWord(string part) => numbered.Contains(Rawg.Numbered(part))
            || words.Any(word => word.StartsWith(part, StringComparison.Ordinal))
            || numbered.Any(word => word.StartsWith(part, StringComparison.Ordinal));

        string Initials(string[] from)
        {
            var letters = new StringBuilder();
            for (var i = 0; i < from.Length; i++) letters.Append(from[i], 0, char.IsDigit(numbered[i][0]) ? from[i].Length : 1);
            return letters.ToString();
        }
    }

    // A text as it is compared: its letters, small and without their accents, its digits and its spaces, and "-" for a sign.
    // An apostrophe parts no words and leaves nothing: "Don't" is "dont", "Ёлка" is "елка", "Counter-Strike" is
    // "counter-strike". The signs go before the accents, and with them what Normalize throws on: half of a character, and
    // U+FFFE.
    static string Letters(string text)
    {
        var kept = new StringBuilder(text.Length);
        foreach (var rune in text.EnumerateRunes())
        {
            if (Rune.IsLetterOrDigit(rune)) kept.Append(Rune.ToLowerInvariant(rune));
            else if (Rune.IsWhiteSpace(rune)) kept.Append(' ');
            else if (rune.Value is not ('\'' or '\u2019') && Rune.GetUnicodeCategory(rune) != UnicodeCategory.NonSpacingMark)
                kept.Append('-');
        }
        var letters = kept.ToString();
        // Most names have no accent to take off, and a search reads them all at every key.
        return Ascii.IsValid(letters) ? letters : string.Concat(letters.Normalize(NormalizationForm.FormD)
            .Where(c => char.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
    }

    // "S.T.A.L.K.E.R." is found by "stalker", and "Warhammer 40,000" by "40000". Not a comparison by culture that ignores
    // signs: to that a space is one too, and "br" would find "Tomb Raider".
    static string WithoutSigns(string letters) => letters.Replace("-", "");

    [GeneratedRegex(@"\d+|[^\d\s]+")]
    private static partial Regex Parts();
}
