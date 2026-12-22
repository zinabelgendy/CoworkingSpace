using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Dto;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CoWorkingSpace.Api.Controllers;

/// <summary>
/// The website's blog: the newest posts for its list (3 pages of 6), and
/// any post by its address, also one the list no longer shows.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/blog")]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Produces("application/json")]
public class BlogController(AppDbContext db) : ControllerBase
{
    [HttpGet]
    public async Task<List<BlogCard>> List(CancellationToken ct) =>
        [.. (await db.BlogPosts.AsNoTracking()
            .OrderByDescending(p => p.PublishedAt).ThenByDescending(p => p.Id)
            .Take(BlogPost.OnWebsite)
            .ToListAsync(ct)).Select(BlogCard.Of)];

    [HttpGet("{slug}")]
    public async Task<ActionResult<BlogArticle>> Read(string slug, CancellationToken ct)
    {
        var post = await db.BlogPosts.AsNoTracking().FirstOrDefaultAsync(p => p.Slug == slug, ct);
        return post is null ? NotFound() : BlogArticle.Of(post);
    }
}

/// <summary>
/// The admin writes, edits and deletes the blog's posts. Every answer is the
/// whole list, newest first, with the website page each one is on.
/// </summary>
[ApiController]
[Route("api/admin/blog")]
[Authorize(Roles = AdminAccount.Role)]
[ResponseCache(NoStore = true, Location = ResponseCacheLocation.None)]
[Produces("application/json")]
public class AdminBlogController(AppDbContext db, TimeProvider time, ILogger<AdminBlogController> logger)
    : ControllerBase
{
    [HttpGet]
    public Task<List<AdminBlogPost>> List(CancellationToken ct) => All(ct);

    [HttpPost]
    public async Task<ActionResult<List<AdminBlogPost>>> Add(SaveBlogPostRequest request, CancellationToken ct)
    {
        if (Problem(request, ownPage: false) is { } problem) return BadRequest(problem);
        var post = new BlogPost { PublishedAt = time.GetUtcNow() };
        Fill(post, request);
        // Unique for now; the real address once the post has its id.
        post.Slug = Guid.NewGuid().ToString("N");
        db.BlogPosts.Add(post);
        await db.SaveChangesAsync(ct);
        post.Slug = await FreeSlug(BlogPost.SlugFrom(post.Title), post.Id, ct);
        await db.SaveChangesAsync(ct);
        logger.LogWarning("Admin posted blog post {Id} /blog/{Slug}", post.Id, post.Slug);
        return await All(ct);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<List<AdminBlogPost>>> Edit(int id, SaveBlogPostRequest request, CancellationToken ct)
    {
        var post = await db.BlogPosts.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (post is null) return NotFound("This post was deleted.");
        if (Problem(request, post.OwnPage) is { } problem) return BadRequest(problem);
        Fill(post, request);
        post.UpdatedAt = time.GetUtcNow();
        await db.SaveChangesAsync(ct);
        logger.LogWarning("Admin edited blog post {Id} /blog/{Slug}", post.Id, post.Slug);
        return await All(ct);
    }

    [HttpDelete("{id:int}")]
    public async Task<ActionResult<List<AdminBlogPost>>> Delete(int id, CancellationToken ct)
    {
        var post = await db.BlogPosts.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (post is not null)
        {
            db.BlogPosts.Remove(post);
            await db.SaveChangesAsync(ct);
            logger.LogWarning("Admin deleted blog post {Id} /blog/{Slug}", post.Id, post.Slug);
        }
        return await All(ct);
    }

    /// <summary>Why it can't be saved: a topic the website doesn't draw, or no text.</summary>
    static string? Problem(SaveBlogPostRequest request, bool ownPage) =>
        !BlogPost.Topics.Contains(request.Topic) ? "Pick one of the blog's topics."
        : !ownPage && string.IsNullOrWhiteSpace(request.Body) ? "Write the post's text."
        : null;

    static void Fill(BlogPost post, SaveBlogPostRequest request)
    {
        post.Title = request.Title!.Trim();
        post.Summary = request.Summary!.Trim();
        post.Topic = request.Topic!;
        post.Body = (request.Body ?? "").Replace("\r\n", "\n").Trim();
        // A designed page keeps the minutes it was given.
        if (!post.OwnPage) post.Minutes = BlogPost.MinutesFor(post.Body);
    }

    /// <summary>[wanted], or with -2, -3… when taken; "post-{id}" when empty.</summary>
    async Task<string> FreeSlug(string wanted, int id, CancellationToken ct)
    {
        if (wanted == "") return $"post-{id}";
        var slug = wanted;
        for (var n = 2; await db.BlogPosts.AnyAsync(p => p.Slug == slug && p.Id != id, ct); n++)
            slug = $"{wanted}-{n}";
        return slug;
    }

    async Task<List<AdminBlogPost>> All(CancellationToken ct)
    {
        var posts = await db.BlogPosts.AsNoTracking()
            .OrderByDescending(p => p.PublishedAt).ThenByDescending(p => p.Id)
            .ToListAsync(ct);
        return [.. posts.Select((p, i) => new AdminBlogPost(
            p.Id, p.Slug, p.Title, p.Summary, p.Body, p.Topic, p.Minutes, p.PublishedAt, p.UpdatedAt, p.OwnPage,
            i < BlogPost.OnWebsite ? i / BlogPost.PerPage + 1 : null))];
    }
}
