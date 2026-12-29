using System.Text;
using System.Text.RegularExpressions;

namespace CoWorkingSpace.Api.Features.Visitors.Rules;

/// <summary>
/// Cleans up a mobile number as people type it (rule 19.1): Arabic digits,
/// spaces, "+20…" and "0020…" all work.
/// </summary>
public static partial class EgyptianMobile
{
    [GeneratedRegex(@"^01[0125][0-9]{8}$")]
    private static partial Regex Whole();

    /// <summary>"01225550000", or null when it isn't a whole Egyptian mobile number.</summary>
    public static string? Clean(string? typed)
    {
        if (string.IsNullOrEmpty(typed)) return null;
        var digits = new StringBuilder(typed.Length);
        foreach (var c in typed)
            if (char.IsDigit(c)) digits.Append((char)('0' + (int)char.GetNumericValue(c)));
        var national = digits.ToString();
        if (national.StartsWith("0020", StringComparison.Ordinal)) national = national[4..];
        else if (national.StartsWith("20", StringComparison.Ordinal)) national = national[2..];
        var number = national.StartsWith('0') ? national : "0" + national;
        return Whole().IsMatch(number) ? number : null;
    }

    /// <summary>The part that is the same however a front desk typed it: "1225550000".</summary>
    public static string LastDigits(string clean) => clean[1..];
}
