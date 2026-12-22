using System.ComponentModel.DataAnnotations;
using CoWorkingSpace.Api.Domain.Entities;

namespace CoWorkingSpace.Api.Features.Dto;

/// <summary>A post on the blog's list: everything but its text.</summary>
public record BlogCard(string Slug, string Title, string Summary, string Topic, int Minutes, DateTimeOffset PublishedAt)
{
    public static BlogCard Of(BlogPost p) => new(p.Slug, p.Title, p.Summary, p.Topic, p.Minutes, p.PublishedAt);
}

/// <summary>A whole post, to read. OwnPage: the website shows its designed page instead of Body.</summary>
public record BlogArticle(
    string Slug, string Title, string Summary, string Body, string Topic, int Minutes,
    DateTimeOffset PublishedAt, DateTimeOffset? UpdatedAt, bool OwnPage)
{
    public static BlogArticle Of(BlogPost p) =>
        new(p.Slug, p.Title, p.Summary, p.Body, p.Topic, p.Minutes, p.PublishedAt, p.UpdatedAt, p.OwnPage);
}

/// <summary>
/// A post as the admin sees it. Page: the website page it shows on (1 to
/// <see cref="BlogPost.Pages"/>), or null once newer posts pushed it off.
/// </summary>
public record AdminBlogPost(
    int Id, string Slug, string Title, string Summary, string Body, string Topic, int Minutes,
    DateTimeOffset PublishedAt, DateTimeOffset? UpdatedAt, bool OwnPage, int? Page);

/// <summary>What the admin writes. Topic: one of <see cref="BlogPost.Topics"/>.</summary>
public record SaveBlogPostRequest(
    [Required, StringLength(BlogLimits.Title, MinimumLength = 3)] string? Title,
    [Required, StringLength(BlogLimits.Summary, MinimumLength = 3)] string? Summary,
    [StringLength(BlogLimits.Body)] string? Body,
    [Required] string? Topic);
