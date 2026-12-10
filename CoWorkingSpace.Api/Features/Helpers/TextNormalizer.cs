using System.Text;

namespace CoWorkingSpace.Api.Features.Helpers;
public static class TextNormalizer
{
    // Arabic-Indic digits to 0-9, keeps digits only
    public static string Digits(string? s)
    {
        var sb = new StringBuilder();
        foreach (var ch in s ?? "")
        {
            if (ch is >= '0' and <= '9') sb.Append(ch);
            else if (ch is >= '\u0660' and <= '\u0669') sb.Append((char)('0' + (ch - '\u0660')));
            else if (ch is >= '\u06F0' and <= '\u06F9') sb.Append((char)('0' + (ch - '\u06F0')));
        }
        return sb.ToString();
    }

    // Arabic: أ إ آ = ا, ة = ه, ى = ي, no diacritics or tatweel. Lowercase, one space.
    public static string Name(string? s)
    {
        var sb = new StringBuilder();
        foreach (var ch in (s ?? "").Trim().ToLowerInvariant())
        {
            if (ch == '\u0640' || ch is >= '\u064B' and <= '\u065F' || ch == '\u0670') continue;
            sb.Append(ch switch
            {
                'أ' or 'إ' or 'آ' or 'ٱ' => 'ا',
                'ة' => 'ه',
                'ى' => 'ي',
                _ => ch
            });
        }
        return string.Join(' ', sb.ToString().Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    // Latin "sounds-like": keep the first letter of each word, drop later vowels and doubles.
    // Karim, Kareem, Careem = krm   |   Mohamed, Muhammad = mhmd   |   Ahmed, Ahmad = ahmd
    public static string Skeleton(string? s)
    {
        var words = new List<string>();
        foreach (var token in Name(s).Split(' ', StringSplitOptions.RemoveEmptyEntries))
        {
            var letters = new string(token.Where(c => c is >= 'a' and <= 'z').ToArray())
                .Replace('c', 'k').Replace('q', 'k').Replace("ph", "f");
            if (letters.Length == 0) continue;

            var sb = new StringBuilder().Append(letters[0]);
            foreach (var c in letters.Skip(1))
                if ("aeiouy".IndexOf(c) < 0 && c != sb[^1]) sb.Append(c);
            words.Add(sb.ToString());
        }
        return string.Join(' ', words);
    }

    public static int LatinLetters(string key) => key.Count(c => c is >= 'a' and <= 'z');
}