using System.ComponentModel.DataAnnotations;
using CoWorkingSpace.Api.Domain.Entities;

namespace CoWorkingSpace.Api.Features.Dto;

/// <summary>
/// A post on the blog's list: everything but its text. The *En fields are
/// its English version (empty when it has none). Cover: its picture's web
/// address, or null.
/// </summary>
public record BlogCard(
    string Slug, string Title, string Summary, string TitleEn, string SummaryEn, string? Cover,
    string Topic, int Minutes, DateTimeOffset PublishedAt)
{
    public static BlogCard Of(BlogPost p) =>
        new(p.Slug, p.Title, p.Summary, p.TitleEn, p.SummaryEn, CoverUrl(p),
            p.Topic, p.Minutes, p.PublishedAt);

    internal static string? CoverUrl(BlogPost p) => p.Cover is { } name ? BlogImage.UrlOf(name) : null;
}

/// <summary>A whole post, to read. OwnPage: the website shows its designed page instead of Body.</summary>
public record BlogArticle(
    string Slug, string Title, string Summary, string Body,
    string TitleEn, string SummaryEn, string BodyEn, string? Cover, string Topic, int Minutes,
    DateTimeOffset PublishedAt, DateTimeOffset? UpdatedAt, bool OwnPage)
{
    public static BlogArticle Of(BlogPost p) =>
        new(p.Slug, p.Title, p.Summary, p.Body, p.TitleEn, p.SummaryEn, p.BodyEn, BlogCard.CoverUrl(p),
            p.Topic, p.Minutes, p.PublishedAt, p.UpdatedAt, p.OwnPage);
}

/// <summary>
/// A post as the admin sees it. Cover: its picture's name, or null. Page:
/// the website page it shows on (1 to <see cref="BlogPost.Pages"/>), or null
/// once newer posts pushed it off.
/// </summary>
public record AdminBlogPost(
    int Id, string Slug, string Title, string Summary, string Body,
    string TitleEn, string SummaryEn, string BodyEn, string? Cover, string Topic, int Minutes,
    DateTimeOffset PublishedAt, DateTimeOffset? UpdatedAt, bool OwnPage, int? Page);

/// <summary>
/// What the admin writes. Topic: one of <see cref="BlogPost.Topics"/>. The
/// English version is optional, but whole when given. Cover: the name of a
/// picture sent to /api/admin/blog/images first.
/// </summary>
public record SaveBlogPostRequest(
    [Required, StringLength(BlogLimits.Title, MinimumLength = 3)] string? Title,
    [Required, StringLength(BlogLimits.Summary, MinimumLength = 3)] string? Summary,
    [StringLength(BlogLimits.Body)] string? Body,
    [Required] string? Topic,
    [StringLength(BlogLimits.Title)] string? TitleEn = null,
    [StringLength(BlogLimits.Summary)] string? SummaryEn = null,
    [StringLength(BlogLimits.Body)] string? BodyEn = null,
    [StringLength(BlogImage.NameLength)] string? Cover = null);

/// <summary>A picture for a post: its bytes in base64 (JPEG, PNG, WebP or GIF).</summary>
public record UploadBlogImageRequest([Required] string? Data);

/// <summary>The picture as kept: its name (for a cover) and web address (for the text).</summary>
public record BlogImageSaved(string Name, string Url);
