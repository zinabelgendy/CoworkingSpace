using CoWorkingSpace.Api.Common;
using CoWorkingSpace.Api.Data;
using CoWorkingSpace.Api.Domain.Entities;
using CoWorkingSpace.Api.Features.Interfaces;
using CoWorkingSpace.Api.Features.Services;
using CoWorkingSpace.Api.Features.Visitors;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.HttpOverrides;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using System.Text;
using System.IO.Compression;
using Microsoft.AspNetCore.ResponseCompression;
using Microsoft.Net.Http.Headers;

var builder = WebApplication.CreateBuilder(args);

// Fail at startup, not on the first login or staff PIN, when a secret is missing.
if (Encoding.UTF8.GetByteCount(builder.Configuration["Jwt:Key"] ?? "") < 32)
    throw new InvalidOperationException("Jwt:Key must be set to at least 32 characters.");
if (string.IsNullOrWhiteSpace(builder.Configuration["Pin:Pepper"]))
    throw new InvalidOperationException("Pin:Pepper must be set (any long random string).");

// Pooled contexts: no new DbContext set-up cost on every request.
builder.Services.AddDbContextPool<AppDbContext>(o =>
    o.UseSqlServer(builder.Configuration.GetConnectionString("Default")));
builder.Services.AddMemoryCache();

// Requests from the app are small JSON; refuse anything over 1 MB.
builder.WebHost.ConfigureKestrel(k => k.Limits.MaxRequestBodySize = 1_000_000);

builder.Services.AddIdentityCore<ApplicationUser>(o =>
{
    // Same rule as the app's sign-up form: 8+ characters with uppercase,
    // lowercase, a number and a symbol.
    o.Password.RequiredLength = 8;
    o.Password.RequireDigit = true;
    o.Password.RequireLowercase = true;
    o.Password.RequireUppercase = true;
    o.Password.RequireNonAlphanumeric = true;
    o.User.RequireUniqueEmail = true;
    o.SignIn.RequireConfirmedEmail = true;
    // Login is locked for 5 minutes after 5 wrong passwords in a row.
    o.Lockout.AllowedForNewUsers = true;
    o.Lockout.MaxFailedAccessAttempts = 5;
    o.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
})
    .AddRoles<IdentityRole>()
    .AddEntityFrameworkStores<AppDbContext>()
    .AddDefaultTokenProviders();

builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
    .AddJwtBearer(o =>
    {
        o.TokenValidationParameters = new TokenValidationParameters
        {
        ValidateIssuer = true,
        ValidIssuer = builder.Configuration["Jwt:Issuer"],
        ValidateAudience = true,
        ValidAudience = builder.Configuration["Jwt:Audience"],
        ValidateLifetime = true,
        ValidateIssuerSigningKey = true,
        IssuerSigningKey = new SymmetricSecurityKey(
            Encoding.UTF8.GetBytes(builder.Configuration["Jwt:Key"]!)),
        // Only the algorithm TokenService signs with; any other is refused.
        ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
        // An ended token stops working a minute after it ends, not five.
        ClockSkew = TimeSpan.FromMinutes(1),
        };
        o.Events = new JwtBearerEvents
        {
            // The browser app logs in with the HttpOnly cookie; Swagger and
            // other clients can still send "Authorization: Bearer <token>".
            OnMessageReceived = ctx =>
            {
                if (string.IsNullOrEmpty(ctx.Request.Headers.Authorization) &&
                    ctx.Request.Cookies.TryGetValue(AuthSessions.CookieName, out var cookie))
                {
                    ctx.Token = cookie;
                    ctx.HttpContext.Items[AuthSessions.CookieAuthItem] = true;
                }
                return Task.CompletedTask;
            },
            // A token is only good while its server session is active
            // (logout and password reset end it).
            OnTokenValidated = async ctx =>
            {
                var sessions = ctx.HttpContext.RequestServices.GetRequiredService<AuthSessions>();
                var sid = ctx.Principal?.FindFirst(AuthSessions.SessionClaim)?.Value;
                if (!Guid.TryParse(sid, out var id) || !await sessions.IsActiveAsync(id))
                    ctx.Fail("This login has ended. Please log in again.");
            },
        };
    });
builder.Services.AddAuthorization();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton<AuthAbuseGuard>();
builder.Services.AddSingleton<RecentChanges>();
builder.Services.AddSingleton<SavesInTurn>();
builder.Services.AddScoped<PlaceGuard>();
builder.Services.AddSingleton<GoogleTokenValidator>();
builder.Services.AddAppRateLimits();

// Behind a proxy (nginx) every request comes from the proxy's address. Its
// X-Forwarded-For is believed only when the proxy is in Proxy:KnownNetworks
// ("172.20.0.0/16"), so a client can't pretend to be someone else.
builder.Services.Configure<ForwardedHeadersOptions>(o =>
{
    o.ForwardedHeaders = ForwardedHeaders.XForwardedFor | ForwardedHeaders.XForwardedProto;
    foreach (var network in builder.Configuration.GetSection("Proxy:KnownNetworks").Get<string[]>() ?? [])
        o.KnownIPNetworks.Add(System.Net.IPNetwork.Parse(network));
});
builder.Services.AddScoped<TokenService>();
builder.Services.AddScoped<PlanPricing>();
builder.Services.AddScoped<AuthSessions>();
builder.Services.AddScoped<IEmailSender, SmtpEmailSender>();
builder.Services.AddScoped<IAccountEmailService, AccountEmailService>();
builder.Services.AddSingleton(_ => LocationCatalog.Load(
    Path.Combine(builder.Environment.ContentRootPath, "Data", "location-catalog.json")));
builder.Services.AddCoWorkingServices();
builder.Services.AddVisitors(builder.Configuration, builder.Environment);
builder.Services.AddControllers().AddJsonOptions(o =>
    // Leave out empty fields: smaller answers (the app reads a missing field as null).
    o.JsonSerializerOptions.DefaultIgnoreCondition =
        System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull);

builder.Services.AddResponseCompression(o =>
{
    o.EnableForHttps = true;
    o.Providers.Add<BrotliCompressionProvider>();
    o.Providers.Add<GzipCompressionProvider>();
    o.MimeTypes = ResponseCompressionDefaults.MimeTypes.Concat(["application/problem+json"]);
});
builder.Services.Configure<BrotliCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
builder.Services.Configure<GzipCompressionProviderOptions>(o => o.Level = CompressionLevel.Fastest);
builder.Services.AddOpenApi(options =>
{
    options.AddDocumentTransformer((doc, context, ct) =>
    {
        doc.Components ??= new OpenApiComponents();
        doc.Components.SecuritySchemes = new Dictionary<string, IOpenApiSecurityScheme>
        {
            ["Bearer"] = new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT"
            }
        };

        // this is the missing part: apply the scheme to the operations
        doc.Security =
        [
            new OpenApiSecurityRequirement
            {
                [new OpenApiSecuritySchemeReference("Bearer", doc)] = []
            }
        ];
        return Task.CompletedTask;
    });
});


// Allowed web origins come from Cors:Origins. In Development any localhost
// port is allowed too, because Flutter web picks a random port on each run.
var corsOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>() ?? [];
var allowLocalhost = builder.Environment.IsDevelopment();
builder.Services.AddCors(o => o.AddPolicy("Frontend", p => p
    .SetIsOriginAllowed(origin =>
        corsOrigins.Contains(origin, StringComparer.OrdinalIgnoreCase) ||
        (allowLocalhost && Uri.TryCreate(origin, UriKind.Absolute, out var uri) && uri.IsLoopback))
    .AllowAnyHeader().AllowAnyMethod()
    .AllowCredentials() // the login cookie
    .WithExposedHeaders("Retry-After")));

builder.Services.AddProblemDetails();
builder.Services.AddExceptionHandler<ApiExceptionHandler>();



var app = builder.Build();

using (var scope = app.Services.CreateScope())
{
    var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>();
    foreach (var role in new[] { "Owner", AdminAccount.Role })
        if (!await roles.RoleExistsAsync(role))
            await roles.CreateAsync(new IdentityRole(role));
    if (await AdminAccount.RunCommandAsync(scope.ServiceProvider, args)) return;
}

if (app.Environment.IsDevelopment())
{
    app.MapOpenApi();
    app.UseSwaggerUI(o =>
    {
        o.SwaggerEndpoint("/openapi/v1.json", "GridOS API v1");
        o.DocumentTitle = "GridOS API";
        o.EnableTryItOutByDefault();
        o.DisplayRequestDuration();
        // Log in with POST /api/auth/login and the cookie does the rest.
        // Swagger sends the same anti-CSRF header as the app.
        o.UseRequestInterceptor(
            "(req) => { req.headers['X-Requested-With'] = 'GridOS'; req.credentials = 'same-origin'; return req; }");
    });
}

app.UseForwardedHeaders(); // first: everything after needs the real client address
// API answers hold workspace data, and front desk computers are shared: no
// browser or proxy may keep a copy. An endpoint that may be kept (the blog's
// pictures) says so itself.
app.Use((context, next) =>
{
    context.Response.OnStarting(() =>
    {
        if (!context.Response.Headers.ContainsKey(HeaderNames.CacheControl))
            context.Response.Headers.CacheControl = "no-store";
        return Task.CompletedTask;
    });
    return next(context);
});
app.UseExceptionHandler();
// Empty 401/403/404/405 answers get a JSON problem body with a message.
app.UseStatusCodePages();
app.UseHttpsRedirection();
// Login answers carry tokens: never compress them (BREACH attack).
app.UseWhen(ctx => !ctx.Request.Path.StartsWithSegments("/api/auth") && !VisitorFeature.IsSessionStart(ctx),
    branch => branch.UseResponseCompression());
app.UseCors("Frontend");
app.UseAuthentication();
app.UseRateLimiter(); // after authentication: limits are per owner
app.UseMiddleware<CsrfGuard>();
app.UseMiddleware<AccountGuard>();
app.UseAuthorization();
app.MapControllers();
app.Run();