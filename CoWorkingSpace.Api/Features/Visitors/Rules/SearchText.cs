using System.Text;

namespace CoWorkingSpace.Api.Features.Visitors.Rules;

/// <summary>Finds what people type, however they spell it.</summary>
public static class SearchText
{
    /// <summary>Whether every word of <paramref name="typed"/> is somewhere in <paramref name="texts"/>.</summary>
    public static bool HasWords(string typed, params IEnumerable<string> texts)
    {
        var all = Simplify(string.Join(' ', texts));
        return Simplify(typed).Split(' ').All(word => all.Contains(word, StringComparison.Ordinal));
    }

    /// <summary>
    /// Lower case, single spaces, and one form for Arabic letters that are
    /// written in several ways (أحمد and احمد, مدرسة and مدرسه).
    /// </summary>
    public static string Simplify(string text)
    {
        var simple = new StringBuilder(text.Length);
        foreach (var c in text.ToLowerInvariant())
        {
            if (c is >= '\u064B' and <= '\u0652' or '\u0640') continue; // vowel marks
            if (char.IsWhiteSpace(c))
            {
                if (simple.Length > 0 && simple[^1] != ' ') simple.Append(' ');
                continue;
            }
            simple.Append(c switch { 'أ' or 'إ' or 'آ' => 'ا', 'ة' => 'ه', 'ى' => 'ي', _ => c });
        }
        return simple.ToString().Trim();
    }
}
