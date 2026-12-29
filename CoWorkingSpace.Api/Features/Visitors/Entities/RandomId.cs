using System.Security.Cryptography;

namespace CoWorkingSpace.Api.Features.Visitors.Entities;

/// <summary>
/// Short ids for the outside: they don't show how many there are, and one
/// can't be guessed from another.
/// </summary>
public static class RandomId
{
    public const int Length = 12;
    // No vowels, so never a word, and none that look alike.
    const string Letters = "23456789bcdfghjkmnpqrstvwxz";

    public static string New() => RandomNumberGenerator.GetString(Letters, Length);
}
