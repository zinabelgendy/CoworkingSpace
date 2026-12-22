using System.ComponentModel.DataAnnotations;
using System.Text;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Domain.Entities;

/// <summary>
/// An article on the website's blog, written by the admin. The website lists
/// only the newest <see cref="OnWebsite"/> (3 pages of 6); an older one is
/// kept, still opens from its link, and the admin can edit or delete it.
/// </summary>
[Index(nameof(Slug), IsUnique = true)]
[Index(nameof(PublishedAt))]
public class BlogPost
{
    public const int PerPage = 6;
    public const int Pages = 3;
    public const int OnWebsite = PerPage * Pages;

    /// <summary>The topics the website draws (each has its icon and colour there).</summary>
    public static readonly string[] Topics = ["systems", "money", "occupancy", "kitchen", "pricing", "start"];

    public int Id { get; set; }

    /// <summary>The post's address: /blog/{Slug}. Never changes once made.</summary>
    [MaxLength(BlogLimits.Slug)] public string Slug { get; set; } = "";

    [MaxLength(BlogLimits.Title)] public string Title { get; set; } = "";
    [MaxLength(BlogLimits.Summary)] public string Summary { get; set; } = "";

    /// <summary>
    /// Plain text. A blank line starts a new paragraph; a line starting with
    /// "## " is a heading, "- " a list item and "> " a quote.
    /// </summary>
    public string Body { get; set; } = "";

    [MaxLength(20)] public string Topic { get; set; } = "systems";

    /// <summary>
    /// The website has a designed page of its own for it (site/blog/{Slug}.html),
    /// which is shown instead of <see cref="Body"/>.
    /// </summary>
    public bool OwnPage { get; set; }

    /// <summary>Minutes to read it, worked out from the body on save.</summary>
    public int Minutes { get; set; } = 1;

    public DateTimeOffset PublishedAt { get; set; }
    public DateTimeOffset? UpdatedAt { get; set; }

    /// <summary>About 200 words a minute; at least 1.</summary>
    public static int MinutesFor(string body)
    {
        var words = body.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).Length;
        return Math.Max(1, (int)Math.Ceiling(words / 200.0));
    }

    /// <summary>
    /// The English letters and digits of the title, joined by "-"
    /// ("Excel or a system?" → "excel-or-a-system"); empty when there are
    /// too few (an Arabic title), then the post is "post-{Id}".
    /// </summary>
    public static string SlugFrom(string title)
    {
        var slug = new StringBuilder();
        foreach (var c in title.ToLowerInvariant())
        {
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9') slug.Append(c);
            else if (slug.Length > 0 && slug[^1] != '-') slug.Append('-');
            if (slug.Length >= 60) break;
        }
        var made = slug.ToString().Trim('-');
        return made.Length >= 3 ? made : "";
    }

    /// <summary>The article that was on the website before the admin could post.</summary>
    public static readonly BlogPost ShiftCash = new()
    {
        Id = 1,
        Slug = "shift-cash",
        Topic = "money",
        Title = "إزاي تعرف إن فلوس الشيفت ناقصة قبل ما الفرق يكبر",
        Summary = "خطوات بسيطة لمراجعة الدرج آخر كل شيفت من غير ما تتهم حد.",
        OwnPage = true,
        Minutes = 5,
        PublishedAt = new DateTimeOffset(2026, 12, 3, 9, 0, 0, TimeSpan.FromHours(2)),
    };
}

public static class BlogLimits
{
    public const int Slug = 80;
    public const int Title = 160;
    public const int Summary = 400;
    public const int Body = 40_000;
}
