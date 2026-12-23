using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Dto;
using System.Security.Cryptography;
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
/// The blog's pictures. A name is never reused, so browsers and Cloudflare
/// may keep each one for good.
/// </summary>
[ApiController]
[AllowAnonymous]
[Route("api/blog/images")]
public class BlogImagesController(AppDbContext db) : ControllerBase
{
    [HttpGet("{name}")]
    public async Task<IActionResult> Read(string name, CancellationToken ct)
    {
        var image = await db.BlogImages.AsNoTracking()
            .Where(i => i.Name == name)
            .Select(i => new { i.ContentType, i.Data })
            .FirstOrDefaultAsync(ct);
        if (image is null) return NotFound();
        Response.Headers.CacheControl = "public, max-age=31536000, immutable";
        return File(image.Data, image.ContentType);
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
    /// <summary>A picture sent but never put in a post is let go after this long.</summary>
    static readonly TimeSpan UnusedImageKept = TimeSpan.FromDays(1);

    [HttpGet]
    public Task<List<AdminBlogPost>> List(CancellationToken ct) => All(ct);

    /// <summary>
    /// Keeps a picture for a post. The app shrinks it first; what arrives
    /// must really be a JPEG, PNG, WebP or GIF of at most 3 MB.
    /// </summary>
    [HttpPost("images")]
    [RequestSizeLimit(4_500_000)] // 3 MB in base64
    public async Task<ActionResult<BlogImageSaved>> AddImage(UploadBlogImageRequest request, CancellationToken ct)
    {
        byte[] data;
        try { data = Convert.FromBase64String(request.Data!); }
        catch (FormatException) { return BadRequest("That picture didn't arrive whole. Try again."); }
        if (data.Length > BlogImage.MaxBytes) return BadRequest("That picture is too big. Use one under 3 MB.");
        if (BlogImage.TypeOf(data) is not { } type) return BadRequest("Use a JPEG, PNG, WebP or GIF picture.");
        var (contentType, extension) = type;

        var image = new BlogImage
        {
            Name = $"{Convert.ToHexStringLower(RandomNumberGenerator.GetBytes(10))}.{extension}",
            ContentType = contentType,
            Data = data,
            CreatedAt = time.GetUtcNow(),
        };
        db.BlogImages.Add(image);
        await db.SaveChangesAsync(ct);
        logger.LogWarning("Admin added blog picture {Name} ({Bytes} bytes)", image.Name, data.Length);
        return new BlogImageSaved(image.Name, BlogImage.UrlOf(image.Name));
    }

    [HttpPost]
    public async Task<ActionResult<List<AdminBlogPost>>> Add(SaveBlogPostRequest request, CancellationToken ct)
    {
        if (await ProblemAsync(request, ownPage: false, ct) is { } problem) return BadRequest(problem);
        var post = new BlogPost { PublishedAt = time.GetUtcNow() };
        Fill(post, request);
        // Unique for now; the real address once the post has its id.
        post.Slug = Guid.NewGuid().ToString("N");
        db.BlogPosts.Add(post);
        await db.SaveChangesAsync(ct);
        var wanted = BlogPost.SlugFrom(post.Title) is { Length: > 0 } fromTitle ? fromTitle : BlogPost.SlugFrom(post.TitleEn);
        post.Slug = await FreeSlug(wanted, post.Id, ct);
        await db.SaveChangesAsync(ct);
        logger.LogWarning("Admin posted blog post {Id} /blog/{Slug}", post.Id, post.Slug);
        await PruneImagesAsync(ct);
        return await All(ct);
    }

    [HttpPut("{id:int}")]
    public async Task<ActionResult<List<AdminBlogPost>>> Edit(int id, SaveBlogPostRequest request, CancellationToken ct)
    {
        var post = await db.BlogPosts.FirstOrDefaultAsync(p => p.Id == id, ct);
        if (post is null) return NotFound("This post was deleted.");
        if (await ProblemAsync(request, post.OwnPage, ct) is { } problem) return BadRequest(problem);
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
            await PruneImagesAsync(ct);
        }
        return await All(ct);
    }

    /// <summary>
    /// Why it can't be saved: a topic the website doesn't draw, no text, half
    /// an English version, or a cover picture that isn't kept.
    /// </summary>
    async Task<string?> ProblemAsync(SaveBlogPostRequest request, bool ownPage, CancellationToken ct)
    {
        if (!BlogPost.Topics.Contains(request.Topic)) return "Pick one of the blog's topics.";
        if (!ownPage && string.IsNullOrWhiteSpace(request.Body)) return "Write the post's text.";
        var english = new[] { request.TitleEn, request.SummaryEn, request.BodyEn };
        if (english.Any(t => !string.IsNullOrWhiteSpace(t)))
        {
            if ((request.TitleEn?.Trim().Length ?? 0) < 3) return "Write the English title too, or leave English empty.";
            if ((request.SummaryEn?.Trim().Length ?? 0) < 3) return "Write the English summary too, or leave English empty.";
            if (!ownPage && string.IsNullOrWhiteSpace(request.BodyEn)) return "Write the English text too, or leave English empty.";
        }
        if (!string.IsNullOrEmpty(request.Cover) && !await db.BlogImages.AnyAsync(i => i.Name == request.Cover, ct))
            return "That cover picture is gone. Add it again.";
        return null;
    }

    static void Fill(BlogPost post, SaveBlogPostRequest request)
    {
        post.Title = request.Title!.Trim();
        post.Summary = request.Summary!.Trim();
        post.Topic = request.Topic!;
        post.Body = Clean(request.Body);
        post.TitleEn = (request.TitleEn ?? "").Trim();
        post.SummaryEn = (request.SummaryEn ?? "").Trim();
        post.BodyEn = Clean(request.BodyEn);
        post.Cover = string.IsNullOrEmpty(request.Cover) ? null : request.Cover;
        // A designed page keeps the minutes it was given.
        if (!post.OwnPage) post.Minutes = BlogPost.MinutesFor(post.Body);
    }

    static string Clean(string? body) => (body ?? "").Replace("\r\n", "\n").Trim();

    /// <summary>
    /// Lets go of the pictures no post uses any more: a cover taken off, a
    /// picture deleted from the text, or a deleted post's. One sent in the
    /// last day is kept, as a post being written may be about to use it.
    /// Not run on an edit, so its Undo can put back a picture it took off.
    /// </summary>
    async Task PruneImagesAsync(CancellationToken ct)
    {
        var before = time.GetUtcNow() - UnusedImageKept;
        var old = await db.BlogImages.Where(i => i.CreatedAt < before).Select(i => new { i.Id, i.Name }).ToListAsync(ct);
        if (old.Count == 0) return;
        var posts = await db.BlogPosts.AsNoTracking().Select(p => new { p.Body, p.BodyEn, p.Cover }).ToListAsync(ct);
        var unused = old
            .Where(i => !posts.Any(p => p.Cover == i.Name || p.Body.Contains(i.Name) || p.BodyEn.Contains(i.Name)))
            .Select(i => i.Id)
            .ToList();
        if (unused.Count == 0) return;
        await db.BlogImages.Where(i => unused.Contains(i.Id)).ExecuteDeleteAsync(ct);
        logger.LogWarning("Let go of {Count} unused blog pictures", unused.Count);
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
            p.Id, p.Slug, p.Title, p.Summary, p.Body, p.TitleEn, p.SummaryEn, p.BodyEn, p.Cover,
            p.Topic, p.Minutes, p.PublishedAt, p.UpdatedAt, p.OwnPage,
            i < BlogPost.OnWebsite ? i / BlogPost.PerPage + 1 : null))];
    }
}
