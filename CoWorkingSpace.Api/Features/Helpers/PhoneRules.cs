using System.Text.RegularExpressions;

namespace CoWorkingSpace.Api.Features.Helpers;

public static class PhoneRules
{
    // Egypt: 11 digits starting with 0. Other countries: 6 to 15 digits.
    public static string? Validate(string code, string digits)
    {
        if (code == "+20")
            return Regex.IsMatch(digits, @"^0\d{10}$")
                ? null : "Egyptian numbers have 11 digits and start with 0.";

        return digits.Length is >= 6 and <= 15 ? null : "Enter a valid phone number.";
    }
}