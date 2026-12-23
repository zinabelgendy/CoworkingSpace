using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>
/// A picture the admin put in a blog post (or as its cover). Kept in the
/// database, so the backups have it, and served at /api/blog/images/{Name}.
/// A name is never reused, so browsers may keep a picture for good.
/// </summary>
[Index(nameof(Name), IsUnique = true)]
public class BlogImage
{
    public const int NameLength = 40;

    /// <summary>The largest picture taken, after the app has shrunk it.</summary>
    public const int MaxBytes = 3 * 1024 * 1024;

    public int Id { get; set; }

    /// <summary>"3f9c…e1.jpg": random, with the type's extension.</summary>
    [MaxLength(NameLength)] public string Name { get; set; } = "";

    [MaxLength(40)] public string ContentType { get; set; } = "";
    public byte[] Data { get; set; } = [];
    public DateTimeOffset CreatedAt { get; set; }

    /// <summary>The web address of the picture called <paramref name="name"/>.</summary>
    public static string UrlOf(string name) => $"/api/blog/images/{name}";

    /// <summary>
    /// What <paramref name="data"/> really is, from its first bytes: a JPEG,
    /// PNG, WebP or GIF with its extension; null for anything else (an SVG
    /// can carry scripts, so it isn't taken).
    /// </summary>
    public static (string ContentType, string Extension)? TypeOf(ReadOnlySpan<byte> data) =>
        data switch
        {
            [0xFF, 0xD8, 0xFF, ..] => ("image/jpeg", "jpg"),
            [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, ..] => ("image/png", "png"),
            [0x52, 0x49, 0x46, 0x46, _, _, _, _, 0x57, 0x45, 0x42, 0x50, ..] => ("image/webp", "webp"),
            [0x47, 0x49, 0x46, 0x38, ..] => ("image/gif", "gif"),
            _ => null,
        };
}
